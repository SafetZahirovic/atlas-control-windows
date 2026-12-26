using System.ComponentModel;
using System.Runtime.InteropServices;
using AtlasControl.Core;
using Microsoft.Win32.SafeHandles;

namespace AtlasControl.Windows;

/// <summary>Talks to the power controller of the Atlas 8. Needs no administrator rights.</summary>
internal sealed class PowerController : IPowerDevice
{
    [StructLayout(LayoutKind.Sequential)] private struct Interface { public int Size; public Guid Class; public int Flags; public nint Reserved; }
    [DllImport("hid")] private static extern void HidD_GetHidGuid(out Guid g);
    [DllImport("hid")] private static extern bool HidD_GetPreparsedData(SafeFileHandle h, out nint p);
    [DllImport("hid")] private static extern bool HidD_FreePreparsedData(nint p);
    [DllImport("hid")] private static extern int HidP_GetCaps(nint p, [Out] ushort[] caps);
    [DllImport("hid", SetLastError = true)] private static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int n);
    [DllImport("hid", SetLastError = true)] private static extern bool HidD_GetFeature(SafeFileHandle h, byte[] b, int n);
    [DllImport("setupapi", CharSet = CharSet.Unicode)] private static extern nint SetupDiGetClassDevsW(ref Guid g, nint name, nint parent, int flags);
    [DllImport("setupapi")] private static extern bool SetupDiEnumDeviceInterfaces(nint set, nint device, ref Guid g, int index, ref Interface d);
    [DllImport("setupapi", CharSet = CharSet.Unicode)] private static extern bool SetupDiGetDeviceInterfaceDetailW(nint set, ref Interface d, nint buffer, int size, out int needed, nint info);
    [DllImport("setupapi")] private static extern bool SetupDiDestroyDeviceInfoList(nint set);
    [DllImport("kernel32")] private static extern bool GetSystemPowerStatus([Out] byte[] status);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, nint security, uint how, uint flags, nint template);

    private const byte Report = 0xA0;
    private SafeFileHandle? _device;
    private int _length;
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

    private SafeFileHandle Open()
    {
        HidD_GetHidGuid(out var hid);
        var set = SetupDiGetClassDevsW(ref hid, 0, 0, 0x12);
        try
        {
            var d = new Interface { Size = Marshal.SizeOf<Interface>() };
            for (var i = 0; SetupDiEnumDeviceInterfaces(set, 0, ref hid, i, ref d); i++)
            {
                SetupDiGetDeviceInterfaceDetailW(set, ref d, 0, 0, out var needed, 0);
                var buffer = Marshal.AllocHGlobal(needed);
                string path;
                try
                {
                    Marshal.WriteInt32(buffer, 8);
                    if (!SetupDiGetDeviceInterfaceDetailW(set, ref d, buffer, needed, out _, 0)) continue;
                    path = Marshal.PtrToStringUni(buffer + 4)!;
                }
                finally { Marshal.FreeHGlobal(buffer); }
                if (!path.Contains("1025174b", StringComparison.OrdinalIgnoreCase)) continue;
                using var look = CreateFileW(path, 0, 3, 0, 3, 0, 0);
                if (look.IsInvalid || !HidD_GetPreparsedData(look, out var parsed)) continue;
                var caps = new ushort[32];
                HidP_GetCaps(parsed, caps);
                HidD_FreePreparsedData(parsed);
                if (caps[0] != 1 || caps[1] != 0xFF05 || caps[4] < 29) continue;
                _length = caps[4];
                var device = CreateFileW(path, 0xC0000000, 3, 0, 3, 0, 0);
                if (device.IsInvalid) throw new Win32Exception();
                return device;
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        throw new IOException("not found");
    }

    private byte[] Ask(PowerQuestion question) => InTurn(() =>
    {
        for (var left = 2; ; left--)
        {
            var answer = Send(question.Message(_length - 1));
            if (question.IsAnswer(answer)) return answer;
            if (left == 0) throw new IOException("unexpected answer " + Convert.ToHexString(answer, 0, 8));
            Thread.Sleep(50);
        }
    });

    private void Tell(PowerCommand command) => InTurn(() => Send(command.Message(_length - 1)));

    private byte[] Send(byte[] message)
    {
        var report = new byte[_length];
        report[0] = Report;
        message.CopyTo(report, 1);
        if (!HidD_SetFeature(_device!, report, _length)) throw new Win32Exception();
        Thread.Sleep(20);
        Array.Clear(report);
        report[0] = Report;
        if (!HidD_GetFeature(_device!, report, _length)) throw new Win32Exception();
        return report[1..];
    }

    private static byte[] InTurn(Func<byte[]> work)
    {
        // Acer's software holds this lock too, while it asks something.
        using var turn = new Mutex(false, @"Global\ECHIDFeatureVID_1025&PID_174B");
        bool mine;
        try { mine = turn.WaitOne(1000); } catch (AbandonedMutexException) { mine = true; }
        if (!mine) throw new TimeoutException("busy");
        try { return work(); }
        finally { turn.ReleaseMutex(); }
    }
}
