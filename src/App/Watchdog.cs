using System.Diagnostics;

namespace AtlasControl;

/// <summary>Keeps Atlas running: a small second process restarts it after a crash or a frozen window.</summary>
internal static class Watchdog
{
    private const string ExitEventName = @"Local\AtlasControl.ExitRequested";
    private const string MutexName = @"Local\AtlasControl.Watchdog";
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(10);
    private static EventWaitHandle? _exit;

    private static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AtlasControl");
    private static string BeatFile => Path.Combine(Root, "heartbeat.txt");
    private static string LogFile => Path.Combine(Root, "watchdog.txt");

    public static void Start()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            _exit = new EventWaitHandle(false, EventResetMode.ManualReset, ExitEventName);
            _exit.Reset();
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return;
            Process.Start(new ProcessStartInfo(exe, $"--watchdog {Environment.ProcessId}")
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Add($"Recovery could not start: {e.Message}");
        }
    }

    public static void Beat()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            Directory.CreateDirectory(Root);
            File.WriteAllText(BeatFile, "1");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The app is exiting on purpose; the recovery process should go too.</summary>
    public static void CleanExit()
    {
        if (!OperatingSystem.IsWindows()) return;
        try { _exit?.Set(); }
        catch (ObjectDisposedException) { }
    }

    public static bool SignalExit()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var exit = EventWaitHandle.OpenExisting(ExitEventName);
            exit.Set();
            return true;
        }
        catch (Exception e) when (e is WaitHandleCannotBeOpenedException or UnauthorizedAccessException or IOException) { return false; }
    }

    internal static bool Stale(DateTime now, DateTime heartbeat, DateTime started, TimeSpan grace, TimeSpan staleAfter) =>
        now - started > grace && now - heartbeat > staleAfter;

    /// <summary>A long gap between checks means the system slept, not that the app hung.</summary>
    internal static bool SystemResumed(DateTime lastCheck, DateTime now) => now - lastCheck > TimeSpan.FromSeconds(3);

    /// <summary>The recovery process. One at a time; returns when the app exits normally.</summary>
    internal static int Run(int initialPid)
    {
        if (!OperatingSystem.IsWindows()) return 0;
        Mutex? only = null;
        try
        {
            only = new Mutex(true, MutexName, out var first);
            if (!first) return 0;
            return Watch(initialPid);
        }
        catch (Exception e) when (e is AbandonedMutexException or WaitHandleCannotBeOpenedException)
        {
            return 0;
        }
        finally { only?.Dispose(); }
    }

    private static int Watch(int initialPid)
    {
        EventWaitHandle? exit = null;
        try { exit = EventWaitHandle.OpenExisting(ExitEventName); }
        catch (WaitHandleCannotBeOpenedException) { }
        try
        {
            if (exit?.WaitOne(0) == true) return 0;
            Process? current = null;
            try { current = Process.GetProcessById(initialPid); }
            catch (ArgumentException) { }
            var started = DateTime.UtcNow;
            var lastLoop = DateTime.UtcNow;
            var quick = 0;
            var killedByUs = false;
            while (true)
            {
                var now = DateTime.UtcNow;
                // Desktop apps and this recovery process are both frozen during Modern Standby.
                // A long gap between checks is a system sleep/wake, not a frozen app.
                if (SystemResumed(lastLoop, now)) started = now;
                lastLoop = now;
                if (exit?.WaitOne(0) == true) { Note("stopped after a normal app exit"); return 0; }
                if (current is null || !Alive(current))
                {
                    var code = ExitCode(current);
                    current?.Dispose();
                    current = null;
                    quick = DateTime.UtcNow - started < TimeSpan.FromSeconds(30) ? quick + 1 : 0;
                    if (!killedByUs) Note($"app closed unexpectedly ({code})");
                    killedByUs = false;
                    var wait = TimeSpan.FromSeconds(Math.Min(10, 1 + Math.Max(0, quick - 1)));
                    if (exit?.WaitOne(wait) == true) { Note("stopped after a normal app exit"); return 0; }
                    current = Launch();
                    started = DateTime.UtcNow;
                    if (current is null)
                    {
                        if (exit?.WaitOne(TimeSpan.FromSeconds(2)) == true) return 0;
                        continue;
                    }
                    Note($"app started again (pid {current.Id})");
                    continue;
                }
                if (Stale(now, Heartbeat(), started, Grace, StaleAfter))
                {
                    Note("app stopped responding; restarting it");
                    try { current.Kill(true); current.WaitForExit(3000); }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
                    killedByUs = true;
                    continue;
                }
                exit?.WaitOne(500);
            }
        }
        finally { exit?.Dispose(); }
    }

    private static DateTime Heartbeat()
    {
        try { return File.Exists(BeatFile) ? File.GetLastWriteTimeUtc(BeatFile) : DateTime.MinValue; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return DateTime.MinValue; }
    }

    private static bool Alive(Process p)
    {
        try { return !p.HasExited; }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { return false; }
    }

    private static string ExitCode(Process? p)
    {
        if (p is null) return "not running";
        try { return $"0x{(uint)p.ExitCode:X8}"; }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { return "unknown"; }
    }

    private static Process? Launch()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return null;
            return Process.Start(new ProcessStartInfo(exe, "--quiet")
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory
            });
        }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException) { return null; }
    }

    private static void Note(string text)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  Recovery: {text}";
        try
        {
            Directory.CreateDirectory(Root);
            File.AppendAllText(LogFile, line + Environment.NewLine);
            using var file = new FileStream(Path.Combine(Root, "events.txt"), FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            using var writer = new StreamWriter(file) { AutoFlush = true };
            writer.WriteLine(line);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
