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
    private bool _touch;
    private readonly TextBlock _status = Ui.Text("", 14, Ui.Dim), _backHint = Ui.Text("Close", 13, Ui.Dim);
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private Action? _refresh, _goBack;

    public string Tab { get; private set; } = "Power";
    public bool HasPage => _goBack is not null;

    public event Action? CloseAsked, ExitAsked, KeyboardAsked, SaveAsked;
    public event Action<bool>? DesktopModeAsked, OnlyAtlasControlAsked;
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
        _scrim.Opacity = 1;
        _move.X = 0;
        Dispatcher.UIThread.Post(FocusFirst, DispatcherPriority.Loaded);
    }

    public Task SlideOut()
    {
        _timer.Stop();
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
            "Graphics" => NotYet("Intel graphics", "Frame rate limit, low latency, frame generation and image quality."),
            "Overlay" => NotYet("Performance overlay", "Four levels, like on SteamOS."),
            _ => NotYet("Lights", "Colours and effects for the rings and the back light.")
        });
    }

    private void SetPage(Action? back, Control content)
    {
        _goBack = back;
        _backHint.Text = back is null ? "Close" : "Back";
        _page.Children.Clear();
        _page.Children.AddRange([content, _above]);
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
            var next = Moves.Next(items.Select(BoxOf).ToList(), now, d);
            if (next >= 0) Focus(items[next]);
            // Nothing further up or down: scroll, so text at the end can be read too.
            if (next == now && d is Pad.Up or Pad.Down) _scroll.Offset += new Vector(0, d == Pad.Up ? -80 : 80);
            return;
        }
    }

    public void Back()
    {
        if (_goBack is { } back) back(); else CloseAsked?.Invoke();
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

    private List<Control> Items() => _scroll.GetVisualDescendants().OfType<Control>().Where(c => Equals(c.Tag, Ui.Nav) && c.IsEffectivelyVisible && c.IsEffectivelyEnabled).ToList();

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
        _refresh?.Invoke();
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
            Ui.CardOf(Ui.Row(info.Model.Length > 0 ? info.Model : "Unknown model", info.IsAtlas8 ? $"Predator Atlas 8, BIOS {info.Bios}" : "Not an Atlas 8. The Atlas buttons will not work here"), Ui.Row("Windows", info.Windows)),
            NotYetCard("Own watt limits and fan speeds", "The fans follow the power mode.")]);
    }

    private PowerValues? _power;
    private bool _asking;

    private Control[] PowerCards()
    {
        TextBlock watts = Value(), fans = Value(), heat = Value(), limit = Value(), wrong = Ui.Note("");
        wrong.Foreground = Ui.Warn;
        wrong.IsVisible = false;
        PowerMode[] modes = [PowerMode.Quiet, PowerMode.Balance, PowerMode.Turbo];
        int? wanted = null;
        ToggleSwitch on = null!;
        Grid step = null!;
        // Quick presses become one change, half a second after the last one.
        var later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        bool filling = false, first = true;

        var pick = new UniformGrid { Rows = 1, ColumnSpacing = 6 };
        foreach (var m in modes)
        {
            var b = Ui.Button(m.ToString(), () => Change(() => _machine.SetMode(m), p => p with { Mode = m }));
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            pick.Children.Add(b);
        }
        on = Ui.Switch(false, yes => { if (!filling) Limit(yes ? 80 : PowerCommand.NoLimit); });
        limit.MinWidth = 44;
        limit.TextAlignment = TextAlignment.Center;
        limit.VerticalAlignment = VerticalAlignment.Center;
        Button less = Ui.Button("−", () => Step(-5)), more = Ui.Button("+", () => Step(5));
        step = Ui.Row("Stop charging at", "Starts again 5 % lower", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { less, limit, more } });
        later.Tick += (_, _) =>
        {
            later.Stop();
            if (wanted is not { } percent) return;
            Change(() => _machine.SetCharge(percent), p => p with { ChargeLimit = percent });
            wanted = null;
        };

        void Step(int by)
        {
            if ((wanted ?? _power?.ChargeLimit) is { } now and < PowerCommand.NoLimit) Limit(Math.Clamp((now + by) / 5 * 5, PowerCommand.LowestLimit, PowerCommand.HighestLimit));
        }
        void Limit(int percent) { wanted = percent; Fill(); later.Stop(); later.Start(); }

        async void Change(Func<string?> change, Func<PowerValues, PowerValues> after)
        {
            // Show it at once. The next reading tells what the device really does.
            if (_power is { } p) _power = after(p);
            _changes++;
            Fill();
            var why = await Task.Run(change);
            _changes--;
            wrong.Text = $"Not changed: {why}";
            wrong.IsVisible = why is not null;
            _refresh?.Invoke();
        }

        void Fill()
        {
            var p = _power;
            filling = true;
            for (var i = 0; i < modes.Length; i++) { pick.Children[i].Classes.Set("accent", p?.Mode == modes[i]); pick.Children[i].IsEnabled = p?.Mode is not null; }
            watts.Text = p?.SteadyWatts is { } w ? $"{w} W, short {p.ShortWatts} W" : "–";
            fans.Text = $"{Rpm(p?.LeftFan)}  ·  {Rpm(p?.RightFan)}";
            heat.Text = p?.CpuTemperature is { } t ? $"{t} °C" : "–";
            var charge = wanted ?? p?.ChargeLimit;
            on.IsEnabled = charge is not null;
            on.IsChecked = charge < PowerCommand.NoLimit;
            step.IsEnabled = charge < PowerCommand.NoLimit;
            step.Opacity = step.IsEnabled ? 1 : 0.4;
            limit.Text = step.IsEnabled ? $"{charge} %" : "–";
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
            Ui.Head("Power mode"), pick, wrong,
            Ui.CardOf(Ui.Row("CPU may use", null, watts), Ui.Row("Fans, left and right", null, fans), Ui.Row("CPU temperature", null, heat)),
            Ui.Head("Battery"),
            Ui.CardOf(Ui.Row("Charge limit", "Spares the battery", on), step)
        ];
        static TextBlock Value() => Ui.Text("–", color: Ui.Dim);
        static string Rpm(int? rpm) => rpm switch { null => "–", 0 => "Off", _ => $"{rpm} RPM" };
    }

    private int _changes;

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
        void Update() => log.Text = string.Join("\n", Log.Last(9));
        _refresh = Update;
        Update();
        Control[] button = _machine.OnlyAtlasControl is not { } only ? [] :
        [
            Ui.Head("Predator button"),
            Ui.CardOf(Ui.Row("Opens only Atlas Control", "PredatorSense stays closed. Windows asks for administrator rights", Ui.Switch(only, on => OnlyAtlasControlAsked?.Invoke(on))))
        ];
        return Ui.Stack([Ui.Head("Desktop mode"),
            Ui.CardOf(
                Ui.Row("Controller as mouse", "Starts when you close this panel. M1 + M2 also turns it on or off", Ui.Switch(DesktopModeOn, on => DesktopModeAsked?.Invoke(on))),
                Ui.Row("Keyboard", "Also M1 + RB, or X in desktop mode", Ui.Button("Open", () => KeyboardAsked?.Invoke()))),
            Ui.Note("Right stick: pointer. Left stick: scroll. RT: click. LT: right click. A: Enter. B: Escape. Y: Start menu. LB and RB: change tab."),
            .. button, Ui.Head("What the buttons send"), Ui.CardOf(log),
            Ui.Note("M1 and M2 only show up here after you set the back buttons to system hotkeys in PredatorSense.")]);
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
            Ui.CardOf(Ui.Row("Save what happened", "A text file in Documents. Nothing is sent", Ui.Button("Save", () => { SaveAsked?.Invoke(); saved.Text = LastSaved ?? "Could not save"; }, true))),
            saved,
            Ui.Head("This app"),
            Ui.CardOf(Ui.Row($"Test build {typeof(PanelView).Assembly.GetName().Version?.ToString(3)}", "Changes only the power mode and the charge limit, when you ask"),
                Ui.Row("Close the app completely", "The buttons then work as before", Ui.Button("Exit", () => ExitAsked?.Invoke()))),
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
