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
        ["System"] = "M3.500 4.500h17v15h-17zM3.500 9h17",
        ["Discord"] = "M8 17H4a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2h-6l-6 4zM7 10v1M12 9v3M17 10v1",
        ["Steam"] = "M4 15v4a1 1 0 0 0 1 1h14a1 1 0 0 0 1-1v-4M12 3v12M7 10l5 5 5-5",
        ["Mic"] = "M9 5a3 3 0 0 1 6 0v7a3 3 0 0 1-6 0zM5 10v2a7 7 0 0 0 14 0v-2M12 19v3M8 22h8",
        ["MicOff"] = "M9 5a3 3 0 0 1 6 0v7M9 9v3a3 3 0 0 0 4 3M5 10v2a7 7 0 0 0 14 0M12 19v3M8 22h8M3 3l18 18",
        ["Headphones"] = "M4 14v-3a8 8 0 0 1 16 0v3M4 12h3v8H4a2 2 0 0 1-2-2v-4a2 2 0 0 1 2-2M20 12h-3v8h3a2 2 0 0 0 2-2v-4a2 2 0 0 0-2-2",
        ["HeadphonesOff"] = "M4 11a8 8 0 0 1 16 0v3M4 12h3v8H4a2 2 0 0 1-2-2v-4M20 12h-3v5M3 3l18 18",
        ["LeaveCall"] = "M3 14q9-9 18 0v5h-5v-4q-4-2-8 0v4H3z",
        ["Logout"] = "M10 3H4v18h6M10 12h11M16 7l5 5-5 5",
        ["Message"] = "M3 6h18v12H3zM3.500 7l8.500 6 8.500-6",
        ["Volume"] = "M4 9h3l5-4v14l-5-4H4zM15.500 9a4 4 0 0 1 0 6M18 6.500a7.500 7.500 0 0 1 0 11",
        ["Refresh"] = "M20 12a8 8 0 1 1-2.400-5.700M20 4v5h-5",
        ["Hash"] = "M9 4L7 20M17 4l-2 16M5 9h15M4 15h15",
        ["Search"] = "M10.500 4a6.500 6.500 0 1 0 .01 0M15.500 15.500L21 21",
        ["Settings"] = "M4 7h9M17 7h3M4 17h3M11 17h9M15 5a2 2 0 1 0 .01 0M9 15a2 2 0 1 0 .01 0",
        ["Close"] = "M6 6l12 12M18 6l-12 12", ["Go"] = "M9 5l7 7-7 7", ["Back"] = "M15 5l-7 7 7 7", ["Down"] = "M5 9l7 7 7-7", ["Up"] = "M5 15l7-7 7 7"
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

    public static Control Monogram(string name, double size = 28)
    {
        var trimmed = name.Trim();
        var initial = trimmed.Length == 0 ? "?" : char.ToUpperInvariant(trimmed[0]).ToString();
        var hash = 17;
        foreach (var c in trimmed) hash = unchecked(hash * 31 + c);
        string[] palette = ["#2F5A57", "#3D486E", "#51406A", "#5C4438", "#3E5540", "#5A3F52"];
        return new Border
        {
            Width = size, Height = size, CornerRadius = new(size / 4), Background = Brush.Parse(palette[(hash & 0x7FFFFFFF) % palette.Length]),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = initial, FontSize = size * 0.44, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        };
    }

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

    /// <summary>The second line of a row.</summary>
    public static TextBlock SubOf(Grid row) => (TextBlock)((StackPanel)row.Children[0]).Children[1];

    public static Button Button(string text, Action click, bool main = false)
    {
        var b = new Button { Content = text, MinHeight = 40, Padding = new(14, 0), Tag = Nav, CornerRadius = new(6), VerticalContentAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center };
        if (main) b.Classes.Add("accent");
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>A few choices next to each other in one dark bar.</summary>
    /// <param name="wide">Over the whole width, else as small as the names allow.</param>
    /// <param name="small">For short numbers.</param>
    public static Control Segment(string title, IEnumerable<(int Value, string Name)> choices, int now, Action<int> chosen, bool wide = false, bool small = false)
    {
        Panel s = wide ? new Avalonia.Controls.Primitives.UniformGrid { Rows = 1 } : new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (value, name) in choices)
        {
            Button b = null!;
            b = Button(name, () =>
            {
                foreach (var c in s.Children) c.Classes.Set("accent", c == b);
                chosen(value);
            }, value == now);
            b.Classes.Add("flat");
            (b.MinWidth, b.MinHeight, b.Padding, b.CornerRadius, b.HorizontalAlignment) = (wide ? 0 : small ? 46 : 64, 38, new(wide ? 2 : small ? 6 : 10, 0), new(5), HorizontalAlignment.Stretch);
            Avalonia.Automation.AutomationProperties.SetName(b, $"{title} {name}");
            s.Children.Add(b);
        }
        return Bar(s);
    }

    public static Border Bar(Control inside) => new() { Background = Brush.Parse("#3D000000"), CornerRadius = new(7), Padding = new(3), Child = inside };

    /// <summary>A large choice, with a second line if there is one.</summary>
    public static Button Tile(string title, string? sub, Action click)
    {
        var b = Button(title, click);
        b.Classes.Add("tile");
        (b.HorizontalAlignment, b.CornerRadius) = (HorizontalAlignment.Stretch, new(8));
        if (sub is null) { b.Padding = new(2, 0); return b; }
        b.Content = new StackPanel { Children = { new TextBlock { Text = title, FontWeight = FontWeight.SemiBold }, new TextBlock { Text = sub, FontSize = 12.5, FontWeight = FontWeight.Normal, Opacity = 0.8 } } };
        (b.MinHeight, b.Padding, b.HorizontalContentAlignment) = (58, new(13, 0), HorizontalAlignment.Left);
        return b;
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
        var slider = new Slider { Minimum = min, Maximum = max, SmallChange = step, LargeChange = step, TickFrequency = step, IsSnapToTickEnabled = true, Tag = Nav, Margin = new(10, -10, 10, -4) };
        Avalonia.Automation.AutomationProperties.SetName(slider, title);
        var value = Text("", color: Dim);
        var row = Row(title, "", value);
        (row.MinHeight, row.Children[0].Margin, value.Margin, value.VerticalAlignment) = (0, new(0, 9, 0, 0), new(0, 9, 0, 0), VerticalAlignment.Top);
        var sub = SubOf(row);
        return (new StackPanel { Children = { row, slider } }, slider, value, sub);
    }

    public static ToggleSwitch Switch(bool on, Action<bool> changed)
    {
        var s = new ToggleSwitch { IsChecked = on, OnContent = null, OffContent = null, Tag = Nav, MinWidth = 0 };
        s.IsCheckedChanged += (_, _) => changed(s.IsChecked == true);
        return s;
    }
}

/// <summary>Shows what is chosen, and opens a list under it.</summary>
internal sealed class Drop : Button
{
    private readonly TextBlock _shown = new() { VerticalAlignment = VerticalAlignment.Center };
    private int _now;
    protected override Type StyleKeyOverride => typeof(Button);

    /// <param name="note">One line under the list, for what the row has no room for.</param>
    public Drop(string title, IReadOnlyList<(int Value, string Name)> choices, int now, string shown, Action<int> chosen, string? note = null)
    {
        (MinHeight, Padding, Tag, CornerRadius, VerticalContentAlignment) = (40, new(14, 0), Ui.Nav, new(6), VerticalAlignment.Center);
        var down = Ui.Icon("Down", 15);
        down.VerticalAlignment = VerticalAlignment.Center;
        Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { _shown, down } };
        Avalonia.Automation.AutomationProperties.SetName(this, title);
        Set(now, shown);
        Click += (_, _) => Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<PanelView>(this)?.OpenMenu(this, choices, _now, note, value =>
        {
            Set(value, choices.First(c => c.Value == value).Name);
            chosen(value);
        });
    }

    public void Set(int now, string shown) => (_now, _shown.Text) = (now, shown);
}
