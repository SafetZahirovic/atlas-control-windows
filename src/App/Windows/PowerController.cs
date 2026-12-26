using System.ComponentModel;
using System.Runtime.InteropServices;
using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Talks to the power controller of the Atlas 8. Needs no administrator rights.</summary>
internal sealed class PowerController : IPowerDevice
{
    [DllImport("kernel32")] private static extern bool GetSystemPowerStatus([Out] byte[] status);

    private EcDevice? _device;
    private string? _said;

    /// <summary>Null when it can't be read. Can take a moment, so not for the window's own thread.</summary>
    public PowerValues? Read()
    {
        lock (this)
        {
            try
            {
                _device ??= Open();
                var mode = PowerAnswers.Mode(Ask(PowerQuestion.Mode));
                var limits = mode is { } m ? PowerAnswers.Limits(Ask(PowerQuestion.Limits(m)), m) : null;
                var values = new PowerValues(mode, limits?.Steady, limits?.Short, PowerAnswers.Charge(Ask(PowerQuestion.Charge)),
                    PowerAnswers.Fan(Ask(PowerQuestion.LeftFan)), PowerAnswers.Fan(Ask(PowerQuestion.RightFan)), PowerAnswers.Temperature(Ask(PowerQuestion.CpuTemperature)));
                Say($"Power controller: mode {mode}, {limits?.Steady}/{limits?.Short} W, charge limit {values.ChargeLimit} %");
                return values;
            }
            catch (Exception e)
            {
                // It can come back as a new device after sleep
                _device?.Dispose();
                _device = null;
                Say($"Power controller: {e.Message}");
                return null;
            }
        }
    }

    /// <summary>Changes one thing, and reads it back. Returns what went wrong, or null.</summary>
    /// <param name="read">The value now, or null when the answer makes no sense.</param>
    private string? Change<T>(string what, PowerCommand command, T wanted, PowerQuestion question, Func<byte[], T?> read) where T : struct
    {
        lock (this)
        {
            try
            {
                _device ??= Open();
                if (read(Ask(question)) is not { } before) return Failed("the value now can't be read");
                if (Equals(before, wanted)) return null;
                try { Tell(command); }
                // It may have arrived anyway. Reading back decides, and it is not sent again.
                catch (Exception e) { Log.Add($"{what}: {e.Message}"); }
                Thread.Sleep(200);
                var after = read(Ask(question));
                if (!Equals(after, wanted)) return Failed($"asked for {wanted}, but the device says {after?.ToString() ?? "nothing"}");
                Log.Add($"{what}: {before} -> {after}");
                return null;
            }
            catch (Exception e)
            {
                _device?.Dispose();
                _device = null;
                return Failed(e.Message);
            }
        }
        string Failed(string why) { Log.Add($"{what} NOT changed: {why}"); return why; }
    }

    public bool Docked => ScreenSettings.Another();
    public bool Charging { get { var s = new byte[12]; return GetSystemPowerStatus(s) && s[0] == 1; } }

    public (int Steady, int Short)? OwnLimits()
    {
        lock (this)
        {
            try { _device ??= Open(); return PowerAnswers.Limits(Ask(PowerQuestion.Limits(PowerMode.Custom)), PowerMode.Custom); }
            catch (Exception e) { Say($"Power controller: {e.Message}"); return null; }
        }
    }

    /// <summary>Puts these watts into the device's Custom mode and chooses it.</summary>
    public string? SetLimits(int steady, int brief)
    {
        lock (this)
        {
            try
            {
                _device ??= Open();
                var question = PowerQuestion.Limits(PowerMode.Custom);
                var before = Ask(question);
                var command = PowerCommand.Custom(before, steady, brief);
                try { Tell(command); } catch (IOException e) { Log.Add($"Watts: {e.Message}"); }
                Thread.Sleep(50);
                var after = Ask(question);
                // Also the fields we don't understand must be as before.
                if (!after.AsSpan(5, 20).SequenceEqual(command.Message(64).AsSpan(5, 20))) return Failed($"the device kept {PowerAnswers.Limits(after, PowerMode.Custom)}");
                // Also when Custom is on already: the device takes new watts only when the mode is chosen.
                Tell(PowerCommand.UseCustom);
                Thread.Sleep(200);
                var mode = PowerAnswers.Mode(Ask(PowerQuestion.Mode));
                if (mode != PowerMode.Custom) return Failed($"the device stays in {mode}");
                Log.Add($"Watts: {PowerAnswers.Limits(before, PowerMode.Custom)} -> {(steady, brief)}");
                return null;
            }
            catch (Exception e)
            {
                _device?.Dispose();
                _device = null;
                return Failed(e.Message);
            }
        }
        static string Failed(string why) { Log.Add($"Watts NOT changed: {why}"); return why; }
    }

    public string? SetMode(PowerMode mode) => Change("Power mode", PowerCommand.Mode(mode), mode, PowerQuestion.Mode, r => PowerAnswers.Mode(r));

    public string? SetCharge(int percent) => Change("Charge limit", PowerCommand.Charge(percent), percent, PowerQuestion.Charge, r => PowerAnswers.Charge(r));

    // Only what is new, so a value read every second doesn't fill the report.
    private void Say(string text)
    {
        if (text != _said) Log.Add(text);
        _said = text;
    }

    private static EcDevice Open() => new();
    private byte[] Ask(PowerQuestion question) => _device!.Ask(question);
    private void Tell(PowerCommand command) => _device!.Tell(command);
}
