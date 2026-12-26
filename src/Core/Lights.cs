using System.Buffers.Binary;
using System.Globalization;

namespace AtlasControl.Core;

public enum LightEffect { Solid, Breathing, Flash, Cycle, Wave, Rainbow, Two, Chase, Heartbeat, Fire, Off }

public readonly record struct Rgb(byte R, byte G, byte B)
{
    public override string ToString() => $"#{R:x2}{G:x2}{B:x2}";

    public static Rgb? Read(string? text) =>
        text is { Length: 7 } && text[0] == '#' && int.TryParse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var v) ? new((byte)(v >> 16), (byte)(v >> 8), (byte)v) : null;

    public Rgb Dim(int percent) => new((byte)(R * percent / 100), (byte)(G * percent / 100), (byte)(B * percent / 100));

    /// <param name="hue">0 to 1, and around again.</param>
    /// <param name="strength">0 is white, 1 is the full colour.</param>
    public static Rgb Of(double hue, double strength = 1)
    {
        hue -= Math.Floor(hue);
        var i = (int)(hue * 6);
        var f = hue * 6 - i;
        double p = 1 - strength, q = 1 - strength * f, t = 1 - strength * (1 - f);
        var (r, g, b) = (i % 6) switch { 0 => (1, t, p), 1 => (q, 1, p), 2 => (p, 1, t), 3 => (p, q, 1), 4 => (t, p, 1), _ => (1.0, p, q) };
        return new((byte)Math.Round(r * 255), (byte)Math.Round(g * 255), (byte)Math.Round(b * 255));
    }

    public (double Hue, double Strength) Place()
    {
        double max = Math.Max(R, Math.Max(G, B)), min = Math.Min(R, Math.Min(G, B)), d = max - min;
        if (d == 0) return (0, 0);
        var h = max == R ? (G - B) / d : max == G ? 2 + (B - R) / d : 4 + (R - G) / d;
        return ((h / 6 + 1) % 1, d / max);
    }
}

/// <summary>The lights the user chose. Colours are written like #00aaff.</summary>
public sealed class LightSettings
{
    public bool Enabled { get; set; }
    public LightEffect Effect { get; set; }
    public bool EachRing { get; set; }
    public string Left { get; set; } = "#00aaff";
    public string Right { get; set; } = "#00aaff";
    public string Second { get; set; } = "#ff00aa";
    public string Logo { get; set; } = "#00aaff";
    public int Brightness { get; set; } = 60;
    public int LogoBrightness { get; set; } = 60;
    /// <summary>0 to 20</summary>
    public int Speed { get; set; } = 10;

    /// <summary>A damaged file must never set something odd.</summary>
    public static LightSettings Clean(LightSettings? s)
    {
        var d = new LightSettings();
        if (s is null) return d;
        static string Colour(string? c, string otherwise) => Rgb.Read(c)?.ToString() ?? otherwise;
        return new()
        {
            Enabled = s.Enabled, EachRing = s.EachRing, Effect = Enum.IsDefined(s.Effect) ? s.Effect : LightEffect.Solid,
            Left = Colour(s.Left, d.Left), Right = Colour(s.EachRing ? s.Right : s.Left, d.Right), Second = Colour(s.Second, d.Second), Logo = Colour(s.Logo, d.Logo),
            Brightness = Math.Clamp(s.Brightness, 0, 100), LogoBrightness = Math.Clamp(s.LogoBrightness, 0, 100), Speed = Math.Clamp(s.Speed, 0, 20)
        };
    }
}

/// <summary>The rings around the sticks. The controller plays up to eight steps by itself and fades from one to the next.</summary>
/// <remarks>From the Atlas Control plugin for Linux and LibHandheld. Only the controller's working memory is changed; what it has stored stays.</remarks>
public static class RingLights
{
    public const int Offset = 586, Length = 883, Chunk = 55;
    private const int Leds = 4;
    private static readonly int[] Beats = [100, 15, 70, 10, 0, 0, 0, 0];
    private static readonly Rgb[] Flames = [new(0xff, 0x5a, 0), new(0xff, 0x20, 0), new(0xff, 0x80, 0), new(0xa0, 0x10, 0), new(0xff, 0x3c, 0), new(0xff, 0x70, 0), new(0xc0, 0x18, 0), new(0xff, 0x4a, 0)];

