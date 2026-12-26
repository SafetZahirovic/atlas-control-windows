using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AtlasControl.Windows;

/// <summary>Windows' own touch keyboard. Which layout it opens with is up to Windows.</summary>
internal static class TouchKeyboard
{
    [ComImport, Guid("37C994E7-432B-4834-A2F7-DCE1F13B834B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITipInvocation { void Toggle(nint window); }

    [ComImport, Guid("5752238B-24F0-495A-82F1-2FD593056796"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFrameworkInputPane
    {
        [PreserveSig] int Advise(nint window, nint handler, out uint cookie);
        [PreserveSig] int AdviseWithHwnd(nint window, nint handler, out uint cookie);
        [PreserveSig] int Unadvise(uint cookie);
        [PreserveSig] int Location(out Native.Rect r);
    }

    private static readonly Guid Tip = new("4CE576FA-83DC-4F88-951C-9D0782B4E376"), Pane = new("D5120AA3-46BA-44C5-822D-CA8092C1FC72");

    public static bool IsOpen()
    {
        try
        {
            var pane = (IFrameworkInputPane)Activator.CreateInstance(Type.GetTypeFromCLSID(Pane)!)!;
            try { return pane.Location(out var r) == 0 && r.Bottom > r.Top; }
            finally { Marshal.ReleaseComObject(pane); }
        }
        catch (Exception) { return false; }
    }

    /// <summary>Microsoft has not documented this call, so a Windows update can break it.</summary>
    public static string Toggle()
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var tip = (ITipInvocation)Activator.CreateInstance(Type.GetTypeFromCLSID(Tip)!)!;
                try { tip.Toggle(Native.GetForegroundWindow()); }
                finally { Marshal.ReleaseComObject(tip); }
                return attempt == 0 ? "Asked Windows for the keyboard" : "Started the keyboard service, then asked for the keyboard";
            }
            catch (Exception) when (attempt == 0)
            {
                var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles), @"microsoft shared\ink\TabTip.exe");
                try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true })?.Dispose(); } catch (Exception e) { return $"Keyboard failed: {e.Message}"; }
                Thread.Sleep(400);
            }
            catch (Exception e) { return $"Keyboard failed: {e.Message}"; }
        }
    }
}
