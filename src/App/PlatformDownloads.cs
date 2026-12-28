using System.Diagnostics;
using System.Runtime.InteropServices;
using AtlasControl.Windows;

namespace AtlasControl;

/// <summary>Finds active downloads from other game launchers by watching how much they write and read.</summary>
internal static class PlatformDownloads
{
    private const double MinimumRate = 512 * 1024; // bytes per second
    private const int RequiredTicks = 2;

    private static readonly Dictionary<string, string> Launchers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["EpicGamesLauncher"] = "Epic Games",
        ["EpicWebHelper"] = "Epic Games",
        ["EADesktop"] = "EA app",
        ["EABackgroundService"] = "EA app",
        ["Origin"] = "EA app",
        ["OriginWebHelperService"] = "EA app",
        ["Battle.net"] = "Battle.net",
        ["UbisoftConnect"] = "Ubisoft Connect",
        ["upc"] = "Ubisoft Connect",
        ["UbisoftGameLauncher"] = "Ubisoft Connect",
        ["GalaxyClient"] = "GOG Galaxy",
        ["GalaxyClientHelper"] = "GOG Galaxy",
        ["RiotClientServices"] = "Riot Client",
        ["RiotClientUx"] = "Riot Client",
        ["RockstarGamesLauncher"] = "Rockstar Games",
        ["WinStore.App"] = "Microsoft Store",
        ["AppInstallerCLI"] = "Microsoft Store",
        ["BackgroundTransferHost"] = "Microsoft Store",
        ["AmazonGames"] = "Amazon Games"
    };

    private sealed record Seen(long Bytes, DateTime At);
    private static readonly Lock Gate = new();
    private static readonly Dictionary<int, Seen> Last = [];
    private static readonly Dictionary<int, int> Ticks = [];
    private static readonly Dictionary<int, string> Names = [];
    private static List<DownloadItem> _last = [];
    private static DateTime _lastSample = DateTime.MinValue;

    internal static string? Launcher(string process) => Launchers.TryGetValue(process, out var name) ? name : null;

    internal static bool Busy(long bytes, TimeSpan elapsed) =>
        elapsed.TotalSeconds > 0.3 && bytes > 0 && bytes / elapsed.TotalSeconds >= MinimumRate;

    public static List<DownloadItem> Sample()
    {
        if (!OperatingSystem.IsWindows()) return [];
        lock (Gate)
        {
            var now = DateTime.UtcNow;
            if (now - _lastSample < TimeSpan.FromMilliseconds(800)) return _last;
            _lastSample = now;
            var current = new Dictionary<int, (string Label, long Bytes)>();
            foreach (var p in Process.GetProcesses())
            {
                using (p)
                {
                    if (Launcher(p.ProcessName) is not { } label) continue;
                    var handle = Native.OpenProcess(0x1000, false, (uint)p.Id);
                    if (handle == IntPtr.Zero) continue;
                    try
                    {
                        if (!GetProcessIoCounters(handle, out var io)) continue;
                        var bytes = unchecked((long)(io.ReadTransferCount + io.WriteTransferCount + io.OtherTransferCount));
                        current[p.Id] = (label, bytes);
                        Names[p.Id] = label;
                    }
                    finally { Native.CloseHandle(handle); }
                }
            }
            var active = new List<DownloadItem>();
            foreach (var (id, (label, bytes)) in current)
            {
                if (Last.TryGetValue(id, out var before) && Busy(bytes - before.Bytes, now - before.At))
                {
                    var streak = Ticks.GetValueOrDefault(id) + 1;
                    Ticks[id] = streak;
                    if (streak >= RequiredTicks) active.Add(new DownloadItem($"{label} download", null, label, label));
                }
                else Ticks[id] = 0;
                Last[id] = new(bytes, now);
            }
            foreach (var id in Last.Keys.Where(id => !current.ContainsKey(id)).ToArray()) { Last.Remove(id); Ticks.Remove(id); Names.Remove(id); }
            _last = active.DistinctBy(x => x.Name).ToList();
            return _last;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
        public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool GetProcessIoCounters(IntPtr process, out IoCounters counters);
}
