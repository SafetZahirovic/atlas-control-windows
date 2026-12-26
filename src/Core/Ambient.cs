namespace AtlasControl.Core;

/// <summary>Finds the colours of the eight lights in a picture of the screen. The same as in Atlas Control for Linux.</summary>
public static class Ambient
{
    public const int Columns = 32, Rows = 20, Count = 24, Gap = 80;
    // Which light shows which part of the screen: the left ring has the left half.
    private static readonly int[,] Zones = { { 6, 5, 1, 0 }, { 7, 4, 2, 3 } };

    /// <summary>Red, green and blue for each light, in the order the controller has them.</summary>
    /// <param name="pixel">Column and row of a grid over the screen.</param>
    public static double[] Colours(Func<int, int, Rgb> pixel)
    {
        Span<double> sums = stackalloc double[8 * 4];
        for (var row = 0; row < Rows; row++)
            for (var column = 0; column < Columns; column++)
            {
                var c = pixel(column, row);
                // More weight on strong colours, as lights show them best
                var weight = Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B)) + 16;
                var at = Zones[row * 2 / Rows, column * 4 / Columns] * 4;
                (sums[at], sums[at + 1], sums[at + 2], sums[at + 3]) = (sums[at] + c.R * weight, sums[at + 1] + c.G * weight, sums[at + 2] + c.B * weight, sums[at + 3] + weight);
            }
        var all = new double[Count];
        for (var light = 0; light < 8; light++)
        {
            var (r, g, b) = (sums[light * 4] / sums[light * 4 + 3], sums[light * 4 + 1] / sums[light * 4 + 3], sums[light * 4 + 2] / sums[light * 4 + 3]);
            var middle = (r + g + b) / 3;
            (all[light * 3], all[light * 3 + 1], all[light * 3 + 2]) = (Glow(r), Glow(g), Glow(b));
            // A light looks brighter than the same value on a screen.
            double Glow(double v) => Math.Pow(Math.Clamp(middle + (v - middle) * 1.6, 0, 255) / 255, 1.6) * 255;
        }
        return all;
    }

    /// <summary>Goes softly towards the new colours.</summary>
    public static void Follow(double[] now, double[] to) { for (var i = 0; i < now.Length; i++) now[i] += (to[i] - now[i]) * 0.4; }

    /// <summary>If somebody could see the difference.</summary>
    public static bool Differs(byte[]? shown, byte[] now) => shown is null || shown.Where((v, i) => Math.Abs(v - now[i]) >= 2).Any();

    /// <summary>Where a part of the screen is in the picture, because the picture stands as the screen is built in.</summary>
    /// <param name="turned">As Windows counts: 1 not, 2 by 90 degrees, 3 by 180, 4 by 270.</param>
    public static (double X, double Y) Place(double x, double y, int turned) => turned switch { 2 => (y, 1 - x), 3 => (1 - x, 1 - y), 4 => (1 - y, x), _ => (x, y) };
}
