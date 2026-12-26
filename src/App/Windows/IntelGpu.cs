using System.Runtime.InteropServices;

namespace AtlasControl.Windows;

/// <summary>Asks Intel's own library, which comes with the graphics driver, how busy and warm the graphics are. Only reads.</summary>
internal sealed unsafe class IntelGpu : IDisposable
{
    private readonly nint _api, _device;
    private (double Time, double Busy, double Energy)? _last;

    public sealed record Values(double? Percent, double? Watts, int? Temperature, int? MHz);

    public IntelGpu(bool levelZero = false)
    {
        // ctl_init_args_t: size, version, the library version we know (1.1), flags
        var init = stackalloc byte[36];
        new Span<byte>(init, 36).Clear();
        *(uint*)init = 36;
        *(uint*)(init + 8) = 1 << 16 | 1;
        *(uint*)(init + 12) = levelZero ? 1u : 0;
        nint api;
        Check(ctlInit(init, &api), "start");
        _api = api;
        uint n = 0;
        Check(ctlEnumerateDevices(api, &n, null), "count");
        if (n == 0) { ctlClose(api); throw new InvalidOperationException("no Intel graphics"); }
        var all = new nint[n];
        fixed (nint* p = all) Check(ctlEnumerateDevices(api, &n, p), "list");
        _device = all[0];
    }

    internal readonly byte[] Raw = new byte[1024];

    public Values Read()
    {
        fixed (byte* t = Raw)
        {
            // ctl_power_telemetry_t: 1024 bytes. Each value has 24: known, unit, type, and the number at 16.
            Array.Clear(Raw);
            *(uint*)t = 1024;
            t[4] = 1;
            Check(ctlPowerTelemetryGet(_device, t), "read");
            double? time = Number(t + 8), energy = Number(t + 32), busy = Number(t + 128);
            double? percent = null, watts = null;
            if (time is { } now)
            {
                if (_last is { } l && now - l.Time > 0.05)
                {
                    if (busy is { } b) percent = Math.Clamp(100 * (b - l.Busy) / (now - l.Time), 0, 100);
                    if (energy is { } e && e >= l.Energy) watts = (e - l.Energy) / (now - l.Time);
                }
                _last = (now, busy ?? 0, energy ?? 0);
            }
            return new(percent, watts, (int?)Number(t + 104), (int?)Number(t + 80));
        }
    }

    internal static double? Number(byte* item)
    {
        if (item[0] == 0) return null;
        var v = item + 16;
        return *(int*)(item + 8) switch { 0 => *(sbyte*)v, 1 => *v, 2 => *(short*)v, 3 => *(ushort*)v, 4 => *(int*)v, 5 => *(uint*)v, 6 => *(long*)v, 7 => *(ulong*)v, 8 => *(float*)v, 9 => *(double*)v, _ => null };
    }

    private static void Check(uint error, string what) { if (error != 0) throw new InvalidOperationException($"Intel graphics, {what}: 0x{error:X8}"); }
    public void Dispose() => ctlClose(_api);

    [DllImport("ControlLib")] private static extern uint ctlInit(byte* args, nint* api);
    [DllImport("ControlLib")] private static extern uint ctlClose(nint api);
    [DllImport("ControlLib")] private static extern uint ctlEnumerateDevices(nint api, uint* count, nint* devices);
    [DllImport("ControlLib")] private static extern uint ctlPowerTelemetryGet(nint device, byte* telemetry);
}
