using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Reads what the overlay shows, and only what its level needs. Changes nothing.</summary>
internal sealed class OverlayReader(Func<PowerValues?> power, Func<ScreenInfo?> screen, string traceName = FrameTrace.Usual, Func<string?, int>? levelFor = null) : IDisposable
{
    private readonly Lock _lock = new();
    private volatile FrameTrace? _trace;
    private IntelGpu? _gpu;
    private Counters? _counters;
    private bool _noTrace, _noGpu;
    private long _lastGame, _lastNet;
    private (int Id, bool Game) _front;
    private (int Id, string? Name) _name;
    private int _game;
    private (long Idle, long Busy)[]? _cores;
    private (long Down, long Up)? _net;
    private volatile PowerValues? _power;
    private int _turn;
    private volatile int _counted;
    private Task? _asking;

    /// <param name="preview">While the panel is open. Then the last game still counts.</param>
    public OverlayValues Read(int level, bool preview)
    {
        lock (_lock)
        {
            var now = Environment.TickCount64;
            var front = Native.GetForegroundWindow();
            Native.GetWindowThreadProcessId(front, out var process);
            var id = (int)process;
            if (id == Environment.ProcessId) id = _game;
            else if (id != _front.Id || !_front.Game) _front = (id, GamePause.IsGame(front));
            var game = id != 0 && id == _front.Id && _front.Game;
            if (game) (_game, _lastGame) = (id, now);
            if (!game && !preview && !AlwaysOn)
            {
                // Nothing runs while there is no game.
                if (now - _lastGame > 30000) Stop();
                return new();
            }
            if (_name.Id != id) _name = (id, game ? GamePause.PathOf(id) is { } path ? Games.Name(path) : null : null);
            // This game has a level of its own, and that is off or not known here yet.
            if ((levelFor?.Invoke(_name.Name) ?? level) == 0 && !preview) { Stop(); return new() { InGame = game, Game = _name.Name }; }
            if (_trace is null && !_noTrace)
                try { _trace = new(traceName); Log.Add("Overlay: counting frames"); }
                catch (Exception e) { _noTrace = true; Log.Add($"Overlay can't count frames: {e.Message}"); }
            _counted = id;
            var v = new OverlayValues { InGame = game, Game = _name.Name, Frames = Frames() };
            if (level < 2) return v;

            _counters ??= new(@"\Energy Meter(RAPL_Package0_PKG)\Power", @"\Energy Meter(RAPL_Package0_PP0)\Power", @"\GPU Adapter Memory(*)\Shared Usage", @"\GPU Adapter Memory(*)\Dedicated Usage", @"\Processor Information(_Total)\% Processor Performance", @"\Processor Information(_Total)\Processor Frequency");
            var c = _counters.Read();
            if (_gpu is null && !_noGpu)
                try { _gpu = new(); }
                catch (Exception e) { _noGpu = true; Log.Add($"Overlay: {e.Message}"); }
            IntelGpu.Values? g = null;
            try { g = _gpu?.Read(); } catch (InvalidOperationException) { /* The driver can be restarting. */ _gpu?.Dispose(); _gpu = null; }
            var cores = ReadCores();
            var mem = new Native.Memory { Length = (uint)Marshal.SizeOf<Native.Memory>() };
            Native.GlobalMemoryStatusEx(ref mem);
            const double gb = 1024.0 * 1024 * 1024;
            v = v with
            {
                GpuPercent = g?.Percent, GpuWatts = g?.Watts, GpuMHz = g?.MHz, CpuPercent = cores.Length > 0 ? cores.Average() : null,
                ChipWatts = Watts(c[0]), CpuWatts = Watts(c[1]), VideoGB = c[2] is null && c[3] is null ? null : ((c[2] ?? 0) + (c[3] ?? 0)) / gb,
                CpuMHz = c[4] * c[5] / 100, MemoryGB = (mem.Total - mem.Free) / gb
            };
            if (Native.CallNtPowerInformation(5, 0, 0, out var b, (uint)Marshal.SizeOf<Native.Battery>()) == 0 && b.Present != 0 && b.Max > 0)
            {
                double? watts = b.Rate is 0 or int.MinValue ? null : Math.Abs(b.Rate / 1000.0);
                v = v with
                {
                    BatteryPercent = (int)Math.Round(100.0 * b.Remaining / b.Max), Charging = b.Charging != 0, BatteryWatts = watts,
                    BatteryLeft = b.Discharging != 0 && watts > 0.5 ? TimeSpan.FromHours(Math.Min(99, b.Remaining / 1000.0 / watts.Value)) : null
                };
            }
            if (level < 3) return v;

            // Heat and fans change slowly, and the power controller can take its time. Nothing waits for it.
            if (_turn++ % 4 == 0 && _asking is null or { IsCompleted: true }) _asking = Task.Run(() => { try { _power = power(); } catch (Exception e) { Log.Add($"Overlay, heat and fans: {e.Message}"); } });
            v = v with { ChipHeat = _power?.CpuTemperature };
            if (level < 4) return v;

            var (down, up) = ReadNet(now);
            return v with { Cores = cores, LeftFan = _power?.LeftFan, RightFan = _power?.RightFan, DownMB = down, UpMB = up, Screen = screen() is { } s ? $"{s.Width} x {s.Height}, {s.Hz} Hz" : null };
        }
    }

