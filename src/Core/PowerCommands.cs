namespace AtlasControl.Core;

/// <summary>The two things this app can change in the power controller. Anything else can't be made here.</summary>
public sealed class PowerCommand
{
    public const int LowestLimit = 60, HighestLimit = 95, NoLimit = 100;
    // Compared on a real device. Another version can mean something else by the same bytes.
    private static readonly string[] KnownBios = ["V1.03", "V1.05"];

    public ushort Number { get; }
    private readonly byte[] _words;

    private PowerCommand(ushort number, params byte[] words) => (Number, _words) = (number, words);

    /// <summary>One of the device's own modes. Custom needs watts first, so it isn't offered.</summary>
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
