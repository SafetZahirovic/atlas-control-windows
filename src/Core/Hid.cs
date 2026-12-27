using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AtlasControl.Core;

/// <summary>Finds one part of a HID device and opens it. Other programs can use it at the same time.</summary>
public static class Hid
{
    [StructLayout(LayoutKind.Sequential)] private struct Interface { public int Size; public Guid Class; public int Flags; public nint Reserved; }
    [DllImport("hid")] private static extern bool HidD_GetAttributes(SafeFileHandle h, [In, Out] ushort[] about);
    [DllImport("hid")] private static extern void HidD_GetHidGuid(out Guid g);
    [DllImport("hid")] private static extern bool HidD_GetPreparsedData(SafeFileHandle h, out nint p);
    [DllImport("hid")] private static extern bool HidD_FreePreparsedData(nint p);
    [DllImport("hid")] private static extern int HidP_GetCaps(nint p, [Out] ushort[] caps);
    [DllImport("setupapi", CharSet = CharSet.Unicode)] private static extern nint SetupDiGetClassDevsW(ref Guid g, nint name, nint parent, int flags);
    [DllImport("setupapi")] private static extern bool SetupDiEnumDeviceInterfaces(nint set, nint device, ref Guid g, int index, ref Interface d);
    [DllImport("setupapi", CharSet = CharSet.Unicode)] private static extern bool SetupDiGetDeviceInterfaceDetailW(nint set, ref Interface d, nint buffer, int size, out int needed, nint info);
    [DllImport("setupapi")] private static extern bool SetupDiDestroyDeviceInfoList(nint set);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, nint security, uint how, uint flags, nint template);

    /// <param name="part">Part of the device's path, with the maker and product.</param>
    /// <param name="fits">Gets the usages and lengths, and the version. Returns the length to keep, or 0 for another part of the device.</param>
    /// <param name="readOnly">Request only read access for input reports.</param>
    public static (SafeFileHandle Device, int Length) Open(string part, Func<ushort[], ushort, int> fits, bool overlapped, bool readOnly = false)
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
                if (!path.Contains(part, StringComparison.OrdinalIgnoreCase)) continue;
                using var look = CreateFileW(path, 0, 3, 0, 3, 0, 0);
                if (look.IsInvalid || !HidD_GetPreparsedData(look, out var parsed)) continue;
                var caps = new ushort[32];
                HidP_GetCaps(parsed, caps);
                HidD_FreePreparsedData(parsed);
                var about = new ushort[6];
                about[0] = 12;
                HidD_GetAttributes(look, about);
                // Size (two words), maker, product, version
                var length = fits(caps, about[4]);
                if (length == 0) continue;
                var device = CreateFileW(path, readOnly ? 0x80000000u : 0xC0000000u, 3, 0, 3, overlapped ? 0x40000000u : 0, 0);
                if (device.IsInvalid) throw new Win32Exception();
                return (device, length);
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        throw new IOException("not found");
    }
}