    /// <summary>One for each step. Each ring has four colours.</summary>
    public static (Rgb[] Left, Rgb[] Right)[] Steps(LightEffect effect, Rgb left, Rgb right, Rgb second)
    {
        static (Rgb[], Rgb[]) Whole(Rgb a, Rgb b) => (Enumerable.Repeat(a, Leds).ToArray(), Enumerable.Repeat(b, Leds).ToArray());
        static IEnumerable<int> To(int n) => Enumerable.Range(0, n);
        return effect switch
        {
            LightEffect.Breathing => [Whole(left, right), Whole(default, default)],
            // Half on and half off, so it blinks slowly
            LightEffect.Flash => [.. To(8).Select(i => i < 4 ? Whole(left, right) : Whole(default, default))],
            // Six, so that every fade in between is a pure colour
            LightEffect.Cycle => [.. To(6).Select(i => Whole(Rgb.Of(i / 6.0), Rgb.Of(i / 6.0)))],
            // The right ring gets each colour a little after the left one
            LightEffect.Wave => [.. To(6).Select(i => Whole(Rgb.Of(i / 6.0), Rgb.Of((i - 1) / 6.0)))],
            LightEffect.Rainbow => [.. To(8).Select(i => { var ring = To(Leds).Select(led => Rgb.Of(i / 8.0 + led / (double)Leds)).ToArray(); return (ring, ring); })],
            LightEffect.Two => [Whole(left, right), Whole(second, second)],
            LightEffect.Chase => [.. To(Leds).Select(i => (To(Leds).Select(led => led == i ? left : default).ToArray(), To(Leds).Select(led => led == i ? right : default).ToArray()))],
            LightEffect.Heartbeat => [.. Beats.Select(p => Whole(left.Dim(p), right.Dim(p)))],
            LightEffect.Fire => [.. To(8).Select(i => (Flame(i, 0), Flame(i, 3)))],
            _ => [Whole(left, right)]
        };
        // Each light takes the flames in another order.
        static Rgb[] Flame(int i, int side) => To(Leds).Select(led => Flames[(i * 3 + led * 5 + side) % 8]).ToArray();
    }

    /// <summary>Where the chosen animation is, or null when this isn't the known layout.</summary>
    public static int? Start(ReadOnlySpan<byte> section)
    {
        if (section.Length != Length || section[0] > 3) return null;
        var o = 1 + section[0] * 220;
        return section[o] is >= 1 and <= 8 && section[o + 1] == 9 && section[o + 2] <= 20 && section[o + 3] <= 100 ? o : null;
    }

    /// <summary>Changes only the steps, speed, brightness and the eight lights that can be seen.</summary>
    public static byte[] Edit(byte[] section, LightSettings lights)
    {
        var o = Start(section) ?? throw new InvalidDataException("unknown layout of the lights");
        var s = LightSettings.Clean(lights);
        var steps = Steps(s.Effect, Rgb.Read(s.Left)!.Value, Rgb.Read(s.Right)!.Value, Rgb.Read(s.Second)!.Value);
        var to = (byte[])section.Clone();
        to[o] = (byte)steps.Length;
        to[o + 2] = (byte)(20 - s.Speed);
        to[o + 3] = (byte)(s.Effect == LightEffect.Off ? 0 : s.Brightness);
        for (var i = 0; i < steps.Length; i++)
            for (var led = 0; led < Leds; led++)
            {
                Put(o + 4 + i * 27 + led * 3, steps[i].Right[led]);
                Put(o + 4 + i * 27 + (led + 4) * 3, steps[i].Left[led]);
            }
        return to;
        void Put(int at, Rgb c) => (to[at], to[at + 1], to[at + 2]) = (c.R, c.G, c.B);
    }

