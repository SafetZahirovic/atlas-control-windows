using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using AtlasControl.Core;
using Microsoft.Win32;

namespace AtlasControl.Windows;

/// <summary>Finds Intel's installer for the graphics driver in Downloads, and starts it. Nothing happens by itself.</summary>
/// <remarks>The browser downloads it: Intel's page doesn't answer other programs.</remarks>
internal sealed class GraphicsDriver
{
    private readonly Lock _lock = new();
    private DriverValues _now = new(null, null, DriverStep.Nothing, null, null, false);
    // The file that was looked at last, as it was then
    private (string Path, long Size, DateTime Time)? _seen;

    public DriverValues Values(string? before) { lock (_lock) return _now with { Now = Current(), Before = before }; }

    /// <summary>The driver in use, null when it isn't Intel's.</summary>
    public static string? Current()
    {
        using var all = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
        foreach (var name in all?.GetSubKeyNames().Where(n => n.All(char.IsAsciiDigit)) ?? [])
        {
            using var one = all!.OpenSubKey(name);
            if (one?.GetValue("ProviderName") is string who && who.StartsWith("Intel", StringComparison.OrdinalIgnoreCase) && one.GetValue("DriverVersion") is string v) return v;
        }
        return null;
    }

    private void Set(Func<DriverValues, DriverValues> change) { lock (_lock) _now = change(_now); }

