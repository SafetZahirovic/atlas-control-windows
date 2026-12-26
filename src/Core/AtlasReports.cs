using System.Buffers.Binary;

namespace AtlasControl.Core;

/// <summary>Buttons with the same bits as XInput, plus the two back buttons.</summary>
[Flags]
public enum Pad
{
    None = 0,
    Up = 0x0001, Down = 0x0002, Left = 0x0004, Right = 0x0008,
    Menu = 0x0010, View = 0x0020, LeftStick = 0x0040, RightStick = 0x0080,
    LB = 0x0100, RB = 0x0200,
    A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000,
    M1 = 0x10000, M2 = 0x20000
}

/// <summary>Sticks from -1 to 1 with up as plus, triggers from 0 to 1.</summary>
public readonly record struct PadState(Pad Buttons, float LeftX, float LeftY, float RightX, float RightY, float LeftTrigger, float RightTrigger);

/// <summary>Reads what the Atlas 8's own buttons send. It never writes to the controller.</summary>
/// <remarks>
/// The meaning of the bytes was measured by LibHandheld (MIT, Copyright (c) 2026 Killer Pixel Crew):
/// https://github.com/KillerPixelCrew/LibHandheld, see THIRD_PARTY_NOTICES.md.
/// </remarks>
public static class AtlasReports
{
    /// <summary>The Predator button: 37 81 FF is down, 37 00 00 is up. Null for anything else.</summary>
    public static bool? PredatorButton(ReadOnlySpan<byte> r) =>
        r.Length != 3 || r[0] != 0x37 ? null
        : BinaryPrimitives.ReadUInt16LittleEndian(r[1..]) switch { 0xFF81 => true, 0 => false, _ => null };

    /// <summary>A short press of the left button. It has no release.</summary>
    public static bool IsLeftButton(ReadOnlySpan<byte> r) =>
        r.Length is 15 or 16 && r[0] == 0x9E && Word(r, 1) == 0 && Word(r, 3) == 5;

    /// <summary>M1, M2 and up to two other buttons held with them. Null when it is another report.</summary>
    /// <remarks>Only sent while PredatorSense has the back buttons as system hotkeys.</remarks>
    public static Pad? BackButtons(ReadOnlySpan<byte> r)
    {
        if (r.Length is not (15 or 16) || r[0] != 0x9A) return null;
        var held = ((r[1] & 2) != 0 ? Pad.M1 : 0) | ((r[1] & 4) != 0 ? Pad.M2 : 0);
        return held == 0 ? Pad.None : held | Named(Word(r, 3)) | Named(Word(r, 5));
    }

    /// <summary>Sticks and triggers while M1 or M2 is held, when the normal controller stands still.</summary>
    public static PadState? Sticks(ReadOnlySpan<byte> r)
    {
        if (r.Length is not (15 or 16) || r[0] != 0x9B || (r[1] & 6) == 0) return null;
        return new PadState(Pad.None, Axis(r, 3), -Axis(r, 5), Axis(r, 7), -Axis(r, 9), Trigger(r, 11), Trigger(r, 13));
    }

    private static ushort Word(ReadOnlySpan<byte> r, int at) => BinaryPrimitives.ReadUInt16LittleEndian(r[at..]);
    private static float Axis(ReadOnlySpan<byte> r, int at) => Math.Clamp((Word(r, at) - 32768) / 32767f, -1, 1);
    private static float Trigger(ReadOnlySpan<byte> r, int at) => Math.Min(Word(r, at), (ushort)1023) / 1023f;

    private static Pad Named(ushort code) => code switch
    {
        0x01 => Pad.A, 0x02 => Pad.B, 0x03 => Pad.X, 0x04 => Pad.Y, 0x05 => Pad.LB, 0x06 => Pad.RB,
        0x07 => Pad.View, 0x08 => Pad.Menu, 0x09 => Pad.LeftStick, 0x0A => Pad.RightStick,
        0x90 => Pad.Up, 0x91 => Pad.Down, 0x92 => Pad.Left, 0x93 => Pad.Right,
        _ => Pad.None
    };
}
