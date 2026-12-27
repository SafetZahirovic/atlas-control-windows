using System.Runtime.InteropServices;

namespace AtlasControl.Windows;

/// <summary>Takes the taskbar away while the panel is open, if it would cover the panel.</summary>
/// <remarks>On a tablet Windows puts it on a layer above all normal windows. Being topmost, having the focus or filling the screen doesn't help there.</remarks>
internal static class Taskbar
{
    // On the taskbar itself, so it is found again after a crash, and gone when Explorer starts again.
    private const string Mark = "AtlasControl.Hidden";
    private const int Hide = 0, ShowWithoutFocus = 8, NormalLayer = 1;

    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint FindWindowW(string type, string? name);
    [DllImport("user32")] private static extern bool ShowWindow(nint hwnd, int how);
    [DllImport("user32")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32")] private static extern bool GetWindowBand(nint hwnd, out uint layer);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool SetPropW(nint hwnd, string name, nint value);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint GetPropW(nint hwnd, string name);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint RemovePropW(nint hwnd, string name);

    private static nint Find() => FindWindowW("Shell_TrayWnd", null);

    /// <param name="panel">Where the panel is. A taskbar on another screen stays.</param>
    public static void Away(Native.Rect panel)
    {
        var bar = Find();
        if (bar == 0 || !IsWindowVisible(bar) || !IsAbove(bar) || !Native.GetWindowRect(bar, out var r)) return;
        // When it hides itself, only a thin line is left on the screen.
        var (wide, high) = (Math.Min(r.Right, panel.Right) - Math.Max(r.Left, panel.Left), Math.Min(r.Bottom, panel.Bottom) - Math.Max(r.Top, panel.Top));
        if (Math.Min(wide, high) < 10) return;
        var first = GetPropW(bar, Mark) == 0;
        // The mark first, so it can always come back.
        if (!SetPropW(bar, Mark, 1)) return;
        ShowWindow(bar, Hide);
        if (first) Log.Add("Taskbar: away while the panel is open");
    }

    /// <summary>Brings it back, if this app took it away. Also to call at the start.</summary>
    public static void Back()
    {
        var bar = Find();
        if (bar == 0 || GetPropW(bar, Mark) == 0) return;
        ShowWindow(bar, ShowWithoutFocus);
        RemovePropW(bar, Mark);
    }

    // Not in Microsoft's documentation, so it can be missing.
    private static bool IsAbove(nint bar)
    {
        try { return GetWindowBand(bar, out var layer) && layer > NormalLayer; }
        catch (EntryPointNotFoundException) { return false; }
    }
}
