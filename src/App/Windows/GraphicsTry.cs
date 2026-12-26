using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Tries every graphics setting on a real device and puts it back at once. Started by hand, with --graphics-try and a file.</summary>
internal static class GraphicsTry
{
    // No game has this name. The driver remembers it with the usual values.
    private const string MadeUp = "AcTry.exe";

    public static int Run(string file)
    {
        var lines = new List<string>();
        var bad = 0;
        void Must(bool ok, string what) { lines.Add($"{(ok ? "OK" : "FAILED")}: {what}"); if (!ok) bad++; }
        try
        {
            using var busy = new IntelGpu();
            busy.Read();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            using (var g = new IntelGraphics())
            {
                var before = g.Read(MadeUp, "Made up", DrawsWith.DirectX12);
                lines.Add($"Read in {clock.ElapsedMilliseconds} ms: {Text(before.All)}, own: {(before.Own is null ? "none" : Text(before.Own))}, syncs 0x{before.Syncs:X}, sharpest {before.MostSharp}");
                Must(before.All.Count == 7, "all seven settings are there");
                foreach (var f in before.All.Keys)
                {
                    int[] choices = f switch
                    {
                        GraphicsField.FrameLimit => GraphicsRules.Limits, GraphicsField.LowLatency => [0, 1, 2], GraphicsField.FrameGeneration => [0, 1, 2, 3], GraphicsField.Endurance => [0, 1, 2, 3],
                        GraphicsField.FrameSync => [1, 4, 8, 32], GraphicsField.Edges => [0, 1, 2], _ => [.. Enumerable.Range(0, before.MostSharp + 1)]
                    };
                    string?[] who = f == GraphicsField.FrameGeneration ? [MadeUp] : f == GraphicsField.Sharpness ? [null] : [null, MadeUp];
                    foreach (var name in who)
                    {
                        var wrong = new List<string>();
                        try { foreach (var c in choices) if (!GraphicsRules.Allowed(f, c, before)) wrong.Add($"{c} not offered"); else if (g.Set(f, c, name) is { } w) wrong.Add($"{c} {w}"); }
                        finally { if (g.Set(f, name is null ? before.All[f] : GraphicsRules.Usual(f), name) is { } w) wrong.Add($"NOT PUT BACK: {w}"); }
                        Must(wrong.Count == 0, $"{f} for {(name is null ? "all games" : "one game")}: {string.Join("/", choices)} {string.Join(", ", wrong)}");
                    }
                }
                var after = g.Read(null, null, 0);
                Must(before.All.All(x => after.All[x.Key] == x.Value), "everything is as before");
            }
            Thread.Sleep(300);
            Must(busy.Read().Percent is not null, "the overlay's numbers still come after the settings were closed");
        }
        catch (Exception e) { Must(false, e.ToString()); }
        lines.Add(bad == 0 ? "ALL OK" : $"{bad} FAILED");
        File.WriteAllLines(file, lines);
        return bad == 0 ? 0 : 1;
    }

    private static string Text(Dictionary<GraphicsField, int> v) => string.Join(" ", v.Select(x => $"{x.Key}={x.Value}"));
}