    /// <summary>Looks in Downloads. Checking the signature of a large file takes a moment, so each file is only checked once.</summary>
    public void Look()
    {
        lock (_lock)
        {
            if (_now.Step is DriverStep.Checking or DriverStep.Installing) return;
            FileInfo? file = null;
            DriverFile? found = null;
            try
            {
                if (Downloads() is { } folder && Directory.Exists(folder)) found = Drivers.Newest(Directory.EnumerateFiles(folder, "gfx_win_*.exe"), Current());
                if (found is not null) file = new FileInfo(found.Path);
                if (file is not null && _seen == (file.FullName, file.Length, file.LastWriteTimeUtc)) return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
            if (file is null) { _seen = null; if (_now.Found is not null) _now = _now with { Found = null, Step = DriverStep.Nothing, Problem = null, NoPoint = false }; return; }
            _seen = (file.FullName, file.Length, file.LastWriteTimeUtc);
            _now = _now with { Found = found, Step = DriverStep.Checking, Problem = null, NoPoint = false };
            _ = Task.Run(() =>
            {
                string? wrong;
                try { wrong = NotIntel(found!.Path); }
                catch (Exception e) { wrong = e.Message; }
                Log.Add($"Driver {found!.Version} in Downloads: {wrong ?? "signed by Intel"}");
                Set(n => n with { Step = wrong is null ? DriverStep.Ready : DriverStep.Nothing, Problem = wrong });
            });
        }
    }

    private static string? Downloads()
    {
        if (SHGetKnownFolderPath(new("374DE290-123F-4565-9164-39C4925E467B"), 0, 0, out var text) != 0) return null;
        try { return Marshal.PtrToStringUni(text); }
        finally { Marshal.FreeCoTaskMem(text); }
    }

    /// <summary>Asks for administrator rights, and waits until Intel's installer is closed. Returns what went wrong, or null.</summary>
    /// <param name="noPoint">Also without a restore point.</param>
    public string? Install(bool noPoint)
    {
        DriverFile file;
        lock (_lock)
        {
            if (_now is not { Step: DriverStep.Ready, Found: { } f }) return "There is no installer";
            file = f;
            _now = _now with { Step = DriverStep.Installing, Problem = null, NoPoint = false };
        }
        var code = -1;
        string? wrong;
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--driver {(noPoint ? "now" : "point")} \"{file.Path}\"") { UseShellExecute = true, Verb = "runas" })!;
            p.WaitForExit();
            code = p.ExitCode;
            wrong = code switch { 0 => null, 2 => "The file isn't signed by Intel", 3 => "Windows could not make a restore point", 4 => "Intel's installer didn't start", _ => $"It did not work ({code})" };
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { wrong = "You said no to administrator rights"; }
        catch (Exception e) { wrong = e.Message; }
        var now = Current();
        // Intel's installer can also be closed without installing. Only the version in use tells.
        var there = now == file.Version;
        if (wrong is null && !there) wrong = $"The driver is still {now}. It can need a restart";
        Log.Add($"Driver {file.Version} installed: {wrong ?? "done"}");
        Set(n => n with { Found = there ? null : file, Step = there || code == 2 ? DriverStep.Nothing : DriverStep.Ready, Problem = wrong, NoPoint = code == 3 });
        return wrong;
    }

    // ---- As administrator -----------------------------------------------------

    /// <summary>Checks the file again, makes a restore point and opens Intel's installer.</summary>
    public static int Run(bool noPoint, string file)
    {
        try
        {
            // While this is open, nobody can put another file in its place.
            using var hold = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (NotIntel(file) is not null) return 2;
            if (!noPoint && !RestorePoint()) return 3;
            try
            {
                using var p = Process.Start(new ProcessStartInfo(file) { UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory });
                p!.WaitForExit();
                return 0;
            }
            catch (Win32Exception) { return 4; }
        }
        catch (Exception) { return 1; }
    }

    private static bool RestorePoint()
    {
        // 100 begins a change, 10 is a driver
        var info = new RestoreInfo { Event = 100, Kind = 10, Text = "Before the Intel graphics driver" };
        return SRSetRestorePointW(ref info, out var answer) && answer.Status == 0;
    }

    /// <summary>What is wrong with the signature, or null when Windows trusts it and it is Intel's.</summary>
    internal static unsafe string? NotIntel(string file)
    {
        var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        fixed (char* path = file)
        {
            var what = new TrustFile { Size = (uint)sizeof(TrustFile), Path = path };
            // No window, ask if certificates were called back, a file, and remember the answer until it is closed
            var data = new TrustData { Size = (uint)sizeof(TrustData), Ui = 2, Revoked = 1, Kind = 1, File = &what, State = 1, Flags = 0x80 };
            var answer = WinVerifyTrust(-1, &action, &data);
            data.State = 2;
            WinVerifyTrust(-1, &action, &data);
            if (answer != 0) return $"Windows doesn't trust the file (0x{answer:X8})";
        }
#pragma warning disable SYSLIB0057 // The only way in .NET to read who signed a program
        using var signer = new X509Certificate2(X509Certificate.CreateFromSignedFile(file));
#pragma warning restore SYSLIB0057
        return Drivers.IsIntel(signer.Subject) ? null : "The file isn't signed by Intel";
    }

    [StructLayout(LayoutKind.Sequential)] private unsafe struct TrustFile { public uint Size; public char* Path; public nint Handle; public nint Known; }
    [StructLayout(LayoutKind.Sequential)] private unsafe struct TrustData { public uint Size; public nint Policy, Sip; public uint Ui, Revoked, Kind; public TrustFile* File; public uint State; public nint Data, Url; public uint Flags, Context; public nint Signature; }
    [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Unicode)] private struct RestoreInfo { public int Event, Kind; public long Number; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Text; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct RestoreAnswer { public uint Status; public long Number; }
    [DllImport("shell32")] private static extern int SHGetKnownFolderPath(in Guid folder, uint flags, nint user, out nint path);
    [DllImport("wintrust")] private static extern unsafe int WinVerifyTrust(nint window, Guid* action, TrustData* data);
    [DllImport("srclient", CharSet = CharSet.Unicode)] private static extern bool SRSetRestorePointW(ref RestoreInfo info, out RestoreAnswer answer);

    // ---- A try without installing ----------------------------------------------

    /// <summary>Looks in Downloads and checks signatures, but installs nothing. Started by hand, with --driver-try and a file.</summary>
    /// <param name="signed">Programs from Intel that must be accepted.</param>
    public static int Try(string file, string[] signed)
    {
        var lines = new List<string>();
        var bad = 0;
        void Must(bool ok, string what) { lines.Add($"{(ok ? "OK" : "FAILED")}: {what}"); if (!ok) bad++; }
        try
        {
            var folder = Downloads();
            Must(Directory.Exists(folder) && Current() is not null, $"driver {Current()}, Downloads found, newer installer there: {(Drivers.Newest(Directory.EnumerateFiles(folder!, "gfx_win_*.exe"), Current()) is { } d ? $"{d.Version} {NotIntel(d.Path) ?? "signed by Intel"}" : "none")}");
            var mine = NotIntel(Environment.ProcessPath!);
            Must(mine is not null, $"a program without a signature: {mine}");
            var edge = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe");
            if (File.Exists(edge)) { var other = NotIntel(edge); Must(other == "The file isn't signed by Intel", $"a program from Microsoft: {other}"); }
            foreach (var s in signed) { var w = NotIntel(s); Must(w is null, $"{Path.GetFileName(s)} from Intel: {w ?? "accepted"}"); }
        }
        catch (Exception e) { Must(false, e.ToString()); }
        lines.Add(bad == 0 ? "ALL OK" : $"{bad} FAILED");
        File.WriteAllLines(file, lines);
        return bad == 0 ? 0 : 1;
    }
}