    /// <summary>Can be called at any time, also while the rest is being read.</summary>
    public FrameValues? Frames()
    {
        if (_trace is not { } t) return null;
        t.Flush();
        return t.Frames.Of((uint)_counted, System.Diagnostics.Stopwatch.GetTimestamp(), System.Diagnostics.Stopwatch.Frequency);
    }

    /// <summary>Also without a game.</summary>
    public bool AlwaysOn { get; set; }

    private static double? Watts(double? thousandths) => thousandths is > 0 and < 200000 ? thousandths / 1000 : null;

    private double[] ReadCores()
    {
        var n = Environment.ProcessorCount;
        // For each: idle, kernel with idle in it, user, two more times, and a count
        var data = new long[n * 6];
        if (NtQuerySystemInformation(8, data, (uint)(data.Length * 8), out _) != 0) return [];
        var now = Enumerable.Range(0, n).Select(i => (Idle: data[i * 6], Busy: data[i * 6 + 1] + data[i * 6 + 2])).ToArray();
        var before = _cores;
        _cores = now;
        return before is null ? [] : [.. now.Select((x, i) => x.Busy > before[i].Busy ? Math.Clamp(100.0 * (1 - (double)(x.Idle - before[i].Idle) / (x.Busy - before[i].Busy)), 0, 100) : 0)];
    }

    private (double?, double?) ReadNet(long now)
    {
        long down = 0, up = 0;
        foreach (var i in NetworkInterface.GetAllNetworkInterfaces().Where(i => i.OperationalStatus == OperationalStatus.Up && i.NetworkInterfaceType is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet))
        {
            var s = i.GetIPStatistics();
            (down, up) = (down + s.BytesReceived, up + s.BytesSent);
        }
        var (before, seconds) = (_net, (now - _lastNet) / 1000.0);
        (_net, _lastNet) = ((down, up), now);
        return before is { } b && seconds is > 0 and < 5 ? (Math.Max(0, down - b.Down) / seconds / 1e6, Math.Max(0, up - b.Up) / seconds / 1e6) : (null, null);
    }

    private void Stop()
    {
        if (_trace is not null) Log.Add("Overlay: not counting frames any more");
        _trace?.Dispose();
        _gpu?.Dispose();
        _counters?.Dispose();
        (_trace, _gpu, _counters, _cores, _net, _power) = (null, null, null, null, null, null);
        (_noTrace, _noGpu) = (false, false);
    }

    public void Dispose() { lock (_lock) Stop(); }

    [DllImport("ntdll")] private static extern uint NtQuerySystemInformation(int what, [Out] long[] data, uint size, out uint used);
}
