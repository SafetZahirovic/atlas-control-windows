using System.Text.RegularExpressions;
using AtlasControl.Windows;
using Microsoft.Win32;

namespace AtlasControl;

internal enum SteamState { Missing, Pending, Installed }
internal enum SteamFilter { All, Installed, NotInstalled }
internal enum SteamSort { LastPlayed, Newest, Oldest, MostPlayed, LeastPlayed, Name }

internal sealed record SteamGame(uint Id, string Name, SteamState State = SteamState.Missing,
    uint Minutes = 0, long LastPlayed = 0, long Release = 0, string? InstallDir = null, string? Library = null)
{
    public bool CanInstall => Id > 0 && State == SteamState.Missing;
    public string InstallUri => CanInstall ? $"steam://install/{Id}" : throw new InvalidOperationException();
    public string Status => State switch { SteamState.Installed => "Installed", SteamState.Pending => "Install pending", _ => "Not installed" };
    public string Time => Minutes < 60 ? $"{Minutes} min" : $"{Minutes / 60} h {Minutes % 60} min";
    public static string Date(long timestamp) => timestamp is > 0 and <= 253402300799
        ? DateTimeOffset.FromUnixTimeSeconds(timestamp).ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture) : "Unknown";
}

internal sealed record InstallChoices(uint Account, SteamGame[] Games)
{
    public SteamGame[] Select(string query, SteamFilter filter, SteamSort sort)
    {
        var matches = Games.Where(g => g.Name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
            (filter == SteamFilter.All || (filter == SteamFilter.Installed) == (g.State == SteamState.Installed)));
        var sorted = sort switch
        {
            SteamSort.LastPlayed => matches.OrderByDescending(g => g.LastPlayed),
            SteamSort.Newest => matches.OrderByDescending(g => g.Release),
            SteamSort.Oldest => matches.OrderBy(g => g.Release == 0 ? long.MaxValue : g.Release),
            SteamSort.MostPlayed => matches.OrderByDescending(g => g.Minutes),
            SteamSort.LeastPlayed => matches.OrderBy(g => g.Minutes),
            _ => matches.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
        };
        return sorted.ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Id).ToArray();
    }
}

/// <summary>Read the local Steam cache only when the picker opens. Never keep a catalogue on disk.</summary>
internal static class SteamInstall
{
    public static uint Account()
    {
        if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess", "ActiveUser", null) is not int id || id == 0)
            throw new AppProblem("Start Steam and sign in on this device, then try again.");
        return unchecked((uint)id);
    }

    public static InstallChoices Read(CancellationToken token)
    {
        var account = Account();
        var libraries = Libraries();
        var games = SteamCatalog.Read(libraries[0], account, libraries, token);
        if (Account() != account) throw new AppProblem("Steam account changed. Refresh the list.");
        return new(account, games);
    }

    internal static string[]? LibraryOverride { get; set; }

    private static string[] Libraries()
    {
        if (LibraryOverride is { } preset) return preset;
        var paths = OptiPackage.Libraries().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (paths.Length == 0) throw new AppProblem("Couldn’t find Steam on this device.");
        return paths;
    }

    public static void Check(ulong account, SteamGame game)
    {
        if (Account() != account) throw new AppProblem("Steam account changed. Refresh the list.");
        if (!game.CanInstall || Libraries().Any(p => File.Exists(Manifest(p, game.Id)))) throw new AppProblem("Already installed or downloading. Refresh the list.");
    }

    private static string Manifest(string root, uint id) => Path.Combine(root, "steamapps", $"appmanifest_{id}.acf");

    internal static bool HasManifest(uint id) => Libraries().Any(root => File.Exists(Manifest(root, id)));

    internal static bool IsInstalled(uint id) => LibraryOf(id) is not null;

    internal static string? LibraryOf(uint id)
    {
        foreach (var root in Libraries())
        {
            var path = Manifest(root, id);
            if (File.Exists(path) && State(path) == SteamState.Installed) return root;
        }
        return null;
    }

    public static void Uninstall(SteamGame game) => UninstallIn(Libraries(), game);

    internal static void UninstallIn(string[] libraries, SteamGame game)
    {
        if (game.Id == 0 || game.State != SteamState.Installed)
            throw new AppProblem("Only installed games can be uninstalled. Refresh the list.");
        string? manifest = null, library = null;
        foreach (var root in libraries)
        {
            var path = Manifest(root, game.Id);
            if (!File.Exists(path)) continue;
            manifest = path;
            library = root;
            break;
        }
        if (manifest is null || library is null)
            throw new AppProblem("This game is no longer installed in a Steam library. Refresh the list.");
        if (State(manifest) != SteamState.Installed)
            throw new AppProblem("Steam is still updating this game. Wait for it to finish, then try again.");

        string installDir;
        try
        {
            var match = Regex.Match(File.ReadAllText(manifest), @"""installdir""\s+""([^""]*)""");
            if (!match.Success) throw new AppProblem("Steam’s install record has no game folder. Refresh the list.");
            installDir = match.Groups[1].Value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new AppProblem("Steam’s install record could not be read. Close Steam and try again.");
        }

        var common = Path.GetFullPath(Path.Combine(library, "steamapps", "common"));
        var target = SafeFolder(common, installDir)
            ?? throw new AppProblem("This game’s install folder could not be verified, so nothing was removed.");
        try
        {
            if (Directory.Exists(target)) Directory.Delete(target, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new AppProblem("The game files could not be removed. Close the game and Steam, then try again.");
        }
        try { File.Delete(manifest); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new AppProblem("The game files were removed, but Steam’s install record could not be. Close Steam and try again.");
        }

        // Steam's own caches for the app are not part of the game folder.
        var app = game.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string[] leftovers =
        [
            Path.Combine(library, "steamapps", "downloading", app),
            Path.Combine(library, "steamapps", "temp", app),
            Path.Combine(library, "steamapps", "shadercache", app),
            Path.Combine(library, "steamapps", "workshop", "content", app)
        ];
        foreach (var folder in leftovers)
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private static string? SafeFolder(string common, string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || folder is "." or "..") return null;
        if (folder.IndexOfAny(['/', '\\', ':']) >= 0 || folder.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
        var root = common.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var full = Path.GetFullPath(Path.Combine(root, folder));
        var prefix = root + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return full.StartsWith(prefix, comparison) ? full : null;
    }

    internal static SteamState State(string path)
    {
        try
        {
            // Steam also writes manifests before downloads finish. Bit 4 means fully installed.
            var flags = Regex.Match(File.ReadAllText(path), @"""StateFlags""\s+""(\d+)""").Groups[1].Value;
            if (uint.TryParse(flags, out var value) && (value & 4) == 0) return SteamState.Pending;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return SteamState.Installed;
    }

}
