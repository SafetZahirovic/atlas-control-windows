using AtlasControl.Core;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;

namespace AtlasControl;

/// <summary>Brightness, resolution, refresh rate and VRR. It shows what Windows and the driver say.</summary>
internal sealed class ScreenTab
{
    /// <summary>How long another screen has to show that it can do the new size.</summary>
    private const int Seconds = 15;
    private readonly IMachine _machine;
    private readonly Action _limit, _bright;
    private readonly Func<string, string?, string, Control> _settings;
    private readonly StackPanel _page = new() { Spacing = 8 };
    private readonly SemaphoreSlim _one = new(1, 1);
    private readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromSeconds(1) };
    private ScreenMode? _before, _tried;
    private TextBlock? _left;
    private string? _wrong, _want;
    private int _seconds, _light;
    private bool _lighting, _fresh = true;

    /// <param name="limit">Goes to the FPS limit.</param>
    /// <param name="bright">Asked while the brightness changes, so that nothing is darkened.</param>
    /// <param name="settings">A row that opens a page of Windows.</param>
    public ScreenTab(IMachine machine, Action limit, Action bright, Func<string, string?, string, Control> settings)
    {
        (_machine, _limit, _bright, _settings) = (machine, limit, bright, settings);
        _wait.Tick += (_, _) => { if (--_seconds <= 0) Undo(); else if (_left is not null) _left.Text = Left; };
        _ = Do(() => null);
    }

    public Control Page => _page;
    private string Left => $"Goes back in {_seconds} seconds";

    /// <summary>One change at a time, and then everything is read again.</summary>
    private async Task Do(Func<string?> change)
    {
        await _one.WaitAsync();
        try
        {
            var (wrong, now) = await Task.Run(() => (change(), _machine.ReadScreen()));
            _wrong = wrong;
            Show(now);
        }
        finally { _one.Release(); }
    }

    private void Change(ScreenMode mode, ScreenValues s)
    {
        if (mode == s.Now) return;
        if (s.BuiltIn || s.Now is not { } before) { _ = Do(() => _machine.SetScreen(mode, true)); return; }
        // A TV or monitor can stay black. Without an answer it goes back.
        _ = Do(() =>
        {
            var wrong = _machine.SetScreen(mode, false);
            Dispatcher.UIThread.Invoke(() =>
            {
                if (wrong is not null) return;
                (_before, _tried, _seconds, _want) = (_before ?? before, mode, Seconds, "Keep");
                _wait.Stop();
                _wait.Start();
            });
            return wrong;
        });
    }

    private void Keep() { _wait.Stop(); var m = _tried!; _before = _tried = null; _want = "Resolution"; _ = Do(() => _machine.SetScreen(m, true)); }
    private void Undo() { _wait.Stop(); var m = _before!; _before = _tried = null; _want = "Resolution"; _ = Do(() => _machine.SetScreen(m, false)); }

    /// <summary>The slider is faster than the screen, so only the last value counts.</summary>
    private async void Light(int percent)
    {
        _light = percent;
        _bright();
        if (_lighting) return;
        _lighting = true;
        for (var done = -1; done != _light;)
        {
            done = _light;
            var p = done;
            await Task.Run(() => _machine.SetBrightness(p));
        }
        _lighting = false;
    }

    private void Show(ScreenValues s)
    {
        // The same button keeps the controller, because the page is drawn again.
        var at = _want ?? (_page.GetVisualDescendantsOf<Control>().FirstOrDefault(c => c.IsFocused) is { } f ? AutomationProperties.GetName(f) : null);
        _want = null;
        var parts = new List<Control>();
        if (_wrong is not null) { var w = Ui.Note($"Not changed: {_wrong}"); w.Foreground = Ui.Warn; parts.Add(w); }
        if (_tried is not null)
        {
            var row = Ui.Row("Keep this picture?", Left, new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, Children = { Ui.Button("Keep", Keep, true), Ui.Button("Go back", Undo) } });
            _left = Ui.SubOf(row);
            parts.Add(Ui.CardOf(row));
        }
        var rows = new List<Control>();
        if (s.Brightness is { } light)
        {
            var b = Ui.Slide("Brightness", ScreenRules.Darkest, 100, 5);
            b.Sub.IsVisible = false;
            // Steps of 5 with a controller, and any number with a finger
            (b.Slider.IsSnapToTickEnabled, b.Slider.Value, b.Value.Text) = (false, light, $"{light} %");
            b.Slider.ValueChanged += (_, e) => { var p = (int)Math.Round(e.NewValue); b.Value.Text = $"{p} %"; if (p != (int)Math.Round(e.OldValue)) Light(p); };
            rows.Add(b.Row);
        }
        if (s.Now is { } now)
        {
            var sizes = ScreenRules.Sizes(s);
            rows.Add(Ui.Row("Resolution", null, new Drop("Resolution", [.. sizes.Select((z, i) => (i, Name(z)))], sizes.IndexOf((now.Width, now.Height)), Name((now.Width, now.Height)), i => { if (ScreenRules.Resized(s, sizes[i].Width, sizes[i].Height) is { } m) Change(m, s); }, "Changes Windows and games without a border.")));
            var rates = ScreenRules.Rates(s);
            if (rates.Count > 5) rows.Add(Ui.Row("Refresh rate", null, new Drop("Refresh rate", [.. rates.Select(r => (r, $"{r} Hz"))], now.Hz, $"{now.Hz} Hz", r => Change(now with { Hz = r }, s))));
            else rows.Add(Ui.Row("Refresh rate", "In Hz", Ui.Segment("Refresh rate", rates.Select(r => (r, $"{r}")), now.Hz, r => Change(now with { Hz = r }, s), small: true)));
        }
        if (rows.Count > 0) parts.Add(Ui.CardOf(rows));

        parts.Add(Ui.Head("Smoothness"));
        var limit = Ui.GoRow("FPS limit", "In the Graphics tab", _limit);
        AutomationProperties.SetName(limit, "FPS limit");
        if (s.Vrr is { } v)
        {
            var use = Ui.Switch(v.On, on => _ = Do(() => _machine.SetVrr(on)));
            AutomationProperties.SetName(use, "VRR");
            parts.Add(Ui.CardOf(Ui.Row("Variable refresh rate (VRR)", v.On ? $"Now {v.From} to {v.To} Hz" : "The screen always runs at its full rate", use), limit));
        }
        else parts.Add(Ui.CardOf(limit));
        if (s.BuiltIn)
        {
            parts.Add(Ui.Head("Picture"));
            var look = (int)_machine.PowerSettings.Picture;
            parts.Add(Ui.CardOf(Ui.Row("Picture preset", "For the built-in screen", new Drop("Picture preset", PictureLooks.Names, look, PictureLooks.Names[look].Name, to => _ = Do(() => _machine.SetPicture((PictureLook)to)), "Not used in HDR, and some games set their own."))));
        }
        if (_machine.Info.IsAtlas8)
        {
            parts.Add(Ui.Head("TV or monitor"));
            var p = _machine.PowerSettings;
            (int, string)[] modes = [(0, "Same as now"), (1, "Ultra quiet"), (2, "Quiet"), (3, "Balanced"), (4, "Performance"), (5, "Turbo"), (6, "Custom")];
            var docked = new Drop("Power when docked", modes, (int)p.Docked, modes[(int)p.Docked].Item2, to => _machine.SetDocked((PowerChoice)to));
            docked.IsEnabled = p.Choice != PowerChoice.None;
            parts.Add(Ui.CardOf(Ui.Row("Power when docked", p.Choice == PowerChoice.None ? "Choose a power mode first" : p.IsDocked ? "Connected now" : "None connected now", docked)));
        }
        parts.Add(Ui.Head("Opens in Windows"));
        parts.Add(Ui.CardOf(_settings("Size of text and apps", _machine.Screen() is { } size ? $"Now {size.ScalePercent} %" : null, "display"), _settings("Night light", null, "nightlight"), _settings("HDR", null, "display-hdr")));
        _page.Children.Clear();
        _page.Children.AddRange(parts);
        var fresh = _fresh;
        _fresh = false;
        if (at is null && !fresh) return;
        Dispatcher.UIThread.Post(() =>
        {
            var all = _page.GetVisualDescendantsOf<Control>().Where(c => Equals(c.Tag, Ui.Nav)).ToList();
            (all.FirstOrDefault(c => at is not null && (AutomationProperties.GetName(c) ?? (c as Button)?.Content as string) == at) ?? all.FirstOrDefault())?.Focus(Avalonia.Input.NavigationMethod.Directional);
        }, DispatcherPriority.Loaded);
        static string Name((int Width, int Height) z) => $"{z.Width} × {z.Height}";
    }
}
