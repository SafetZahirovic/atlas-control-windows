using System.Text.RegularExpressions;

namespace AtlasControl.Core;

/// <summary>A graphics driver on Intel's page.</summary>
public sealed record DriverOffer(string Version, Uri From);

public enum DriverStep { Nothing, Looking, Loading, Ready, Installing }

/// <param name="Now">The driver in use, null when it isn't Intel's.</param>
/// <param name="Newest">Null until Intel's page was read.</param>
/// <param name="Bytes">How large the download is, 0 when unknown.</param>
/// <param name="Before">The driver before the last update from here, or null.</param>
/// <param name="NoPoint">Windows could not make a restore point, so the user has to say if it goes on.</param>
public sealed record DriverValues(string? Now, DriverOffer? Newest, DriverStep Step, int Percent, long Bytes, string? Problem, string? Before, bool NoPoint)
{
    public bool IsNewer => Newest is { } n && Drivers.Newer(n.Version, Now);
}

public static partial class Drivers
{
    public static readonly Uri Page = new("https://www.intel.com/content/www/us/en/download/785597/intel-arc-graphics-windows.html");
    /// <summary>In percent, without the charger.</summary>
    public const int LeastBattery = 40;

    /// <summary>What the page offers first, or null when the page looks different. A file from anywhere else than Intel's download server doesn't count.</summary>
    public static DriverOffer? Read(string page)
    {
        var link = Link().Match(page);
        if (!link.Success) return null;
        // The file's name has the last two numbers, and the page has the whole one.
        var end = link.Groups[2].Value;
        var version = Full().Matches(page).Select(m => m.Value).FirstOrDefault(v => v.EndsWith("." + end, StringComparison.Ordinal));
        return version is null ? null : new(version, new(link.Groups[1].Value));
    }

    public static bool Newer(string version, string? than) => Version.TryParse(version, out var a) && Version.TryParse(than, out var b) && a > b;

    /// <summary>If a certificate's owner is Intel itself.</summary>
    public static bool IsIntel(string subject) => Owner().Match(subject) is { Success: true } m && m.Groups[1].Value.Trim() is "Intel Corporation";

    /// <summary>Why it can't be installed now, or null.</summary>
    public static string? NotNow(string? game, bool charging, int? battery) =>
        game is not null ? $"Close {game} first" : !charging && battery is { } b && b < LeastBattery ? $"Connect the charger, or charge to {LeastBattery} % first" : null;

    [GeneratedRegex("""href="(https://downloadmirror\.intel\.com/\d+/gfx_win_(\d+\.\d+)\.exe)["]""")] private static partial Regex Link();
    [GeneratedRegex(@"\b\d+\.\d+\.\d+\.\d+\b")] private static partial Regex Full();
    [GeneratedRegex("(?:^|, )O=\"?([^,\"]+)")] private static partial Regex Owner();
}
