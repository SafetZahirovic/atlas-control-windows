using System.ComponentModel;
using System.Runtime.InteropServices;
using AtlasControl.Core;

namespace AtlasControl.Fans;

/// <summary>The fans, through the same functions of the firmware that PredatorSense uses. Needs administrator rights, but no driver.</summary>
internal sealed class FanDevice : IFanDevice
{
    [DllImport("advapi32")] private static extern uint WmiOpenBlock(in Guid g, uint access, out nint block);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] private static extern uint WmiExecuteMethodW(nint block, string instance, uint method, uint inSize, byte[] input, ref uint outSize, byte[] output);

    private static readonly Guid Gaming = new("7A4DDFE7-5B5D-40B4-8595-4408E0CC7F56");
    private nint _block;
    private EcDevice? _ec;

    private ulong Call(uint method, byte[] input)
    {
        // 0x10 is the right to call its functions
        if (_block == 0 && WmiOpenBlock(Gaming, 0x10, out _block) is var e and not 0) { _block = 0; throw new Win32Exception((int)e); }
        var output = new byte[16];
        var size = (uint)output.Length;
        if (WmiExecuteMethodW(_block, @"ACPI\PNP0C14\APGe_0", method, (uint)input.Length, input, ref size, output) is var wrong and not 0) throw new Win32Exception((int)wrong);
        if (size < 4) throw new IOException($"function {method} gave no answer");
        var answer = BitConverter.ToUInt64(output);
        return FanCommands.Worked(answer) ? answer : throw new IOException($"function {method} answered {answer:X}");
    }

    public (int Left, int Right) Behaviors() => FanCommands.Behaviors(Call(FanCommands.GetBehavior, BitConverter.GetBytes(FanCommands.BothFans)));
    public void SetBoth(int behavior) => Call(FanCommands.SetBehavior, BitConverter.GetBytes(FanCommands.Behavior(behavior)));
    public void SetSpeed(int percent) { for (var fan = 0; fan < 2; fan++) Call(FanCommands.SetSpeed, BitConverter.GetBytes(FanCommands.Speed(fan, percent))); }

    public int? Temperature() => Ask(PowerQuestion.CpuTemperature) is { } r ? PowerAnswers.Temperature(r) : null;
    public (int? Left, int? Right) Rpm() => (Fan(PowerQuestion.LeftFan), Fan(PowerQuestion.RightFan));
    private int? Fan(PowerQuestion q) => Ask(q) is { } r ? PowerAnswers.Fan(r) : null;

    private byte[]? Ask(PowerQuestion question)
    {
        try { return (_ec ??= new()).Ask(question); }
        catch (Exception)
        {
            // It can come back as a new device after sleep
            _ec?.Dispose();
            _ec = null;
            return null;
        }
    }
}
