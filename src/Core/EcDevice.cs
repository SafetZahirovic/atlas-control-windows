using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using Microsoft.Win32.SafeHandles;

namespace AtlasControl.Core;

/// <summary>The line to the power controller of the Atlas 8 (HID 1025:174B). Needs no administrator rights.</summary>
public sealed class EcDevice : IDisposable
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
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, nint security, uint how, uint flags, nint template);


    private const byte Report = 0xA0;
    private readonly SafeFileHandle _device;
    private int _length;

    public EcDevice() => _device = Open();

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
