using System.Buffers.Binary;

namespace AtlasControl.Core;

public enum PowerMode { Balance = 0, Turbo = 1, Quiet = 2, Custom = 3 }

/// <param name="ChargeLimit">Percent, with 100 meaning no limit.</param>
public sealed record PowerValues(PowerMode? Mode, int? SteadyWatts, int? ShortWatts, int? ChargeLimit, int? LeftFan, int? RightFan, int? CpuTemperature);

/// <summary>One question to the power controller (1025:174B). There are only questions here, nothing that changes a setting.</summary>
/// <remarks>The formats come from Atlas Control for Linux and LibHandheld, and were compared with an Atlas 8 with BIOS 1.05.</remarks>
public sealed class PowerQuestion
{
    private readonly ushort _command;
    private readonly byte[] _words;

    private PowerQuestion(ushort command, params byte[] words) => (_command, _words) = (command, words);

    public static readonly PowerQuestion Mode = new(1, 2), Charge = new(0x0B03, 2, 3);
    public static PowerQuestion Limits(PowerMode mode) => new(2, 2, (byte)mode);
    public static readonly PowerQuestion CpuTemperature = new(8, 2, 1), LeftFan = new(8, 2, 4), RightFan = new(8, 2, 8);

    /// <summary>What to send, without the report number.</summary>
    public byte[] Message(int length)
    {
        var m = new byte[length];
        m[1] = 0xA0;
        BinaryPrimitives.WriteUInt16LittleEndian(m.AsSpan(2), _command);
        _words.CopyTo(m, 4);
        return m;
    }

    /// <summary>If this is an answer to this question, and not to one from another program.</summary>
    public bool IsAnswer(ReadOnlySpan<byte> r) => r.Length >= 28 && r[0] == 0 && r[1] == 0xE0 && BinaryPrimitives.ReadUInt16LittleEndian(r[2..]) == _command;
}

public static class PowerAnswers
{
    private static int Word(ReadOnlySpan<byte> r, int at) => BinaryPrimitives.ReadUInt16LittleEndian(r[at..]);

    public static PowerMode? Mode(ReadOnlySpan<byte> r) => r[4] <= 3 ? (PowerMode)r[4] : null;

    /// <summary>Watts the CPU may use all the time, and for a short time.</summary>
    public static (int Steady, int Short)? Limits(ReadOnlySpan<byte> r, PowerMode mode)
    {
        int steady = Word(r, 6), brief = Word(r, 10);
        return r[5] == (byte)mode && steady is > 0 and <= 100 && brief is > 0 and <= 150 ? (steady, brief) : null;
    }

    public static int? Fan(ReadOnlySpan<byte> r) => Word(r, 7) is var rpm and <= 15000 ? rpm : null;

    public static int? Temperature(ReadOnlySpan<byte> r) => Word(r, 7) is var degrees and > 0 and < 126 ? degrees : null;

    public static int? Charge(ReadOnlySpan<byte> r)
    {
        // Never set
        if (r[5..9].IndexOfAnyExcept((byte)0xFF) < 0) return 100;
        if (r[4] != 0 || r[5] != 3 || r[6] > 1) return null;
        return r[6] == 0 ? 100 : r[7] is >= 50 and <= 100 ? r[7] : null;
    }
}
