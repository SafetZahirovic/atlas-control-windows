using System.Buffers.Binary;

namespace AtlasControl.Core;

/// <summary>What can be set in the controller. The first twelve are in the order the controller has them.</summary>
public enum PadField
{
    Up, Down, Left, Right, LB, RB, LeftStickPress, RightStickPress, A, B, X, Y, M1, M2,
    VibrationLeft, VibrationRight,
    LeftStickDead, LeftStickFull, RightStickDead, RightStickFull,
    LeftTriggerStart, LeftTriggerFull, RightTriggerStart, RightTriggerFull
}

/// <summary>Reads and changes the controller's plan of its buttons, vibration, sticks and triggers.</summary>
/// <remarks>
/// The places come from LibHandheld and from the names in PredatorSense's own controller file, and were compared with what an Atlas 8 answers.
/// Only the controller's working memory is changed; what it has stored stays.
/// </remarks>
public static class PadPlan
{
    public const int Length = 586, Nothing = 255;
    private const int Keys = 58, M1 = 186, M2 = 355, Triggers = 524, Sticks = 554, Motors = 34;

    /// <summary>What a button can work as, with the controller's own numbers.</summary>
    public static readonly (int Code, string Name)[] Targets =
    [
        (9, "A"), (10, "B"), (11, "X"), (12, "Y"), (5, "LB"), (6, "RB"), (19, "LT"), (20, "RT"), (7, "Left stick press"), (8, "Right stick press"),
        (1, "D-pad up"), (2, "D-pad down"), (3, "D-pad left"), (4, "D-pad right"), (14, "View"), (15, "Menu"), (Nothing, "Nothing")
    ];

    public static bool IsButton(PadField f) => f <= PadField.M2;

    public static string Name(PadField f) => f switch { PadField.M1 => "M1", PadField.M2 => "M2", <= PadField.Y => NameOf((int)f + 1), _ => f.ToString() };

    public static string NameOf(int code) => code switch { 17 => "M1", 18 => "M2", _ => Targets.FirstOrDefault(t => t.Code == code).Name ?? PadKeys.Name(code) ?? $"Something else ({code})" };

    private static int Place(PadField f) => f switch
    {
        <= PadField.Y => Keys + (int)f * 8 + 3,
        PadField.M1 => M1 + 3, PadField.M2 => M2 + 3,
        PadField.VibrationLeft => Motors, PadField.VibrationRight => Motors + 1,
        PadField.LeftStickDead => Sticks + 2, PadField.LeftStickFull => Sticks + 10,
        PadField.RightStickDead => Sticks + 18, PadField.RightStickFull => Sticks + 26,
        PadField.LeftTriggerStart => Triggers + 3, PadField.LeftTriggerFull => Triggers + 4,
        PadField.RightTriggerStart => Triggers + 18, PadField.RightTriggerFull => Triggers + 19,
        _ => throw new ArgumentOutOfRangeException(nameof(f))
    };

    /// <summary>The least and most this app sets. A dead zone can never take the whole stick.</summary>
    public static (int Least, int Most) Range(PadField f) => f switch
    {
        PadField.VibrationLeft or PadField.VibrationRight => (1, 100),
        PadField.LeftStickDead or PadField.RightStickDead => (0, 40),
        PadField.LeftStickFull or PadField.RightStickFull => (60, 100),
        PadField.LeftTriggerStart or PadField.RightTriggerStart => (0, 45),
        PadField.LeftTriggerFull or PadField.RightTriggerFull => (50, 100),
        _ => throw new ArgumentOutOfRangeException(nameof(f))
    };

    public static bool Allowed(PadField f, int value) => Enum.IsDefined(f) && (IsButton(f) ? Targets.Any(t => t.Code == value) || PadKeys.Parts(value) is not null : value >= Range(f).Least && value <= Range(f).Most);

    private static readonly int[] Blocks =
    [
        .. Enumerable.Range(0, 12).Select(i => Keys + i * 8),
        M1, M2, Triggers, Triggers + 15, Sticks, Sticks + 16
    ];

    /// <summary>Why this isn't the known layout, or null when it is. Values can differ with older profiles.</summary>
    public static string? Problem(ReadOnlySpan<byte> p)
    {
        if (p.Length != Length) return $"the settings are {p.Length} bytes instead of {Length}";
        var missing = new List<int>();
        foreach (var at in Blocks) if (p[at] != 1) missing.Add(at);
        return missing.Count <= 2 ? null :
            $"{missing.Count} of {Blocks.Length} sections are not where expected (at {string.Join(", ", missing.Take(5))})";
    }

    /// <summary>False when this isn't the known layout. Then nothing is written.</summary>
    public static bool IsKnown(ReadOnlySpan<byte> p) => Problem(p) is null;

    public static int Get(ReadOnlySpan<byte> p, PadField f)
    {
        var at = Place(f);
        if (!IsButton(f))
        {
            var (least, most) = Range(f);
            return Math.Clamp(p[at], least, most);
        }
        if (p[at + 1] == 0) return p[at];
        // More than one: held keys and a key, the way this app writes them
        var codes = p.Slice(at, 5).ToArray().Where(c => c != 0).Select(c => (int)c).ToArray();
        var all = codes.Length <= 4 ? PadKeys.Make(codes[^1], codes[..^1]) : 0;
        return PadKeys.Parts(all) is not null ? all : p[at];
    }

