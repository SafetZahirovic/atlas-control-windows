namespace AtlasControl.Core;

/// <summary>The game behind the panel. Never says why it can't be paused, or is null.</summary>
public sealed record GameBehind(string Name, bool Paused, bool LeftOut, string? Never);

/// <summary>Decides if a program is a game that can be paused.</summary>
public static class Games
{
    private static readonly string[] Libraries = [@"\steamapps\common\", @"\XboxGames\", @"\Epic Games\", @"\GOG Galaxy\Games\", @"\GOG Games\"];

    // Stores, browsers and players can fill the screen too. Streaming breaks when it is paused.
    private static readonly HashSet<string> NotGames = new(StringComparer.OrdinalIgnoreCase)
    {
        "AtlasControl", "explorer", "steam", "steamwebhelper", "gameoverlayui", "gameoverlayui64", "EpicGamesLauncher", "EpicWebHelper", "GalaxyClient", "Battle.net", "EADesktop", "upc", "UbisoftConnect",
        "XboxPcApp", "XboxGameBar", "GameBar", "Handheld.Desktop", "Handheld.Widget", "Playnite.DesktopApp", "Playnite.FullscreenApp", "OptiScaler",
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "Discord", "Spotify", "vlc", "mpv", "mpc-hc64", "kodi", "obs64",
        "Moonlight", "chiaki", "chiaki-ng", "parsecd", "GeForceNOW", "steamlink", "streaming_client",
        // They draw like games do, and would keep RTSS open.
        "WindowsTerminal", "IntelGraphicsSoftware", "IntelGraphicsSoftware.Overlay", "PredatorSense", "Notepad", "Photos", "Microsoft.Media.Player", "ms-teams", "WhatsApp", "slack", "Code", "TabTip"
    };

    // Online games whose protection can't be seen in their folder.
    private static readonly HashSet<string> Online = new(StringComparer.OrdinalIgnoreCase)
    {
        "cs2", "dota2", "cod", "Overwatch", "VALORANT-Win64-Shipping", "League of Legends", "RobloxPlayerBeta", "destiny2", "Wow", "WowClassic", "ffxiv_dx11", "PathOfExileSteam", "PathOfExile", "r5apex", "r5apex_dx12", "FortniteClient-Win64-Shipping"
    };

    public static IEnumerable<string> OnlineNames => Online;

    public const string HasGuard = "It has anti-cheat", PlaysOnline = "Online game";

    /// <summary>If other programs should stay out of this game.</summary>
    public static bool Protected(GameBehind game) => game.Never is HasGuard or PlaysOnline;

    private static readonly string[] Guards = ["EasyAntiCheat", "BattlEye", "BEClient", "BEService", "start_protected_game", "AntiCheat", "GameGuard", "XIGNCODE", "mhyprot", "HoYoKProtect", "equ8", "PunkBuster"];

    /// <param name="fills">If it fills the screen and reads controllers. Only asked for programs outside the known game folders.</param>
    public static bool IsGame(string path, string windows, Func<bool> fills)
    {
        if (path.StartsWith(windows.TrimEnd('\\') + @"\", StringComparison.OrdinalIgnoreCase) || NotGames.Contains(Name(path))) return false;
        return InLibrary(path) || fills();
    }

    public static bool InLibrary(string path) => Libraries.Any(l => path.Contains(l, StringComparison.OrdinalIgnoreCase));

    public static bool IsOnline(string path) => Online.Contains(Name(path));

    public static bool IsGuard(string fileName) => Guards.Any(g => fileName.Contains(g, StringComparison.OrdinalIgnoreCase));

    /// <summary>The game's own folder, which can be a few levels above the program.</summary>
    public static string Folder(string path)
    {
        foreach (var l in Libraries)
        {
            var at = path.IndexOf(l, StringComparison.OrdinalIgnoreCase);
            if (at < 0) continue;
            var end = path.IndexOf('\\', at + l.Length);
            if (end > 0) return path[..end];
        }
        var last = path.LastIndexOf('\\');
        return last > 0 ? path[..last] : path;
    }

    // Also on a Mac, where the tests run
    public static string Name(string path)
    {
        var file = path[(path.LastIndexOf('\\') + 1)..];
        return file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file[..^4] : file;
    }
}
