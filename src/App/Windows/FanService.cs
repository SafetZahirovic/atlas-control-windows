using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using AtlasControl.Core;
using Microsoft.Win32;

namespace AtlasControl.Windows;

/// <summary>Installs and removes the fan service, and talks to it once a second while own fan speeds are chosen.</summary>
internal sealed class FanService
{
    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint OpenServiceW(nint manager, string name, uint access);
    [DllImport("advapi32", SetLastError = true)] private static extern bool StartServiceW(nint service, uint count, nint words);

    private const string File = "AtlasControl.Fans.exe", Key = @"SOFTWARE\AtlasControl";
    // Only administrators can write there, so no other program can put itself in its place.
    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "AtlasControl"), Installed = Path.Combine(Folder, File);
    private static string Delivered => Path.Combine(AppContext.BaseDirectory, File);

    public static bool IsInstalled
    {
        get
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + FanTalk.Service);
            return key is not null && System.IO.File.Exists(Installed);
        }
    }

    /// <summary>If this version of the app came with another service than the installed one.</summary>
    public static bool IsOld => IsInstalled && System.IO.File.Exists(Delivered) && !System.IO.File.ReadAllBytes(Delivered).AsSpan().SequenceEqual(System.IO.File.ReadAllBytes(Installed));

    /// <summary>Asks for administrator rights and does it. Returns what went wrong, or null.</summary>
    public static string? Ask(bool on)
    {
        try
        {
            if (on && !System.IO.File.Exists(Delivered)) return $"{File} is missing";
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--fans {(on ? "on" : "off")}") { UseShellExecute = true, Verb = "runas" })!;
            p.WaitForExit();
            return p.ExitCode == 0 && IsInstalled == on ? null : $"It did not work ({p.ExitCode})";
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return "You said no to administrator rights"; }
        catch (Exception e) { return e.Message; }
    }

    /// <summary>The part that runs as administrator.</summary>
    public static int Set(bool on)
    {
        try
        {
            var there = Sc("query", FanTalk.Service) == 0;
            if (there && !Stop()) return 2;
            if (!on)
            {
                if (there && Sc("delete", FanTalk.Service) != 0) return 3;
                System.IO.File.Delete(Installed);
                if (Directory.Exists(Folder) && !Directory.EnumerateFileSystemEntries(Folder).Any()) Directory.Delete(Folder);
                using (var key = Registry.LocalMachine.OpenSubKey(Key, true)) key?.DeleteValue("FansHeld", false);
                // The notes about Acer's software can be in there too, and must stay.
                bool empty;
                using (var key = Registry.LocalMachine.OpenSubKey(Key)) empty = key is { ValueCount: 0, SubKeyCount: 0 };
                if (empty) Registry.LocalMachine.DeleteSubKey(Key, false);
                return 0;
            }
            Directory.CreateDirectory(Folder);
            System.IO.File.Copy(Delivered, Installed, true);
            // It starts only when the app asks for it.
            if (!there && Sc("create", FanTalk.Service, "binPath=", $"\"{Installed}\"", "start=", "demand", "DisplayName=", "Atlas Control fans") != 0) return 4;
            Sc("description", FanTalk.Service, "Holds the fan speeds you chose in Atlas Control. Runs only while you use them, and then gives the fans back to the device.");
            // After a crash it starts again, and gives the fans back.
            if (Sc("failure", FanTalk.Service, "reset=", "3600", "actions=", "restart/500/restart/2000/restart/10000") != 0) return 5;
            // Windows' own rights for a service, and people at this computer may start it (RP).
            return Sc("sdset", FanTalk.Service, "D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)(A;;CCLCSWLOCRRCRP;;;IU)") == 0 ? 0 : 6;
        }
        catch (Exception) { return 1; }
    }

    private static bool Stop()
    {
        Sc("stop", FanTalk.Service);
        // Its process must be gone before the file can change.
        for (var i = 0; i < 40; i++)
        {
            var running = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(File));
            foreach (var p in running) p.Dispose();
            if (running.Length == 0) return true;
            Thread.Sleep(250);
        }
        return false;
    }

    private static int Sc(params string[] words)
    {
        using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"), words) { CreateNoWindow = true, UseShellExecute = false })!;
        p.WaitForExit();
        return p.ExitCode;
    }

    // ---- Talking to it --------------------------------------------------

    private readonly Lock _turn = new();
    private NamedPipeClientStream? _pipe;
    private long _askedAt = -100000;
    private bool _afresh;
    private FanStatus? _said;

    public FanStatus? Status { get; private set; }

    /// <summary>The user chose something. Forgets earlier trouble.</summary>
    public void Afresh() => _afresh = true;

    /// <summary>To call every second. Null gives the fans back.</summary>
    public void Tell(int[]? points)
    {
        lock (_turn)
        {
            if (points is null) { Close(); Status = null; return; }
            try
            {
                if (_pipe is null)
                {
                    // An older service doesn't know nine points. The panel offers the update.
                    if (!IsInstalled || IsOld) { Status = null; return; }
                    var pipe = new NamedPipeClientStream(".", FanTalk.Pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
                    try { pipe.Connect(200); }
                    catch (Exception e) when (e is TimeoutException or IOException) { pipe.Dispose(); Start(); return; }
                    _pipe = pipe;
                }
                using var wait = new CancellationTokenSource(4000);
                _pipe.WriteAsync(FanTalk.Request(points, _afresh), wait.Token).AsTask().GetAwaiter().GetResult();
                var answer = new byte[FanTalk.AnswerLength];
                _pipe.ReadExactlyAsync(answer, wait.Token).AsTask().GetAwaiter().GetResult();
                _afresh = false;
                Status = FanTalk.Status(answer);
                if (_said is not { } s || s.Holding != Status.Value.Holding || s.Problem != Status.Value.Problem) Log.Add($"Fans: {Status}");
                _said = Status;
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or UnauthorizedAccessException)
            {
                Log.Add($"Fans: {e.Message}");
                Close();
                Status = null;
            }
        }
    }

    private void Close()
    {
        // The service gives the fans back as soon as the line is closed.
        _pipe?.Dispose();
        _pipe = null;
        _said = null;
    }

    private void Start()
    {
        if (Environment.TickCount64 - _askedAt < 5000) return;
        _askedAt = Environment.TickCount64;
        var manager = Native.OpenSCManagerW(null, null, 1);
        var service = manager == 0 ? 0 : OpenServiceW(manager, FanTalk.Service, 0x10);
        // 1056 is running already
        if (service == 0 || (!StartServiceW(service, 0, 0) && Marshal.GetLastPInvokeError() is not 1056)) Log.Add($"Fan service does not start: error {Marshal.GetLastPInvokeError()}");
        if (service != 0) Native.CloseServiceHandle(service);
        if (manager != 0) Native.CloseServiceHandle(manager);
    }

    /// <summary>After a crash or a power cut in between: the service gives the fans back when it starts.</summary>
    public void Recover()
    {
        using var key = Registry.LocalMachine.OpenSubKey(Key);
        if (key?.GetValue("FansHeld") is not null && IsInstalled) lock (_turn) Start();
    }
}
