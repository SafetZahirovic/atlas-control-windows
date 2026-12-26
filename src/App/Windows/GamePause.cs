using System.Diagnostics;
using System.Runtime.InteropServices;
using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Pauses the game behind the panel, so it doesn't react to the buttons. Nothing is put into the game.</summary>
/// <remarks>Windows itself lets the game go on when this app ends, also after a crash.</remarks>
internal sealed class GamePause(PowerSettings settings)
{
    private sealed record Found(int Id, string Path, string? Never);

    private readonly Lock _lock = new();
    private readonly Dictionary<string, string?> _guards = new(StringComparer.OrdinalIgnoreCase);
    private Found? _game;
    private nint _process, _hold;
    private bool _wanted;

    public GameBehind? Behind
    {
        get { lock (_lock) return _game is { } g ? new(Games.Name(g.Path), _hold != 0, settings.LeftOut.Contains(Games.Name(g.Path), StringComparer.OrdinalIgnoreCase), g.Never) : null; }
    }

    /// <summary>The game's process and the name of its file, for the graphics driver.</summary>
    public (int Id, string File)? Program { get { lock (_lock) return _game is { } g ? (g.Id, g.Path[(g.Path.LastIndexOf('\\') + 1)..]) : null; } }

    /// <summary>Finds out if this window is a game. Looks through its folder the first time, so not for the window's own thread.</summary>
    public void Look(nint window)
    {
        Found? found = null;
        try
        {
            Native.GetWindowThreadProcessId(window, out var id);
            using var p = Process.GetProcessById((int)id);
            var path = PathOf((int)id);
            if (path is not null && Games.IsGame(path, Environment.GetFolderPath(Environment.SpecialFolder.Windows), () => FillsScreen(window) && ReadsControllers(p)))
                found = new((int)id, path, Never(path));
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }
        lock (_lock) { if (_hold == 0) _game = found; }
    }

    /// <summary>Pauses the game that was found, if the settings say so. Safe to call again.</summary>
    public void Pause()
    {
        lock (_lock)
        {
            _wanted = true;
            if (!settings.PauseGames || _hold != 0 || Behind is not { LeftOut: false } game) return;
            if (game.Never is { } never) { Log.Add($"{game.Name} not paused: {never}"); return; }
            var clock = Stopwatch.StartNew();
            var error = Hold(_game!.Id, out _process, out _hold);
            Log.Add(error == 0 ? $"{game.Name} paused after {clock.ElapsedMilliseconds} ms" : $"{game.Name} NOT paused: 0x{error:X8}");
            if (error != 0) _game = _game with { Never = "Windows doesn't allow it" };
        }
    }

    public void GoOn()
    {
        lock (_lock)
        {
            _wanted = false;
            Release();
        }
    }

    /// <summary>After a setting changed while the panel is open.</summary>
    public void Again()
    {
        lock (_lock)
        {
            if (!_wanted) return;
            if (settings.PauseGames && Behind is { LeftOut: false }) Pause(); else Release();
        }
    }

    private void Release()
    {
        if (_hold == 0) return;
        LetGo(_process, _hold);
        (_process, _hold) = (0, 0);
        Log.Add("The game goes on");
    }

    /// <summary>Returns 0, or Windows' error.</summary>
    internal static uint Hold(int id, out nint process, out nint hold)
    {
        hold = 0;
        // Pause and go on, change its state, ask for its name
        process = OpenProcess(0x0800 | 0x0200 | 0x1000, false, id);
        if (process == 0) return (uint)Marshal.GetLastPInvokeError();
        var error = NtCreateProcessStateChange(out hold, 0x02000000, 0, process, 0);
        if (error == 0) error = NtChangeProcessState(hold, process, 0, 0, 0, 0);
        if (error == 0) return 0;
        if (hold != 0) CloseHandle(hold);
        CloseHandle(process);
        (process, hold) = (0, 0);
        return error;
    }

    internal static void LetGo(nint process, nint hold)
    {
        NtChangeProcessState(hold, process, 1, 0, 0, 0);
        // Closing it is enough, also if the line above failed.
        CloseHandle(hold);
        CloseHandle(process);
    }

    private string? Never(string path)
    {
        if (Games.IsOnline(path)) return "Online game";
        var folder = Games.Folder(path);
        if (_guards.TryGetValue(folder, out var known)) return known;
        string? why = null;
        try
        {
            var all = Directory.EnumerateFileSystemEntries(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true, AttributesToSkip = 0 });
            if (all.Take(20000).Any(f => Games.IsGuard(Path.GetFileName(f)))) why = "It has anti-cheat";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { why = "Its folder can't be checked for anti-cheat"; }
        return _guards[folder] = why;
    }

    /// <summary>If the program of this window is a game. Doesn't look for anti-cheat.</summary>
    internal static bool IsGame(nint window)
    {
        Native.GetWindowThreadProcessId(window, out var id);
        try
        {
            using var p = Process.GetProcessById((int)id);
            return PathOf((int)id) is { } path && Games.IsGame(path, Environment.GetFolderPath(Environment.SpecialFolder.Windows), () => FillsScreen(window) && ReadsControllers(p));
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }

    private static bool FillsScreen(nint window)
    {
        if (!Native.GetWindowRect(window, out var r)) return false;
        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfoW(MonitorFromWindow(window, 2), ref info) && r.Left <= info.Screen.Left && r.Top <= info.Screen.Top && r.Right >= info.Screen.Right && r.Bottom >= info.Screen.Bottom;
    }

    private static bool ReadsControllers(Process p)
    {
        try { return p.Modules.Cast<ProcessModule>().Any(m => m.ModuleName.StartsWith("xinput", StringComparison.OrdinalIgnoreCase) || m.ModuleName.StartsWith("dinput", StringComparison.OrdinalIgnoreCase) || m.ModuleName.StartsWith("gameinput", StringComparison.OrdinalIgnoreCase)); }
        catch (Exception) { return false; }
    }

    private static string? PathOf(int id)
    {
        var p = OpenProcess(0x1000, false, id);
        if (p == 0) return null;
        try
        {
            var text = new char[1024];
            var length = text.Length;
            return QueryFullProcessImageNameW(p, 0, text, ref length) ? new(text, 0, length) : null;
        }
        finally { CloseHandle(p); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public uint Size; public Native.Rect Screen, Work; public uint Flags; }
    [DllImport("user32")] private static extern nint MonitorFromWindow(nint window, uint otherwise);
    [DllImport("user32")] private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [DllImport("kernel32", SetLastError = true)] private static extern nint OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(nint process, uint flags, [Out] char[] name, ref int length);
    [DllImport("ntdll")] private static extern uint NtCreateProcessStateChange(out nint hold, uint access, nint attributes, nint process, ulong zero);
    [DllImport("ntdll")] private static extern uint NtChangeProcessState(nint hold, nint process, int what, nint more, nuint length, ulong zero);
}
