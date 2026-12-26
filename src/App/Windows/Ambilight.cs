using System.Diagnostics;
using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Lets the rings follow the screen while that effect is chosen. Else nothing of it runs or uses memory.</summary>
internal sealed class Ambilight
{
    private readonly Lock _lock = new();
    private Thread? _thread;
    private volatile bool _stop;
    public int Painted, Read;

    public void Start()
    {
        lock (_lock)
        {
            if (_thread is { IsAlive: true }) return;
            _stop = false;
            _thread = new(Run) { IsBackground = true, Name = "Ambilight", Priority = ThreadPriority.BelowNormal };
            _thread.Start();
        }
    }

    /// <summary>Waits for the last colour, so nothing is written afterwards.</summary>
    public void Stop()
    {
        lock (_lock)
        {
            _stop = true;
            _thread?.Join(3000);
            _thread = null;
        }
    }

    private void Run()
    {
        string? said = null;
        var wait = 1;
        while (!_stop)
        {
            var before = Painted;
            try { Follow(ref said); }
            catch (Exception e)
            {
                // Also when Windows shows its own secure screen, or changes the resolution
                if (e.Message != said) Log.Add($"Ambilight waits: {said = e.Message}");
            }
            // Longer each time, because the lock screen can stay for hours
            wait = Painted > before ? 1 : Math.Min(wait * 2, 10);
            for (var i = 0; i < wait * 10 && !_stop; i++) Thread.Sleep(100);
        }
    }

    private void Follow(ref string? said)
    {
        using var screen = new ScreenColours();
        using var rings = new RingPainter();
        double[] now = new double[Ambient.Count];
        double[]? target = null;
        byte[]? shown = null;
        var (looked, version) = (0L, -1);
        while (!_stop)
        {
            var next = Environment.TickCount64 + Ambient.Gap;
            if (screen.Read() is { } fresh) { target = fresh; Read++; }
            if (target is not null)
            {
                Ambient.Follow(now, target);
                var colours = Array.ConvertAll(now, v => (byte)Math.Round(v));
                // Other settings of the lights were written meanwhile, or the controller started again.
                if (version != Lights.Version || Environment.TickCount64 - looked > 10_000)
                {
                    (version, looked) = (Lights.Version, Environment.TickCount64);
                    if (!rings.Aim(shown)) shown = null;
                }
                if (Ambient.Differs(shown, colours))
                {
                    rings.Paint(shown = colours);
                    Painted++;
                    if (said is not null || Painted == 1) Log.Add($"Ambilight follows the screen ({screen.Name})");
                    said = null;
                }
            }
            Thread.Sleep((int)Math.Clamp(next - Environment.TickCount64, 5, Ambient.Gap));
        }
    }

    /// <summary>For the test report: follows the screen for a while and says what it costs. Then the lights are as before.</summary>
    public static int Try(string report)
    {
        var lines = new List<string>();
        var fine = true;
        void Tell(string what, bool good) { lines.Add($"{(good ? "OK" : "FAILED")}: {what}"); fine &= good; }
        try
        {
            using (var screen = new ScreenColours())
            {
                double[]? c = null;
                for (var i = 0; i < 40 && c is null; i++) c = screen.Read();
                Tell($"screen {screen.Name}: {(c is null ? "nothing" : string.Join(" ", c.Chunk(3).Select(x => $"{x[0]:0}/{x[1]:0}/{x[2]:0}")))}", c is not null);
            }
        }
        catch (Exception e) { Tell(e.Message, false); }
        if (new WindowsMachine().Info.IsAtlas8)
            try
            {
                var kept = PadCopy();
                try
                {
                    if (Lights.Set(new() { Enabled = true, Effect = LightEffect.Screen, Brightness = 60 }) is { } wrong) throw new IOException(wrong);
                    var light = new Ambilight();
                    using var me = Process.GetCurrentProcess();
                    me.Refresh();
                    var (cpu, memory, time) = (me.TotalProcessorTime, me.PrivateMemorySize64, Stopwatch.StartNew());
                    light.Start();
                    Thread.Sleep(15000);
                    me.Refresh();
                    var used = (me.TotalProcessorTime - cpu).TotalMilliseconds / time.ElapsedMilliseconds * 100;
                    light.Stop();
                    Tell($"15 s: {light.Read} new pictures, {light.Painted} times painted, {used:0.0} % of one core, {(me.PrivateMemorySize64 - memory) / 1048576.0:0} MB more", light.Painted > 0);
                    Tell($"lights now: {Lights.Look()}", true);
                }
                finally { Lights.PutBack(kept); }
                Tell("lights as before", PadCopy().AsSpan().SequenceEqual(kept));
            }
            catch (Exception e) { Tell(e.Message, false); }
        lines.Add(fine ? "ALL OK" : "NOT OK");
        File.WriteAllLines(report, lines);
        return fine ? 0 : 1;
        static byte[] PadCopy() => Lights.Copy();
    }
}

/// <summary>Writes only the colours of the eight lights, many times a second, over a connection that stays open.</summary>
internal sealed class RingPainter : IDisposable
{
    private readonly FileStream _line = PadLine.Connect();
    private int _place = -1;

    /// <summary>Finds out where the colours are. False when the lights don't show what was painted.</summary>
    public bool Aim(byte[]? painted)
    {
        var section = Lights.Copy();
        var o = RingLights.Start(section)!.Value;
        if (section[o] != 1) throw new IOException("another light effect is active");
        _place = o + 4;
        return painted is not null && section.AsSpan(_place, painted.Length).SequenceEqual(painted);
    }

    public void Paint(byte[] colours) { lock (PadLine.Turn) _line.Write(RingLights.Write(_place, colours)); }

    public void Dispose() => _line.Dispose();
}
