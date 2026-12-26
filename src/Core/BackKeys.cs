namespace AtlasControl.Core;

/// <summary>What the controller does with M1 and M2. PredatorSense calls the second one System Hotkeys.</summary>
public enum BackKeyMode : byte { Buttons = 0, Shortcuts = 1, Off = 2 }

/// <summary>The only two messages this app sends to the controller: ask for the modes, and choose what M1 and M2 do.</summary>
/// <remarks>From LibHandheld. It only lasts in the controller's working memory; nothing is saved in the controller.</remarks>
public static class BackKeyTalk
{
    public const int Length = 64;
    /// <summary>The normal controller for games. In any other mode nothing is changed.</summary>
    public const byte XInput = 1;

    public static bool IsKnown(ushort[] caps, ushort version) => caps[0] == 1 && caps[1] == 0xFFA0 && caps[2] == Length && caps[3] == Length && version is 0x0100 or 0x0105;

    public static byte[] Question() => Message(0x26);
    public static byte[] Choose(BackKeyMode mode) => Enum.IsDefined(mode) ? Message(0x24, XInput, (byte)mode) : throw new ArgumentOutOfRangeException(nameof(mode));

    /// <summary>Null for an answer to something else.</summary>
    public static (byte Controller, BackKeyMode Keys)? Read(ReadOnlySpan<byte> r) =>
        r.Length >= 7 && r[0] == 0x10 && r[3] == 0x3C && r[4] == 0x27 && r[5] <= 6 && r[6] <= 2 ? (r[5], (BackKeyMode)r[6]) : null;

    private static byte[] Message(params ReadOnlySpan<byte> words)
    {
        var m = new byte[Length];
        (m[0], m[3]) = (0x0F, 0x3C);
        words.CopyTo(m.AsSpan(4));
        return m;
    }
}
