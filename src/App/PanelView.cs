using AtlasControl.Core;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AtlasControl;

/// <summary>The dark layer and the panel that slides in from the right.</summary>
public sealed class PanelView : UserControl
{
    public static readonly string[] Tabs = ["Power", "Screen", "Graphics", "Overlay", "Lights", "Controls", "Windows"];
    public const double PanelWidth = 480;
    private static readonly TimeSpan Slide = TimeSpan.FromMilliseconds(250);

    private readonly IMachine _machine;
    private readonly Border _scrim, _panel;
    private readonly TranslateTransform _move = new(PanelWidth + 40, 0);
    private readonly ScrollViewer _scroll = new() { Padding = new(14, 12), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly List<Button> _tabButtons = [];
    // Shows where the controller is. It lies on the page itself, so it scrolls along.
    private readonly Border _frame = new() { BorderBrush = Brushes.White, BorderThickness = new(2.5), CornerRadius = new(9), IsHitTestVisible = false, IsVisible = false };
    private readonly Canvas _above = new() { IsHitTestVisible = false };
    private readonly Panel _page = new();
    // The list of a drop-down. It covers the page, so a touch beside it closes it.
    private readonly Panel _menu = new() { Background = Brushes.Transparent, IsVisible = false };
    private Button? _menuOf;
    private bool _touch;
    private readonly TextBlock _status = Ui.Text("", 14, Ui.Dim), _backHint = Ui.Text("Close", 13, Ui.Dim);
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private Action? _refresh, _goBack;

    public string Tab { get; private set; } = "Power";
    public bool HasPage => _goBack is not null;

    public event Action? CloseAsked, ExitAsked, KeyboardAsked, SaveAsked;
    public event Action? OverlayChanged, TabShown;
    public event Action<bool>? FrameRightAsked, DesktopModeAsked, OnlyAtlasControlAsked, FanControlAsked, AcerAsked, LimiterAsked;
    public bool DesktopModeOn { get; set; }

    public PanelView(IMachine machine)
    {
        _machine = machine;
        _scrim = new Border { Background = Brush.Parse("#8C000000"), Opacity = 0, Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = Slide }] };
        _scrim.PointerPressed += (_, e) => { e.Handled = true; CloseAsked?.Invoke(); };
        _move.Transitions = [new DoubleTransition { Property = TranslateTransform.XProperty, Duration = Slide, Easing = new CubicEaseOut() }];

        var header = new DockPanel { Margin = new(20, 10, 10, 6) };
        var close = HeaderButton("Close", () => CloseAsked?.Invoke());
        var settings = HeaderButton("Settings", ShowAppSettings);
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(settings, Dock.Right);
        DockPanel.SetDock(_status, Dock.Right);
        _status.VerticalAlignment = VerticalAlignment.Center;
        _status.Margin = new(0, 0, 8, 0);
        var title = Ui.Text("Atlas Control", 18, bold: true);
        title.VerticalAlignment = VerticalAlignment.Center;
        header.Children.AddRange([close, settings, _status, title]);

        var nav = new UniformGrid { Rows = 1, Margin = new(8, 0) };
        foreach (var t in Tabs)
        {
            var b = new Button
            {
                Classes = { "tab" }, Focusable = false, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
                Content = new StackPanel { Spacing = 3, Children = { Ui.Icon(t), new TextBlock { Text = t, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center } } }
            };
            b.Click += (_, _) => Show(t);
            _tabButtons.Add(b);
            nav.Children.Add(b);
        }

