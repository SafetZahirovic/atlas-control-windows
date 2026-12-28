using AtlasControl.Core;
using AtlasControl.Windows;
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
    public static readonly string[] Tabs = ["Power", "Screen", "Graphics", "Overlay", "Lights", "Controls", "System"];
    public const double PanelWidth = 480;
    private static readonly TimeSpan Slide = TimeSpan.FromMilliseconds(250);

    private readonly IMachine _machine;
    private readonly Border _scrim, _panel;
    private readonly TranslateTransform _move = new(PanelWidth + 40, 0);
    private readonly ScrollViewer _scroll = new() { Padding = new(14, 12), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private const double TabWidth = 66, TabFadeLeftWidth = 32, TabFadeRightWidth = 58;
    private readonly StackPanel _nav = new() { Orientation = Orientation.Horizontal };
    private readonly ScrollViewer _navScroll;
    private readonly Border _navFadeLeft, _navFadeRight;
    private string[] _visible = [];
    private bool _reloadTab;
    // Shows where the controller is. It lies on the page itself, so it scrolls along.
    private readonly Border _frame = new() { BorderBrush = Brushes.White, BorderThickness = new(2.5), CornerRadius = new(9), IsHitTestVisible = false, IsVisible = false };
    private readonly Border _modalFrame = new() { BorderBrush = Brushes.White, BorderThickness = new(2.5), CornerRadius = new(9), IsHitTestVisible = false, IsVisible = false };
    private readonly Canvas _above = new() { IsHitTestVisible = false };
    private readonly Panel _page = new();
    // The list of a drop-down. It covers the page, so a touch beside it closes it.
    private readonly Panel _menu = new() { Background = Brushes.Transparent, IsVisible = false };
    private readonly Panel _modalHost = new() { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Background = Brush.Parse("#99000000"), IsVisible = false };
    private readonly Canvas _modalAbove = new() { IsHitTestVisible = false };
    private Control? _modalReturn;
    private Button? _menuOf;
    private bool _touch;
    private readonly TextBlock _status = Ui.Text("", 14, Ui.Dim), _backHint = Ui.Text("Close", 13, Ui.Dim);
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private Action? _refresh, _goBack;
    private bool _discordRemoving;
    /// <summary>Makes the rest dark again, after the brightness was changed.</summary>
    private readonly DispatcherTimer _dark = new() { Interval = TimeSpan.FromSeconds(1.5) };

    public string Tab { get; private set; } = "Power";
    public bool HasPage => _goBack is not null;

    internal event Action<AppRequest>? AppAsked;
    internal OptionalApps Apps { get; }
    public event Action? CloseAsked, ExitAsked, KeyboardAsked, SaveAsked;
    public event Action? OverlayChanged, TabShown;
    public event Action<bool>? FrameRightAsked, DesktopModeAsked, OnlyAtlasControlAsked, FanControlAsked, AcerAsked, LimiterAsked, DriverAsked;
    public bool DesktopModeOn { get; set; }

    public PanelView(IMachine machine)
    {
        _machine = machine;
        Apps = new(Host, () => CloseAsked?.Invoke(), request => AppAsked?.Invoke(request));
        _scrim = new Border { Background = Brush.Parse("#8C000000"), Opacity = 0, Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = Slide }] };
        _scrim.PointerPressed += (_, e) => { e.Handled = true; CloseAsked?.Invoke(); };
        _move.Transitions = [new DoubleTransition { Property = TranslateTransform.XProperty, Duration = Slide, Easing = new CubicEaseOut() }];
        _navScroll = new ScrollViewer
        {
            Content = _nav, Focusable = false,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        _navFadeLeft = NavFade(false);
        _navFadeRight = NavFade(true);
        _navScroll.ScrollChanged += (_, _) => UpdateNavFades();
        _navScroll.SizeChanged += (_, _) => UpdateNavFades();
        _navScroll.AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            var max = Math.Max(0, _navScroll.Extent.Width - _navScroll.Viewport.Width);
            if (max <= 0) return;
            var delta = e.Delta.X != 0 ? e.Delta.X : e.Delta.Y;
            if (delta == 0) return;
            _navScroll.Offset = new Vector(Math.Clamp(_navScroll.Offset.X - delta * 56, 0, max), 0);
            UpdateNavFades();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);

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

        BuildTabs();

        var footer = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Margin = new(18, 9) };
        foreach (var (keys, what) in new (string[], TextBlock)[] { (["LB", "RB"], Ui.Text("Tabs", 13, Ui.Dim)), (["A"], Ui.Text("Select", 13, Ui.Dim)), (["B"], _backHint), (["Y"], Ui.Text("App settings", 13, Ui.Dim)) })
        {
            foreach (var k in keys) footer.Children.Add(new Border { BorderBrush = Ui.Dim, BorderThickness = new(1.4), CornerRadius = new(11), MinWidth = 22, Height = 22, Padding = new(6, 0), Child = new TextBlock { Text = k, FontSize = 11.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
            what.VerticalAlignment = VerticalAlignment.Center;
            what.Margin = new(0, 0, 9, 0);
            footer.Children.Add(what);
        }

        var body = new Grid { RowDefinitions = new("Auto,Auto,*,Auto") };
        var navGrid = new Grid { Margin = new(8, 0), Children = { _navScroll, _navFadeLeft, _navFadeRight } };
        var navLine = new Border { BorderBrush = Ui.Line, BorderThickness = new(0, 0, 0, 1), Child = navGrid };
        var footLine = new Border { BorderBrush = Ui.Line, BorderThickness = new(0, 1, 0, 0), Child = footer };
        Grid.SetRow(navLine, 1);
        Grid.SetRow(_scroll, 2);
        Grid.SetRow(footLine, 3);
        body.Children.AddRange([header, navLine, _scroll, footLine]);
        _panel = new Border { Width = PanelWidth, HorizontalAlignment = HorizontalAlignment.Right, Background = Ui.Back, BorderBrush = Ui.Line, BorderThickness = new(1, 0, 0, 0), RenderTransform = _move, Child = body };
        Content = new Panel { Children = { _scrim, _panel, _modalHost } };
        _timer.Tick += (_, _) => Tick();
        _dark.Tick += (_, _) => { _dark.Stop(); if (_timer.IsEnabled && Tab != "Overlay") _scrim.Opacity = 1; };
        _above.Children.Add(_frame);
        _scroll.Content = _page;
        _page.LayoutUpdated += (_, _) => PlaceFrame();
        _page.AddHandler(GotFocusEvent, (_, _) => PlaceFrame(), RoutingStrategies.Bubble, true);
        _modalHost.LayoutUpdated += (_, _) => PlaceFrame();
        _modalHost.AddHandler(GotFocusEvent, (_, _) => PlaceFrame(), RoutingStrategies.Bubble, true);
        AddHandler(PointerPressedEvent, (_, _) => { _touch = true; PlaceFrame(); }, RoutingStrategies.Tunnel, true);
        AddHandler(KeyDownEvent, (_, _) => { _touch = false; PlaceFrame(); }, RoutingStrategies.Tunnel, true);
        _menu.PointerPressed += (_, e) => { if (e.Source == _menu) CloseMenu(); };
        Show(_visible[0]);
    }

    private void BuildTabs()
    {
        var settings = _machine.PowerSettings;
        _visible = [.. Tabs.Except(settings.HiddenTabs).Where(t => t != "System"),
            .. settings.DiscordEnabled ? new[] { "Discord" } : [],
            .. settings.SteamInstallEnabled ? new[] { "Steam" } : [],
            .. !settings.HiddenTabs.Contains("System") ? new[] { "System" } : []];
        if (_visible.Length == 0) _visible = [.. Tabs];
        if (!_visible.Contains(Tab)) Tab = _visible[0];
        _nav.Children.Clear();
        foreach (var name in _visible)
        {
            var button = new Button
            {
                Classes = { "tab" }, Focusable = false, Width = TabWidth,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Content = new StackPanel { Spacing = 3, Children = { Ui.Icon(name),
                    new TextBlock { Text = name, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center } } }
            };
            button.Classes.Set("on", name == Tab);
            button.Click += (_, _) => Show(name);
            _nav.Children.Add(button);
        }
        RevealTab(Array.IndexOf(_visible, Tab));
        Dispatcher.UIThread.Post(UpdateNavFades, DispatcherPriority.Loaded);
    }

    private static Border NavFade(bool right)
    {
        var clear = Color.FromArgb(0, 0x1C, 0x1F, 0x27);
        var solid = Color.FromArgb(255, 0x1C, 0x1F, 0x27);
        return new Border
        {
            Width = right ? TabFadeRightWidth : TabFadeLeftWidth,
            HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Stretch, IsHitTestVisible = false, IsVisible = false,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops = { new(right ? clear : solid, 0), new(right ? solid : clear, right ? 0.9 : 0.25), new(right ? solid : clear, 1) }
            }
        };
    }

    private void UpdateNavFades()
    {
        var max = Math.Max(0, _navScroll.Extent.Width - _navScroll.Viewport.Width);
        _navFadeLeft.IsVisible = _navScroll.Offset.X > 0.5;
        _navFadeRight.IsVisible = max > 0.5 && _navScroll.Offset.X < max - 0.5;
    }

    private void RevealTab(int index)
    {
        if (index < 0 || index >= _visible.Length) return;
        var viewport = _navScroll.Viewport.Width > 0 ? _navScroll.Viewport.Width : PanelWidth - 16;
        var max = Math.Max(0, _visible.Length * TabWidth - viewport);
        var left = index * TabWidth;
        var right = left + TabWidth;
        var offset = _navScroll.Offset.X;
        var after = index < _visible.Length - 1 ? TabFadeRightWidth : 0;
        if (right + after > offset + viewport) offset = right + after - viewport;
        if (left - (index > 0 ? TabFadeLeftWidth : 0) < offset) offset = left - (index > 0 ? TabFadeLeftWidth : 0);
        offset = Math.Clamp(offset, 0, max);
        if (Math.Abs(_navScroll.Offset.X - offset) > 0.5) _navScroll.Offset = new Vector(offset, 0);
        UpdateNavFades();
    }

    internal ScrollViewer TabScroll => _navScroll;
    internal bool TabFadeLeft => _navFadeLeft.IsVisible;
    internal bool TabFadeRight => _navFadeRight.IsVisible;

    private static Button HeaderButton(string icon, Action click, bool nav = false)
    {
        var b = new Button { Content = Ui.Icon(icon), Width = 44, Height = 40, Background = Brushes.Transparent, Focusable = nav, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        if (nav) { b.Tag = Ui.Nav; b.Classes.Add("pageback"); }
        Avalonia.Automation.AutomationProperties.SetName(b, icon == "Settings" ? "App settings" : icon);
        b.Click += (_, _) => click();
        return b;
    }

    public void SlideIn()
    {
        if (_reloadTab) Show(Tab);
        Tick();
        _timer.Start();
        _scrim.Opacity = Tab == "Overlay" ? 0 : 1;
        _move.X = 0;
        Dispatcher.UIThread.Post(FocusFirst, DispatcherPriority.Loaded);
    }

    public Task SlideOut()
    {
        _timer.Stop();
        CloseModal(false);
        if (Apps.HasAccountPage)
        {
            _reloadTab = true;
            _refresh = null;
            SetPage(null, new Border());
        }
        CloseMenu(false);
        _scrim.Opacity = 0;
        _move.X = PanelWidth + 40;
        return Task.Delay(Slide + TimeSpan.FromMilliseconds(30));
    }

    public void Show(string tab)
    {
        CloseModal(false);
        _reloadTab = false;
        if (!_visible.Contains(tab)) tab = _visible[0];
        if (tab != Tab) Log.Add($"Tab: {tab}");
        Tab = tab;
        for (var i = 0; i < _visible.Length; i++) _nav.Children[i].Classes.Set("on", _visible[i] == tab);
        RevealTab(Array.IndexOf(_visible, tab));
        _refresh = null;
        if (tab == "Discord") Apps.Discord();
        else if (tab == "Steam") Apps.Steam();
        else SetPage(null, tab switch
        {
            "Power" => PowerTab(),
            "Screen" => ScreenPage(),
            "Controls" => ControlsTab(),
            "System" => WindowsPage(),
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
        CloseModal(false);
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
        if (_modalHost.IsVisible && (pressed & (Pad.Y | Pad.LB | Pad.RB)) != 0) return;
        if (pressed.HasFlag(Pad.Y)) { ShowAppSettings(); return; }
        if ((pressed & (Pad.LB | Pad.RB)) != 0)
        {
            var i = Array.IndexOf(_visible, Tab) + (pressed.HasFlag(Pad.RB) ? 1 : -1);
            Show(_visible[(i + _visible.Length) % _visible.Length]);
            return;
        }
        var items = Items();
        var now = items.FindIndex(c => c.IsFocused);
        var point = now >= 0 ? items[now] as CurvePoint : null;
        if (pressed.HasFlag(Pad.A)) { if (point is not null) point.Hold(!point.Held); else if (now >= 0) Activate(items[now]); return; }
        foreach (var d in new[] { Pad.Up, Pad.Down, Pad.Left, Pad.Right })
        {
            if (!pressed.HasFlag(d)) continue;
            if (d is Pad.Left or Pad.Right && now >= 0 && items[now] is Slider slider)
            {
                slider.Value += d == Pad.Left ? -slider.SmallChange : slider.SmallChange;
                return;
            }
            if (point is not null)
            {
                if (point.Held) { if (d is Pad.Up or Pad.Down) point.Step(d == Pad.Up ? 1 : -1); return; }
                if (d is Pad.Left or Pad.Right) { if (point.Next(d == Pad.Left ? -1 : 1) is { } beside) Focus(beside); return; }
                // Up and down leave the curve.
                items.RemoveAll(point.Beside);
                now = items.IndexOf(point);
            }
            // The curve is as wide as the card, so nothing beside its point is skipped.
            var next = Moves.Next(items.Select(c => c == point ? BoxOf(point) with { X = BoxOf(point.Curve).X, Width = point.Curve.Bounds.Width } : BoxOf(c)).ToList(), now, d);
            if (next >= 0) Focus(items[next]);
            // Nothing further up or down: scroll, so text at the end can be read too.
            if (next == now && !_menu.IsVisible && !_modalHost.IsVisible && d is Pad.Up or Pad.Down) _scroll.Offset += new Vector(0, d == Pad.Up ? -80 : 80);
            return;
        }
    }

    public void Back()
    {
        if (_modalHost.IsVisible) { CloseModal(); return; }
        if (_menu.IsVisible) CloseMenu();
        else if (Items().OfType<CurvePoint>().FirstOrDefault(p => p.Held) is { } held) held.Hold(false);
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
            b.Classes.Add("flat");
            Avalonia.Automation.AutomationProperties.SetName(b, $"{Avalonia.Automation.AutomationProperties.GetName(of)} {name}");
            if (value == now || first is null) first = b;
            list.Children.Add(b);
        }
        if (note is not null) { var n = Ui.Text(note, 13, Ui.Dim); n.Margin = new(14, 6, 14, 8); list.Children.Add(n); }
        var width = Math.Max(of.Bounds.Width, 230);
        var box = new Border { Width = width, Background = Brush.Parse("#2E323C"), BorderBrush = Brush.Parse("#30FFFFFF"), BorderThickness = new(1), CornerRadius = new(8), Padding = new(5), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, BoxShadow = BoxShadows.Parse("0 8 28 0 #80000000"), Child = list };
        // On the page first, because only there it gets its styles.
        _menu.Children.Clear();
        _menu.Children.Add(box);
        (_menuOf, _menu.IsVisible) = (of, true);
        box.Measure(new(width, double.PositiveInfinity));
        // Under the button, or as far up as it needs to be seen whole.
        var (top, bottom) = (_scroll.Offset.Y + 4, _scroll.Offset.Y + _scroll.Bounds.Height - _scroll.Padding.Top - _scroll.Padding.Bottom - 4);
        box.Margin = new(0, Math.Max(top, Math.Min(at.Y + of.Bounds.Height + 6, bottom - box.DesiredSize.Height)), _page.Bounds.Width - at.X - of.Bounds.Width, 0);
        Dispatcher.UIThread.Post(() => { if (_menu.IsVisible) first?.Focus(NavigationMethod.Directional); }, DispatcherPriority.Loaded);
    }

    internal Panel ModalLayer => _modalHost;

    internal void OpenModal(Control content, Control? returnFocus = null)
    {
        _scroll.Offset = default;
        _modalReturn = returnFocus;
        _modalHost.Children.Clear();
        _modalAbove.Children.Clear();
        _modalFrame.IsVisible = false;
        _modalAbove.Children.Add(_modalFrame);
        var card = new Border
        {
            Width = 420, MaxHeight = 560, Margin = new Thickness(24, 0, 24, 24), Padding = new Thickness(14), CornerRadius = new CornerRadius(12),
            Background = Brush.Parse("#22252D"), BorderBrush = Ui.Line, BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center,
            Child = content
        };
        var layout = new Grid { RowDefinitions = new("1*,9*"), Children = { card } };
        Grid.SetRow(card, 1);
        _modalHost.Children.Add(layout);
        _modalHost.Children.Add(_modalAbove);
        _modalHost.IsVisible = true;
        Dispatcher.UIThread.Post(FocusFirst, DispatcherPriority.Loaded);
    }

    internal void CloseModal(bool returnFocus = true)
    {
        if (!_modalHost.IsVisible) return;
        _modalHost.IsVisible = false;
        _modalHost.Children.Clear();
        _modalAbove.Children.Clear();
        _modalFrame.IsVisible = false;
        PlaceFrame();
        var previous = _modalReturn;
        _modalReturn = null;
        if (returnFocus && previous is not null)
            Dispatcher.UIThread.Post(() => { if (previous.IsEffectivelyVisible) previous.Focus(NavigationMethod.Directional); }, DispatcherPriority.Loaded);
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
        var modal = _modalHost.IsVisible;
        var scope = modal ? (Visual)_modalHost : _page;
        var canvas = modal ? _modalAbove : _above;
        var frame = modal ? _modalFrame : _frame;
        if (modal) _frame.IsVisible = false; else _modalFrame.IsVisible = false;
        var item = _touch ? null : scope.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.IsFocused && Equals(c.Tag, Ui.Nav));
        frame.IsVisible = item is not null;
        if (item?.TranslatePoint(default, canvas) is not { } at) return;
        var (w, h) = (item.Bounds.Width + 6, item.Bounds.Height + 6);
        // On a slider and on the fan curve, a ring around the dot
        Control? dot = item is Slider ? item.GetVisualDescendants().OfType<Thumb>().FirstOrDefault() : item as CurvePoint;
        if (dot?.TranslatePoint(new(dot.Bounds.Width / 2, dot.Bounds.Height / 2), canvas) is { } middle) (w, h, at) = (30, 30, new(middle.X - 12, middle.Y - 12));
        frame.CornerRadius = new(dot is null ? 9 : 15);
        // Only when something moved, because this also runs after every layout.
        if (frame.Width == w && frame.Height == h && Canvas.GetLeft(frame) == at.X - 3 && Canvas.GetTop(frame) == at.Y - 3) return;
        (frame.Width, frame.Height) = (w, h);
        Canvas.SetLeft(frame, at.X - 3);
        Canvas.SetTop(frame, at.Y - 3);
    }

    /// <summary>Where the frame is, for the tests.</summary>
    internal Rect? Frame => _frame.IsVisible ? _frame.Bounds : null;

    private void Activate(Control c)
    {
        if (c is ToggleButton t) t.IsChecked = t.IsChecked != true;
        else if (c is Button b) b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        else if (c is TextBox text)
        {
            text.Focus(NavigationMethod.Directional);
            _machine.ToggleKeyboard();
        }
    }

    private List<Control> Items() => (_modalHost.IsVisible ? (Visual)_modalHost : _menu.IsVisible ? (Visual)_menu : _scroll).GetVisualDescendants().OfType<Control>().Where(c => Equals(c.Tag, Ui.Nav) && c.IsEffectivelyVisible && c.IsEffectivelyEnabled).ToList();

    private Box BoxOf(Control c)
    {
        var surface = _modalHost.IsVisible ? (Visual)_modalHost : _scroll;
        var p = c.TranslatePoint(default, surface) ?? default;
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
        // The page's back arrow stays reachable, but content gets the first focus.
        var content = items.Where(c => !c.Classes.Contains("pageback")).ToList();
        var pool = content.Count > 0 ? content : items;
        // What is chosen now in the first group, else the first
        if (pool.Count > 0) (pool.FirstOrDefault(c => c.Classes.Contains("accent") && c.Parent == pool[0].Parent) ?? pool[0]).Focus(NavigationMethod.Directional);
        else _scroll.Focus();
    }

    // ---- Tabs -----------------------------------------------------------

    internal void TickNow() => Tick();

    private void Tick()
    {
        var v = _machine.Live();
        _status.Text = $"{(v.BatteryPercent is { } p ? $"{p} %   " : "")}{DateTime.Now:HH:mm}";
        _live = v;
        // A page that is drawn again would take the open list away.
        if (!_menu.IsVisible) _refresh?.Invoke();
    }

    private LiveValues? _live;

    private static Border Stats(TextBlock[] big, string[] names)
    {
        var grid = new UniformGrid { Rows = 1, Margin = new(-8, 0) };
        for (var i = 0; i < names.Length; i++)
        {
            big[i].HorizontalAlignment = HorizontalAlignment.Center;
            var n = Ui.Text(names[i], 12.5, Ui.Dim);
            n.HorizontalAlignment = HorizontalAlignment.Center;
            grid.Children.Add(new StackPanel { Margin = new(0, 9), Children = { big[i], n } });
        }
        return Ui.CardOf(grid);
    }

    private static TextBlock[] Big(int count) => [.. Enumerable.Range(0, count).Select(_ => Ui.Text("–", 17, bold: true))];

    private Control PowerTab()
    {
        if (_machine.Info.IsAtlas8) { _refresh = null; return Ui.Stack(PowerCards()); }
        var big = Big(4);
        _refresh = () =>
        {
            if (_live is not { } v) return;
            big[0].Text = v.BatteryPercent is { } p ? $"{p} %" : "–";
            big[1].Text = v.BatteryWatts is { } w ? $"{(v.Charging ? "+" : "")}{w:0.0} W" : "–";
            big[2].Text = v.CpuPercent is { } c ? $"{c:0} %" : "–";
            big[3].Text = $"{v.MemoryUsedGB:0.0} GB";
        };
        _refresh();
        return Ui.Stack(Ui.Head("Right now"), Stats(big, ["Battery", "Battery power", "CPU", "Memory"]), Ui.Note("This isn't an Atlas 8, so the power modes and fans can't be used here."));
    }

    private PowerValues? _power;
    private bool _asking;

    private Control[] PowerCards()
    {
        var saved = _machine.PowerSettings;
        TextBlock wrong = Ui.Note(""), other = Ui.Note("");
        var big = Big(5);
        wrong.Foreground = Ui.Warn;
        wrong.IsVisible = false;
        (PowerChoice Choice, string Name, string Watts)[] modes =
        [
            (PowerChoice.UltraQuiet, "Ultra quiet", "12 W"), (PowerChoice.Quiet, "Quiet", "15 W"), (PowerChoice.Balanced, "Balanced", "20 W"),
            (PowerChoice.Performance, "Performance", "25 W"), (PowerChoice.Turbo, "Turbo", "30 to 40 W"), (PowerChoice.Custom, "Custom", "Your own")
        ];
        var (choice, steady, brief) = (saved.Active, saved.Steady, saved.Short);
        int? charge = null;
        bool filling = false, first = true;
        // Moving a slider becomes one change, half a second after the last step.
        var limitsLater = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        var pick = new UniformGrid { Rows = 2, Columns = 3, ColumnSpacing = 6, RowSpacing = 6 };
        var p1 = Ui.Slide("Steady limit (P1)", PowerPlan.Lowest, PowerPlan.Highest, 1);
        var p2 = Ui.Slide("Short bursts (P2)", PowerPlan.Lowest, PowerPlan.HighestShort, 1);
        p1.Sub.IsVisible = p2.Sub.IsVisible = false;
        var own = Ui.CardOf(p1.Row, p2.Row);
        var dlRow = Ui.Row("Download mode", "While a game downloads: 8 W, splash, then screen darkens — still downloading", Ui.Switch(saved.DownloadModeEnabled, on =>
        {
            saved.DownloadModeEnabled = on;
            AtlasControl.Settings.Save(saved);
        }));
        var dlSub = Ui.SubOf(dlRow);
        var dlLeave = Ui.Button("Leave Download Mode", () => DownloadModeService.Current?.LeaveNow());
        dlLeave.HorizontalAlignment = HorizontalAlignment.Stretch;
        var dlLeaveBox = new Border { Margin = new(0, 8, 0, 10), Child = dlLeave, IsVisible = false };
        // The same steps as in the Linux version. 100 is no limit.
        Drop stop = null!;
        Grid battery = null!;
        stop = new Drop("Battery charge limit", [.. Enumerable.Range(0, (PowerCommand.NoLimit - PowerCommand.LowestLimit) / 5 + 1).Select(i => PowerCommand.LowestLimit + i * 5).Select(p => (p, Limit(p)))], 0, "–", percent =>
        {
            charge = percent;
            Change(() => _machine.SetCharge(percent), () => { _power = _power is { } p ? p with { ChargeLimit = percent } : null; if (charge == percent) charge = null; });
        });
        battery = Ui.Row("Battery charge limit", "", stop);

        foreach (var m in modes)
        {
            pick.Children.Add(Ui.Tile(m.Name, m.Watts, () => Choose(m.Choice)));
        }
        p1.Slider.ValueChanged += (_, e) => { var v = (int)e.NewValue; if (!filling) Own(v, brief == steady ? v : Math.Max(v, brief)); };
        p2.Slider.ValueChanged += (_, e) => { if (!filling) Own(steady, Math.Max((int)e.NewValue, steady)); };
        limitsLater.Tick += (_, _) => { limitsLater.Stop(); Choose(PowerChoice.Custom); };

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
            if (_changes == 0 && !limitsLater.IsEnabled) (choice, steady, brief) = (saved.Active, saved.Steady, saved.Short);
            filling = true;
            for (var i = 0; i < modes.Length; i++) { pick.Children[i].Classes.Set("accent", choice == modes[i].Choice); pick.Children[i].IsEnabled = p?.Mode is not null; }
            other.IsVisible = choice == PowerChoice.None && p?.Mode is not null;
            other.Text = $"Now the device's own {p?.Mode}, {p?.SteadyWatts} W.";
            own.IsVisible = choice == PowerChoice.Custom;
            (p1.Slider.Value, p2.Slider.Value) = (steady, brief);
            (p1.Value.Text, p2.Value.Text) = ($"{steady} W", $"{brief} W");
            big[0].Text = _live?.ChipWatts is { } u ? $"{u:0.0} W" : "–";
            big[1].Text = _live?.BatteryWatts is { } w ? $"{(_live.Charging ? "+" : "")}{w:0.0} W" : "–";
            big[2].Text = p?.CpuTemperature is { } t ? $"{t} °C" : "–";
            big[3].Text = Rpm(p?.LeftFan);
            big[4].Text = Rpm(p?.RightFan);
            var limit = charge ?? p?.ChargeLimit;
            stop.IsEnabled = limit is not null;
            stop.Set(limit ?? 0, limit is { } l ? Limit(l) : "–");
            Ui.SubOf(battery).Text = limit < PowerCommand.NoLimit ? $"Starts again below {limit - 5} %" : "Charges to 100 %";
            try
            {
                var active = saved.DownloadModeEnabled ? DownloadMonitor.Snapshot() : [];
                if (active.Count > 0)
                {
                    var first = active[0];
                    dlSub.Text = $"Active — {first.Name}{(first.Percent is { } pct ? $" · {pct:0}%" : "")}. Keeping the Atlas awake.";
                    dlLeaveBox.IsVisible = DownloadModeService.Current?.Engaged == true;
                }
                else
                {
                    dlSub.Text = "While a game downloads: 8 W, splash, then screen darkens — still downloading";
                    dlLeaveBox.IsVisible = false;
                }
            }
            catch (Exception)
            {
                dlLeaveBox.IsVisible = false;
            }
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
            .. FanCards(),
            .. Boost(why => { wrong.Text = $"Not changed: {why}"; wrong.IsVisible = why is not null; }),
            Ui.Head("Right now"), Stats(big, ["CPU and GPU", "Battery", "CPU", "Left RPM", "Right RPM"]),
            Ui.CardOf(battery, dlRow, dlLeaveBox)
        ];
        static string Limit(int percent) => percent == PowerCommand.NoLimit ? "No limit" : $"{percent} %";
        static string Rpm(int? rpm) => rpm switch { null => "–", 0 => "Off", _ => $"{rpm:#,0}" };
        static void Restart(DispatcherTimer t) { t.Stop(); t.Start(); }
    }

    private Control[] Boost(Action<string?> say)
    {
        if (_machine.CpuBoost is not { } on) return [];
        return
        [
            Ui.Head("CPU boost"),
            Ui.Segment("CPU boost", [(1, "On"), (0, "Off")], on ? 1 : 0, async to => say(await Task.Run(() => _machine.SetCpuBoost(to == 1))), true),
            Ui.Note("Off keeps the CPU below about 1.8 GHz: cooler, but many games run slower.")
        ];
    }

    private int _changes;

    private Control[] FanCards()
    {
        if (_machine.FanControl is not { } ready) return [];
        if (!ready) return
        [
            Ui.CardOf(Ui.GoRow("Fans", "The device decides. Own speeds need a setup", () =>
            {
                _refresh = null;
                SetPage(() => Show("Power"), Ui.Stack(PageHead("Own fan speeds", "The same choices as in Linux"),
                    Ui.CardOf(Ui.Row("Fan control", "Windows asks for administrator rights", Ui.Button("Turn on", () => FanControlAsked?.Invoke(true)))),
                    Ui.Note("Adds a small Windows service. It runs only while you use own speeds, and changes nothing but the speed of the two fans. At 95 °C they always run at full speed. If the app closes or stops working, the device takes over again.")));
            }))
        ];
        var old = _machine.FanControlIsOld;
        var saved = _machine.PowerSettings;
        var (choice, points) = (saved.Fans, FanCurve.Clean(saved.FanPoints));
        var wrong = Ui.Note("");
        wrong.Foreground = Ui.Warn;
        (FanChoice Choice, string Name)[] choices = [(FanChoice.Automatic, "Automatic"), (FanChoice.Quiet, "Quiet"), (FanChoice.Balance, "Balance (fastest)"), (FanChoice.Own, "Your own curve")];
        Drop pick = null!;
        Grid row = null!;
        // Moving a point becomes one change, half a second after the last step.
        var later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        const string Always = "At 95 °C the fans always run at full speed.";
        var about = Ui.Text(Always, 13, Ui.Dim);
        about.Margin = new(0, 6, 0, 10);
        CurveView curve = null!;
        StackPanel own = null!;
        curve = new CurveView((i, v) =>
        {
            // The curve never falls: a point takes the ones after it up with it, and the ones before it down.
            var to = FanCurve.Clean([.. points.Select((p, j) => j < i ? Math.Min(p, v) : j > i ? Math.Max(p, v) : v)]);
            if (to.SequenceEqual(points)) return;
            points = to;
            later.Stop();
            later.Start();
            Fill();
        }, text => about.Text = text ?? Always);
        var reset = Ui.Row("Reset the curve", "Back to the speeds it starts with", Ui.Button("Reset", () => { points = [.. FanCurve.Default]; Choose(FanChoice.Own); }));
        own = new StackPanel { Children = { curve, about, reset } };
        pick = new Drop("Fans", [.. choices.Select(c => ((int)c.Choice, c.Name))], 0, "", c => Choose((FanChoice)c), "Automatic is quiet in every power mode, except Turbo: that uses Balance.");
        row = Ui.Row("Fans", "", pick);
        later.Tick += (_, _) => { later.Stop(); Choose(FanChoice.Own); };
        void Choose(FanChoice wanted)
        {
            later.Stop();
            choice = wanted;
            _machine.SetFans(wanted, points);
            Fill();
        }

        void Fill()
        {
            pick.Set((int)choice, choices.First(c => c.Choice == choice).Name);
            own.IsVisible = choice == FanChoice.Own;
            curve.Set(points);
            var s = _machine.Fans;
            // Without a power mode from here, automatic means the device itself.
            var device = FanCurve.Points(choice, points, saved.Active) is null;
            Ui.SubOf(row).Text = device ? "The device decides" : old ? "Needs the update first" : s is { Holding: true } h ? $"{h.Percent} % at {h.Degrees} °C{(h.Slowing ? ", slowing down" : "")}" : s?.Problem is null or FanProblem.None ? "Starting" : "The device decides";
            var why = device ? null : s?.Problem switch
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
            wrong.IsVisible = why is not null;
            wrong.Text = why;
        }
        Fill();
        var others = _refresh;
        _refresh = () => { others?.Invoke(); Fill(); };
        var fans = new StackPanel { Children = { row, own } };
        return
        [
            Ui.CardOf(old ? [Ui.Row("Update for fan control", "Windows asks for administrator rights", Ui.Button("Update", () => FanControlAsked?.Invoke(true))), fans] : [fans]), wrong
        ];
    }

    private Control ScreenPage()
    {
        _refresh = null;
        return new ScreenTab(_machine, () => Show("Graphics"), () => { _scrim.Opacity = 0; _dark.Stop(); _dark.Start(); }).Page;
    }

    private Control ControlsTab()
    {
        // Only this part changes when the game is found, so the frame stays where it is.
        var gameRow = new StackPanel { Spacing = 8 };
        (GameBehind?, bool)? shown = null;
        void Update()
        {
            var now = (Game: _machine.Game, On: _machine.PowerSettings.PauseGames);
            if (shown == now) return;
            shown = now;
            var focused = gameRow.GetVisualDescendants().OfType<ToggleSwitch>().Any(t => t.IsFocused);
            gameRow.Children.Clear();
            gameRow.IsVisible = now.On;
            if (!now.On) return;
            if (now.Game is { } game)
            {
                var use = Ui.Switch(!game.LeftOut, on => _machine.SetLeftOut(game.Name, !on));
                gameRow.Children.Add(Ui.CardOf([game.Never is { } never ? Ui.Row(game.Name, $"Never paused. {never}")
                    : Ui.Row($"Pause {game.Name}", game.Paused ? "Paused now" : game.LeftOut ? "Keeps running" : "Not paused now", use)]));
                if (focused) Dispatcher.UIThread.Post(() => use.Focus(NavigationMethod.Directional), DispatcherPriority.Loaded);
            }
            gameRow.Children.Add(Ui.Note("If a game crashes after a pause, turn this off. A long pause can disconnect you from online games."));
        }
        _refresh = Update;
        Update();
        var acer = _machine.Acer;
        return Ui.Stack([
            Ui.CardOf(
                Ui.Row("Desktop mode", "The controller as mouse. Also M1 + M2", Ui.Switch(DesktopModeOn, on => DesktopModeAsked?.Invoke(on))),
                Ui.Row("Keyboard", "Also M1 + RB", Ui.Button("Open", () => KeyboardAsked?.Invoke()))),
            Ui.Head("Controller"),
            Ui.CardOf(
                Ui.GoRow("Buttons", "Works as another button or a keyboard key", () => PadPage().Buttons()),
                Ui.GoRow("M1 and M2", "Shortcuts and keyboard keys", () => PadPage().Shortcuts()),
                Ui.GoRow("Vibration", "The strength of both motors", () => PadPage().Vibration()),
                Ui.GoRow("Sticks and triggers", "Dead zones, and how far to push", () => PadPage().Sticks())),
            Ui.Head("Games"),
            Ui.CardOf(Ui.Row("Pause the game while this is open", "So it doesn't react to your buttons", Ui.Switch(_machine.PowerSettings.PauseGames, on => { _machine.SetPauseGames(on); Update(); }))),
            gameRow,
            .. acer == AcerState.NotInstalled ? new Control[0] : [Ui.CardOf(Ui.GoRow("PredatorSense", acer switch { AcerState.On => "On", AcerState.PartlyOff => "Some of it came back", _ => "Turned off" }, ShowAcer))]]);
    }

    private void ShowAcer()
    {
        _refresh = null;
        var acer = _machine.Acer;
        SetPage(() => Show("Controls"), Ui.Stack(PageHead("PredatorSense", "Atlas Control can replace it"),
            Ui.CardOf([
                acer == AcerState.PartlyOff
                    ? Ui.Row("Some of it came back", "Most likely an update. Windows asks for administrator rights", Ui.Button("Turn off", () => AcerAsked?.Invoke(false)))
                    : Ui.Row("Use Atlas Control without it", "Windows asks for administrator rights", Ui.Switch(acer == AcerState.Off, on => AcerAsked?.Invoke(!on))),
                .. acer == AcerState.On && _machine.OnlyAtlasControl is { } only
                    ? new Control[] { Ui.Row("Predator button opens only Atlas Control", "PredatorSense stays closed, but keeps running", Ui.Switch(only, on => OnlyAtlasControlAsked?.Invoke(on))) } : [],
                .. acer == AcerState.PartlyOff ? new Control[] { Ui.Row("Bring all of it back", null, Ui.Button("Turn on", () => AcerAsked?.Invoke(true))) } : []]),
            Ui.Note(acer == AcerState.On
                ? "Turns off PredatorSense and its five services. Nothing is removed, and the switch brings it all back. Atlas Control then sets up M1 and M2, opens Game Bar with the left button, and starts with Windows."
                : "Turn it on again to look for BIOS updates.")));
    }

    private Control Graphics()
    {
        var tab = new GraphicsTab(_machine, on => LimiterAsked?.Invoke(on), page => SetPage(() => Show("Graphics"), page), PageHead, Driver, ShowOptiScaler);
        _refresh = tab.Refresh;
        return tab.Page;
    }

    internal void ShowOptiScaler()
    {
        var page = new OptiScalerPage(_machine, PageHead("OptiScaler", "Another upscaler for games with DLSS, FSR or XeSS"));
        SetPage(() => Show("Graphics"), page.Page);
        _refresh = page.Refresh;
    }

    internal void Driver()
    {
        var page = new DriverPage(_machine, noPoint => DriverAsked?.Invoke(noPoint), () =>
        {
            CloseAsked?.Invoke();
            try { _machine.OpenDriverPage(); } catch (Exception e) { Log.Add($"Could not open Intel's page: {e.Message}"); }
        }, PageHead("Graphics driver", "From Intel's own page"));
        SetPage(() => Show("Graphics"), page.Page);
        _refresh = page.Refresh;
    }

    private Control Overlay()
    {
        var game = _machine.Game?.Name;
        // The game is found a moment after the panel opens.
        _refresh = () => { if (_machine.Game?.Name != game) Show("Overlay"); };
        return OverlayTab.Build(_machine, () => OverlayChanged?.Invoke(), on => FrameRightAsked?.Invoke(on), () => Show("Overlay"));
    }

    private PadPages? _pad;
    private PadPages PadPage()
    {
        _refresh = null;
        return _pad ??= new(_machine, SetPage, PageHead, () => Show("Controls"));
    }

    private WindowsTab.Panel ForWindows => new(page => { _refresh = null; SetPage(() => Show("System"), page); }, PageHead, Settings, ShowServices, ShowBluetooth,
        () => KeyboardAsked?.Invoke(), () => DesktopModeOn, on => DesktopModeAsked?.Invoke(on), (doing, change, done) => ChangeAsked?.Invoke(doing, change, done), () => Show("System"), Host);

    /// <summary>What the pages for Windows' own settings need.</summary>
    private PageHost Host => new(_machine, (back, page, refresh) => { SetPage(back, page); _refresh = refresh; }, PageHead, (doing, change, done) => ChangeAsked?.Invoke(doing, change, done))
    {
        HeadWith = PageHeadWith, ShowModal = (content, returnFocus) => OpenModal(content, returnFocus), CloseModal = () => CloseModal()
    };

    private Control WindowsPage()
    {
        var tab = new WindowsTab(_machine, ForWindows);
        _refresh = tab.Refresh;
        return tab.Page;
    }

    private void ShowBluetooth()
    {
        var tab = new WindowsTab(_machine, ForWindows, true);
        SetPage(() => Show("System"), tab.Page);
        _refresh = tab.Refresh;
    }

    /// <summary>A change that needs the panel out of the way: what is being done, the change itself, and what to say when it worked.</summary>
    public event Action<string, Func<string?>, string>? ChangeAsked;

    private Button Settings(string title, string? sub, string page)
    {
        var b = Ui.GoRow(title, sub, () =>
        {
            CloseAsked?.Invoke();
            try { _machine.OpenSettings(page); } catch (Exception e) { Log.Add($"Could not open {title}: {e.Message}"); }
        });
        Avalonia.Automation.AutomationProperties.SetName(b, title);
        return b;
    }

    private async void ShowServices()
    {
        _refresh = null;
        void ToWindows() => Show("System");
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
        var pick = Ui.Segment("Risk", Enum.GetValues<Risk>().Select(r => ((int)r, RiskName(r))), (int)risk, r => ServicesPage(rows, (Risk)r), true);
        var off = rows.Count(r => r.On == false);
        Control[] back = off == 0 ? [] : [Ui.CardOf(Ui.Row($"Turned off here: {off}", null, Ui.Button("Turn all back on", () => ChangeAsked?.Invoke("", () => _machine.SetService(null, true), "All services are on again"))))];
        var shown = rows.Where(r => r.Risk == risk).OrderByDescending(r => r.Running).ThenByDescending(r => r.MemoryMB ?? -1).Select(ServiceCard);
        SetPage(() => Show("System"), Ui.Stack(
            [PageHead("Windows services", "Windows asks for administrator rights"), pick, .. back, Ui.Note(risk switch
            {
                Risk.Low => "Low risk: safe to turn off, if you don't use the feature.",
                Risk.Medium => "Medium risk: depends on what you use.",
                Risk.High => "High risk: these always stay on.",
                _ => "We have not looked at these. Leave them as they are."
            }), Ui.CardOf(shown), Ui.Note("Don’t expect more FPS from turning these off. Some changes count after a restart. Impact is our estimate, memory is measured.")]));
    }

    private static string RiskName(Risk r) => r == Risk.NotJudged ? "Others" : r.ToString();

    private Control ServiceCard(ServiceRow r)
    {
        var use = r.On == false ? "Turned off" : !r.Running ? "Not running" : r.MemoryMB is not { } mb ? "Memory unknown" : r.SharedWith > 0 ? $"{mb:0.#} MB, shared with {r.SharedWith}" : $"{mb:0.#} MB";
        var facts = Ui.Text(r.Impact.Length > 0 ? $"{use}  ·  Impact: {r.Impact.ToLowerInvariant()}" : use, 12.5, r.Running ? Ui.Accent : Ui.Dim);
        var s = new StackPanel { Margin = new(0, 8), Children = { Ui.Text(r.Name), Ui.Text(r.Risk is Risk.Low or Risk.Medium ? $"You lose: {r.Note}" : r.Note, 13, Ui.Dim), facts } };
        if (r.On is { } on)
        {
            var use2 = Ui.Switch(on, to => ChangeAsked?.Invoke("", () => _machine.SetService(r.Id, to), $"{r.Name} is {(to ? "on" : "off")}"));
            Avalonia.Automation.AutomationProperties.SetName(use2, r.Name);
            use2.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(use2, 1);
            return new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 12, Children = { s, use2 } };
        }
        return new Border { Focusable = true, Tag = Ui.Nav, Classes = { "item" }, Margin = new(-14, 0), Padding = new(14, 0), CornerRadius = new(8), Background = Brushes.Transparent, Child = s };
    }

    private Control PageHead(string title, string sub)
    {
        var back = HeaderButton("Back", Back, nav: true);
        return new StackPanel { Orientation = Orientation.Horizontal, Margin = new(-8, -4, 0, 0), Spacing = 4, Children = { back, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Text(title, 17, bold: true), Ui.Text(sub, 13, Ui.Dim) } } } };
    }

    private Control PageHeadWith(string title, string sub, Control right)
    {
        var back = HeaderButton("Back", Back, nav: true);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Text(title, 17, bold: true), Ui.Text(sub, 13, Ui.Dim) } };
        right.VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 4, Margin = new(-8, -4, 0, 0), Children = { back, text, right } };
        Grid.SetColumn(text, 1);
        Grid.SetColumn(right, 2);
        return grid;
    }

    public void ShowAppSettings()
    {
        _refresh = null;
        var info = _machine.Info;
        var saved = Ui.Note("");
        saved.IsVisible = false;
        SetPage(() => Show(Tab), Ui.Stack(PageHead("App settings", "Opens with the button at the top, or Y"),
            Ui.Head("Test report"),
            Ui.CardOf(Ui.Row("Save what happened", "A text file in Documents. The app also keeps its own list. Nothing is sent", Ui.Button("Save", () => { SaveAsked?.Invoke(); saved.Text = LastSaved ?? "Could not save"; saved.IsVisible = true; }, true))),
            saved,
            Ui.Head("This app"),
            Ui.CardOf(Ui.Row($"Version {typeof(PanelView).Assembly.GetName().Version?.ToString(3)}", "Changes only what you ask for"),
                Ui.Row("Start with Windows", "Quietly, without opening the panel", Ui.Switch(_machine.StartsWithWindows, on => _machine.StartsWithWindows = on)),
                Ui.Row("Close the app completely", "The buttons and the power mode then go back to before", Ui.Button("Exit", () => ExitAsked?.Invoke()))),
            Ui.CardOf(Ui.GoRow("Back to stock", "Undoes what this app changed", ShowStock)),
            Ui.CardOf(Ui.GoRow("Tabs", "Show or hide tabs, including Discord and Steam", () => ShowTabs())),
            Ui.Head("This device"),
            Ui.CardOf([Ui.Row(info.Model.Length > 0 ? info.Model : "Unknown model", info.IsAtlas8 ? $"Predator Atlas 8, BIOS {info.Bios}" : "Not an Atlas 8. The Atlas buttons will not work here"), Ui.Row("Windows", info.Windows),
                .. _machine.FanControl == true ? new Control[] { Ui.Row("Fan control", "Removes its service. The device decides again", Ui.Button("Remove", () => FanControlAsked?.Invoke(false))) } : [],
                Ui.GoRow("What the buttons send", "For finding problems", ShowSent)]),
            Ui.Note("Unofficial. Not made or approved by Acer.")));
    }

    private void ShowTabs(string? notice = null)
    {
        var settings = _machine.PowerSettings;
        var toggles = new Dictionary<string, ToggleSwitch>();
        void Limit()
        {
            foreach (var (name, toggle) in toggles)
                toggle.IsEnabled = _visible.Length > 1 || name != Tab;
        }
        void Change(string name, bool on)
        {
            if (name == "Discord" && on)
            {
                if (_discordRemoving) { ShowTabs("Removing Vesktop…"); return; }
                if (!DiscordClient.Shared.Installed)
                {
                    AskDiscordInstall();
                    return;
                }
                settings.DiscordEnabled = true;
            }
            else if (name == "Discord")
            {
                if (!settings.DiscordEnabled && !DiscordClient.Shared.Installed) { ShowTabs(); return; }
                settings.DiscordEnabled = false;
                Apps.ResetDiscordInstallApproval();
                _machine.SaveOptionalApps();
                BuildTabs();
                RemoveDiscord();
                return;
            }
            else if (name == "Steam") settings.SteamInstallEnabled = on;
            else settings.HiddenTabs = [.. Tabs.Where(t => t == name ? !on : !_visible.Contains(t))];
            BuildTabs();
            Limit();
            _machine.SaveOptionalApps();
        }
        Control Row(string name, string? hint = null)
        {
            var toggle = Ui.Switch(_visible.Contains(name), on => Change(name, on));
            toggles.Add(name, toggle);
            Avalonia.Automation.AutomationProperties.SetName(toggle, name);
            return Ui.Row(name, hint, toggle);
        }
        var parts = new List<Control>
        {
            PageHead("Tabs", "LB and RB skip hidden tabs. Keep at least one."),
            Ui.Head("Optional apps"),
            Ui.CardOf(Row("Discord", "Servers and voice channels"), Row("Steam", "Browse local Steam games and install them")),
            Ui.Head("Device controls"), Ui.CardOf(Tabs.Select(t => Row(t)))
        };
        if (notice is not null) parts.Add(Ui.Note(notice));
        SetPage(ShowAppSettings, Ui.Stack(parts));
        Limit();
    }

    private void AskDiscordInstall()
    {
        var install = Ui.Button("Turn on Discord", () =>
        {
            var settings = _machine.PowerSettings;
            settings.DiscordEnabled = true;
            Apps.ApproveDiscordInstall();
            _machine.SaveOptionalApps();
            BuildTabs();
            ShowTabs("Discord is on. Install Vesktop from the Discord tab.");
        }, true);
        install.HorizontalAlignment = HorizontalAlignment.Stretch;
        Avalonia.Automation.AutomationProperties.SetName(install, "Turn on Discord");
        var cancel = Ui.Button("Cancel", () => ShowTabs());
        cancel.HorizontalAlignment = HorizontalAlignment.Stretch;
        Avalonia.Automation.AutomationProperties.SetName(cancel, "Cancel");
        SetPage(() => ShowTabs(), Ui.Stack(
            PageHead("Install Vesktop for Discord?", "Discord inside Atlas uses its own client"),
            Ui.CardOf(Ui.Row("Vesktop", "A separate Discord client, about 150 MB")),
            Ui.Note("Atlas will download and install Vesktop in its own folder when you set up Discord, and remove it again when you turn Discord off here. Nothing is installed unless you continue."),
            install, cancel));
    }

    private async void RemoveDiscord()
    {
        if (_discordRemoving) { ShowTabs("Removing Vesktop…"); return; }
        _discordRemoving = true;
        var page = Ui.Stack(
            new StackPanel { Margin = new(0, 4, 0, 0), Children = { Ui.Text("Discord", 17, bold: true), Ui.Text("Removing Vesktop…", 13, Ui.Dim) } },
            Ui.Note("Atlas is removing Vesktop and its sign-in data from the computer."));
        SetPage(() => { }, page);
        var shown = _page.Children[0];
        string? wrong = null;
        try { await Task.Run(() => DiscordClient.Shared.Uninstall()); }
        catch (Exception e)
        {
            wrong = e is AppProblem problem ? problem.Message : "Close Vesktop and try again.";
            Log.Add("Discord uninstall: " + e.Message);
        }
        finally { _discordRemoving = false; }
        if (_page.Children[0] == shown)
            ShowTabs(wrong is null ? "Discord is off. Vesktop was removed." : "Vesktop could not be removed. " + wrong);
    }

    private void ShowStock()
    {
        _refresh = null;
        SetPage(ShowAppSettings, Ui.Stack(PageHead("Back to stock", "As if this app was never here"),
            Ui.CardOf(Ui.Row("Put everything back?", "Windows asks once for administrator rights. Then the app closes", Ui.Button("Put back", () => StockAsked?.Invoke()))),
            Ui.Note("Goes back: power mode, fans, CPU boost, lights, buttons, picture, VRR, hibernation, Windows services and PredatorSense."),
            Ui.Note("Stays as it is: the battery charge limit, brightness, resolution, the settings in Intel's driver, RTSS, which you can remove in Windows, and OptiScaler in your games, which you can remove on its page.")));
    }

    public event Action? StockAsked;

    private void ShowSent()
    {
        var log = Ui.Text("", 12.5, Ui.Dim);
        log.FontFamily = new("Cascadia Mono, Consolas, Menlo, monospace");
        log.MinHeight = 400;
        log.Margin = new(0, 10);
        void Update() => log.Text = string.Join("\n", Log.Last(20));
        SetPage(ShowAppSettings, Ui.Stack(PageHead("What the buttons send", "The newest is at the bottom"), Ui.CardOf(log)));
        _refresh = Update;
        Update();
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
