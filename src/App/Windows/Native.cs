using System.Runtime.InteropServices;

namespace AtlasControl.Windows;

internal static class Native
{
    public delegate nint WndProc(nint hwnd, uint msg, nint w, nint l);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WndClass { public uint Style; public nint Proc; public int ClsExtra, WndExtra; public nint Instance, Icon, Cursor, Background; public string? Menu; public string Name; }
    [StructLayout(LayoutKind.Sequential)] public struct Msg { public nint Hwnd; public uint Id; public nint W, L; public uint Time; public int X, Y; public uint Private; }
    [StructLayout(LayoutKind.Sequential)] public struct RawDevice { public ushort Page, Usage; public uint Flags; public nint Target; }
    [StructLayout(LayoutKind.Sequential)] public struct RawDeviceItem { public nint Device; public uint Type; }
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct MouseInput { public int X, Y; public int Data; public uint Flags, Time; public nint Extra; }
    [StructLayout(LayoutKind.Sequential)] public struct KeyInput { public ushort Key, Scan; public uint Flags, Time; public nint Extra; }
    [StructLayout(LayoutKind.Explicit)] public struct InputUnion { [FieldOffset(0)] public MouseInput Mouse; [FieldOffset(0)] public KeyInput Key; }
    [StructLayout(LayoutKind.Sequential)] public struct Input { public uint Type; public InputUnion U; }
    [StructLayout(LayoutKind.Sequential)] public struct XGamepad { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [StructLayout(LayoutKind.Sequential)] public struct XVibration { public ushort Left, Right; }
    [StructLayout(LayoutKind.Sequential)] public struct XState { public uint Packet; public XGamepad Pad; }
    [StructLayout(LayoutKind.Sequential)] public struct Memory { public uint Length, Load; public ulong Total, Free, PageTotal, PageFree, VirtualTotal, VirtualFree, Extended; }
    // The first four are BOOLEAN bytes, then four spare bytes, then numbers
    [StructLayout(LayoutKind.Sequential)] public struct Battery { public byte AcOnLine, Present, Charging, Discharging, S1, S2, S3, Tag; public uint Max, Remaining; public int Rate; public uint Time, Alert1, Alert2; }
    [StructLayout(LayoutKind.Sequential)] public struct ServiceStatus { public nint Name, Display; public uint Type, State, Controls, Exit, ServiceExit, CheckPoint, WaitHint, ProcessId, Flags; }
    [StructLayout(LayoutKind.Sequential)] public struct ProcessMemory { public uint Size, Faults; public nuint PeakSet, Set, PeakPaged, Paged, PeakNonPaged, NonPaged, PageFile, PeakPageFile, Private; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        public ushort Spec, Driver, Size, Extra; public uint Fields; public int X, Y; public uint Orientation, FixedOutput;
        public short Color, Duplex, YRes, TT, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form;
        public ushort LogPixels; public uint Bits, Width, Height, Flags, Hz, I1, I2, I3, I4, I5, I6, PanW, PanH;
    }

    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern ushort RegisterClassW(ref WndClass c);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern nint CreateWindowExW(uint ex, string cls, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint p);
    [DllImport("user32")] public static extern nint DefWindowProcW(nint hwnd, uint msg, nint w, nint l);
    [DllImport("user32")] public static extern int GetMessageW(out Msg m, nint hwnd, uint min, uint max);
    [DllImport("user32")] public static extern nint DispatchMessageW(ref Msg m);
    [DllImport("user32", SetLastError = true)] public static extern bool RegisterHotKey(nint hwnd, int id, uint mods, uint key);
    [DllImport("user32", SetLastError = true)] public static extern bool RegisterRawInputDevices(RawDevice[] d, uint n, uint size);
    [DllImport("user32", SetLastError = true)] public static extern nint RegisterPowerSettingNotification(nint hwnd, ref Guid guid, uint flags);
    [DllImport("user32", SetLastError = true)] public static extern bool UnregisterPowerSettingNotification(nint handle);
    [DllImport("user32")] public static extern uint GetRawInputData(nint raw, uint cmd, byte[]? data, ref uint size, uint header);
    [DllImport("user32")] public static extern uint GetRawInputDeviceList([Out] RawDeviceItem[]? list, ref uint n, uint size);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern uint GetRawInputDeviceInfoW(nint device, uint cmd, char[]? data, ref uint size);
    [DllImport("user32")] public static extern bool PostMessageW(nint hwnd, uint msg, nint w, nint l);
    [StructLayout(LayoutKind.Sequential)] public struct CursorInfo { public int Size, Flags; public nint Shape; public int X, Y; }
    [DllImport("user32.dll")] public static extern bool GetCursorInfo(ref CursorInfo c);
    [DllImport("api-ms-win-gaming-experience-l1-1-0.dll")] private static extern int IsGamingFullScreenExperienceActive();
    /// <summary>If Windows is in Xbox mode. Older versions of Windows don't have it.</summary>
    public static bool XboxMode { get { try { return IsGamingFullScreenExperienceActive() != 0; } catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; } } }