    /// <summary>A copy with these values.</summary>
    public static byte[] Edit(byte[] plan, IEnumerable<KeyValuePair<PadField, int>> values)
    {
        if (!IsKnown(plan)) throw new InvalidDataException("unknown layout of the controller's settings");
        var p = (byte[])plan.Clone();
        foreach (var (f, v) in values)
        {
            if (!Allowed(f, v)) throw new ArgumentOutOfRangeException(nameof(values), $"{f} {v}");
            var at = Place(f);
            if (IsButton(f))
            {
                // Index 1 uses the button/key mapping rather than the M1/M2 macro. Map without rapid fire,
                // and clear an active macro so a leftover A/B macro cannot keep running instead.
                var start = at - 3;
                p[start] = 1;
                p[start + 1] = (byte)(p[start + 1] & ~1 | 4);
                p[start + 2] = 0;
                p[start + 3] = (byte)v;
                p.AsSpan(start + 4, 4).Clear();
                if (PadKeys.Parts(v) is { } keys) for (var i = 0; i < keys.Length; i++) p[start + 3 + i] = (byte)keys[i].Code;
                if (f is PadField.M1 or PadField.M2) p[start + 8] = 0;
            }
            else
            {
                p[at] = (byte)v;
                if (f is PadField.LeftStickDead or PadField.RightStickDead or PadField.LeftStickFull or PadField.RightStickFull) p[at - 1] = 1;
                else if (f is PadField.LeftTriggerStart or PadField.RightTriggerStart) p[at - 2] |= 2;
                else if (f is PadField.LeftTriggerFull or PadField.RightTriggerFull) p[at - 3] |= 2;
            }
        }
        return p;
    }

    /// <summary>Puts single fields back to how they are in another plan.</summary>
    public static byte[] Back(byte[] plan, byte[] original, IEnumerable<PadField> fields)
    {
        if (!IsKnown(plan) || !IsKnown(original)) throw new InvalidDataException("unknown layout of the controller's settings");
        var p = (byte[])plan.Clone();
        foreach (var f in fields)
        {
            var (at, count) = !IsButton(f) ? (Place(f), 1) : f is PadField.M1 or PadField.M2 ? (Place(f) - 3, 9) : (Place(f) - 3, 8);
            original.AsSpan(at, count).CopyTo(p.AsSpan(at));
        }
        return p;
    }

    public static byte[] Ask(int at, int count) => at >= 0 && at + count <= Length ? PadMessage.Make(0x04, at, count, []) : throw new ArgumentOutOfRangeException(nameof(at));

    public static byte[]? Answer(ReadOnlySpan<byte> r, int at, int count) => PadMessage.Answer(r, at, count);

    /// <summary>The writes that turn one plan into another. Only parts this app knows can be written.</summary>
    public static IEnumerable<byte[]> Changes(byte[] from, byte[] to)
    {
        (int At, int Count)[] parts = [(Motors, 2), .. Enumerable.Range(0, 12).Select(i => (Keys + i * 8, 8)), (M1, 9), (M2, 9), (Triggers, 15), (Triggers + 15, 15), (Sticks, 16), (Sticks + 16, 16)];
        return parts.Where(p => !from.AsSpan(p.At, p.Count).SequenceEqual(to.AsSpan(p.At, p.Count))).Select(p => PadMessage.Make(0x21, p.At, p.Count, to.AsSpan(p.At, p.Count)));
    }

    /// <summary>Only what makes sense, for a file that can be damaged.</summary>
    public static Dictionary<PadField, int> Clean(Dictionary<PadField, int>? values) => (values ?? []).Where(v => Allowed(v.Key, v.Value)).ToDictionary();
}

/// <summary>A message about the controller's working memory. Never one that saves in the controller.</summary>
internal static class PadMessage
{
    public const int Chunk = 55;

    public static byte[] Make(byte command, int at, int count, ReadOnlySpan<byte> data)
    {
        if (command is not (0x04 or 0x21) || at < 0 || count is < 1 or > Chunk || data.Length != (command == 0x21 ? count : 0)) throw new ArgumentOutOfRangeException(nameof(at));
        var m = new byte[64];
        (m[0], m[3], m[4], m[5], m[8]) = (0x0F, 0x3C, command, (byte)(command == 0x21 ? 1 : 0), (byte)count);
        BinaryPrimitives.WriteUInt16BigEndian(m.AsSpan(6), (ushort)at);
        data.CopyTo(m.AsSpan(9));
        return m;
    }

    public static byte[]? Answer(ReadOnlySpan<byte> r, int at, int count) =>
        r.Length == 64 && r[0] == 0x10 && r[3] == 0x3C && r[4] == 0x05 && r[5] == 1 && BinaryPrimitives.ReadUInt16BigEndian(r[6..]) == at && r[8] == count ? r.Slice(9, count).ToArray() : null;
}
