using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using AtlasControl.Core;
using Microsoft.Win32;

namespace AtlasControl.Windows;

/// <summary>Limits frames with RTSS. It runs only while there is a limit, and its own overlay isn't used.</summary>
/// <remarks>RTSS needs administrator rights to start. The setup asks once and leaves two tasks in Windows: one starts RTSS, one closes it. Neither runs anything of this app.</remarks>
internal static unsafe class Rtss
{
    private const string Notes = @"SOFTWARE\AtlasControl", Note = "LimiterFor", Start = @"\AtlasControl RTSS start", Close = @"\AtlasControl RTSS close";
    private static readonly Lock One = new();
    private static readonly string X86 = Environment.GetFolderPath(Environment.SpecialFolder.SystemX86);

    private static string? Program { get { using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Unwinder\RTSS"); return key?.GetValue("InstallPath") is string p && File.Exists(p) ? p : null; } }
    private static string? Folder => Path.GetDirectoryName(Program);
    private static bool HasRuntime => new[] { "mfc140.dll", "vcruntime140.dll", "msvcp140.dll" }.All(f => File.Exists(Path.Combine(X86, f)));
    private static bool Runs { get { var all = Process.GetProcessesByName("RTSS"); foreach (var p in all) p.Dispose(); return all.Length > 0; } }

    public static LimiterState State
    {
        get
        {
            if (Program is null) return LimiterState.NotInstalled;
            using var me = WindowsIdentity.GetCurrent();
            using var key = Registry.LocalMachine.OpenSubKey(Notes);
            return HasRuntime && key?.GetValue(Note) as string == me.User!.Value ? LimiterState.Ready : LimiterState.NotSetUp;
        }
    }

    /// <summary>Sets the limit for all games, and starts RTSS when needed. Returns what went wrong, or null.</summary>
    /// <remarks>Off doesn't close RTSS: that takes its file out of a running game, and a game crashed when RTSS then started again.</remarks>
    /// <param name="ours">Becomes true when this app started RTSS.</param>
    public static string? Set(int fps, ref bool ours)
    {
        lock (One)
        {
            if (!FpsLimit.Allowed(fps)) return "this limit is not allowed";
            if (State != LimiterState.Ready) return fps == 0 ? null : "RTSS isn't set up";
            try { if (Write(fps) is { } wrong) return wrong; }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { return $"RTSS doesn't answer: {e.Message}"; }
            if (fps == 0 || Runs) return null;
            var code = Tasks("/run", "/tn", Start);
            if (!Wait(() => Runs)) return $"RTSS doesn't start ({code})";
            ours = true;
            return null;
        }
    }

    /// <summary>Tells the games again. RTSS waits 15 seconds in a game with Steam's overlay, and doesn't hear about changes until then.</summary>
    public static void Tell()
    {
        lock (One)
        {
            if (State != LimiterState.Ready || !Runs) return;
            var library = NativeLibrary.Load(Path.Combine(Folder!, "RTSSHooks64.dll"));
            try { ((delegate* unmanaged[Cdecl]<void>)NativeLibrary.GetExport(library, "UpdateProfiles"))(); }
            finally { NativeLibrary.Free(library); }
        }
    }

    /// <summary>Closes RTSS, but never while something that draws like a game is running. True when it is closed.</summary>
    public static bool CloseIfFree()
    {
        lock (One)
        {
            if (!Runs) return true;
            if (GameRuns() is not null) return false;
            // When asked to close, RTSS only hides, so the task ends it.
            Tasks("/run", "/tn", Close);
            return Wait(() => !Runs);
        }
    }

    /// <summary>The program that keeps RTSS open, or null.</summary>
    internal static string? GameRuns()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (var p in Process.GetProcesses())
            using (p)
            {
                try
                {
                    if (p.Id == Environment.ProcessId || p.MainWindowHandle == 0 || GamePause.PathOf(p.Id) is not { } path || !Games.IsGame(path, windows, () => true)) continue;
                    if (Games.InLibrary(path) || p.Modules.Cast<ProcessModule>().Any(m => m.ModuleName.StartsWith("RTSSHooks", StringComparison.OrdinalIgnoreCase)) && GraphicsRules.Draws(p.Modules.Cast<ProcessModule>().Select(m => m.ModuleName)) != DrawsWith.Unknown) return path;
                }
                // Closed meanwhile, or it runs as administrator and says nothing.
                catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
            }
        return null;
    }

    private static bool Wait(Func<bool> until)
    {
        for (var i = 0; i < 40; i++) { if (until()) return true; Thread.Sleep(200); }
        return false;
    }

    // RTSS' own way for other programs to change a setting, from its SDK. It tells the games at once.
    private static string? Write(int fps)
    {
        var library = NativeLibrary.Load(Path.Combine(Folder!, "RTSSHooks64.dll"));
        try
        {
            void Named(string function, string text) { fixed (byte* t = Encoding.ASCII.GetBytes(text + "\0")) ((delegate* unmanaged[Cdecl]<byte*, void>)NativeLibrary.GetExport(library, function))(t); }
            int Property(string function, string text, uint* value) { fixed (byte* t = Encoding.ASCII.GetBytes(text + "\0")) return ((delegate* unmanaged[Cdecl]<byte*, void*, uint, int>)NativeLibrary.GetExport(library, function))(t, value, 4); }
            uint wanted = (uint)fps, one = 1, now = uint.MaxValue;
            Named("LoadProfile", "");
            if (Property("GetProfileProperty", "FramerateLimit", &now) == 0) return "RTSS doesn't know its limit";
            if (now == wanted) return null;
            Property("SetProfileProperty", "FramerateLimit", &wanted);
            Property("SetProfileProperty", "FramerateLimitDenominator", &one);
            Named("SaveProfile", "");
            ((delegate* unmanaged[Cdecl]<void>)NativeLibrary.GetExport(library, "UpdateProfiles"))();
            // Read again from the file, because it can be read-only.
            Named("LoadProfile", "");
            Property("GetProfileProperty", "FramerateLimit", &now);
            return now == wanted ? null : "RTSS didn't keep the limit";
        }
        finally { NativeLibrary.Free(library); }
    }

    /// <summary>If RTSS stays out of this program. Null when RTSS isn't set up.</summary>
    public static bool? StaysOut(string game)
    {
        if (State != LimiterState.Ready) return null;
        try { var f = Path.Combine(Folder!, "Profiles", FpsLimit.FileFor(game)); return File.Exists(f) && FpsLimit.StaysOut(File.ReadAllText(f)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Counts when the game starts the next time.</summary>
    public static string? StayOut(string game, bool on)
    {
        if (StaysOut(game) is not { } now) return "RTSS isn't set up";
        if (now == on) return null;
        try
        {
            var f = Path.Combine(Folder!, "Profiles", FpsLimit.FileFor(game));
            if (on && !File.Exists(f)) { File.WriteAllText(f, FpsLimit.StayOut); return null; }
            if (!on && File.ReadAllText(f) == FpsLimit.StayOut) { File.Delete(f); return null; }
            // The user's own settings for this game stay.
            return WritePrivateProfileStringW("Hooking", "EnableHooking", on ? "0" : "1", f) ? null : "RTSS' file can't be changed";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
    }

    /// <summary>Asks for administrator rights and sets it up, or takes the setup away. Returns what went wrong, or null.</summary>
    public static string? Ask(bool on)
    {
        try
        {
            using var me = WindowsIdentity.GetCurrent();
            // Another account can be the one that answers.
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--limiter {(on ? "on" : "off")} {me.User!.Value}") { UseShellExecute = true, Verb = "runas" })!;
            p.WaitForExit();
            return p.ExitCode switch
            {
                0 => null, 2 => "RTSS could not be downloaded", 3 => "The downloaded RTSS isn't the expected file", 4 => "RTSS could not be installed",
                5 => "Microsoft's runtime could not be downloaded", 6 => "Microsoft's runtime could not be installed", 7 => "Windows didn't take the tasks for RTSS", _ => $"It did not work ({p.ExitCode})"
            };
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return "You said no to administrator rights"; }
        catch (Exception e) { return e.Message; }
    }

    /// <summary>The part that runs as administrator.</summary>
    public static int SetUp(bool on, string user)
    {
        try
        {
            var sid = new SecurityIdentifier(user);
            if (!on)
            {
                foreach (var t in new[] { Start, Close }) Tasks("/delete", "/tn", t, "/f");
                if (Folder is { } there)
                {
                    foreach (var g in Games.OnlineNames) { var f = Path.Combine(there, "Profiles", FpsLimit.FileFor(g)); if (File.Exists(f) && File.ReadAllText(f) == FpsLimit.StayOut) File.Delete(f); }
                    Rights(Path.Combine(there, "Profiles"), sid, false);
                }
                using var notes = Registry.LocalMachine.OpenSubKey(Notes, true);
                notes?.DeleteValue(Note, false);
                return 0;
            }
            if (Program is null)
            {
                if (Get(FpsLimit.Rtss) is not { } zip) return 2;
                if (!FpsLimit.Rtss.Is(zip)) return 3;
                using var archive = new ZipArchive(new MemoryStream(zip));
                if (archive.GetEntry(FpsLimit.Rtss.Name) is not { } entry) return 3;
                using var setup = new MemoryStream();
                using (var from = entry.Open()) from.CopyTo(setup);
                Install(FpsLimit.Rtss.Name, setup.ToArray(), "/S");
                if (!Wait(() => Program is not null)) return 4;
            }
            // RTSS needs this from Microsoft. It can also be listed as installed while its files are gone.
            if (!HasRuntime)
            {
                if (Get(FpsLimit.Runtime) is not { } runtime || !FpsLimit.Runtime.Is(runtime)) return 5;
                Install(FpsLimit.Runtime.Name, runtime, "/install /quiet /norestart");
                if (!HasRuntime) Install(FpsLimit.Runtime.Name, runtime, "/repair /quiet /norestart");
                if (!HasRuntime) return 6;
            }
            var folder = Folder!;
            var profiles = Path.Combine(folder, "Profiles");
            Directory.CreateDirectory(profiles);
            // Only for its settings of games, not for its programs.
            Rights(profiles, sid, true);
            foreach (var g in Games.OnlineNames) { var f = Path.Combine(profiles, FpsLimit.FileFor(g)); if (!File.Exists(f)) File.WriteAllText(f, FpsLimit.StayOut); }
            // Its window would open over the game. Someone who already used RTSS keeps their choice.
            var config = Path.Combine(folder, "Config");
            if (!File.Exists(config)) File.WriteAllText(config, "[Settings]\r\nStartMinimized=1\r\n");
            if (!Task(Start, FpsLimit.Task(user, Program!, "")) || !Task(Close, FpsLimit.Task(user, Path.Combine(Environment.SystemDirectory, "taskkill.exe"), "/F /T /IM RTSS.exe"))) return 7;
            using var key = Registry.LocalMachine.CreateSubKey(Notes);
            key.SetValue(Note, user);
            return 0;
        }
        catch (Exception) { return 1; }
    }

    private static byte[]? Get(OfficialFile file)
    {
        try
        {
            using var web = new HttpClient { Timeout = TimeSpan.FromMinutes(5), MaxResponseContentBufferSize = 100_000_000 };
            return web.GetByteArrayAsync(file.From).GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return null; }
    }

    // Only administrators can write in Program Files, so nothing can take its place before it starts.
    private static void Install(string name, byte[] file, string words)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "AtlasControl", "Setup");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        try
        {
            File.WriteAllBytes(path, file);
            using var p = Process.Start(new ProcessStartInfo(path, words) { UseShellExecute = false })!;
            p.WaitForExit(TimeSpan.FromMinutes(5));
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    private static void Rights(string folder, SecurityIdentifier user, bool on)
    {
        var info = new DirectoryInfo(folder);
        if (!info.Exists) return;
        var rights = info.GetAccessControl();
        var rule = new FileSystemAccessRule(user, FileSystemRights.Modify, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow);
        if (on) rights.SetAccessRule(rule); else rights.RemoveAccessRuleSpecific(rule);
        info.SetAccessControl(rights);
    }

    private static bool Task(string name, string xml)
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "AtlasControl", "task.xml");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        try { File.WriteAllText(file, xml, Encoding.Unicode); return Tasks("/create", "/tn", name, "/xml", file, "/f") == 0; }
        finally { File.Delete(file); }
    }

    private static int Tasks(params string[] words)
    {
        using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), words) { CreateNoWindow = true, UseShellExecute = false })!;
        p.WaitForExit();
        return p.ExitCode;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern bool WritePrivateProfileStringW(string section, string name, string value, string file);
}