    public static byte[] Ask(int at, int count) => Message(0x04, 0, at, count, []);
    public static byte[] Write(int at, ReadOnlySpan<byte> data) => Message(0x21, 1, at, data.Length, data);

    /// <summary>What the controller answered, or null when it was an answer to something else.</summary>
    public static byte[]? Answer(ReadOnlySpan<byte> r, int at, int count) =>
        r.Length == 64 && r[0] == 0x10 && r[3] == 0x3C && r[4] == 0x05 && r[5] == 1 && BinaryPrimitives.ReadUInt16BigEndian(r[6..]) == Offset + at && r[8] == count ? r.Slice(9, count).ToArray() : null;

    /// <summary>The writes that turn one section into another.</summary>
    public static IEnumerable<byte[]> Changes(byte[] from, byte[] to)
    {
        if (from.Length != Length || to.Length != Length) throw new ArgumentException("wrong length");
        var first = Enumerable.Range(0, Length).FirstOrDefault(i => from[i] != to[i], -1);
        if (first < 0) yield break;
        var end = Enumerable.Range(0, Length).Last(i => from[i] != to[i]) + 1;
        for (var i = first; i < end; i += Chunk) yield return Write(i, to.AsSpan(i, Math.Min(Chunk, end - i)));
    }

    private static byte[] Message(byte command, byte profile, int at, int count, ReadOnlySpan<byte> data)
    {
        // Nothing outside the lights is ever asked for or changed.
        if (at < 0 || count is < 1 or > Chunk || at + count > Length) throw new ArgumentOutOfRangeException(nameof(at));
        var m = new byte[64];
        (m[0], m[3], m[4], m[5], m[8]) = (0x0F, 0x3C, command, profile, (byte)count);
        BinaryPrimitives.WriteUInt16BigEndian(m.AsSpan(6), (ushort)(Offset + at));
        data.CopyTo(m.AsSpan(9));
        return m;
    }
}

/// <summary>The logo on the back, which has its own light chip.</summary>
/// <remarks>Its modes were mapped by the kbrgb project.</remarks>
public static class LogoLight
{
    private const byte Id = 0x80;
    public static byte[] List() => [0xA1, .. new byte[10]];
    public static byte[] Choose() => [0xA2, Id];
    public static byte[] Can() => [0xA3, .. new byte[8]];

    public static bool IsListed(ReadOnlySpan<byte> r) => r[0] == 0xA1 && r[1] is >= 1 and <= 9 && r.Slice(2, r[1]).Contains(Id);
    /// <summary>One bit for each mode, or 0 when unknown.</summary>
    public static uint Modes(ReadOnlySpan<byte> r) => r[0] == 0xA3 && r[1] == Id ? BinaryPrimitives.ReadUInt32LittleEndian(r[5..]) : 0;

    public static byte[] Set(LightSettings lights, uint modes)
    {
        var s = LightSettings.Clean(lights);
        var mode = s.Effect switch { LightEffect.Off => 1, LightEffect.Breathing or LightEffect.Heartbeat => 4, LightEffect.Cycle or LightEffect.Rainbow => 5, LightEffect.Wave => 7, _ => 2 };
        // What the chip can't play becomes a steady light.
        var special = mode is 5 or 7;
        if (special && (modes >> (mode - 1) & 1) == 0) (mode, special) = (2, false);
        var c = Rgb.Read(s.Logo)!.Value;
        return [0xA4, Id, (byte)mode, (byte)(mode == 1 ? 0 : s.LogoBrightness), (byte)(special ? Math.Clamp(s.Speed / 2, 1, 9) : s.Speed / 2), (byte)(special ? 1 : 0), c.R, c.G, c.B, 1, 0];
    }
}
