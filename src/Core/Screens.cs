namespace AtlasControl.Core;

public sealed record ScreenMode(int Width, int Height, int Hz);

/// <summary>Variable refresh rate. Off means that the lowest rate is the highest too.</summary>
public sealed record VrrValues(bool On, int From, int To);

/// <param name="Now">Null when Windows doesn't say.</param>
/// <param name="BuiltIn">The Atlas's own screen, which can show everything that Windows offers.</param>
/// <param name="Brightness">In percent, null when it can't be changed.</param>
/// <param name="Vrr">Null when Intel's driver doesn't say it for exactly one screen.</param>
public sealed record ScreenValues(ScreenMode? Now, IReadOnlyList<ScreenMode> All, bool BuiltIn, int? Brightness, VrrValues? Vrr);

public static class ScreenRules
{
    /// <summary>The darkest that is offered. At 0 % the picture can be hard to see.</summary>
    public const int Darkest = 1;

    /// <summary>The sizes worth choosing, largest first: 16:10 and 16:9, the largest and the one in use.</summary>
    public static List<(int Width, int Height)> Sizes(ScreenValues s)
    {
        var all = s.All.Select(m => (m.Width, m.Height)).Distinct().OrderByDescending(m => (long)m.Width * m.Height).ToList();
        var now = s.Now is { } n ? (n.Width, n.Height) : default;
        return [.. all.Where((m, i) => i == 0 || m == now || m.Height >= 720 && (m.Width * 10 == m.Height * 16 || m.Width * 9 == m.Height * 16))];
    }

    /// <summary>The refresh rates for the size in use, slowest first.</summary>
    public static List<int> Rates(ScreenValues s) => s.Now is not { } n ? [] : [.. s.All.Where(m => (m.Width, m.Height) == (n.Width, n.Height)).Select(m => m.Hz).Distinct().Order()];

    /// <summary>Another size, with the same refresh rate if it has that, else the fastest below it.</summary>
    public static ScreenMode? Resized(ScreenValues s, int width, int height)
    {
        var there = s.All.Where(m => (m.Width, m.Height) == (width, height)).OrderByDescending(m => m.Hz).ToList();
        return there.FirstOrDefault(m => m.Hz <= (s.Now?.Hz ?? int.MaxValue)) ?? there.LastOrDefault();
    }
}
