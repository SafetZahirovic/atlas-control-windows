using AtlasControl.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace AtlasControl;

/// <summary>The fan curve as a picture. Its points move with a finger, or with a controller after A.</summary>
internal sealed class CurveView : Canvas
{
    private const double Left = 46, Right = 14, Top = 12, Bottom = 24;
    private static readonly IPen Grid = new Pen(Brush.Parse("#22FFFFFF")), Line = new Pen(Ui.Accent, 3, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private readonly Action<int, int> _moved;
    private readonly Action<string?> _says;
    private readonly Picture _picture;
    private int[] _points = [.. FanCurve.Default];

    /// <param name="moved">The number of a point, and its new speed.</param>
    /// <param name="says">What to show about the chosen point, or null.</param>
    public CurveView(Action<int, int> moved, Action<string?> says)
    {
        (_moved, _says, Height) = (moved, says, 176);
        Children.Add(_picture = new Picture(Draw));
        for (var i = 0; i < FanCurve.Temperatures.Length; i++) Children.Add(new CurvePoint(this, i));
        SizeChanged += (_, _) => { (_picture.Width, _picture.Height) = (Bounds.Width, Bounds.Height); Place(); };
    }

    public void Set(int[] points)
    {
        if (points.SequenceEqual(_points)) return;
        _points = [.. points];
        Place();
        _picture.InvalidateVisual();
        Say();
    }

    internal void Move(int i, double percent) => _moved(i, Math.Clamp((int)Math.Round(percent), FanCurve.Least[i], 100));
    internal void Step(int i, int by) => Move(i, _points[i] + by);
    internal double PercentAt(double y) => 100 - (y - Top) / (Bounds.Height - Top - Bottom) * 100;
    internal CurvePoint? Next(CurvePoint from, int by) => Children.OfType<CurvePoint>().ElementAtOrDefault(from.Number + by);

    internal void Say()
    {
        var p = Children.OfType<CurvePoint>().FirstOrDefault(c => c.IsFocused);
        _says(p is null ? null : $"{FanCurve.Temperatures[p.Number]} °C: {_points[p.Number]} %. {(p.Held ? "Up and down change it, A is done" : "Press A to change it, or drag it")}");
    }

    private Point At(int i) => new(Left + (Bounds.Width - Left - Right) * (FanCurve.Temperatures[i] - 5) / (FanCurve.Full - 5), Y(_points[i]));
    private double Y(double percent) => Top + (Bounds.Height - Top - Bottom) * (100 - percent) / 100;

    private void Place()
    {
        foreach (var p in Children.OfType<CurvePoint>()) { SetLeft(p, At(p.Number).X - CurvePoint.Size / 2); SetTop(p, At(p.Number).Y - CurvePoint.Size / 2); }
    }

    private void Draw(DrawingContext c)
    {
        var end = Bounds.Width - Right;
        foreach (var percent in new[] { 0, 50, 100 })
        {
            c.DrawLine(Grid, new(Left, Y(percent)), new(end, Y(percent)));
            var t = Text($"{percent}%");
            c.DrawText(t, new(Left - 8 - t.Width, Y(percent) - t.Height / 2));
        }
        for (var i = 0; i < _points.Length; i++)
        {
            var t = Text($"{FanCurve.Temperatures[i]}°");
            c.DrawText(t, new(At(i).X - t.Width / 2, Bounds.Height - t.Height));
        }
        Point[] line = [new(Left, Y(_points[0])), .. _points.Select((_, i) => At(i)), new(end, Y(100))];
        for (var i = 1; i < line.Length; i++) c.DrawLine(Line, line[i - 1], line[i]);
        static FormattedText Text(string s) => new(s, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 12.5, Ui.Dim);
    }
}

/// <summary>Lines and texts, because a panel can't draw by itself.</summary>
internal sealed class Picture(Action<DrawingContext> draw) : Control
{
    public override void Render(DrawingContext c) => draw(c);
}

/// <summary>One point of the curve.</summary>
internal sealed class CurvePoint : Control
{
    public const double Size = 36;
    private static readonly IBrush Ring = Brush.Parse("#454B57");
    private readonly CurveView _curve;
    public Control Curve => _curve;
    public int Number { get; }
    /// <summary>Up and down on the controller change it now.</summary>
    public bool Held { get; private set; }

    public CurvePoint(CurveView curve, int number)
    {
        (_curve, Number, Width, Height, Focusable, Tag) = (curve, number, Size, Size, true, Ui.Nav);
        Avalonia.Automation.AutomationProperties.SetName(this, $"Fans at {FanCurve.Temperatures[number]} °C");
        GotFocus += (_, _) => _curve.Say();
        LostFocus += (_, _) => { Hold(false); _curve.Say(); };
    }

    public void Hold(bool on) { Held = on; InvalidateVisual(); _curve.Say(); }
    public void Step(int by) => _curve.Step(Number, by);
    public CurvePoint? Next(int by) => _curve.Next(this, by);
    public bool Beside(Control other) => other is CurvePoint p && p != this && p._curve == _curve;

    public override void Render(DrawingContext c)
    {
        var middle = new Point(Size / 2, Size / 2);
        // The whole square can be touched, not only the dot.
        c.DrawRectangle(Brushes.Transparent, null, new(0, 0, Size, Size));
        c.DrawEllipse(Held ? Brushes.White : Ring, null, middle, 10, 10);
        c.DrawEllipse(Ui.Accent, null, middle, 6.5, 6.5);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        Focus(NavigationMethod.Pointer);
        e.Pointer.Capture(this);
        // Else the page scrolls with the finger.
        e.PreventGestureRecognition();
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (e.Pointer.Captured == this) _curve.Move(Number, _curve.PercentAt(e.GetPosition(_curve).Y));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) => e.Pointer.Capture(null);
}
