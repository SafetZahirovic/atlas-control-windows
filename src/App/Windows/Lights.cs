using System.ComponentModel;
using System.Runtime.InteropServices;
using AtlasControl.Core;
using Microsoft.Win32.SafeHandles;

namespace AtlasControl.Windows;

/// <summary>Writes the lights of the rings and of the logo. Needs no administrator rights.</summary>
internal static class Lights
{
    // How the rings were before the first change
    private static readonly string Original = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AtlasControl", "lights-before.bin");
    private static readonly Lock Turn = new();

    [DllImport("hid", SetLastError = true)] private static extern bool HidD_GetFeature(SafeFileHandle h, [In, Out] byte[] report, int length);
    [DllImport("hid", SetLastError = true)] private static extern bool HidD_SetFeature(SafeFileHandle h, byte[] report, int length);

    /// <summary>Returns what went wrong, or null.</summary>
    public static string? Set(LightSettings lights)
    {
        lock (Turn)
        {
            var wrong = new List<string>();
            Try("Rings", () => Rings(lights));
            // The logo can't be read, so without own lights there is nothing to put back.
            if (lights.Enabled) Try("Back light", () => Logo(lights));
            Log.Add($"Lights: {(lights.Enabled ? lights.Effect : "as before")}, {(wrong.Count == 0 ? "done" : string.Join("; ", wrong))}");
            return wrong.Count == 0 ? null : string.Join(". ", wrong);

            void Try(string name, Action work)
            {
                try { work(); } catch (Exception e) { wrong.Add($"{name}: {e.Message}"); }
            }
        }
    }

    private static void Rings(LightSettings lights)
    {
        if (!lights.Enabled && !File.Exists(Original)) return;
        using var line = new PadLine();
        Interlocked.Increment(ref _version);
        var before = Read(line);
        byte[] after;
        if (lights.Enabled)
        {
            if (!File.Exists(Original))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Original)!);
                File.WriteAllBytes(Original + ".new", before);
                File.Move(Original + ".new", Original);
            }
            after = RingLights.Edit(before, lights);
        }
        else
        {
            after = File.ReadAllBytes(Original);
            if (RingLights.Start(after) is null) throw new InvalidDataException("the saved lights are damaged");
        }
        var changed = false;
        foreach (var part in RingLights.Changes(before, after)) { line.Send(part); Thread.Sleep(20); changed = true; }
        if (changed && !Read(line).AsSpan().SequenceEqual(after)) throw new IOException("the controller did not keep the new colours");
    }

    private static int _version;
    /// <summary>Another number after each change, for Ambilight.</summary>
    public static int Version => Volatile.Read(ref _version);

    /// <summary>All of the rings' settings, as they are now.</summary>
    public static byte[] Copy() { using var line = new PadLine(); return Read(line); }

    /// <summary>For trying things out: exactly what <see cref="Copy"/> gave.</summary>
    public static void PutBack(byte[] copy)
    {
        using var line = new PadLine();
        foreach (var part in RingLights.Changes(Read(line), copy)) { line.Send(part); Thread.Sleep(20); }
    }

    private static byte[] Read(PadLine line)
    {
        var all = new List<byte>();
        while (all.Count < RingLights.Length)
        {
            var (at, count) = (all.Count, Math.Min(RingLights.Chunk, RingLights.Length - all.Count));
            all.AddRange(line.Ask(RingLights.Ask(at, count), r => RingLights.Answer(r, at, count)) ?? throw new IOException("the controller doesn't answer"));
        }
        var section = all.ToArray();
        return RingLights.Start(section) is null ? throw new InvalidDataException("unknown layout of the lights") : section;
    }

    private static void Logo(LightSettings lights)
    {
        using var chip = Chip();
        Send(chip, LogoLight.Set(lights, lights.Effect is LightEffect.Cycle or LightEffect.Rainbow or LightEffect.Wave ? Modes(chip) : 0));
    }

    private static SafeFileHandle Chip()
    {
        // On another bus than the controller, so it has no maker and product in its path.
        var (chip, _) = Hid.Open("enek5130", (caps, version) => caps[0] == 1 && caps[1] == 0xFF5A && caps[4] == 11 && version == 1 ? 11 : 0, false);
        try
        {
            if (!LogoLight.IsListed(Get(chip, LogoLight.List()))) throw new IOException("the light is not listed");
            return chip;
        }
        catch { chip.Dispose(); throw; }
    }

    private static uint Modes(SafeFileHandle chip)
    {
        try { Send(chip, LogoLight.Choose()); return LogoLight.Modes(Get(chip, LogoLight.Can())); }
        catch (Win32Exception) { return 0; }
    }

    // Windows wants the length of the longest report, also for the short ones.
    private static void Send(SafeFileHandle chip, byte[] report)
    {
        Array.Resize(ref report, 11);
        if (!HidD_SetFeature(chip, report, report.Length)) throw new Win32Exception();
    }

    private static byte[] Get(SafeFileHandle chip, byte[] report)
    {
        Array.Resize(ref report, 11);
        if (!HidD_GetFeature(chip, report, report.Length)) throw new Win32Exception();
        return report;
    }

    /// <summary>For the test report. Changes nothing.</summary>
    public static string Look()
    {
        string rings, logo;
        try
        {
            using var line = new PadLine();
            var s = Read(line);
            var o = RingLights.Start(s)!.Value;
            rings = $"animation {s[0]}, {s[o]} steps, speed {20 - s[o + 2]}, {s[o + 3]} %, first step {Convert.ToHexString(s, o + 4, 24)}";
        }
        catch (Exception e) { rings = e.Message; }
        try { using var chip = Chip(); logo = $"modes 0x{Modes(chip):X}"; }
        catch (Exception e) { logo = e.Message; }
        return $"rings {rings}; back light {logo}; {(File.Exists(Original) ? "lights from before are saved" : "never changed")}";
    }
}