        var footer = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Margin = new(18, 9) };
        foreach (var (keys, what) in new (string[], TextBlock)[] { (["LB", "RB"], Ui.Text("Tabs", 13, Ui.Dim)), (["A"], Ui.Text("Select", 13, Ui.Dim)), (["B"], _backHint), (["Y"], Ui.Text("App settings", 13, Ui.Dim)) })
        {
            foreach (var k in keys) footer.Children.Add(new Border { BorderBrush = Ui.Dim, BorderThickness = new(1.4), CornerRadius = new(11), MinWidth = 22, Height = 22, Padding = new(6, 0), Child = new TextBlock { Text = k, FontSize = 11.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
            what.VerticalAlignment = VerticalAlignment.Center;
            what.Margin = new(0, 0, 9, 0);
            footer.Children.Add(what);
        }

        var body = new Grid { RowDefinitions = new("Auto,Auto,*,Auto") };
        var navLine = new Border { BorderBrush = Ui.Line, BorderThickness = new(0, 0, 0, 1), Child = nav };
        var footLine = new Border { BorderBrush = Ui.Line, BorderThickness = new(0, 1, 0, 0), Child = footer };
        Grid.SetRow(navLine, 1);
        Grid.SetRow(_scroll, 2);
        Grid.SetRow(footLine, 3);
        body.Children.AddRange([header, navLine, _scroll, footLine]);
        _panel = new Border { Width = PanelWidth, HorizontalAlignment = HorizontalAlignment.Right, Background = Ui.Back, BorderBrush = Ui.Line, BorderThickness = new(1, 0, 0, 0), RenderTransform = _move, Child = body };
        Content = new Panel { Children = { _scrim, _panel } };
        _timer.Tick += (_, _) => Tick();
        _above.Children.Add(_frame);
        _scroll.Content = _page;
        _page.LayoutUpdated += (_, _) => PlaceFrame();
        _page.AddHandler(GotFocusEvent, (_, _) => PlaceFrame(), RoutingStrategies.Bubble, true);
        AddHandler(PointerPressedEvent, (_, _) => { _touch = true; PlaceFrame(); }, RoutingStrategies.Tunnel, true);
        AddHandler(KeyDownEvent, (_, _) => { _touch = false; PlaceFrame(); }, RoutingStrategies.Tunnel, true);
        _menu.PointerPressed += (_, e) => { if (e.Source == _menu) CloseMenu(); };
        Show("Power");
    }

    private static Button HeaderButton(string icon, Action click)
    {
        var b = new Button { Content = Ui.Icon(icon), Width = 44, Height = 40, Background = Brushes.Transparent, Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        Avalonia.Automation.AutomationProperties.SetName(b, icon == "Settings" ? "App settings" : icon);
        b.Click += (_, _) => click();
        return b;
    }

    public void SlideIn()
    {
        Tick();
        _timer.Start();
        _scrim.Opacity = Tab == "Overlay" ? 0 : 1;
        _move.X = 0;
        Dispatcher.UIThread.Post(FocusFirst, DispatcherPriority.Loaded);
    }

    public Task SlideOut()
    {
        _timer.Stop();
        CloseMenu(false);
        _scrim.Opacity = 0;
        _move.X = PanelWidth + 40;
        return Task.Delay(Slide + TimeSpan.FromMilliseconds(30));
    }

    public void Show(string tab)
    {
        Tab = tab;
        for (var i = 0; i < Tabs.Length; i++) _tabButtons[i].Classes.Set("on", Tabs[i] == tab);
        SetPage(null, tab switch
        {
            "Power" => PowerTab(),
            "Screen" => ScreenTab(),
            "Controls" => ControlsTab(),
            "Windows" => WindowsTab(),
            "Graphics" => Graphics(),
            "Overlay" => Overlay(),
            _ => LightsTab.Build(_machine)
        });
        // The overlay is to the left of the panel, and nobody can choose it in the dark.
        if (_timer.IsEnabled) _scrim.Opacity = tab == "Overlay" ? 0 : 1;
        TabShown?.Invoke();
    }

    private void SetPage(Action? back, Control content)
    {
        _goBack = back;
        _backHint.Text = back is null ? "Close" : "Back";
        _page.Children.Clear();
        CloseMenu(false);
        _page.Children.AddRange([content, _menu, _above]);
        _scroll.Offset = default;
        if (_timer.IsEnabled) Dispatcher.UIThread.Post(FocusFirst, DispatcherPriority.Loaded);
    }

    // ---- What a controller does -----------------------------------------

    public void Press(Pad pressed)
    {
        _touch = false;
        PlaceFrame();
        if (pressed.HasFlag(Pad.B)) { Back(); return; }
        if (pressed.HasFlag(Pad.Y)) { ShowAppSettings(); return; }
        if ((pressed & (Pad.LB | Pad.RB)) != 0)
        {
            var i = Array.IndexOf(Tabs, Tab) + (pressed.HasFlag(Pad.RB) ? 1 : -1);
            Show(Tabs[(i + Tabs.Length) % Tabs.Length]);
            return;
        }
        var items = Items();
        var now = items.FindIndex(c => c.IsFocused);
        if (pressed.HasFlag(Pad.A)) { if (now >= 0) Activate(items[now]); return; }
        foreach (var d in new[] { Pad.Up, Pad.Down, Pad.Left, Pad.Right })
        {
            if (!pressed.HasFlag(d)) continue;
            if (d is Pad.Left or Pad.Right && now >= 0 && items[now] is Slider slider)
            {
                slider.Value += d == Pad.Left ? -slider.SmallChange : slider.SmallChange;
                return;
            }
            var next = Moves.Next(items.Select(BoxOf).ToList(), now, d);
            if (next >= 0) Focus(items[next]);
            // Nothing further up or down: scroll, so text at the end can be read too.
            if (next == now && !_menu.IsVisible && d is Pad.Up or Pad.Down) _scroll.Offset += new Vector(0, d == Pad.Up ? -80 : 80);
            return;
        }
    }

    public void Back()
    {
        if (_menu.IsVisible) CloseMenu();
        else if (_goBack is { } back) back(); else CloseAsked?.Invoke();
    }

    internal void OpenMenu(Button of, IReadOnlyList<(int Value, string Name)> choices, int now, string? note, Action<int> chosen)
    {
        if (of.TranslatePoint(default, _page) is not { } at) return;
        var list = new StackPanel { Spacing = 2 };
        Button? first = null;
        foreach (var (value, name) in choices)
        {
            var b = Ui.Button(name, () => { CloseMenu(); chosen(value); }, value == now);
            (b.HorizontalAlignment, b.HorizontalContentAlignment) = (HorizontalAlignment.Stretch, HorizontalAlignment.Left);
            if (value != now) b.Background = Brushes.Transparent;
            Avalonia.Automation.AutomationProperties.SetName(b, $"{Avalonia.Automation.AutomationProperties.GetName(of)} {name}");
            if (value == now || first is null) first = b;
            list.Children.Add(b);
        }
        if (note is not null) { var n = Ui.Text(note, 13, Ui.Dim); n.Margin = new(14, 6, 14, 8); list.Children.Add(n); }
        var width = Math.Max(of.Bounds.Width, 230);
        var box = new Border { Width = width, Background = Brush.Parse("#2E323C"), BorderBrush = Brush.Parse("#30FFFFFF"), BorderThickness = new(1), CornerRadius = new(8), Padding = new(5), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, BoxShadow = BoxShadows.Parse("0 8 28 0 #80000000"), Child = list };
        box.Measure(new(width, double.PositiveInfinity));
        // Under the button, or as far up as it needs to be seen whole.
        var (top, bottom) = (_scroll.Offset.Y + 4, _scroll.Offset.Y + _scroll.Bounds.Height - _scroll.Padding.Top - _scroll.Padding.Bottom - 4);
        box.Margin = new(0, Math.Max(top, Math.Min(at.Y + of.Bounds.Height + 6, bottom - box.DesiredSize.Height)), _page.Bounds.Width - at.X - of.Bounds.Width, 0);
        _menu.Children.Clear();
        _menu.Children.Add(box);
        (_menuOf, _menu.IsVisible) = (of, true);
        Dispatcher.UIThread.Post(() => { if (_menu.IsVisible) first?.Focus(NavigationMethod.Directional); }, DispatcherPriority.Loaded);
    }

    private void CloseMenu(bool back = true)
    {
        if (!_menu.IsVisible) return;
        _menu.IsVisible = false;
        _menu.Children.Clear();
        if (back) _menuOf?.Focus(NavigationMethod.Directional);
        _menuOf = null;
    }

    private void PlaceFrame()
    {
        var item = _touch ? null : _page.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.IsFocused && Equals(c.Tag, Ui.Nav));
        _frame.IsVisible = item is not null;
        if (item?.TranslatePoint(default, _above) is not { } at) return;
        var (w, h) = (item.Bounds.Width + 6, item.Bounds.Height + 6);
        // Only when something moved, because this also runs after every layout.
        if (_frame.Width == w && _frame.Height == h && Canvas.GetLeft(_frame) == at.X - 3 && Canvas.GetTop(_frame) == at.Y - 3) return;
        (_frame.Width, _frame.Height) = (w, h);
        Canvas.SetLeft(_frame, at.X - 3);
        Canvas.SetTop(_frame, at.Y - 3);
    }

    /// <summary>Where the frame is, for the tests.</summary>
    internal Rect? Frame => _frame.IsVisible ? _frame.Bounds : null;

    private static void Activate(Control c)
    {
        if (c is ToggleButton t) t.IsChecked = t.IsChecked != true;
        else if (c is Button b) b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private List<Control> Items() => (_menu.IsVisible ? (Visual)_menu : _scroll).GetVisualDescendants().OfType<Control>().Where(c => Equals(c.Tag, Ui.Nav) && c.IsEffectivelyVisible && c.IsEffectivelyEnabled).ToList();

    private Box BoxOf(Control c)
    {
        var p = c.TranslatePoint(default, _scroll) ?? default;
        return new(p.X, p.Y, c.Bounds.Width, c.Bounds.Height);
    }

    private static void Focus(Control c)
    {
        c.Focus(NavigationMethod.Directional);
        c.BringIntoView();
    }

    private void FocusFirst()
    {
        var items = Items();
        // What is chosen now, else the first
        if (items.Count > 0) (items.FirstOrDefault(c => c.Classes.Contains("accent")) ?? items[0]).Focus(NavigationMethod.Directional);
        else _scroll.Focus();
    }

    // ---- Tabs -----------------------------------------------------------

    private void Tick()
    {
        var v = _machine.Live();
        _status.Text = $"{(v.BatteryPercent is { } p ? $"{p} %   " : "")}{DateTime.Now:HH:mm}";
        _live = v;
        // A page that is drawn again would take the open list away.
        if (!_menu.IsVisible) _refresh?.Invoke();
    }

    private LiveValues? _live;

    private Control PowerTab()
    {
        TextBlock[] big = [.. Enumerable.Range(0, 4).Select(_ => Ui.Text("–", 17, bold: true))];
        string[] names = ["Battery", "Battery power", "CPU", "Memory"];
        var grid = new UniformGrid { Rows = 1 };
        for (var i = 0; i < 4; i++)
        {
            big[i].HorizontalAlignment = HorizontalAlignment.Center;
            var n = Ui.Text(names[i], 12.5, Ui.Dim);
            n.HorizontalAlignment = HorizontalAlignment.Center;
            grid.Children.Add(new StackPanel { Margin = new(0, 9), Children = { big[i], n } });
        }
        _refresh = () =>
        {
            if (_live is not { } v) return;
            big[0].Text = v.BatteryPercent is { } p ? $"{p} %" : "–";
            big[1].Text = v.BatteryWatts is { } w ? $"{(v.Charging ? "+" : "")}{w:0.0} W" : "–";
            big[2].Text = v.CpuPercent is { } c ? $"{c:0} %" : "–";
            big[3].Text = $"{v.MemoryUsedGB:0.0} GB";
        };
        _refresh();
        var info = _machine.Info;
        return Ui.Stack([Ui.Head("Right now"), Ui.CardOf(grid), .. info.IsAtlas8 ? PowerCards() : [],
            Ui.Head("This device"),
            Ui.CardOf(Ui.Row(info.Model.Length > 0 ? info.Model : "Unknown model", info.IsAtlas8 ? $"Predator Atlas 8, BIOS {info.Bios}" : "Not an Atlas 8. The Atlas buttons will not work here"), Ui.Row("Windows", info.Windows))]);
    }

    private PowerValues? _power;
    private bool _asking;

    private Control[] PowerCards()
    {
        var saved = _machine.PowerSettings;
        TextBlock uses = Value(), watts = Value(), fans = Value(), heat = Value(), wrong = Ui.Note(""), other = Ui.Note("");
        wrong.Foreground = Ui.Warn;
        wrong.IsVisible = false;
        (PowerChoice Choice, string Name, string Watts)[] modes =
        [
            (PowerChoice.UltraQuiet, "Ultra quiet", "12 W"), (PowerChoice.Quiet, "Quiet", "15 W"), (PowerChoice.Balanced, "Balanced", "20 W"),
            (PowerChoice.Performance, "Performance", "25 W"), (PowerChoice.Turbo, "Turbo", "30 W, charging 40"), (PowerChoice.Custom, "Custom", "Your own")
        ];
        var (choice, steady, brief) = (saved.Choice, saved.Steady, saved.Short);
        int? charge = null;
        bool filling = false, first = true;
        // Moving a slider becomes one change, half a second after the last step.
        DispatcherTimer limitsLater = Later(), chargeLater = Later();
        var pick = new UniformGrid { Rows = 2, Columns = 3, ColumnSpacing = 6, RowSpacing = 6 };
        var p1 = Ui.Slide("Steady limit", PowerPlan.Lowest, PowerPlan.Highest, 1);
        var p2 = Ui.Slide("Short bursts", PowerPlan.Lowest, PowerPlan.HighestShort, 1);
        p1.Sub.Text = "What it may use all the time";
        var own = Ui.CardOf(p1.Row, p2.Row);
        // The same steps as in the Linux version. 100 is no limit.
        var stop = Ui.Slide("Stop charging at", PowerCommand.LowestLimit, PowerCommand.NoLimit, 5);

        foreach (var m in modes)
        {
            var b = Ui.Button("", () => Choose(m.Choice));
            b.Content = new StackPanel { Children = { new TextBlock { Text = m.Name, HorizontalAlignment = HorizontalAlignment.Center }, new TextBlock { Text = m.Watts, FontSize = 12, Opacity = 0.8, HorizontalAlignment = HorizontalAlignment.Center } } };
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.Padding = new(2, 0);
            b.MinHeight = 52;
            pick.Children.Add(b);
        }
        p1.Slider.ValueChanged += (_, e) => { var v = (int)e.NewValue; if (!filling) Own(v, brief == steady ? v : Math.Max(v, brief)); };
        p2.Slider.ValueChanged += (_, e) => { if (!filling) Own(steady, Math.Max((int)e.NewValue, steady)); };
        stop.Slider.ValueChanged += (_, e) => { if (!filling) { charge = (int)e.NewValue; Fill(); Restart(chargeLater); } };
        limitsLater.Tick += (_, _) => { limitsLater.Stop(); Choose(PowerChoice.Custom); };
        chargeLater.Tick += (_, _) =>
        {
            chargeLater.Stop();
            if (charge is { } percent) Change(() => _machine.SetCharge(percent), () => { _power = _power is { } p ? p with { ChargeLimit = percent } : null; charge = null; });
        };

        void Own(int newSteady, int newShort) { (steady, brief) = (newSteady, newShort); Restart(limitsLater); Fill(); }

        void Choose(PowerChoice wanted)
        {
            limitsLater.Stop();
            choice = wanted;
            var (s1, s2) = (steady, brief);
            Change(() => _machine.Choose(wanted, s1, s2), null);
        }

        async void Change(Func<string?> change, Action? done)
        {
            _changes++;
            Fill();
            var why = await Task.Run(change);
            _changes--;
            done?.Invoke();
            wrong.Text = $"Not changed: {why}";
            wrong.IsVisible = why is not null;
            _refresh?.Invoke();
        }

        void Fill()
        {
            var p = _power;
            // While nothing is on its way, show what is really kept.
            if (_changes == 0 && !limitsLater.IsEnabled) (choice, steady, brief) = (saved.Choice, saved.Steady, saved.Short);
            filling = true;
            for (var i = 0; i < modes.Length; i++) { pick.Children[i].Classes.Set("accent", choice == modes[i].Choice); pick.Children[i].IsEnabled = p?.Mode is not null; }
            other.IsVisible = choice == PowerChoice.None && p?.Mode is not null;
            other.Text = $"Now the device's own {p?.Mode}, {p?.SteadyWatts} W.";
            own.IsVisible = choice == PowerChoice.Custom;
            (p1.Slider.Value, p2.Slider.Value) = (steady, brief);
            (p1.Value.Text, p2.Value.Text) = ($"{steady} W", $"{brief} W");
            p2.Sub.Text = brief == steady ? "Same as the steady limit" : "May go above the steady limit for a while";
            uses.Text = _live?.ChipWatts is { } u ? $"{u:0.0} W" : "–";
            watts.Text = p?.SteadyWatts is { } w ? w == p.ShortWatts ? $"{w} W" : $"{w} W, short {p.ShortWatts} W" : "–";
            fans.Text = $"{Rpm(p?.LeftFan)}  ·  {Rpm(p?.RightFan)}";
            heat.Text = p?.CpuTemperature is { } t ? $"{t} °C" : "–";
            var limit = charge ?? p?.ChargeLimit;
            stop.Slider.IsEnabled = limit is not null;
            stop.Slider.Value = limit ?? PowerCommand.NoLimit;
            stop.Value.Text = limit switch { null => "–", PowerCommand.NoLimit => "No limit", _ => $"{limit} %" };
            stop.Sub.Text = limit < PowerCommand.NoLimit ? $"Starts again below {limit - 5} %" : "Charges to 100 %";
            filling = false;
        }
        Fill();
        var others = _refresh;
        _refresh = async () =>
        {
            others?.Invoke();
            if (_asking || _changes > 0) return;
            _asking = true;
            PowerValues? read;
            try { read = await Task.Run(_machine.Power); }
            finally { _asking = false; }
            // An answer from before a change is old news.
            if (_changes > 0) return;
            _power = read;
            Fill();
            // Start on the mode that is on, so an early press of A changes nothing.
            if (first && read is not null && pick.Children.Any(c => c.IsFocused)) pick.Children.FirstOrDefault(c => c.Classes.Contains("accent"))?.Focus(NavigationMethod.Directional);
            first = false;
        };
        _refresh();
        return
        [
            Ui.Head("Power mode"), pick, own, wrong, other,
            Ui.CardOf(Ui.Row("CPU and graphics use now", null, uses), Ui.Row("They may use", null, watts), Ui.Row("Fans, left and right", null, fans), Ui.Row("CPU temperature", null, heat)),
            .. FanCards(),
            Ui.Head("Battery"),
            Ui.CardOf(stop.Row)
        ];
        static TextBlock Value() => Ui.Text("–", color: Ui.Dim);
        static string Rpm(int? rpm) => rpm switch { null => "–", 0 => "Off", _ => $"{rpm} RPM" };
        static void Restart(DispatcherTimer t) { t.Stop(); t.Start(); }
        static DispatcherTimer Later() => new() { Interval = TimeSpan.FromMilliseconds(500) };
    }

    private int _changes;

    private Control[] FanCards()
    {
        if (_machine.FanControl is not { } ready) return [];
        if (!ready) return
        [
            Ui.Head("Fans"),
            Ui.Note("Adds a small Windows service. It runs only while you use own speeds, and changes nothing but the speed of the two fans. At 95 °C they always run at full speed. If the app closes or stops working, the device takes over again."),
            Ui.CardOf(Ui.Row("Own fan speeds", "Now the device decides. Windows asks for administrator rights", Ui.Button("Turn on", () => FanControlAsked?.Invoke(true))))
        ];
        var saved = _machine.PowerSettings;
        var (choice, points, filling) = (saved.Fans, saved.FanPoints.ToArray(), false);
        TextBlock now = Ui.Note(""), wrong = Ui.Note("");
        wrong.Foreground = Ui.Warn;
        (FanChoice Choice, string Name)[] choices = [(FanChoice.Automatic, "Automatic"), (FanChoice.Quiet, "Quiet"), (FanChoice.Cool, "Cool"), (FanChoice.Own, "Own")];
        var pick = new UniformGrid { Rows = 1, ColumnSpacing = 6 };
        // Moving a slider becomes one change, half a second after the last step.
        var later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        var slides = FanCurve.Temperatures.Select((t, i) => Ui.Slide($"{(i == 0 ? "Up to" : "At")} {t} °C", FanCurve.Least[i], 100, 5)).ToArray();
        var own = Ui.CardOf(slides.Select(s => s.Row));
        foreach (var c in choices)
        {
            var b = Ui.Button(c.Name, () => Choose(c.Choice));
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.HorizontalContentAlignment = HorizontalAlignment.Center;
            b.Padding = new(2, 0);
            pick.Children.Add(b);
        }
        later.Tick += (_, _) => { later.Stop(); Choose(FanChoice.Own); };
        for (var at = 0; at < slides.Length; at++)
        {
            var i = at;
            slides[i].Sub.IsVisible = false;
            slides[i].Slider.ValueChanged += (_, e) =>
            {
                if (filling) return;
                // The curve never falls: a point takes the ones after it up with it, and the ones before it down.
                var v = (int)e.NewValue;
                points = FanCurve.Clean([.. points.Select((p, j) => j < i ? Math.Min(p, v) : j > i ? Math.Max(p, v) : v)]);
                later.Stop();
                later.Start();
                Fill();
            };
        }

        void Choose(FanChoice wanted)
        {
            later.Stop();
            choice = wanted;
            _machine.SetFans(wanted, points);
            Fill();
        }

        void Fill()
        {
            filling = true;
            for (var i = 0; i < choices.Length; i++) pick.Children[i].Classes.Set("accent", choice == choices[i].Choice);
            own.IsVisible = choice == FanChoice.Own;
            for (var i = 0; i < slides.Length; i++) { slides[i].Slider.Value = points[i]; slides[i].Value.Text = $"{points[i]} %"; }
            var s = _machine.Fans;
            now.Text = choice == FanChoice.Automatic ? "The device decides." : s is { Holding: true } h ? $"{h.Percent} % at {h.Degrees} °C. Full speed from 95 °C." : "Starting. Until then the device decides.";
            var why = choice == FanChoice.Automatic ? null : s?.Problem switch
            {
                FanProblem.OtherProgram => "Another program changed the fans, so they are left alone. Set them to automatic in PredatorSense, then choose again.",
                FanProblem.NoTemperature => "The temperature can't be read, so the device decides.",
                FanProblem.BothStoodStill => "The fans stood still although they should turn, so the device decides.",
                FanProblem.LeftStandsStill => "The left fan stands still. The right one runs faster.",
                FanProblem.RightStandsStill => "The right fan stands still. The left one runs faster.",
                FanProblem.NotThisDevice => "Not tested with this device or BIOS.",
                FanProblem.Failed => "The fans did not follow, so the device decides.",
                _ => null
            };
            now.IsVisible = why is null || s?.Holding == true;
            wrong.IsVisible = why is not null;
            wrong.Text = why;
            filling = false;
        }
        Fill();
        var others = _refresh;
        _refresh = () => { others?.Invoke(); Fill(); };
        var old = _machine.FanControlIsOld;
        return
        [
            Ui.Head("Fans"), pick, now, wrong, own,
            .. old ? new Control[] { Ui.CardOf(Ui.Row("Update for fan control", "Windows asks for administrator rights", Ui.Button("Update", () => FanControlAsked?.Invoke(true)))) } : [],
            Ui.CardOf(Ui.Row("Fan control", "Removes the service. The device decides again", Ui.Button("Remove", () => FanControlAsked?.Invoke(false))))
        ];
    }

    private Control ScreenTab()
    {
        _refresh = null;
        var s = _machine.Screen();
        return Ui.Stack(Ui.CardOf(
                Ui.Row("Resolution", null, Ui.Text(s is null ? "Unknown" : $"{s.Width} × {s.Height}", color: Ui.Dim)),
                Ui.Row("Refresh rate", null, Ui.Text(s is null ? "Unknown" : $"{s.Hz} Hz", color: Ui.Dim)),
                Ui.Row("Size of text and apps", null, Ui.Text(s is null ? "Unknown" : $"{s.ScalePercent} %", color: Ui.Dim))),
            Ui.CardOf(Settings("Screen settings", "Opens in Windows", "display"), Settings("Night light", "Opens in Windows", "nightlight"), Settings("HDR", "Opens in Windows", "display-hdr")));
    }

    private Control ControlsTab()
    {
        var log = Ui.Text("", 12.5, Ui.Dim);
        log.FontFamily = new("Cascadia Mono, Consolas, Menlo, monospace");
        log.MinHeight = 190;
        log.Margin = new(0, 10);
        // Only this part changes when the game is found, so the frame stays where it is.
        var gameRow = new StackPanel();
        (GameBehind?, bool)? shown = null;
        void Update()
        {
            log.Text = string.Join("\n", Log.Last(9));
            var now = (Game: _machine.Game, On: _machine.PowerSettings.PauseGames);
            if (shown == now) return;
            shown = now;
            var focused = gameRow.GetVisualDescendants().OfType<ToggleSwitch>().Any(t => t.IsFocused);
            gameRow.Children.Clear();
            if (now is not { Game: { } game, On: true }) return;
            var use = Ui.Switch(!game.LeftOut, on => _machine.SetLeftOut(game.Name, !on));
            gameRow.Children.Add(Ui.CardOf([game.Never is { } never ? Ui.Row(game.Name, $"Never paused. {never}")
                : Ui.Row($"Pause {game.Name}", game.Paused ? "Paused now" : game.LeftOut ? "Keeps running" : "Not paused now", use)]));
            if (focused) Dispatcher.UIThread.Post(() => use.Focus(NavigationMethod.Directional), DispatcherPriority.Loaded);
        }
        _refresh = Update;
        Update();
        Control[] games =
        [
            Ui.Head("Games"),
            Ui.CardOf([Ui.Row("Pause the game while this is open", "So it doesn't react to the buttons you press here", Ui.Switch(_machine.PowerSettings.PauseGames, _machine.SetPauseGames))]),
            gameRow,
            Ui.Note("Off unless you turn it on. Picture and sound stop until you close the panel. If a game crashes after a pause, turn it off. Leave out online games, because a long pause can disconnect you. Games with known anti-cheat are never paused.")
        ];
        var keys = Ui.Switch(false, _ => { });
        var keyNote = Ui.Note("");
        keyNote.Foreground = Ui.Warn;
        keyNote.IsVisible = false;
        keys.IsEnabled = false;
        ShowKeys(null);
        async void ShowKeys(bool? wanted)
        {
            var wrong = wanted is { } on ? await Task.Run(() => _machine.SetShortcuts(on)) : null;
            var now = await Task.Run(_machine.BackKeys);
            keys.IsCheckedChanged -= Changed;
            keys.IsChecked = now == BackKeyMode.Shortcuts;
            keys.IsEnabled = now is not null;
            keys.IsCheckedChanged += Changed;
            keyNote.Text = $"Not changed: {wrong}";
            keyNote.IsVisible = wrong is not null;
        }
        void Changed(object? sender, RoutedEventArgs e) => ShowKeys(keys.IsChecked == true);

        var acer = _machine.Acer;
        Control[] predator = acer == AcerState.NotInstalled ? [] :
        [
            Ui.Head("PredatorSense"),
            Ui.CardOf([
                acer == AcerState.PartlyOff
                    ? Ui.Row("Some of it came back", "Most likely an update. Windows asks for administrator rights", Ui.Button("Turn off", () => AcerAsked?.Invoke(false)))
                    : Ui.Row("Use Atlas Control without it", "Windows asks for administrator rights", Ui.Switch(acer == AcerState.Off, on => AcerAsked?.Invoke(!on))),
                .. acer == AcerState.On && _machine.OnlyAtlasControl is { } only
                    ? new Control[] { Ui.Row("Predator button opens only Atlas Control", "PredatorSense stays closed, but keeps running", Ui.Switch(only, on => OnlyAtlasControlAsked?.Invoke(on))) } : [],
                .. acer == AcerState.PartlyOff ? new Control[] { Ui.Row("Bring all of it back", null, Ui.Button("Turn on", () => AcerAsked?.Invoke(true))) } : []]),
            Ui.Note(acer == AcerState.On
                ? "Turns off PredatorSense and its five services. Nothing is removed, and the switch brings it all back. Atlas Control then sets up M1 and M2, and starts with Windows."
                : "Turn it on again to look for BIOS updates.")
        ];
        return Ui.Stack([Ui.Head("Desktop mode"),
            Ui.CardOf(
                Ui.Row("Controller as mouse", "Starts when you close this panel. M1 + M2 also turns it on or off", Ui.Switch(DesktopModeOn, on => DesktopModeAsked?.Invoke(on))),
                Ui.Row("Keyboard", "Also M1 + RB, or X in desktop mode", Ui.Button("Open", () => KeyboardAsked?.Invoke())),
                Ui.Row("M1 and M2 as shortcuts", "Games can't use them then", keys),
                Ui.GoRow("What M1 and M2 do", "Desktop mode, keyboard keys and more", () => PadPage().Shortcuts())), keyNote,
            Ui.Head("Controller"),
            Ui.CardOf(
                Ui.GoRow("Buttons", "Works as another button or a keyboard key", () => PadPage().Buttons()),
                Ui.GoRow("Vibration", "The strength of both motors", () => PadPage().Vibration()),
                Ui.GoRow("Sticks and triggers", "Dead zones, and how far to push", () => PadPage().Sticks())),
            Ui.Note("Right stick: pointer. Left stick: scroll. RT: click. LT: right click. A: Enter. B: Escape. Y: Start menu. LB and RB: change tab."),
            .. games, .. predator, Ui.Head("What the buttons send"), Ui.CardOf(log)]);
    }

    private Control Graphics()
    {
        var tab = new GraphicsTab(_machine, on => LimiterAsked?.Invoke(on), page => SetPage(() => Show("Graphics"), page), PageHead);
        _refresh = tab.Refresh;
        return tab.Page;
    }

    private Control Overlay()
    {
        _refresh = null;
        return OverlayTab.Build(_machine, () => OverlayChanged?.Invoke(), on => FrameRightAsked?.Invoke(on));
    }

    private PadPages? _pad;
    private PadPages PadPage()
    {
        _refresh = null;
        return _pad ??= new(_machine, SetPage, PageHead, () => Show("Controls"));
    }

    private Control WindowsTab()
    {
        _refresh = null;
        return Ui.Stack(
            Ui.CardOf(Settings("Wi-Fi", null, "network-wifi"), Settings("Bluetooth", null, "bluetooth"), Settings("Sound", null, "sound"), Settings("Flight mode", null, "network-airplanemode")),
            Ui.CardOf(Ui.GoRow("Windows services", "What runs, the risk and the memory", ShowServices)),
            Ui.CardOf(Settings("Power and sleep", null, "powersleep"), Settings("Startup apps", "Often use more memory than services", "startupapps"), Settings("Touch keyboard", "Choose the gamepad layout here", "personalization-touchkeyboard"), Settings("All Windows settings", null, "")),
            Ui.Note("These open in Windows for now. Later you can change the first ones here."));
    }

    private Button Settings(string title, string? sub, string page) => Ui.GoRow(title, sub, () =>
    {
        CloseAsked?.Invoke();
        try { _machine.OpenSettings(page); } catch (Exception e) { Log.Add($"Could not open {title}: {e.Message}"); }
    });

    private async void ShowServices()
    {
        _refresh = null;
        void ToWindows() => Show("Windows");
        SetPage(ToWindows, Ui.Stack(PageHead("Windows services", "Looking…")));
        var page = _page.Children[0];
        List<ServiceRow> rows;
        try { rows = await Task.Run(_machine.Services); }
        catch (Exception e)
        {
            Log.Add($"Services: {e.Message}");
            if (_page.Children[0] == page) SetPage(ToWindows, Ui.Stack(PageHead("Windows services", $"Could not read them: {e.Message}")));
            return;
        }
        Log.Add($"Services: {rows.Count} found, {rows.Count(r => r.Running)} running");
        // The user may have moved on while Windows was answering.
        if (_page.Children[0] == page) ServicesPage(rows, Risk.Low);
    }

    private void ServicesPage(List<ServiceRow> rows, Risk risk)
    {
        var pick = new UniformGrid { Rows = 1, ColumnSpacing = 6 };
        foreach (var r in Enum.GetValues<Risk>())
        {
            var b = Ui.Button(RiskName(r), () => ServicesPage(rows, r), r == risk);
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.Padding = new(4, 0);
            pick.Children.Add(b);
        }
        var shown = rows.Where(r => r.Risk == risk).OrderByDescending(r => r.Running).ThenByDescending(r => r.MemoryMB ?? -1).Select(ServiceCard);
        SetPage(() => Show("Windows"), Ui.Stack(
            [PageHead("Windows services", "Only a list. Nothing can be turned off in this build"), pick, Ui.Note(risk switch
            {
                Risk.Low => "Low risk: safe to turn off, if you don't use the feature.",
                Risk.Medium => "Medium risk: depends on what you use.",
                Risk.High => "High risk: keep these on.",
                _ => "We have not looked at these. Leave them as they are."
            }), Ui.CardOf(shown), Ui.Note("Don’t expect more FPS from turning these off. Impact is our estimate, memory is measured.")]));
    }

    private static string RiskName(Risk r) => r == Risk.NotJudged ? "Others" : r.ToString();

    private static Control ServiceCard(ServiceRow r)
    {
        var use = !r.Running ? "Not running" : r.MemoryMB is not { } mb ? "Memory unknown" : r.SharedWith > 0 ? $"{mb:0.#} MB, shared with {r.SharedWith}" : $"{mb:0.#} MB";
        var facts = Ui.Text(r.Impact.Length > 0 ? $"{use}  ·  Impact: {r.Impact.ToLowerInvariant()}" : use, 12.5, r.Running ? Ui.Accent : Ui.Dim);
        var s = new StackPanel { Margin = new(0, 8), Children = { Ui.Text(r.Name), Ui.Text(r.Risk is Risk.Low or Risk.Medium ? $"You lose: {r.Note}" : r.Note, 13, Ui.Dim), facts } };
        return new Border { Focusable = true, Tag = Ui.Nav, Classes = { "item" }, Margin = new(-14, 0), Padding = new(14, 0), CornerRadius = new(8), Background = Brushes.Transparent, Child = s };
    }

    private Control PageHead(string title, string sub)
    {
        var back = HeaderButton("Back", Back);
        return new StackPanel { Orientation = Orientation.Horizontal, Margin = new(-8, -4, 0, 0), Spacing = 4, Children = { back, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Text(title, 17, bold: true), Ui.Text(sub, 13, Ui.Dim) } } } };
    }

    public void ShowAppSettings()
    {
        _refresh = null;
        var tab = Tab;
        var saved = Ui.Note("");
        SetPage(() => Show(tab), Ui.Stack(PageHead("App settings", "Opens with the button at the top, or Y"),
            Ui.Head("Test report"),
            Ui.CardOf(Ui.Row("Save what happened", "A text file in Documents. The app also keeps its own list. Nothing is sent", Ui.Button("Save", () => { SaveAsked?.Invoke(); saved.Text = LastSaved ?? "Could not save"; }, true))),
            saved,
            Ui.Head("This app"),
            Ui.CardOf(Ui.Row($"Test build {typeof(PanelView).Assembly.GetName().Version?.ToString(3)}", "Changes only what you ask for"),
                Ui.Row("Start with Windows", "Quietly, without opening the panel", Ui.Switch(_machine.StartsWithWindows, on => _machine.StartsWithWindows = on)),
                Ui.Row("Close the app completely", "The buttons and the power mode then go back to before", Ui.Button("Exit", () => ExitAsked?.Invoke()))),
            Ui.Note("Unofficial. Not made or approved by Acer.")));
    }

    public string? LastSaved { get; set; }

    private Control NotYet(string title, string what)
    {
        _refresh = null;
        return Ui.Stack(NotYetCard(title, what));
    }

    private static Border NotYetCard(string title, string what) => new()
    {
        BorderBrush = Ui.Warn, BorderThickness = new(1), CornerRadius = new(8), Background = Brush.Parse("#1AFFD85E"), Padding = new(14, 11),
        Child = new StackPanel { Children = { Ui.Text($"{title}: not built yet", bold: true), Ui.Text(what, 13, Ui.Dim) } }
    };
}
