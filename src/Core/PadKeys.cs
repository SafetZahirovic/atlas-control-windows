namespace AtlasControl.Core;

/// <summary>A key or mouse button. Code is the controller's own number, Scan is what a keyboard sends for it (0xE000 for the extended ones, 0 for the mouse).</summary>
public sealed record PadKey(int Code, string Name, ushort Scan, string Group);

/// <summary>Keyboard keys a button can work as, also together with Ctrl, Alt, Shift or Windows.</summary>
/// <remarks>
/// The numbers come from PredatorSense's own controller file. A choice is one number: the key in the lowest byte, and up to three held keys above it.
/// Letters are places on the keyboard, so on another layout the letter can be a different one.
/// </remarks>
public static class PadKeys
{
    public const string Mouse = "Mouse";

    public static readonly PadKey[] Held = [new(116, "Ctrl", 0x1D, ""), new(118, "Alt", 0x38, ""), new(104, "Shift", 0x2A, ""), new(117, "Windows", 0xE05B, "")];

    public static readonly PadKey[] All =
    [
        .. Keys("Often used", (122, "Insert", 0xE052), (123, "Home", 0xE047), (126, "End", 0xE04F), (125, "Delete", 0xE053), (124, "Page up", 0xE049), (127, "Page down", 0xE051),
            (50, "Esc", 0x01), (77, "Tab", 0x0F), (103, "Enter", 0x1C), (119, "Space", 0x39), (76, "Backspace", 0x0E), (63, "Left of 1", 0x29)),
        .. Enumerable.Range(1, 12).Select(n => new PadKey(50 + n, $"F{n}", (ushort)(n <= 10 ? 0x3A + n : 0x4C + n), "F keys")),
        .. Keys("Arrows", (128, "Up", 0xE048), (129, "Down", 0xE050), (130, "Left", 0xE04B), (131, "Right", 0xE04D)),
        .. "1234567890".Select((c, i) => new PadKey(64 + i, $"{c}", (ushort)(0x02 + i), "Numbers")),
        .. Row("QWERTYUIOP", 78, 0x10).Concat(Row("ASDFGHJKL", 92, 0x1E)).Concat(Row("ZXCVBNM", 105, 0x2C)).OrderBy(k => k.Name, StringComparer.Ordinal),
        .. Keys("Sound and music", (153, "Louder", 0xE030), (154, "Quieter", 0xE02E), (155, "Mute", 0xE020), (149, "Play", 0xE022), (152, "Previous", 0xE010), (151, "Next", 0xE019)),
        .. Keys(Mouse, (200, "Left click", 0), (202, "Right click", 0), (201, "Middle click", 0), (205, "Wheel up", 0), (206, "Wheel down", 0))
    ];

    private static IEnumerable<PadKey> Keys(string group, params (int Code, string Name, int Scan)[] keys) => keys.Select(k => new PadKey(k.Code, k.Name, (ushort)k.Scan, group));
    private static IEnumerable<PadKey> Row(string letters, int code, int scan) => letters.Select((c, i) => new PadKey(code + i, $"{c}", (ushort)(scan + i), "Letters"));

    private static PadKey? Find(int code) => All.FirstOrDefault(k => k.Code == code);

    public static int Make(int key, IEnumerable<int> held) => held.Order().Take(3).Select((h, i) => h << 8 * (i + 1)).Aggregate(key, (a, b) => a | b);

    /// <summary>What to press, held keys first. Null when it isn't something from here.</summary>
    public static PadKey[]? Parts(int choice)
    {
        if (choice <= 0 || Find(choice & 0xFF) is not { } key) return null;
        var held = new List<PadKey>();
        for (var rest = choice >> 8; rest != 0; rest >>= 8)
        {
            if (Held.FirstOrDefault(h => h.Code == (rest & 0xFF)) is not { } h || held.Contains(h)) return null;
            held.Add(h);
        }
        // Always in the same order, so one combination has one number.
        if (Make(key.Code, held.Select(h => h.Code)) != choice) return null;
        return [.. Held.Where(held.Contains), key];
    }

    public static string? Name(int choice) => Parts(choice) is { } p ? string.Join(" + ", p.Select(k => k.Name)) : null;

    /// <summary>For keys this app sends itself. The mouse is only for the controller.</summary>
    public static bool IsKeyboard(int choice) => Parts(choice) is { } p && p[^1].Group != Mouse;
}
