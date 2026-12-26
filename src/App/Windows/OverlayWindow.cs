using System.Diagnostics;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace AtlasControl.Windows;

/// <summary>The window of the overlay. It has its own thread and draws in step with the screen, so the line moves evenly.</summary>
internal sealed unsafe class OverlayWindow : IDisposable
{
    private sealed record Shown(OverlayPicture Picture, int X, int Y);

    private readonly AutoResetEvent _wake = new(false);
    private readonly Native.WndProc _proc = Native.DefWindowProcW;
    private volatile Shown? _next;
    private volatile long[] _at = [];
    private volatile bool _stop, _toTop;
    private nint _window, _dc, _bitmap, _old, _bits;
    private int _width, _height;
    private SKSurface? _surface;
    private double _normal;

    /// <summary>How often the line may move in a second. 0 is only together with the text.</summary>
    public int Rate { get; set; } = 120;
    public int ScreenHz { get; set; } = 60;
    public bool IsShown => _next is not null;
    /// <summary>When it was drawn, for measuring.</summary>
    public List<long>? Drawn { get; set; }

    public OverlayWindow() => new Thread(Run) { IsBackground = true, Name = "Overlay", Priority = ThreadPriority.AboveNormal }.Start();

    public void Show(OverlayPicture picture, int x, int y) { _next = new(picture, x, y); _wake.Set(); }
    public void Hide() { if (_next is null) return; _next = null; _wake.Set(); }
    public void Frames(long[] at) { _at = at; _wake.Set(); }
    /// <summary>Above a game that put itself on top.</summary>
    public void ToTop() { _toTop = true; _wake.Set(); }

    private void Run()
    {
        try
        {
            var c = new Native.WndClass { Proc = Marshal.GetFunctionPointerForDelegate(_proc), Name = "AtlasControlOverlay", Instance = Native.GetModuleHandleW(null) };
            Native.RegisterClassW(ref c);
            // Clicks go through, never in front, not in the task bar, on top, with see-through pixels. A window without a frame.
            _window = Native.CreateWindowExW(0x20 | 0x08000000 | 0x80 | 0x8 | 0x80000, c.Name, "Atlas Control overlay", 0x80000000, 0, 0, 1, 1, 0, 0, c.Instance, 0);
            if (_window == 0) throw new System.ComponentModel.Win32Exception();
            Shown? now = null;
            var visible = false;
            long turn = 0, last = 0;
            while (!_stop)
            {
                while (PeekMessageW(out var m, 0, 0, 0, 1)) Native.DispatchMessageW(ref m);
                var next = _next;
                if (next is null)
                {
                    if (visible) ShowWindow(_window, 0);
                    (visible, now) = (false, null);
                    _wake.WaitOne(250);
                    continue;
                }
                if (_toTop) { _toTop = false; Native.SetWindowPos(_window, -1, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200); }
                var fresh = next != now;
                var moves = Rate > 0 && next.Picture.Line.Width > 0 && OverlayPicture.Moves(_at, Stopwatch.GetTimestamp());
                if (!fresh && !moves) { _wake.WaitOne(100); continue; }
                if (moves)
                {
                    // Waits until Windows shows the next picture.
                    if (DwmFlush() != 0 || Stopwatch.GetElapsedTime(last).TotalMilliseconds < 1) Thread.Sleep(4);
                    last = Stopwatch.GetTimestamp();
                    if (turn++ % Math.Max(1, (int)Math.Round((double)ScreenHz / Rate)) != 0) continue;
                }
                Draw(next, fresh);
                now = next;
                if (!visible) { ShowWindow(_window, 8); visible = true; }
                if (Drawn is { } d) lock (d) d.Add(Stopwatch.GetTimestamp());
            }
        }
        catch (Exception e) { Log.Add($"Overlay window: {e.Message}"); }
        Free();
        if (_window != 0) DestroyWindow(_window);
        GC.KeepAlive(_proc);
    }

    private void Draw(Shown s, bool all)
    {
        var p = s.Picture;
        if (p.Width != _width || p.Height != _height) { Make(p.Width, p.Height); all = true; }
        if (all) Marshal.Copy(p.Pixels, 0, _bits, p.Pixels.Length);
        p.PaintLine(_bits, _surface!.Canvas, _at, Stopwatch.GetTimestamp(), ref _normal);
        var (at, size, zero) = (new Point { X = s.X, Y = s.Y }, new Point { X = p.Width, Y = p.Height }, new Point());
        // See-through as each pixel says
        var blend = 0x01FF0000u;
        var part = new Native.Rect { Left = p.Line.Left, Top = p.Line.Top, Right = p.Line.Right, Bottom = p.Line.Bottom };
        var u = new Update { Size = (uint)sizeof(Update), At = &at, Bounds = &size, From = _dc, FromAt = &zero, Blend = &blend, Flags = 2, Dirty = all ? null : &part };
        if (!UpdateLayeredWindowIndirect(_window, &u)) throw new System.ComponentModel.Win32Exception();
    }

    private void Make(int width, int height)
    {
        Free();
        // 32 bits, and the first row at the top
        var info = stackalloc int[10];
        new Span<int>(info, 10).Clear();
        (info[0], info[1], info[2], info[3]) = (40, width, -height, 1 | 32 << 16);
        _dc = CreateCompatibleDC(0);
        _bitmap = CreateDIBSection(_dc, info, 0, out _bits, 0, 0);
        if (_bitmap == 0) throw new InvalidOperationException("no room for the picture");
        _old = SelectObject(_dc, _bitmap);
        _surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul), _bits, width * 4);
        (_width, _height) = (width, height);
    }

    private void Free()
    {
        _surface?.Dispose();
        _surface = null;
        if (_dc != 0) { SelectObject(_dc, _old); DeleteObject(_bitmap); DeleteDC(_dc); }
        (_dc, _bitmap, _width, _height) = (0, 0, 0, 0);
    }

    public void Dispose() { _stop = true; _wake.Set(); }

    private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct Update { public uint Size; public nint To; public Point* At, Bounds; public nint From; public Point* FromAt; public uint Color; public uint* Blend; public uint Flags; public Native.Rect* Dirty; }
    [DllImport("user32", SetLastError = true)] private static extern bool UpdateLayeredWindowIndirect(nint window, Update* update);
    [DllImport("user32")] private static extern bool PeekMessageW(out Native.Msg m, nint window, uint min, uint max, uint remove);
    [DllImport("user32")] private static extern bool ShowWindow(nint window, int how);
    [DllImport("user32")] private static extern bool DestroyWindow(nint window);
    [DllImport("dwmapi")] private static extern int DwmFlush();
    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] private static extern nint CreateDIBSection(nint dc, int* info, uint use, out nint bits, nint section, uint offset);
    [DllImport("gdi32")] private static extern nint SelectObject(nint dc, nint what);
    [DllImport("gdi32")] private static extern bool DeleteObject(nint what);
    [DllImport("gdi32")] private static extern bool DeleteDC(nint dc);
}
