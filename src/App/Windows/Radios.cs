using System.Runtime.InteropServices;
using System.Text;
using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Turns Wi-Fi and Bluetooth on and off, and lists the paired Bluetooth devices.</summary>
/// <remarks>Windows' library for this is called by hand, because the whole package would add 25 MB.</remarks>
internal static unsafe class Radios
{
    private const int Wifi = 1, Bluetooth = 3, On = 1, Off = 2;
    private static Guid _statics = new("5FB6A12E-67CB-46AE-AAE9-65919F86EFF4"), _info = new("00000036-0000-0000-C000-000000000046");

    /// <summary>Null when the device has none.</summary>
    public static (bool? Wifi, bool? Bluetooth) Read()
    {
        bool? wifi = null, bluetooth = null;
        Each((radio, kind) =>
        {
            int state;
            Check(((delegate* unmanaged<nint, int*, int>)Slot(radio, 9))(radio, &state));
            if (kind == Wifi) wifi = wifi == true || state == On; else if (kind == Bluetooth) bluetooth = bluetooth == true || state == On;
        });
        return (wifi, bluetooth);
    }

    /// <summary>Null leaves it as it is.</summary>
    public static string? Set(bool? wifi, bool? bluetooth)
    {
        string? wrong = null;
        Each((radio, kind) =>
        {
            if ((kind == Wifi ? wifi : kind == Bluetooth ? bluetooth : null) is not { } on) return;
            nint asked;
            Check(((delegate* unmanaged<nint, int, nint*, int>)Slot(radio, 6))(radio, on ? On : Off, &asked));
            // 1 is allowed
            int answer;
            try { Wait(asked); Check(((delegate* unmanaged<nint, int*, int>)Slot(asked, 8))(asked, &answer)); }
            finally { Marshal.Release(asked); }
            if (answer != 1) wrong = $"Windows doesn't allow apps to change {(kind == Wifi ? "Wi-Fi" : "Bluetooth")}";
        });
        return wrong;
    }

    private static void Each(Action<nint, int> with)
    {
        // 1 is for many threads. It is fine when the thread was set up already.
        _ = RoInitialize(1);
        nint name, all = 0, asked = 0, list = 0;
        const string Class = "Windows.Devices.Radios.Radio";
        Check(WindowsCreateString(Class, (uint)Class.Length, out name));
        try
        {
            Check(RoGetActivationFactory(name, ref _statics, out all));
            Check(((delegate* unmanaged<nint, nint*, int>)Slot(all, 6))(all, &asked));
            Wait(asked);
            Check(((delegate* unmanaged<nint, nint*, int>)Slot(asked, 8))(asked, &list));
            uint n;
            Check(((delegate* unmanaged<nint, uint*, int>)Slot(list, 7))(list, &n));
            for (uint i = 0; i < n; i++)
            {
                nint radio;
                Check(((delegate* unmanaged<nint, uint, nint*, int>)Slot(list, 6))(list, i, &radio));
                try
                {
                    int kind;
                    Check(((delegate* unmanaged<nint, int*, int>)Slot(radio, 11))(radio, &kind));
                    with(radio, kind);
                }
                finally { Marshal.Release(radio); }
            }
        }
        finally
        {
            foreach (var p in new[] { list, asked, all }) if (p != 0) Marshal.Release(p);
            _ = WindowsDeleteString(name);
        }
    }

    internal static nint Slot(nint thing, int number) => (*(nint**)thing)[number];
    internal static void Check(int error) => Marshal.ThrowExceptionForHR(error);

    internal static void Wait(nint asked, int most = 10000)
    {
        Check(Marshal.QueryInterface(asked, in _info, out var info));
        try
        {
            for (var end = Environment.TickCount64 + most; ; Thread.Sleep(10))
            {
                int status;
                Check(((delegate* unmanaged<nint, int*, int>)Slot(info, 7))(info, &status));
                if (status == 1) return;
                if (status != 0) throw new InvalidOperationException("Windows couldn't do it");
                if (Environment.TickCount64 > end) throw new InvalidOperationException("Windows didn't answer");
            }
        }
        finally { Marshal.Release(info); }
    }

    // ---- Paired devices ------------------------------------------------

    public static List<BluetoothThing> Paired()
    {
        var found = new List<(string, BluetoothThing)>();
        foreach (var kind in new[] { "BTHLE", "BTHENUM" })
        {
            // 1 is by this kind, and 0x100 only what is there
            if (CM_Get_Device_ID_List_SizeW(out var size, kind, 0x101) != 0 || size < 2) continue;
            var names = new char[size];
            if (CM_Get_Device_ID_ListW(kind, names, size, 0x101) != 0) continue;
            foreach (var id in new string(names).Split('\0').Where(x => x.StartsWith(kind + @"\DEV_", StringComparison.OrdinalIgnoreCase)))
            {
                if (CM_Locate_DevNodeW(out var node, id, 0) != 0) continue;
                var name = Property(node, "a45c254e-df1c-4efd-8020-67d146a850e0", 14) is { } n ? Encoding.Unicode.GetString(n).TrimEnd('\0') : "";
                var connected = Property(node, "83da6326-97a6-4088-9453-a1923f573b29", 15) is [not 0, ..];
                int? battery = Property(node, "104ea319-6ee2-4701-bd47-8ddbf425bbe5", 2) is [<= 100 and var b, ..] ? b : null;
                var address = id[(kind.Length + 5)..];
                found.Add((address[..Math.Min(12, address.Length)], new(name, connected, battery)));
            }
        }
        return WindowsRules.Merge(found);
    }

    private static byte[]? Property(uint node, string group, uint number)
    {
        var key = new Sound.PropertyKey { Group = new(group), Id = number };
        var value = new byte[512];
        var size = (uint)value.Length;
        return CM_Get_DevNode_PropertyW(node, ref key, out _, value, ref size, 0) == 0 ? value[..(int)size] : null;
    }

    [DllImport("combase")] internal static extern int RoInitialize(int kind);
    [DllImport("combase")] internal static extern int RoGetActivationFactory(nint name, ref Guid kind, out nint made);
    [DllImport("combase", CharSet = CharSet.Unicode)] internal static extern int WindowsCreateString(string text, uint length, out nint made);
    [DllImport("combase")] internal static extern int WindowsDeleteString(nint text);
    [DllImport("cfgmgr32", CharSet = CharSet.Unicode)] private static extern uint CM_Get_Device_ID_List_SizeW(out uint size, string filter, uint flags);
    [DllImport("cfgmgr32", CharSet = CharSet.Unicode)] private static extern uint CM_Get_Device_ID_ListW(string filter, [Out] char[] list, uint size, uint flags);
    [DllImport("cfgmgr32", CharSet = CharSet.Unicode)] private static extern uint CM_Locate_DevNodeW(out uint node, string id, uint flags);
    [DllImport("cfgmgr32")] private static extern uint CM_Get_DevNode_PropertyW(uint node, ref Sound.PropertyKey key, out uint kind, [Out] byte[] value, ref uint size, uint flags);
}
