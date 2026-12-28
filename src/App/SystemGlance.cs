using System.Globalization;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using AtlasControl.Core;
using AtlasControl.Windows;

namespace AtlasControl;

internal sealed record GlanceSnapshot(
    string Time, string? Battery, string? Power, string? Thermal, string? Network, string? Storage)
{
    public static readonly GlanceSnapshot Empty = new(DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture), null, null, null, null, null);
}

/// <summary>The small strip of system facts at the top of Download Mode.</summary>
internal static class SystemGlance
{
    private static readonly Lock NetworkGate = new();
    private static long _lastBytes, _lastAt;
    private static string? _kind, _cachedNetwork;

    internal static GlanceSnapshot Capture(IMachine machine, DownloadItem? item = null)
    {
        LiveValues? live = null;
        try { live = machine.Live(); } catch (Exception e) when (IsExpected(e)) { }
        PowerValues? power = null;
        try { power = machine.Power(); } catch (Exception e) when (IsExpected(e)) { }
        FanStatus? fans = null;
        try { fans = machine.Fans; } catch (Exception e) when (IsExpected(e)) { }
        return new(
            DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture),
            BatteryText(live),
            PowerText(power, downloading: item is not null),
            ThermalText(power, fans),
            NetworkText(),
            StorageText(item));
    }

    internal static string? BatteryText(LiveValues? live)
    {
        if (live?.BatteryPercent is not { } percent) return null;
        return live.Charging ? $"{percent}% · Charging" : $"{percent}%";
    }

    internal static string? PowerText(PowerValues? power, bool downloading)
    {
        if (downloading) return "8 W";
        return power?.SteadyWatts is { } watts ? $"{watts} W" : null;
    }

    internal static string? ThermalText(PowerValues? power, FanStatus? fans)
    {
        var parts = new List<string>();
        if (power?.CpuTemperature is { } temp) parts.Add($"{temp} °C");
        if (fans is { Holding: true } f) parts.Add($"Fan {f.Percent}%");
        return parts.Count > 0 ? string.Join(" · ", parts) : null;
    }

    internal static string? StorageText(DownloadItem? item)
    {
        if (item?.Drive is not { Length: > 0 } drive || item.FreeBytes is not { } free) return null;
        return $"{drive} · {SteamDrive.Format(free)} free";
    }

    internal static string? NetworkText()
    {
        lock (NetworkGate)
        {
            var (bytes, kind) = NetworkCount();
            var now = Environment.TickCount64;
            if (_lastAt == 0 || now <= _lastAt)
            {
                _lastBytes = bytes;
                _lastAt = now;
                _kind = kind;
                _cachedNetwork = kind;
                return _cachedNetwork;
            }
            var seconds = (now - _lastAt) / 1000.0;
            if (seconds < 0.2) return _cachedNetwork;
            var rate = Math.Max(0, (bytes - _lastBytes) / seconds);
            _lastBytes = bytes;
            _lastAt = now;
            if (kind is not null) _kind = kind;
            var label = _kind ?? "Network";
            _cachedNetwork = $"{label} · ↓ {FormatRate(rate)}";
            return _cachedNetwork;
        }
    }

    internal static string FormatRate(double bytesPerSecond)
    {
        if (bytesPerSecond >= 1024 * 1024) return string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB/s", bytesPerSecond / (1024 * 1024));
        if (bytesPerSecond >= 1024) return string.Format(CultureInfo.InvariantCulture, "{0:0} KB/s", bytesPerSecond / 1024);
        return string.Format(CultureInfo.InvariantCulture, "{0:0} B/s", bytesPerSecond);
    }

    private static (long Bytes, string? Kind) NetworkCount()
    {
        try
        {
            long total = 0;
            string? kind = null;
            var foundGateway = false;
            foreach (var network in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (network.OperationalStatus != OperationalStatus.Up) continue;
                if (network.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                IPInterfaceProperties properties;
                try { properties = network.GetIPProperties(); }
                catch (Exception e) when (IsExpected(e)) { continue; }
                var gateway = properties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork);
                if (!gateway && foundGateway) continue;
                long received;
                try { received = network.GetIPv4Statistics().BytesReceived; }
                catch (Exception e) when (IsExpected(e)) { continue; }
                if (gateway && !foundGateway) { total = 0; foundGateway = true; }
                total += received;
                var name = network.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi‑Fi" : "Ethernet";
                if (gateway || kind is null) kind = name;
            }
            return (total, kind);
        }
        catch (Exception e) when (IsExpected(e)) { return (0, null); }
    }

    private static bool IsExpected(Exception e) => e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception
        or InvalidOperationException or NotSupportedException or NetworkInformationException;
}
