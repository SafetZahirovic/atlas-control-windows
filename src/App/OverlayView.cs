using System.Diagnostics;
using System.Globalization;
using AtlasControl.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AtlasControl;

/// <summary>Draws the overlay. The text changes a few times a second, and only the line of frame times moves all the time.</summary>
public sealed class OverlayView : Decorator
{
    private static readonly IBrush[] Colors = [Brush.Parse("#8CCBFF"), Brush.Parse("#FFB07A"), Brush.Parse("#D3A4FF"), Brush.Parse("#A2E57F"), Brush.Parse("#FF93A7")];
    private static readonly Typeface Normal = new(FontFamily.Default, weight: FontWeight.Medium), Bold = new(FontFamily.Default, weight: FontWeight.Bold);
    private const double Font = 14, Line = 20, Names = 58, Column = 66, Last = 82, Graph = 30, Pad = 10;
    // The most room a value needs in the line, so the line doesn't move all the time
    private static readonly Dictionary<string, string[]> Room = new() { ["GPU"] = ["100 %", "30 W"], ["CPU"] = ["100 %", "30 W"], ["VRAM"] = ["10.0 GB"], ["RAM"] = ["20.0 GB"], ["BAT"] = ["100 %", "+30 W", "10:00"], ["FPS"] = ["120"] };

    private OverlayValues _values = new();
    private OverlaySettings _settings = new() { Level = 1 };
    private Rect _place;

    internal FrameLine Times { get; } = new();

    public OverlayView() { Child = Times; ClipToBounds = false; }

    public string Text => string.Join("\n", Rows().Select(r => string.Join(" ", new[] { r.Name }.Concat(r.Cells).Where(c => c.Length > 0))));

    public void Update(OverlayValues values, OverlaySettings settings)
    {
        (_values, _settings) = (values, settings);
        Times.IsVisible = settings.Level >= 2;
        Times.Update(values.Frames?.At ?? []);
        InvalidateMeasure();
        InvalidateArrange();
        InvalidateVisual();
    }

    private bool IsBox => _settings.Level >= 3;
    private List<OverlayRow> Rows() => IsBox ? OverlayText.Box(_values, _settings.Level) : OverlayText.Line(_values, _settings.Level);
    private static FormattedText Make(string t, bool bold, IBrush b) => new(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, bold ? Bold : Normal, Font, b);

    protected override Size MeasureOverride(Size _)
    {
        var s = _settings.Size / 100.0;
        Size size;
        if (IsBox)
        {
            size = new(2 * Pad + Names + 3 * Column + Last, 2 * Pad + Rows().Count * Line + Graph);
            _place = new(Pad, size.Height - Pad - Graph + 4, size.Width - 2 * Pad, Graph - 4);
        }
        else size = new(DrawLine(null), Line + 10);
        Times.Measure(_place.Size * s);
        return size * s;
    }

    protected override Size ArrangeOverride(Size size)
    {
        var s = _settings.Size / 100.0;
        Times.Arrange(new(_place.Position * s, _place.Size * s));
        return size;
    }

    public override void Render(DrawingContext d)
    {
        using var scale = d.PushTransform(Matrix.CreateScale(_settings.Size / 100.0, _settings.Size / 100.0));
        var size = Bounds.Size / (_settings.Size / 100.0);
        d.DrawRectangle(new SolidColorBrush(Color.FromRgb(14, 16, 22), _settings.Background / 100.0), null, new RoundedRect(new(size), 7));
        if (!IsBox) { DrawLine(d); return; }
        var y = Pad;
        foreach (var r in Rows())
        {
            Put(d, Make(r.Name, true, Colors[(int)r.Color]), Pad, y);
            // A long text at the start may use more columns.
            for (var i = 0; i < r.Cells.Length; i++)
            {
                if (r.Cells[i].Length == 0) continue;
                var t = Make(r.Cells[i], false, Brushes.White);
                var right = Pad + Names + (i == 3 ? 3 * Column + Last : (i + 1) * Column);
                Put(d, t, r.Cells.Length == 1 && t.Width > Column ? Pad + Names + 12 : right - t.Width, y);
            }
            y += Line;
        }
    }

