using System.Runtime.InteropServices;

namespace AtlasControl.Windows;

/// <summary>Sees the power button, which Windows otherwise turns into sleep, and tells it from normal input.</summary>
internal static class InputWatch
{
    [StructLayout(LayoutKind.Sequential)] private struct LastInputInfo { public uint Size, Time; }
    [DllImport("user32")] private static extern bool GetLastInputInfo(ref LastInputInfo info);

    private static long _lastRaw = Environment.TickCount64;
    private static long _lastPress;

    /// <summary>A controller button went down.</summary>
    public static event Action? ButtonPressed;

    /// <summary>A raw input report just arrived from a keyboard, mouse, touch, or game controller.</summary>
    public static void Saw() => Volatile.Write(ref _lastRaw, Environment.TickCount64);

    public static void Press()
    {
        var now = Environment.TickCount64;
        Saw();
        var before = Interlocked.Read(ref _lastPress);
        if (now - before < 80) return;
        Interlocked.Exchange(ref _lastPress, now);
        ButtonPressed?.Invoke();
    }
    public static long LastRaw => Volatile.Read(ref _lastRaw);
    public static bool RecentRaw(int windowMs = 500) => Environment.TickCount64 - LastRaw < windowMs;

    public static uint IdleMilliseconds()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        return GetLastInputInfo(ref info) ? unchecked((uint)Environment.TickCount - info.Time) : 0;
    }
}
