using System.Text.RegularExpressions;
using AtlasControl.Windows;

namespace AtlasControl;

/// <summary>One game that is downloading now, for the download-mode splash and the tests.</summary>
internal sealed record DownloadItem(
    string Name, double? Percent, string Detail,
    string? Source = null, uint? SteamAppId = null, string? Drive = null, long? FreeBytes = null)
{
    /// <summary>What makes this download the same one across ticks, for leaving Download Mode for it.</summary>
    public string Key => SteamAppId is { } id ? $"steam:{id}" : Name;
}

internal static class DownloadPresentation
{
    public static string Source(DownloadItem item) => string.IsNullOrWhiteSpace(item.Source) ? "Download" : item.Source!;

    public static string Status(DownloadItem item)
    {
        var text = item.Detail?.Trim();
        if (string.IsNullOrEmpty(text) || string.Equals(text, item.Source, StringComparison.OrdinalIgnoreCase) || text == "Steam download")
            return "Downloading";
        if (text.StartsWith("Downloading…", StringComparison.Ordinal)) return "Downloading";
        return text;
    }

    public static string Subtitle(DownloadItem item)
    {
        var parts = new List<string> { Status(item) };
        if (SystemGlance.StorageText(item) is { } storage) parts.Add(storage);
        return string.Join(" · ", parts);
    }
}

/// <summary>Atlas's own downloads and Steam's active downloads, without touching the network.</summary>
internal static class DownloadMonitor
{
    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, DownloadItem> Owned = [];

    public static void SetOwned(string key, string name, double? percent, string detail,
        string? source = null, uint? steamAppId = null, string? drive = null, long? freeBytes = null)
    {
        lock (Gate) Owned[key] = new(name, percent, detail, source, steamAppId, drive, freeBytes);
    }

    public static void ClearOwned(string key)
    {
        lock (Gate) Owned.Remove(key);
    }

    public static List<DownloadItem> Snapshot()
    {
        List<DownloadItem> list;
        lock (Gate) list = [.. Owned.Values];
        // Steam's own live download state works even when the manifest is not written yet.
        foreach (var live in SteamWatch.Downloads)
        {
            if (string.IsNullOrWhiteSpace(live.Name)) continue;
            list.Add(new DownloadItem(live.Name, live.Percent, live.StatusText, "Steam", live.AppId));
        }
        list.AddRange(Steam());
        list.AddRange(PlatformDownloads.Sample());
        return list.DistinctBy(x => x.Key).ToList();
    }

    private static List<DownloadItem> Steam()
    {
        try { return Steam(OptiPackage.Libraries()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    internal static List<DownloadItem> Steam(IEnumerable<string> libraries)
    {
        var list = new List<DownloadItem>();
        foreach (var library in libraries)
        {
            var apps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(apps)) continue;
            IEnumerable<string> manifests;
            try { manifests = Directory.EnumerateFiles(apps, "appmanifest_*.acf").ToArray(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var manifest in manifests)
            {
                if (!uint.TryParse(Path.GetFileNameWithoutExtension(manifest).AsSpan("appmanifest_".Length), out var id)) continue;
                string? name = null;
                long total = 0, done = 0;
                uint flags = 0;
                var inDownloading = Directory.Exists(Path.Combine(apps, "downloading", id.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                try
                {
                    var text = File.ReadAllText(manifest);
                    name = Regex.Match(text, @"""\s*name\s*""\s*""([^""]+)""").Groups[1].Value;
                    _ = long.TryParse(Regex.Match(text, @"""BytesToDownload""\s*""(\d+)""").Groups[1].Value, out total);
                    _ = long.TryParse(Regex.Match(text, @"""BytesDownloaded""\s*""(\d+)""").Groups[1].Value, out done);
                    _ = uint.TryParse(Regex.Match(text, @"""StateFlags""\s*""(\d+)""").Groups[1].Value, out flags);
                    var recent = inDownloading && DateTime.UtcNow - File.GetLastWriteTimeUtc(manifest) < TimeSpan.FromSeconds(30);
                    var pending = total > 0 && done < total && ((flags & 4) == 0 || recent);
                    if (!pending) continue;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
                double? percent = total > 0 ? Math.Clamp(done * 100.0 / total, 0, 100) : null;
                var title = string.IsNullOrWhiteSpace(name) ? $"Game {id}" : name;
                string? drive = null;
                long? free = null;
                try
                {
                    var root = Path.GetPathRoot(library);
                    if (!string.IsNullOrWhiteSpace(root) && DriveInfo.GetDrives().FirstOrDefault(d => string.Equals(d.RootDirectory.FullName, root, StringComparison.OrdinalIgnoreCase)) is { IsReady: true } disk)
                    {
                        drive = root.TrimEnd('\\', '/');
                        free = disk.AvailableFreeSpace;
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
                list.Add(new DownloadItem(title, percent, "Steam download", "Steam", id, drive, free));
            }
        }
        return list;
    }
}
