namespace AtlasControl.Core;

public enum FrameSource { Dxgi, D3D9, Kernel }

/// <summary>Frames a second, the slowest ones, the time for one, and when the last ones were shown.</summary>
public sealed record FrameValues(double Fps, double Low, double Milliseconds, long[] At);

/// <summary>Remembers when each program showed its last frames.</summary>
public sealed class FrameLog
{
    // Enough for ten seconds at 200 frames a second
    private const int Room = 2048;
    private sealed class Ring { public readonly long[] At = new long[Room]; public int Count; public void Add(long t) => At[Count++ % Room] = t; }
    private readonly Lock _lock = new();
    private readonly Dictionary<(uint, FrameSource), Ring> _rings = [];

    public void Add(uint process, FrameSource source, long at)
    {
        lock (_lock)
        {
            if (!_rings.TryGetValue((process, source), out var r))
            {
                // Programs come and go.
                if (_rings.Count >= 64) foreach (var old in _rings.OrderBy(x => x.Value.At[(x.Value.Count - 1) % Room]).Take(32).ToList()) _rings.Remove(old.Key);
                _rings[(process, source)] = r = new();
            }
            r.Add(at);
        }
    }

    /// <param name="second">Clock ticks in a second.</param>
    public FrameValues? Of(uint process, long now, long second)
    {
        lock (_lock)
        {
            // The kernel hears about the same frames again, so it only counts when nothing else does.
            foreach (var source in new[] { FrameSource.Dxgi, FrameSource.D3D9, FrameSource.Kernel })
                if (_rings.TryGetValue((process, source), out var r) && Values(r, now, second) is { } v) return v;
            return null;
        }
    }

    private static FrameValues? Values(Ring r, long now, long second)
    {
        var have = Math.Min(r.Count, Room);
        var at = new List<long>(have);
        for (var i = r.Count - have; i < r.Count; i++) if (now - r.At[i % Room] <= 10 * second) at.Add(r.At[i % Room]);
        // Several processors can report a little out of order.
        at.Sort();
        if (at.Count < 2 || now - at[^1] > 2 * second) return null;
        var times = new double[at.Count - 1];
        for (var i = 1; i < at.Count; i++) times[i - 1] = (at[i] - at[i - 1]) * 1000.0 / second;
        // Whole frames within the last half second, so it doesn't jump by one
        var first = at.FindIndex(t => at[^1] - t <= second / 2);
        if (first == at.Count - 1) first--;
        var count = at.Count - 1 - first;
        var ms = (at[^1] - at[first]) * 1000.0 / second / count;
        var slow = times.OrderDescending().Take(Math.Max(1, times.Length / 100)).Average();
        return new(1000 / ms, 1000 / slow, ms, [.. at.SkipWhile(t => now - t > 5 * second)]);
    }
}
