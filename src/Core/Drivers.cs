using System.Text.RegularExpressions;

namespace AtlasControl.Core;

/// <summary>An installer from Intel that the user downloaded.</summary>
public sealed record DriverFile(string Version, string Path);

public enum DriverStep { Nothing, Checking, Ready, Installing }

/// <param name="Now">The driver in use, null when it isn't Intel's.</param>
/// <param name="Found">The newest installer in Downloads that is newer than the driver in use, or null.</param>
/// <param name="Before">The driver before the last update from here, or null.</param>
/// <param name="NoPoint">Windows could not make a restore point, so the user has to say if it goes on.</param>
public sealed record DriverValues(string? Now, DriverFile? Found, DriverStep Step, string? Problem, string? Before, bool NoPoint);

public static partial class Drivers
{
    public static readonly Uri Page = new("https://www.intel.com/content/www/us/en/download/785597/intel-arc-graphics-windows.html");
    /// <summary>In percent, without the charger.</summary>
    public const int LeastBattery = 40;

    /// <summary>The newest installer among these files that is newer than the driver in use, or null. Intel names them after the last two numbers of the version.</summary>
    public static DriverFile? Newest(IEnumerable<string> files, string? now) => now is null ? null : files
        .Select(f => (File: f, Name: Installer().Match(f[(f.LastIndexOfAny(['\\', '/']) + 1)..])))
        .Where(f => f.Name.Success)
        .Select(f => new DriverFile($"{string.Join('.', now.Split('.').Take(2))}.{f.Name.Groups[1].Value}", f.File))
        .Where(d => Newer(d.Version, now)).OrderByDescending(d => Version.Parse(d.Version)).FirstOrDefault();

    public static bool Newer(string version, string? than) => Version.TryParse(version, out var a) && Version.TryParse(than, out var b) && a > b;

    /// <summary>If a certificate's owner is Intel itself.</summary>
    public static bool IsIntel(string subject) => Owner().Match(subject) is { Success: true } m && m.Groups[1].Value.Trim() is "Intel Corporation";

    /// <summary>Why it can't be installed now, or null.</summary>
    public static string? NotNow(string? game, bool charging, int? battery) =>
        game is not null ? $"Close {game} first" : !charging && battery is { } b && b < LeastBattery ? $"Connect the charger, or charge to {LeastBattery} % first" : null;

    // A browser adds a number to the name when the file is there already.
    [GeneratedRegex(@"^gfx_win_(\d{1,5}\.\d{1,5})(?: ?\(\d+\))?\.exe$", RegexOptions.IgnoreCase)] private static partial Regex Installer();
    [GeneratedRegex("(?:^|, )O=\"?([^,\"]+)")] private static partial Regex Owner();
}
