using System.Globalization;
using AtlasControl.Windows;
using Microsoft.Win32;

namespace AtlasControl;

/// <summary>Finds the game artwork Steam already keeps on the disk, so Download Mode works offline.</summary>
internal static class GameArt
{
    /// <summary>For tests: the folder that holds the numbered appcache folders.</summary>
    internal static string? LibraryCacheOverride { get; set; }
    internal static string? Find(DownloadItem item) => item.SteamAppId is { } id ? FindSteam(id) : null;

    internal static string? FindSteam(uint appId)
    {
        var root = CacheRoot();
        return root is null ? null : Look(root, appId);
    }

    private static string? Look(string root, uint appId)
    {
        var id = appId.ToString(CultureInfo.InvariantCulture);
        var folder = Path.Combine(root, id);
        if (!Directory.Exists(folder)) return null;
        List<string> files;
        try { files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        if (files.Count == 0) return null;
        string[] preferred = ["library_capsule.png", "library_capsule.jpg", "library_header.png", "library_header.jpg", "logo.png", "library_hero.jpg"];
        foreach (var name in preferred)
            if (files.FirstOrDefault(f => string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase)) is { } hit) return hit;
        // Older Steam layout: numbered folder with the small square app icon directly inside.
        return files.FirstOrDefault(f => Path.GetExtension(f) is ".jpg" or ".jpeg" or ".png")
            ?? files.FirstOrDefault(f => Path.GetExtension(f) is ".ico");
    }

    private static string? CacheRoot()
    {
        if (LibraryCacheOverride is { } preset) return preset;
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is string steam && !string.IsNullOrWhiteSpace(steam))
            {
                var folder = Path.Combine(steam.Replace('/', Path.DirectorySeparatorChar), "appcache", "librarycache");
                if (Directory.Exists(folder)) return folder;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException) { }
        try
        {
            foreach (var library in OptiPackage.Libraries())
            {
                var folder = Path.Combine(library, "appcache", "librarycache");
                if (Directory.Exists(folder)) return folder;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return null;
    }
}
