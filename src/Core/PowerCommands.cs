namespace AtlasControl.Core;

/// <summary>The only things this app can change in the power controller. Anything else can't be made here.</summary>
public sealed class PowerCommand
{
    public const int LowestLimit = 60, HighestLimit = 95, NoLimit = 100;
    // Compared on a real device. Another version can mean something else by the same bytes.
    private static readonly string[] KnownBios = ["V1.03", "V1.05"];

    public ushort Number { get; }
    private readonly byte[] _words;

    private PowerCommand(ushort number, params byte[] words) => (Number, _words) = (number, words);

    /// <summary>Writes watts into the device's Custom mode. The mode must be chosen after that, with <see cref="UseCustom" />.</summary>
    /// <param name="now">The answer to <see cref="PowerQuestion.Limits" /> for Custom. Its other fields are not understood, so they go back unchanged.</param>
    public static PowerCommand Custom(ReadOnlySpan<byte> now, int steady, int brief)
    {
        if (!PowerPlan.Allowed(steady, brief)) throw new ArgumentOutOfRangeException(nameof(steady));
        if (PowerAnswers.Limits(now, PowerMode.Custom) is null) throw new ArgumentException("not the Custom mode", nameof(now));
        // Operation 1, then the mode's number and its 19 bytes
        byte[] words = [1, .. now[5..25]];
        (words[2], words[3], words[6], words[7]) = ((byte)steady, 0, (byte)brief, 0);
        return new(2, words);
    }

    public static readonly PowerCommand UseCustom = new(1, 1, (byte)PowerMode.Custom);

    /// <summary>One of the device's own modes.</summary>
    public static PowerCommand Mode(PowerMode mode) =>
        mode is PowerMode.Quiet or PowerMode.Balance or PowerMode.Turbo ? new(1, 1, (byte)mode) : throw new ArgumentOutOfRangeException(nameof(mode));

    /// <summary>60 to 95 percent, or 100 for no limit. Charging starts again 5 percent lower.</summary>
    public static PowerCommand Charge(int percent) => percent switch
    {
        NoLimit => new(0x0B03, 1, 3, 0, 100, 50),
        >= LowestLimit and <= HighestLimit => new(0x0B03, 1, 3, 1, (byte)percent, (byte)(percent - 5)),
        _ => throw new ArgumentOutOfRangeException(nameof(percent))
    };

    /// <summary>What to send, without the report number.</summary>
    public byte[] Message(int length)
    {
        var m = new byte[length];
        (m[1], m[2], m[3]) = (0xA0, (byte)Number, (byte)(Number >> 8));
        _words.CopyTo(m, 4);
        return m;
    }

    public static bool IsKnownBios(string bios) => KnownBios.Contains(bios.Trim(), StringComparer.OrdinalIgnoreCase);
}
