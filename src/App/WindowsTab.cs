using AtlasControl.Core;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Threading;

namespace AtlasControl;

/// <summary>The settings of Windows that are used every day.</summary>
internal sealed class WindowsTab
{
    /// <summary>How long Bluetooth stays off without an answer, when something was connected.</summary>
    private const int Seconds = 15;

    /// <summary>What the tab needs from the panel.</summary>
    public sealed record Panel(Action<Control> Open, Func<string, string, Control> Head, Func<string, string?, string, Button> Settings, Action Services, Action Bluetooth, Action Keyboard, Func<bool> DesktopOn, Action<bool> Desktop, Action<string, Func<string?>, string> Ask, Action Again, PageHost Host);

    private readonly IMachine _machine;
    private readonly Panel _panel;
    private readonly StackPanel _page = new() { Spacing = 8 };
    private readonly SemaphoreSlim _one = new(1, 1);
    private readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromSeconds(1) };
    private (bool? Wifi, bool? Bluetooth)? _back;
    private TextBlock? _left;
    private WindowsValues? _now;
    private List<BluetoothThing> _things = [];
    private string? _shown, _wrong, _want;
    private int _seconds, _volume, _busy;
    private bool _bluetooth, _loud, _fresh = true;

    /// <param name="bluetooth">Only the page for Bluetooth.</param>
    public WindowsTab(IMachine machine, Panel panel, bool bluetooth = false)
    {
        (_machine, _panel, _bluetooth) = (machine, panel, bluetooth);
        _wait.Tick += (_, _) => { if (--_seconds <= 0) GoBack(); else if (_left is not null) _left.Text = Left; };
        _page.Children.Add(bluetooth ? panel.Head("Bluetooth", "Looking…") : Ui.Note("Looking…"));
        _ = Do(() => null);
    }

    public Control Page => _page;
    private string Left => $"Goes on again in {_seconds} seconds";

    /// <summary>The volume buttons and other apps change these too.</summary>
    public void Refresh() { if (_busy == 0 && !_loud) _ = Do(() => null); }

    /// <summary>One change at a time, and then everything is read again.</summary>
    private async Task Do(Func<string?> change)
    {
        _busy++;
        await _one.WaitAsync();
        try
        {
            var (wrong, now, things) = await Task.Run(() => (change(), _machine.ReadWindows(), _bluetooth ? _machine.BluetoothThings() : []));
            if (wrong is not null) _wrong = wrong;
            (_now, _things) = (now, things);
        }
        finally { _busy--; _one.Release(); }
        // Drawn only when something is different, and never under a finger on the slider.
        var key = $"{_now.Key()} {string.Join("|", _things)} {_wrong} {_back} {_panel.DesktopOn()} {_machine.More.Dark} {_machine.More.TimeZone}";
        if (_busy > 0 || _loud || key == _shown) return;
        _shown = key;
        Show(_now);
    }

    private void Radio(bool? wifi, bool? bluetooth, WindowsValues v)
    {
        _wrong = null;
        // The controller in the user's hands can be one of them.
        if (bluetooth == false && v.InUse > 0)
        {
            (_back, _seconds, _want) = ((wifi is null ? null : v.Wifi, true), Seconds, "Keep");
            _wait.Stop();
            _wait.Start();
        }
        else if (bluetooth == true) { _wait.Stop(); _back = null; }
        _ = Do(() => _machine.SetRadios(wifi, bluetooth));
    }

    private void GoBack() { _wait.Stop(); var b = _back; _back = null; _want = "Bluetooth"; if (b is { } x) _ = Do(() => _machine.SetRadios(x.Wifi, x.Bluetooth)); }
    private void Keep() { _wait.Stop(); _back = null; _want = "Bluetooth"; _ = Do(() => null); }

    /// <summary>The slider is faster than Windows, so only the last value counts.</summary>
    private async void Loud(int percent)
    {
        _volume = percent;
        if (_loud) return;
        _loud = true;
        for (var done = -1; done != _volume;)
        {
            done = _volume;
            var p = done;
            var wrong = await Task.Run(() => _machine.SetVolume(p));
            if (wrong is not null) { _wrong = wrong; break; }
        }
        _loud = false;
    }

    private static T Named<T>(T control, string name) where T : Control { AutomationProperties.SetName(control, name); return control; }

    private Control? KeepOff()
    {
        if (_back is null) return null;
        var row = Ui.Row("Keep Bluetooth off?", Left, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Named(Ui.Button("Keep", Keep, true), "Keep"), Named(Ui.Button("Turn on", GoBack), "Turn on") } });
        _left = Ui.SubOf(row);
        return Ui.CardOf(row);
    }

    private void Show(WindowsValues v)
    {
        // The same button keeps the controller, because the page is drawn again.
        var at = _want ?? (_page.GetVisualDescendantsOf<Control>().FirstOrDefault(c => c.IsFocused) is { } f ? AutomationProperties.GetName(f) : null);
        _want = null;
        var parts = _bluetooth ? Bluetooth(v) : Everything(v);
        if (KeepOff() is { } keep) parts.Insert(_bluetooth ? 1 : 0, keep);
        if (_wrong is not null) { var w = Ui.Note($"Not changed: {_wrong}"); w.Foreground = Ui.Warn; parts.Insert(_bluetooth ? 1 : 0, w); }
        _page.Children.Clear();
        _page.Children.AddRange(parts);
        var fresh = _fresh;
        _fresh = false;
        if (at is null && !fresh) return;
        Dispatcher.UIThread.Post(() =>
        {
            var all = _page.GetVisualDescendantsOf<Control>().Where(c => Equals(c.Tag, Ui.Nav)).ToList();
            var first = all.FirstOrDefault(c => !c.Classes.Contains("pageback")) ?? all.FirstOrDefault();
            (all.FirstOrDefault(c => at is not null && AutomationProperties.GetName(c) == at) ?? first)?.Focus(Avalonia.Input.NavigationMethod.Directional);
        }, DispatcherPriority.Loaded);
    }

    private List<Control> Everything(WindowsValues v)
    {
        var tiles = new UniformGrid { Columns = 3, ColumnSpacing = 6, RowSpacing = 6 };
        void Tile(string name, string sub, bool on, Action press) { var t = Named(Ui.Tile(name, sub, press), name); t.Classes.Set("accent", on); tiles.Children.Add(t); }
        static string Word(bool on) => on ? "On" : "Off";
        if (v.Wifi is { } wifi) Tile("Wi-Fi", Word(wifi), wifi, () => Radio(!wifi, null, v));
        if (v.Bluetooth is { } blue) Tile("Bluetooth", v.InUse > 0 ? $"{v.InUse} connected" : Word(blue), blue, () => Radio(null, !blue, v));
        if (v.Wifi is not null || v.Bluetooth is not null) Tile("Flight mode", Word(v.Flight), v.Flight, () => Radio(v.Wifi is null ? null : v.Flight, v.Bluetooth is null ? null : v.Flight, v));
        var desktop = _panel.DesktopOn();
        Tile("Desktop mode", "M1 + M2", desktop, () => _panel.Desktop(!desktop));
        Tile("Keyboard", "M1 + RB", false, _panel.Keyboard);
        if (v.Hdr is { } hdr) Tile("HDR", Word(hdr), hdr, () => { _wrong = null; _ = Do(() => _machine.SetHdr(!hdr)); });

        var parts = new List<Control> { tiles };
        var sound = new List<Control>();
        if (v.Volume is { } volume)
        {
            var s = Ui.Slide("Volume", 0, 100, 5);
            s.Sub.IsVisible = false;
            // Steps of 5 with a controller, and any number with a finger
            (s.Slider.IsSnapToTickEnabled, s.Slider.Value, s.Value.Text) = (false, volume, $"{volume} %");
            s.Slider.ValueChanged += (_, e) => { var p = (int)Math.Round(e.NewValue); s.Value.Text = $"{p} %"; if (p != (int)Math.Round(e.OldValue)) Loud(p); };
            sound.Add(s.Row);
        }
        if (v.Outputs.Count > 1)
        {
            var names = v.Outputs.Select((o, i) => (i, o.Name)).ToList();
            var now = v.Outputs.ToList().FindIndex(o => o.Id == v.Output);
            sound.Add(Ui.Row("Sound comes from", null, new Drop("Sound comes from", names, now, now < 0 ? "Unknown" : Short(v.Outputs[now].Name), i => { _wrong = null; _ = Do(() => _machine.SetOutput(v.Outputs[i].Id)); })));
        }
        if (v.Microphone is { } mic) sound.Add(Ui.Row("Microphone", null, Named(Ui.Switch(mic, on => { _wrong = null; _ = Do(() => _machine.SetMicrophone(on)); }), "Microphone")));
        if (sound.Count > 0) parts.Add(Ui.CardOf(sound));

        parts.Add(Ui.CardOf(
            Named(Ui.GoRow("Wi-Fi networks", null, () => new WifiPage(_panel.Host, _panel.Again).Open()), "Wi-Fi networks"),
            Named(Ui.GoRow("Bluetooth devices", null, _panel.Bluetooth), "Bluetooth devices")));
        var more = _machine.More;
        parts.Add(Ui.Head("Sleep"));
        var rows = new List<Control> { Go("Screen off and sleep", null, () => new SleepPage(_panel.Host, _panel.Again).Open()) };
        if (v.Hibernate is { } after)
        {
            var times = WindowsRules.HibernateAfter.Append(after).Distinct().Order().Select(m => (m, WindowsRules.Time(m))).ToList();
            rows.Add(Ui.Row("Hibernate after sleep", null, new Drop("Hibernate after sleep", times, after, WindowsRules.Time(after), minutes =>
            {
                _wrong = null;
                if (minutes > 0 && !v.HibernateReady) _panel.Ask("Turning on hibernation", () => _machine.SetHibernate(minutes), "Hibernation is on");
                else _ = Do(() => _machine.SetHibernate(minutes));
            }, v.HibernateReady ? "Uses no battery, and starts slower. Never start Linux while Windows hibernates." : "Uses no battery, but several GB on the disk. Windows asks for administrator rights. Never start Linux while Windows hibernates.")));
        }
        parts.Add(Ui.CardOf(rows));
        parts.Add(Ui.Head("System"));
        var system = new List<Control>
        {
            Go("Windows Update", null, Updates),
            Go("Apps that start with Windows", null, () => new StartupPage(_panel.Host, _panel.Again).Open()),
            Go("Windows services", "What runs, the risk and the memory", _panel.Services)
        };
        if (more.Dark is { } dark) system.Add(Ui.Row("Dark mode", "For Windows and apps", Named(Ui.Switch(dark, on => { _wrong = null; _ = Do(() => more.SetDark(on)); }), "Dark mode")));
        system.Add(Go("Time zone", more.TimeZone, () => ZonePage.Open(_panel.Host, _panel.Again)));
        system.Add(_panel.Settings("Accounts, language and printers", "These open in Windows", ""));
        parts.Add(Ui.CardOf(system));

        var leave = new UniformGrid { Rows = 1, ColumnSpacing = 6 };
        leave.Children.Add(Leave("Sleep", () => _panel.Ask("", () => _machine.Leave(Leaving.Sleep), "")));
        leave.Children.Add(Leave("Restart", () => Sure("Restart", Leaving.Restart)));
        leave.Children.Add(Leave("Shut down", () => Sure("Shut down", Leaving.ShutDown)));
        parts.Add(leave);
        return parts;
        Button Go(string name, string? sub, Action press) => Named(Ui.GoRow(name, sub, press), name);
        void Updates() => new UpdatesPage(_panel.Host, _panel.Again, () => Sure("Restart", Leaving.Restart)).Open();
        Button Leave(string name, Action press) { var b = Named(Ui.Button(name, press), name); b.HorizontalAlignment = HorizontalAlignment.Stretch; return b; }
        // "Speakers (Realtek(R) Audio)" is too long for the button.
        static string Short(string name) => name.IndexOf(" (", StringComparison.Ordinal) is > 0 and var i ? name[..i] : name;
    }

    /// <summary>A game can have something unsaved, so one press is not enough.</summary>
    private void Sure(string what, Leaving how) => _panel.Open(Ui.Stack(_panel.Head(what, "Save your game first"),
        Ui.CardOf(Ui.Row($"{what} now?", "A program with something unsaved can still ask", new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8, Children = { Named(Ui.Button("Cancel", _panel.Again), "Cancel"), Named(Ui.Button(what, () => _panel.Ask("", () => _machine.Leave(how), "")), $"{what} now") }
        }))));

    private List<Control> Bluetooth(WindowsValues v)
    {
        var parts = new List<Control> { _panel.Head("Bluetooth", "Devices that were paired before connect by themselves") };
        if (v.Bluetooth is not { } on) { parts.Add(Ui.Note("Windows finds no Bluetooth here.")); return parts; }
        parts.Add(Ui.CardOf(Ui.Row("Bluetooth", null, Named(Ui.Switch(on, to => Radio(null, to, v)), "Bluetooth"))));
        if (_things.Count > 0)
        {
            parts.Add(Ui.Head("Your devices"));
            parts.Add(Ui.CardOf(_things.Select(t => Named(Ui.GoRow(t.Name, (t.Connected ? "Connected" : "Not connected") + (t.Battery is { } b ? $"  ·  {(t.Connected ? "Battery" : "Last battery")} {b} %" : ""), () => PairPage.Device(_panel.Host, t, _panel.Bluetooth)), t.Name))));
        }
        else parts.Add(Ui.Note("No devices are paired yet."));
        if (on) parts.Add(Ui.CardOf(Named(Ui.GoRow("Add a device", null, () => new PairPage(_panel.Host, _panel.Bluetooth).Open()), "Add a device")));
        parts.Add(Ui.Note("If something is connected when you turn Bluetooth off, it goes on again after 15 seconds without an answer. So you never lose your controller."));
        return parts;
    }
}