    [DllImport("user32")] public static extern nint GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32")] public static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32")] private static extern bool BringWindowToTop(nint hwnd);
    [DllImport("user32")] private static extern bool AttachThreadInput(uint from, uint to, bool on);
    [DllImport("user32")] private static extern bool IsHungAppWindow(nint hwnd);
    [DllImport("kernel32")] private static extern uint GetCurrentThreadId();
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint hwnd, [Out] char[] name, int size);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32")] public static extern bool GetWindowRect(nint hwnd, out Rect r);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32", SetLastError = true)] public static extern uint SendInput(uint n, Input[] list, int size);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool EnumDisplaySettingsW(string? device, int mode, ref DevMode m);
    [DllImport("user32")] public static extern uint GetDpiForSystem();
    [DllImport("user32")] public static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32")] public static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
    [DllImport("user32")] public static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    /// <summary>While the taskbar is the active window, Windows shows it above every other one.</summary>
    public static bool IsTaskbar(nint hwnd)
    {
        var name = new char[64];
        return new string(name, 0, GetClassNameW(hwnd, name, name.Length)) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
    }

    /// <summary>For when the usual way is refused. To call on the thread of the window.</summary>
    public static void TakeOver(nint window)
    {
        var front = GetForegroundWindow();
        if (front == 0 || IsHungAppWindow(front)) return;
        var (mine, other) = (GetCurrentThreadId(), GetWindowThreadProcessId(front, out _));
        if (other == mine || !AttachThreadInput(mine, other, true)) return;
        try { BringWindowToTop(window); SetForegroundWindow(window); }
        finally { AttachThreadInput(mine, other, false); }
    }
    /// <summary>Clicks go through this window, and it never comes to the front.</summary>
    public static void LetThrough(nint hwnd) => SetWindowLongPtrW(hwnd, -20, GetWindowLongPtrW(hwnd, -20) | 0x08000000 | 0x20 | 0x80);
    [DllImport("shell32")] public static extern int SHQueryUserNotificationState(out int state);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern nint GetModuleHandleW(string? name);
    [DllImport("kernel32")] public static extern bool GlobalMemoryStatusEx(ref Memory m);
    [DllImport("kernel32")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32")] public static extern nint OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32")] public static extern bool CloseHandle(nint h);
    [DllImport("kernel32", EntryPoint = "K32GetProcessMemoryInfo")] public static extern bool GetProcessMemoryInfo(nint h, out ProcessMemory m, uint size);
    [DllImport("powrprof")] public static extern uint CallNtPowerInformation(int level, nint input, uint inSize, out Battery b, uint outSize);
    [DllImport("xinput1_4")] public static extern uint XInputSetState(uint slot, ref XVibration vibration);
    [DllImport("xinput1_4")] public static extern uint XInputGetState(uint slot, out XState state);
    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern nint OpenSCManagerW(string? machine, string? db, uint access);
    [DllImport("advapi32")] public static extern bool CloseServiceHandle(nint h);
    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool EnumServicesStatusExW(nint scm, int level, uint type, uint state, nint buffer, uint size, out uint needed, out uint count, ref uint resume, string? group);

    public static string ProcessName(nint hwnd)
    {
        GetWindowThreadProcessId(hwnd, out var pid);
        try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); return p.ProcessName; }
        catch (Exception) { return "unknown"; }
    }
}
