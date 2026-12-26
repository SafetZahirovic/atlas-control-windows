using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;

namespace AtlasControl;

/// <summary>Small building blocks, with the colours and sizes from the mockups.</summary>
internal static class Ui
{
    public const string Nav = "nav";
    public static readonly IBrush Accent = Brush.Parse("#5FD0C5"), OnAccent = Brush.Parse("#06302C"), Dim = Brush.Parse("#C3C8D1"),
        Card = Brush.Parse("#11FFFFFF"), Line = Brush.Parse("#18FFFFFF"), Back = Brush.Parse("#F61C1F27"), Warn = Brush.Parse("#FFD85E");

    public static readonly Dictionary<string, string> Icons = new()
    {
        ["Power"] = "M12 3v8M6.5 6.5a8 8 0 1 0 11 0",
        ["Screen"] = "M3 5h18v12h-18zM9 20.5h6",
        ["Graphics"] = "M3 6h18v12h-18zM9 9.4a2.6 2.6 0 1 0 .01 0M15 10v4M18 10v4",
        ["Overlay"] = "M4 5v14h16M7.500 15l3.500-5 3 3 5-7",
        ["Lights"] = "M12 8a4 4 0 1 0 .01 0M12 3v2M12 19v2M3 12h2M19 12h2M5.600 5.600l1.400 1.400M17 17l1.400 1.400M5.600 18.400l1.400-1.400M17 7l1.400-1.400",
        ["Controls"] = "M8 7h8a5.500 5.500 0 0 1 0 11h-8a5.500 5.500 0 0 1 0-11zM8 10.500v4M6 12.500h4M15 11.500h.01M17.500 14h.01",
        ["Windows"] = "M3.500 4.500h17v15h-17zM3.500 9h17",
        ["Settings"] = "M4 7h9M17 7h3M4 17h3M11 17h9M15 5a2 2 0 1 0 .01 0M9 15a2 2 0 1 0 .01 0",
        ["Close"] = "M6 6l12 12M18 6l-12 12", ["Go"] = "M9 5l7 7-7 7", ["Back"] = "M15 5l-7 7 7 7", ["Down"] = "M5 9l7 7 7-7"
    };

    public static Control Icon(string name, double size = 22) => new Viewbox
    {
        Width = size, Height = size,
        Child = new Canvas
        {
            Width = 24, Height = 24,
            Children =
            {
                new Avalonia.Controls.Shapes.Path
                {
                    Data = Geometry.Parse(Icons[name]), StrokeThickness = 1.7, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
                    [!Shape.StrokeProperty] = new Avalonia.Data.Binding("Foreground") { RelativeSource = new(Avalonia.Data.RelativeSourceMode.FindAncestor) { AncestorType = typeof(ContentControl) } }
                }
            }
        }
    };

    public static TextBlock Text(string text, double size = 15, IBrush? color = null, bool bold = false) => new()
    {
        Text = text, FontSize = size, Foreground = color ?? Brushes.White, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, TextWrapping = TextWrapping.Wrap
    };

    public static TextBlock Head(string text) { var t = Text(text, 14, Dim, true); t.Margin = new(4, 6, 4, 0); return t; }
    public static TextBlock Note(string text) { var t = Text(text, 13, Dim); t.Margin = new(4, 0); return t; }

    public static StackPanel Stack(params IEnumerable<Control> items) { var s = new StackPanel { Spacing = 8 }; s.Children.AddRange(items); return s; }

    public static Border CardOf(params IEnumerable<Control> rows)
    {
        var s = new StackPanel();
        foreach (var r in rows)
        {
            if (s.Children.Count > 0) s.Children.Add(new Border { Height = 1, Background = Line });
            s.Children.Add(r);
        }
        return new Border { Background = Card, BorderBrush = Line, BorderThickness = new(1), CornerRadius = new(8), Padding = new(14, 0), Child = s };
    }

    public static Grid Row(string title, string? sub, Control? right = null)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text(title) } };
        if (sub is not null) text.Children.Add(Text(sub, 13, Dim));
        var g = new Grid { MinHeight = 52, ColumnDefinitions = new("*,Auto"), ColumnSpacing = 12, Children = { text } };
        text.Margin = new(0, 7);
        if (right is not null) { right.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(right, 1); g.Children.Add(right); }
        return g;
    }

    public static Button Button(string text, Action click, bool main = false)
    {
        var b = new Button { Content = text, MinHeight = 40, Padding = new(14, 0), Tag = Nav, CornerRadius = new(6), VerticalContentAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center };
        if (main) b.Classes.Add("accent");
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Shows what is chosen, and opens a list under it.</summary>
    /// <param name="note">One line under the list, for what the row has no room for.</param>
    public static Button Drop(string title, IReadOnlyList<(int Value, string Name)> choices, int now, string shown, Action<int> chosen, string? note = null)
    {
        Button b = null!;
        b = Button("", () => Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<PanelView>(b)?.OpenMenu(b, choices, now, note, chosen));
        var down = Icon("Down", 15);
        down.VerticalAlignment = VerticalAlignment.Center;
        b.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { new TextBlock { Text = shown, VerticalAlignment = VerticalAlignment.Center }, down } };
        Avalonia.Automation.AutomationProperties.SetName(b, title);
        return b;
    }

    /// <summary>A few choices next to each other in one row.</summary>
    public static Control Segment(string title, IEnumerable<(int Value, string Name)> choices, int now, Action<int> chosen)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (value, name) in choices)
        {
            var b = Button(name, () => chosen(value), value == now);
            (b.MinWidth, b.MinHeight, b.Padding, b.CornerRadius) = (64, 38, new(10, 0), new(5));
            if (value != now) b.Background = Brushes.Transparent;
            Avalonia.Automation.AutomationProperties.SetName(b, $"{title} {name}");
            s.Children.Add(b);
        }
        return new Border { Background = Brush.Parse("#3D000000"), CornerRadius = new(7), Padding = new(3), Child = s };
    }

    /// <summary>A whole row that opens something.</summary>
    public static Button GoRow(string title, string? sub, Action click)
    {
        var b = new Button { Content = Row(title, sub, Icon("Go", 18)), Tag = Nav, Padding = new(14, 0), Margin = new(-14, 0), Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, CornerRadius = new(8) };
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>A slider with its name and value above it. Left and right on a controller move it.</summary>
    public static (Control Row, Slider Slider, TextBlock Value, TextBlock Sub) Slide(string title, int min, int max, int step)
    {
        var slider = new Slider { Minimum = min, Maximum = max, SmallChange = step, LargeChange = step, TickFrequency = step, IsSnapToTickEnabled = true, Tag = Nav, Margin = new(0, -6, 0, 0) };
        Avalonia.Automation.AutomationProperties.SetName(slider, title);
        var value = Text("", color: Dim);
        var row = Row(title, "", value);
        var sub = (TextBlock)((StackPanel)row.Children[0]).Children[1];
        return (new StackPanel { Children = { row, slider } }, slider, value, sub);
    }

    public static ToggleSwitch Switch(bool on, Action<bool> changed)
    {
        var s = new ToggleSwitch { IsChecked = on, OnContent = null, OffContent = null, Tag = Nav, MinWidth = 0 };
        s.IsCheckedChanged += (_, _) => changed(s.IsChecked == true);
        return s;
    }
}
