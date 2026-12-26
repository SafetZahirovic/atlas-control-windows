using System.Runtime.InteropServices;

namespace AtlasControl.Windows;

/// <summary>Reads Windows' own performance counters, all at once.</summary>
internal sealed unsafe class Counters : IDisposable
{
    private readonly nint _query;
    private readonly List<nint> _counters = [];

    /// <summary>The names in English, on every language of Windows.</summary>
    public Counters(params string[] paths)
    {
        if (PdhOpenQueryW(0, 0, out _query) is var e and not 0) throw new InvalidOperationException($"counters: 0x{e:X8}");
        // One that doesn't exist here stays empty.
        foreach (var p in paths) _counters.Add(PdhAddEnglishCounterW(_query, p, 0, out var c) == 0 ? c : 0);
        PdhCollectQueryData(_query);
    }

    /// <summary>One number for each name. With a star in the name it is the sum.</summary>
    public double?[] Read() => PdhCollectQueryData(_query) == 0 ? [.. _counters.Select(Sum)] : new double?[_counters.Count];

    private static double? Sum(nint counter)
    {
        if (counter == 0) return null;
        uint size = 0;
        // As a double, and more than 100 % is allowed
        if (PdhGetFormattedCounterArrayW(counter, 0x8200, ref size, out var n, null) != 0x800007D2) return null;
        var all = new byte[size];
        fixed (byte* p = all)
        {
            if (PdhGetFormattedCounterArrayW(counter, 0x8200, ref size, out n, p) != 0) return null;
            double? sum = null;
            // Name, state at 8, number at 16
            for (var i = 0; i < n; i++) if (*(uint*)(p + i * 24 + 8) <= 1) sum = (sum ?? 0) + *(double*)(p + i * 24 + 16);
            return sum;
        }
    }

    public void Dispose() => PdhCloseQuery(_query);

    [DllImport("pdh", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQueryW(nint source, nint data, out nint query);
    [DllImport("pdh", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounterW(nint query, string path, nint data, out nint counter);
    [DllImport("pdh")] private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh")] private static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint size, out uint count, byte* items);
    [DllImport("pdh")] private static extern uint PdhCloseQuery(nint query);
}