    private double DrawLine(DrawingContext? d)
    {
        var x = Pad;
        foreach (var r in Rows())
        {
            var name = Make(r.Name, true, Colors[(int)r.Color]);
            if (d is not null) Put(d, name, x, 5);
            x += name.Width + 6;
            for (var i = 0; i < r.Cells.Length; i++)
            {
                var t = Make(r.Cells[i], false, Brushes.White);
                var width = Math.Max(t.Width, Room.TryGetValue(r.Name, out var room) && i < room.Length ? Make(room[i], false, Brushes.White).Width : 0);
                if (d is not null) Put(d, t, x + width - t.Width, 5);
                x += width + 6;
            }
            x += 8;
        }
        x -= 14;
        if (_settings.Level == 2)
        {
            if (d is null) _place = new(x + 12, 6, 90, Line - 2);
            x += 102;
        }
        return x + Pad;
    }

    // A dark edge, so it can be read without a background too
    private void Put(DrawingContext d, FormattedText t, double x, double y)
    {
        // Other signs can come from another font. All stand on the same line.
        y += 14.5 - t.Baseline;
        if (_settings.Background < 40)
        {
            var g = t.BuildGeometry(new(x, y));
            if (g is not null) d.DrawGeometry(null, new Pen(Brush.Parse("#C0000000"), 2.4, lineJoin: PenLineJoin.Round), g);
        }
        d.DrawText(t, new(x, y));
    }
}

/// <summary>A line with each frame's time that scrolls by itself. The middle is normal, higher is slower.</summary>
internal sealed class FrameLine : Control
{
    // Frames arrive a little late and in groups. Drawing them a moment later makes the line even.
    private static readonly double Late = 0.15, Seconds = 3;
    private static readonly Pen Pen = new(Brush.Parse("#A2E57F"), 1.4, lineJoin: PenLineJoin.Round);
    private long[] _at = [];
    private double _normal;
    private bool _moving;
    private TimeSpan _last;

    public int Drawn { get; private set; }

    public void Update(long[] at) { _at = at; Move(); }

    private void Move()
    {
        if (_moving || !IsEffectivelyVisible || TopLevel.GetTopLevel(this) is not { } top) return;
        _moving = true;
        top.RequestAnimationFrame(t =>
        {
            _moving = false;
            // 60 times a second is enough, also on a screen with 120.
            if (t - _last > TimeSpan.FromMilliseconds(12)) { _last = t; InvalidateVisual(); }
            // Nothing moves any more a while after the last frame, such as in a paused game.
            if (_at.Length > 0 && Age(_at[^1]) < Seconds + 1) Move();
        });
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); Move(); }

    private static double Age(long at) => (double)(Stopwatch.GetTimestamp() - at) / Stopwatch.Frequency;

    public override void Render(DrawingContext d)
    {
        Drawn++;
        var at = _at;
        if (at.Length < 3) return;
        var times = new double[at.Length - 1];
        for (var i = 1; i < at.Length; i++) times[i - 1] = (double)(at[i] - at[i - 1]) / Stopwatch.Frequency;
        var middle = times.Order().ElementAt(times.Length / 2);
        // Slowly to a new normal, so the whole line doesn't jump
        _normal = _normal is 0 || middle > _normal * 3 || middle < _normal / 3 ? middle : _normal + (middle - _normal) * 0.05;
        using var clip = d.PushClip(new Rect(Bounds.Size));
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            var begun = false;
            for (var i = 0; i < times.Length; i++)
            {
                var x = Bounds.Width * (1 - (Age(at[i + 1]) - Late) / Seconds);
                if (x < -40) continue;
                var p = new Point(x, 1 + (Bounds.Height - 2) * (1 - Math.Clamp(times[i] / _normal / 3, 0, 1)));
                if (begun) c.LineTo(p); else c.BeginFigure(p, false);
                begun = true;
                // The rest is still to come.
                if (x > Bounds.Width) break;
            }
            if (!begun) return;
        }
        d.DrawGeometry(null, Pen, g);
    }
}
