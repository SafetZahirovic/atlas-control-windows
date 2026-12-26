using System.Runtime.InteropServices;

namespace AtlasControl.Windows;

/// <summary>What the CPU and graphics really use, from Windows' own energy meter. Needs no driver.</summary>
internal sealed class ChipPower
{
    [StructLayout(LayoutKind.Explicit)] private struct Value { [FieldOffset(0)] public uint Status; [FieldOffset(8)] public double Number; }
    [DllImport("pdh", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQueryW(string? source, nint user, out nint query);
    [DllImport("pdh", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounterW(nint query, string path, nint user, out nint counter);
    [DllImport("pdh")] private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh")] private static extern uint PdhGetFormattedCounterValue(nint counter, uint format, nint type, out Value value);

    private nint _query, _counter;
    private bool _missing;

    public double? Watts()
    {
        if (_missing) return null;
        if (_query == 0 && (PdhOpenQueryW(null, 0, out _query) != 0 || PdhAddEnglishCounterW(_query, @"\Energy Meter(RAPL_Package0_PKG)\Power", 0, out _counter) != 0))
        {
            _missing = true;
            return null;
        }
        // The first time there is nothing to compare with yet. The meter counts in thousandths of a watt.
        return PdhCollectQueryData(_query) == 0 && PdhGetFormattedCounterValue(_counter, 0x200, 0, out var v) == 0 && v is { Status: 0 or 1, Number: > 0 and < 200000 } ? v.Number / 1000 : null;
    }
}
