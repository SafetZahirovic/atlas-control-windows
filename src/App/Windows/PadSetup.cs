using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Changes the controller's buttons, vibration, sticks and triggers. Needs no administrator rights.</summary>
internal static class PadSetup
{
    // How everything was before the first change
    private static readonly string Original = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AtlasControl", "controller-before.bin");

    public static byte[] Read() { using var line = new PadLine(); return Read(line); }

    /// <summary>Sets these, and puts others back to how they were. Returns what went wrong, or null.</summary>
    public static string? Set(Dictionary<PadField, int> values, IReadOnlyCollection<PadField> back)
    {
        if (values.Count == 0 && back.Count == 0) return null;
        try
        {
            using var line = new PadLine();
            var before = Read(line);
            if (!File.Exists(Original))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Original)!);
                File.WriteAllBytes(Original + ".new", before);
                File.Move(Original + ".new", Original);
            }
            var after = PadPlan.Edit(back.Count == 0 ? before : PadPlan.Back(before, File.ReadAllBytes(Original), back), values);
            var parts = PadPlan.Changes(before, after).ToList();
            foreach (var part in parts) { line.Send(part); Thread.Sleep(20); }
            if (parts.Count > 0 && !Read(line).AsSpan().SequenceEqual(after)) throw new IOException("the controller did not keep the new settings");
            Log.Add($"Controller: {string.Join(", ", values.Select(v => $"{v.Key} {v.Value}"))}{(back.Count > 0 ? $", back: {string.Join(", ", back)}" : "")}, {parts.Count} changes");
            return null;
        }
        catch (Exception e) { Log.Add($"Controller NOT changed: {e.Message}"); return e.Message; }
    }

    private static byte[] Read(PadLine line)
    {
        var all = new List<byte>();
        while (all.Count < PadPlan.Length)
        {
            var (at, count) = (all.Count, Math.Min(55, PadPlan.Length - all.Count));
            all.AddRange(line.Ask(PadPlan.Ask(at, count), r => PadPlan.Answer(r, at, count)) ?? throw new IOException("the controller doesn't answer"));
        }
        var plan = all.ToArray();
        return PadPlan.Problem(plan) is { } why
            ? throw new InvalidDataException($"unknown layout of the controller's settings: {why}")
            : plan;
    }

    /// <summary>For the test report. Changes nothing.</summary>
    public static string Look()
    {
        try { var p = Read(); return string.Join(", ", Enum.GetValues<PadField>().Select(f => $"{f} {(PadPlan.IsButton(f) ? PadPlan.NameOf(PadPlan.Get(p, f)) : PadPlan.Get(p, f))}")); }
        catch (Exception e) { return e.Message; }
    }

    /// <summary>The left motor, then the right one.</summary>
    public static void Shake()
    {
        foreach (var (left, right) in new (ushort, ushort)[] { (0xFFFF, 0), (0, 0), (0, 0xFFFF), (0, 0) })
        {
            var v = new Native.XVibration { Left = left, Right = right };
            for (uint i = 0; i < 4; i++) Native.XInputSetState(i, ref v);
            Thread.Sleep(left + right > 0 ? 600 : 250);
        }
    }
}
