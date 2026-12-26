using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Draws a small window as fast as it can, and looks if RTSS holds it at the limit. For the build on GitHub, and to try it on an Atlas.</summary>
internal static unsafe class LimiterTry
{
    /// <param name="setUp">Also sets RTSS up first and takes it away afterwards. Needs administrator rights.</param>
    public static int Run(string file, bool setUp)
    {
        var bad = 0;
        using var to = new StreamWriter(file) { AutoFlush = true };
        void Say(bool ok, string what) { to.WriteLine($"{DateTime.Now:HH:mm:ss}  {(ok ? "OK" : "FAILED")}: {what}"); if (!ok) bad++; }
        using var me = WindowsIdentity.GetCurrent();
        var ours = false;
        try
        {
            if (setUp) { var code = Rtss.SetUp(true, me.User!.Value); Say(code == 0, $"set up, {code}"); }
            Say(Rtss.State == LimiterState.Ready, $"RTSS is {Rtss.State}");
            if (Rtss.State != LimiterState.Ready) return 1;
            Say(Rtss.StaysOut("cs2") == true && Rtss.StaysOut("SomeGame") == false, "stays out of a known online game only");
            var before = Frames(3);
            Say(before > 60, $"without a limit {before:0} FPS");
            // Not 30, because Intel's driver can have a limit of its own.
            foreach (var fps in new[] { 25, 45 })
            {
                var wrong = Rtss.Set(fps, ref ours);
                var now = Frames(4, 6);
                Say(wrong is null && Math.Abs(now - fps) < 1.5, $"limit {fps}: {now:0.0} FPS, {wrong ?? "set"}");
            }
            using (var p = Process.GetProcessesByName("RTSS").FirstOrDefault()) Say(p is not null, $"RTSS runs with {p?.WorkingSet64 / 1048576} MB, window: {p?.MainWindowHandle != 0}");
            var off = Rtss.Set(0, ref ours);
            Say(Process.GetProcessesByName("RTSS").Length == 1, "off leaves RTSS running at first");
            Say(Rtss.CloseIfFree(), $"and it is closed when no game runs. Drawing now: {Rtss.GameRuns() ?? "nothing"}");
            var after = Frames(3);
            var left = Process.GetProcesses().Where(p => p.ProcessName.StartsWith("RTSS", StringComparison.OrdinalIgnoreCase) || p.ProcessName.StartsWith("EncoderServer", StringComparison.OrdinalIgnoreCase)).Select(p => p.ProcessName).ToList();
            Say(off is null && after > 60 && left.Count == 0, $"limit off: {after:0} FPS, {off ?? "done"}, still running: {(left.Count == 0 ? "nothing" : string.Join(", ", left))}");
        }
        catch (Exception e) { Say(false, e.ToString()); }
        finally
        {
            Rtss.Set(0, ref ours);
            if (setUp && ours) Rtss.CloseIfFree();
            if (setUp) { var code = Rtss.SetUp(false, me.User!.Value); Say(code == 0 && Rtss.State == LimiterState.NotSetUp, $"taken away, {code}, now {Rtss.State}"); }
        }
        to.WriteLine(bad == 0 ? "ALL OK" : $"{bad} FAILED");
        return bad;
    }

    /// <summary>Frames per second, after waiting a moment for RTSS to find the window.</summary>
    private static double Frames(int seconds, int wait = 1)
    {
        var window = CreateWindowExW(0x08000000, "Static", "Atlas Control limit test", 0x10CF0000, 40, 40, 420, 260, 0, 0, 0, 0);
        nint chain = 0, device = 0, context = 0;
        try
        {
            var d = new Chain { Format = 28, Samples = 1, Usage = 0x20, Count = 2, Window = window, Windowed = 1, Swap = 4, Flags = 2048 };
            // The graphics card, else Windows' own drawing on the processor
            if (D3D11CreateDeviceAndSwapChain(0, 1, 0, 0, 0, 0, 7, &d, &chain, &device, null, &context) != 0) Marshal.ThrowExceptionForHR(D3D11CreateDeviceAndSwapChain(0, 5, 0, 0, 0, 0, 7, &d, &chain, &device, null, &context));
            var present = (delegate* unmanaged<nint, uint, uint, int>)(*(nint**)chain)[8];
            var message = stackalloc byte[64];
            var frames = 0;
            var clock = Stopwatch.StartNew();
            var counting = false;
            while (clock.Elapsed.TotalSeconds < (counting ? seconds : wait) || !counting)
            {
                if (!counting && clock.Elapsed.TotalSeconds >= wait) { (counting, frames) = (true, 0); clock.Restart(); }
                while (PeekMessageW(message, 0, 0, 0, 1)) DispatchMessageW(message);
                Marshal.ThrowExceptionForHR(present(chain, 0, 512));
                frames++;
            }
            return frames / clock.Elapsed.TotalSeconds;
        }
        finally
        {
            foreach (var x in new[] { context, chain, device }) if (x != 0) Marshal.Release(x);
            DestroyWindow(window);
        }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Chain { public uint Width, Height, RateUp, RateDown, Format, Order, Scaling, Samples, Quality, Usage, Count; public nint Window; public int Windowed; public uint Swap, Flags; }
    [DllImport("d3d11")] private static extern int D3D11CreateDeviceAndSwapChain(nint adapter, uint type, nint software, uint flags, nint levels, uint count, uint version, Chain* chain, nint* swap, nint* device, uint* level, nint* context);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint CreateWindowExW(uint more, string kind, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint extra);
    [DllImport("user32")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32")] private static extern bool PeekMessageW(byte* message, nint window, uint first, uint last, uint remove);
    [DllImport("user32")] private static extern nint DispatchMessageW(byte* message);
}
