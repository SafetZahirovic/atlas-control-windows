using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using Microsoft.Win32.SafeHandles;

namespace AtlasControl.Core;

/// <summary>The line to the power controller of the Atlas 8 (HID 1025:174B). Needs no administrator rights.</summary>
public sealed class EcDevice : IDisposable
{
    [DllImport("hid", SetLastError = true)] private static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int n);
    [DllImport("hid", SetLastError = true)] private static extern bool HidD_GetFeature(SafeFileHandle h, byte[] b, int n);

    private const byte Report = 0xA0;
    private readonly SafeFileHandle _device;
    private readonly int _length;

    public EcDevice() => (_device, _length) = Hid.Open("1025174b", (caps, _) => caps[0] == 1 && caps[1] == 0xFF05 && caps[4] >= 29 ? caps[4] : 0, false);

    public byte[] Ask(PowerQuestion question) => InTurn(() =>
    {
        for (var left = 2; ; left--)
        {
            var answer = Send(question.Message(_length - 1));
            if (question.IsAnswer(answer)) return answer;
            if (left == 0) throw new IOException("unexpected answer " + Convert.ToHexString(answer, 0, 8));
            Thread.Sleep(50);
        }
    });

    public void Tell(PowerCommand command) => InTurn(() => Send(command.Message(_length - 1)));

    private byte[] Send(byte[] message)
    {
        var report = new byte[_length];
        report[0] = Report;
        message.CopyTo(report, 1);
        if (!HidD_SetFeature(_device, report, _length)) throw new Win32Exception();
        Thread.Sleep(20);
        Array.Clear(report);
        report[0] = Report;
        if (!HidD_GetFeature(_device, report, _length)) throw new Win32Exception();
        return report[1..];
    }

    private static byte[] InTurn(Func<byte[]> work)
    {
        // Acer's software holds this lock too, while it asks something.
        using var turn = Lock();
        bool mine;
        try { mine = turn.WaitOne(1000); } catch (AbandonedMutexException) { mine = true; }
        if (!mine) throw new TimeoutException("busy");
        try { return work(); }
        finally { turn.ReleaseMutex(); }
    }

    private static Mutex Lock()
    {
        const string name = @"Global\ECHIDFeatureVID_1025&PID_174B";
        for (var left = 2; ; left--)
        {
            if (Mutex.TryOpenExisting(name, out var there)) return there;
            // When the fan service is the first one here, the app without administrator rights must still get in.
            var rights = new MutexSecurity();
            rights.SetSecurityDescriptorSddlForm("D:(A;;0x1F0001;;;SY)(A;;0x1F0001;;;BA)(A;;0x100001;;;AU)");
            try { return MutexAcl.Create(false, name, out _, rights); }
            catch (UnauthorizedAccessException) when (left > 0) { }
        }
    }

    public void Dispose() => _device.Dispose();
}
