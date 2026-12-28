using System.Runtime.InteropServices;
using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Moves the pointer and presses keys for desktop mode.</summary>
internal static class Sender
{
    private static readonly int Size = Marshal.SizeOf<Native.Input>();
    private static bool _failed;

    public static void Send(int x, int y, int wheel, IEnumerable<KeyChange> keys)
    {
        var list = new List<Native.Input>();
        if (x != 0 || y != 0) list.Add(Mouse(1, x, y));
        if (wheel != 0) list.Add(Mouse(0x0800, 0, 0, wheel));
        foreach (var (key, down) in keys)
        {
            if (key == DesktopKey.LeftClick) list.Add(Mouse(down ? 2u : 4u));
            else if (key == DesktopKey.RightClick) list.Add(Mouse(down ? 8u : 16u));
            else if (key is DesktopKey.NextTab or DesktopKey.PreviousTab or DesktopKey.NextControl or DesktopKey.PreviousControl)
            {
                if (!down) continue;
                ushort[] combo = key switch
                {
                    DesktopKey.NextControl => [0x09],
                    DesktopKey.PreviousControl => [0x10, 0x09],
                    DesktopKey.NextTab => [0x11, 0x09],
                    _ => [0x11, 0x10, 0x09]
                };
                list.AddRange(combo.Select(k => Key(k, true)).Concat(combo.Reverse().Select(k => Key(k, false))));
            }
            else list.Add(Key(key switch
            {
                DesktopKey.Space => 0x20, DesktopKey.Enter => 0x0D, DesktopKey.Escape => 0x1B, DesktopKey.StartMenu => 0x5B,
                DesktopKey.Left => 0x25, DesktopKey.Up => 0x26, DesktopKey.Right => 0x27, _ => 0x28
            }, down));
        }
        Send(list);
    }

    /// <summary>A key that does nothing. After it, Windows lets this app come to the front.</summary>
    public static void Nudge() => Press(0xE8);

    /// <summary>Windows + G, which opens and closes Game Bar.</summary>
    public static void GameBar() => Send([Key(0x5B, true), Key(0x47, true), Key(0x47, false), Key(0x5B, false)]);

    public static void Press(ushort key) => Send([Key(key, true), Key(key, false)]);

    /// <summary>Presses a key from PadKeys like a keyboard does. Games look at the keys now and then, so it is held for a moment.</summary>
    public static async Task Tap(int choice)
    {
        if (!PadKeys.IsKeyboard(choice)) return;
        var keys = PadKeys.Parts(choice)!;
        Send([.. keys.Select(k => Scan(k.Scan, true))]);
        try { await Task.Delay(80).ConfigureAwait(false); }
        finally { Send([.. keys.Reverse().Select(k => Scan(k.Scan, false))]); }
    }

    // 8: by its place on the keyboard, 1: extended, 2: up
    private static Native.Input Scan(ushort scan, bool down) => new() { Type = 1, U = new() { Key = new() { Scan = (ushort)(scan & 0xFF), Flags = 8u | (down ? 0u : 2u) | (scan >> 8 == 0xE0 ? 1u : 0u) } } };

    private static void Send(List<Native.Input> list)
    {
        if (list.Count == 0) return;
        // Input Atlas injects is still user activity, not a power button press.
        InputWatch.Saw();
        var ok = Native.SendInput((uint)list.Count, [.. list], Size) == list.Count;
        if (!ok && !_failed) Log.Add($"Windows refused a click or key, front program {Native.ProcessName(Native.GetForegroundWindow())}");
        _failed = !ok;
    }

    private static Native.Input Mouse(uint flags, int x = 0, int y = 0, int data = 0) => new() { U = new() { Mouse = new() { X = x, Y = y, Data = data, Flags = flags } } };
    // Arrows and the Windows key are extended keys
    private static Native.Input Key(ushort key, bool down) => new() { Type = 1, U = new() { Key = new() { Key = key, Flags = (down ? 0u : 2u) | (key is >= 0x25 and <= 0x28 or 0x5B ? 1u : 0u) } } };
}
