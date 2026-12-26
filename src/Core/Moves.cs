namespace AtlasControl.Core;

public readonly record struct Box(double X, double Y, double Width, double Height)
{
    public double CenterX => X + Width / 2;
    public double CenterY => Y + Height / 2;
}

/// <summary>Finds which control a controller should go to next.</summary>
public static class Moves
{
    public static int Next(IReadOnlyList<Box> boxes, int from, Pad direction)
    {
        if (boxes.Count == 0) return -1;
        if (from < 0 || from >= boxes.Count) return 0;
        var a = boxes[from];
        var best = from;
        var bestScore = double.MaxValue;
        for (var i = 0; i < boxes.Count; i++)
        {
            if (i == from) continue;
            var b = boxes[i];
            var (along, across) = direction switch
            {
                Pad.Up => (a.CenterY - b.CenterY, Gap(a.X, a.Width, b.X, b.Width)),
                Pad.Down => (b.CenterY - a.CenterY, Gap(a.X, a.Width, b.X, b.Width)),
                Pad.Left => (a.CenterX - b.CenterX, Gap(a.Y, a.Height, b.Y, b.Height)),
                Pad.Right => (b.CenterX - a.CenterX, Gap(a.Y, a.Height, b.Y, b.Height)),
                _ => (0, 0)
            };
            // Left and right stay on the same line.
            if (along <= 1 || (direction is Pad.Left or Pad.Right && across > 0)) continue;
            var side = direction is Pad.Up or Pad.Down ? Math.Abs(a.CenterX - b.CenterX) * 0.1 : 0;
            var score = along + across * 3 + side;
            if (score < bestScore) (best, bestScore) = (i, score);
        }
        return best;
    }

    private static double Gap(double a, double aSize, double b, double bSize) => Math.Max(0, Math.Max(a, b) - Math.Min(a + aSize, b + bSize));
}
