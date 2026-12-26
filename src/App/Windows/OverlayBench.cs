using System.Diagnostics;
using System.Globalization;
using System.Text;
using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Compares how much the overlay costs a running game when it moves more or less often. Only for testing: started with --overlay-bench.</summary>
internal static class OverlayBench
{
    // There and back again, so a change in the game counts for all of them
    private static int[] Rates => Environment.GetCommandLineArgs().Contains("--low") ? [-1, 0, 15, 20, 30, 30, 20, 15, 0, -1] : [-1, 0, 30, 60, 120, 120, 60, 30, 0, -1];
    private const int Settle = 1500, Measure = 7000;

    public static async Task Run(IMachine machine, Overlay overlay, string file)
    {
        var text = new StringBuilder();
        void Say(FormattableString s) => text.AppendLine(s.ToString(CultureInfo.InvariantCulture));
        var own = machine.PowerSettings.Overlay;
        try
        {
            // Until the start is over
            await Task.Delay(20000);
            var window = Native.GetForegroundWindow();
            Native.GetWindowThreadProcessId(window, out var game);
            if (!GamePause.IsGame(window)) { Say($"No game in front, but {Native.ProcessName(window)}"); return; }
            Say($"Game: {Native.ProcessName(window)}, {machine.Screen()}, power {machine.Power()}");
            using var trace = new FrameTrace(FrameTrace.Usual + "Bench");
            using var watts = new Counters(@"\Energy Meter(RAPL_Package0_PKG)\Power");
            using var gpu = new IntelGpu();
            using var me = Process.GetCurrentProcess();
            foreach (var rate in Rates)
            {
                machine.PowerSettings.Overlay = new() { Level = rate < 0 ? 0 : 4, Size = own.Size, Background = own.Background, Place = own.Place, Smooth = Math.Max(0, rate) };
                overlay.Apply();
                await Task.Delay(Settle);
                overlay.Drawn = [];
                watts.Read();
                gpu.Read();
                me.Refresh();
                var (cpu, from) = (me.TotalProcessorTime, Stopwatch.GetTimestamp());
                var shown = new SortedSet<long>();
                for (var end = Environment.TickCount64 + Measure; Environment.TickCount64 < end;)
                {
                    await Task.Delay(500);
                    trace.Flush();
                    await Task.Delay(20);
                    if (trace.Frames.Of(game, Stopwatch.GetTimestamp(), Stopwatch.Frequency) is { } v) shown.UnionWith(v.At.Where(t => t >= from));
                }
                me.Refresh();
                var seconds = Stopwatch.GetElapsedTime(from).TotalSeconds;
                var work = (me.TotalProcessorTime - cpu).TotalSeconds / seconds / Environment.ProcessorCount * 100;
                var power = watts.Read()[0] / 1000;
                var g = gpu.Read();
                var drawn = overlay.Drawn;
                overlay.Drawn = null;
                if (Native.GetForegroundWindow() != window) { Say($"Stopped: the game is not in front any more"); return; }
                Say($"{rate,4} | game {Of([.. shown])} | overlay {(drawn is { Count: > 2 } ? Of([.. drawn]) : "-")} | app {work:0.00} % | chip {power:0.0} W, graphics {g.Percent:0} % {g.MHz} MHz");
            }
        }
        catch (Exception e) { Say($"{e}"); }
        finally
        {
            machine.PowerSettings.Overlay = own;
            overlay.Drawn = null;
            overlay.Apply();
            File.WriteAllText(file + ".new", text.ToString());
            File.Move(file + ".new", file, true);
        }
    }

    private static string Of(long[] at)
    {
        if (at.Length < 10) return $"only {at.Length} frames";
        var ms = at.Zip(at.Skip(1), (a, b) => (b - a) * 1000.0 / Stopwatch.Frequency).ToArray();
        var (mean, middle) = (ms.Average(), ms.Order().ElementAt(ms.Length / 2));
        var low = 1000 / ms.OrderDescending().Take(Math.Max(1, ms.Length / 100)).Average();
        // Uneven: how much one frame differs from the one before it
        var uneven = ms.Zip(ms.Skip(1), (a, b) => Math.Abs(a - b)).Average();
        return string.Create(CultureInfo.InvariantCulture, $"{1000 / mean:0.0} fps, low {low:0.0}, uneven {uneven:0.00} ms, long ones {ms.Count(m => m > middle * 1.8)}");
    }
}
