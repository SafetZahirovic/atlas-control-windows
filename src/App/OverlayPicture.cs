using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using SkiaSharp;

namespace AtlasControl;

/// <summary>The overlay as pixels, without the line of frame times. The line goes on top, many times a second.</summary>
internal sealed class OverlayPicture
{
    // Frames arrive a little late and in groups. Drawing them a moment later makes the line even.
    private const double Late = 0.15, Seconds = 3;
    private static readonly byte[][] Spare = new byte[3][];
    private static int _turn;

    public byte[] Pixels { get; private init; } = [];
    public int Width { get; private init; }
    public int Height { get; private init; }
    public SKRectI Line { get; private init; }
    public float Scale { get; private init; }

    /// <summary>Only on the window's own thread. The pixels are used again after three more pictures.</summary>
    public static OverlayPicture Of(OverlayView view, double scaling, int most = int.MaxValue)
    {
        view.Measure(Size.Infinity);
        view.Arrange(new(view.DesiredSize));
        scaling = Math.Min(scaling, (most - 1) / view.DesiredSize.Width);
        var (w, h) = ((int)Math.Ceiling(view.DesiredSize.Width * scaling), (int)Math.Ceiling(view.DesiredSize.Height * scaling));
        using var drawn = new RenderTargetBitmap(new PixelSize(w, h), new Vector(96 * scaling, 96 * scaling));
        drawn.Render(view);
        ref var pixels = ref Spare[_turn++ % Spare.Length];
        if (pixels?.Length != w * h * 4) pixels = new byte[w * h * 4];
        var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try { drawn.CopyPixels(new PixelRect(0, 0, w, h), pin.AddrOfPinnedObject(), pixels.Length, w * 4); } finally { pin.Free(); }
        // A Mac has red and blue the other way round. Windows doesn't.
        if (drawn.Format == Avalonia.Platform.PixelFormat.Rgba8888) for (var i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
        else if (drawn.Format != Avalonia.Platform.PixelFormat.Bgra8888) throw new NotSupportedException($"pixels as {drawn.Format}");
        var l = view.LinePlace;
        return new() { Pixels = pixels, Width = w, Height = h, Scale = (float)scaling, Line = new((int)(l.X * scaling), (int)(l.Y * scaling), (int)(l.Right * scaling), (int)(l.Bottom * scaling)) };
    }

    public static double Age(long at, long now) => (double)(now - at) / Stopwatch.Frequency;

    /// <summary>If the line still moves. It stops a while after the last frame, such as in a paused game.</summary>
    public static bool Moves(long[] at, long now) => at.Length > 2 && Age(at[^1], now) < Seconds + 1;

    /// <summary>Puts the pixels back where the line was, and draws it as it is now.</summary>
    public unsafe void PaintLine(nint target, SKCanvas canvas, long[] at, long now, ref double normal)
    {
        if (Line.Width <= 0) return;
        for (var y = Line.Top; y < Line.Bottom; y++) Marshal.Copy(Pixels, (y * Width + Line.Left) * 4, target + (y * Width + Line.Left) * 4, Line.Width * 4);
        if (at.Length < 3) return;
        var times = new double[at.Length - 1];
        for (var i = 1; i < at.Length; i++) times[i - 1] = (double)(at[i] - at[i - 1]) / Stopwatch.Frequency;
        var middle = times.Order().ElementAt(times.Length / 2);
        // Slowly to a new normal, so the whole line doesn't jump
        normal = normal is 0 || middle > normal * 3 || middle < normal / 3 ? middle : normal + (middle - normal) * 0.05;
        using var path = new SKPath();
        var begun = false;
        for (var i = 0; i < times.Length; i++)
        {
            var x = (float)(Line.Left + Line.Width * (1 - (Age(at[i + 1], now) - Late) / Seconds));
            if (x < Line.Left - 60) continue;
            var y = (float)(Line.Bottom - Scale - (Line.Height - 2 * Scale) * Math.Clamp(times[i] / normal / 3, 0, 1));
            if (begun) path.LineTo(x, y); else path.MoveTo(x, y);
            begun = true;
            // The rest is still to come.
            if (x > Line.Right) break;
        }
        canvas.Save();
        canvas.ClipRect(Line);
        using var pen = new SKPaint { Color = new(0xA2, 0xE5, 0x7F), Style = SKPaintStyle.Stroke, StrokeWidth = 1.4f * Scale, StrokeJoin = SKStrokeJoin.Round, IsAntialias = true };
        canvas.DrawPath(path, pen);
        canvas.Restore();
        canvas.Flush();
    }
}
