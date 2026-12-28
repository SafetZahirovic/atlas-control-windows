using AtlasControl.Core;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;

namespace AtlasControl;

/// <summary>What a page needs from the panel.</summary>
/// <param name="Open">Shows a page: where Back goes, the page, and what to do every second.</param>
/// <param name="Ask">A change that needs the panel out of the way, because Windows asks something.</param>
internal sealed record PageHost(IMachine Machine, Action<Action, Control, Action?> Open, Func<string, string, Control> Head, Action<string, Func<string?>, string> Ask)
{
    public Func<string, string, Control, Control>? HeadWith { get; init; }
    public Action<Control, Control?>? ShowModal { get; init; }
    public Action? CloseModal { get; init; }
}

/// <summary>A page that is drawn again when something changed, and keeps the controller where it was.</summary>
internal abstract class LivePage
{
    protected readonly StackPanel Body = new() { Spacing = 8 };
    /// <summary>What gets the controller the next time it is drawn.</summary>
    protected string? Want;
    private string? _shown;
    private bool _reading;

    public Control Page => Body;

    protected static T Named<T>(T control, string name) where T : Control { AutomationProperties.SetName(control, name); return control; }
    protected static Control Wrong(string text) { var w = Ui.Note(text); w.Foreground = Ui.Warn; return w; }

    /// <summary>Reads on another thread, and only once at a time.</summary>
    protected async Task Read<T>(Func<T> read, Action<T> then)
    {
        if (_reading) return;
        _reading = true;
        try { then(await Task.Run(read)); }
        catch (Exception e) { Log.Add($"{GetType().Name}: {e.Message}"); }
        finally { _reading = false; }
    }

    protected void Draw(string key, Func<List<Control>> parts)
    {
        if (key == _shown) return;
        _shown = key;
        var at = Want ?? (Body.GetVisualDescendantsOf<Control>().FirstOrDefault(c => c.IsFocused) is { } f ? AutomationProperties.GetName(f) : null);
        // A page that isn't shown yet gets the controller from the panel.
        var visible = Body.IsLoaded;
        Want = null;
        Body.Children.Clear();
        Body.Children.AddRange(parts());
        if (visible) Dispatcher.UIThread.Post(() =>
        {
            var all = Body.GetVisualDescendantsOf<Control>().Where(c => Equals(c.Tag, Ui.Nav) && c.IsEffectivelyVisible).ToList();
            var first = all.FirstOrDefault(c => !c.Classes.Contains("pageback")) ?? all.FirstOrDefault();
            (all.FirstOrDefault(c => at is not null && AutomationProperties.GetName(c) == at) ?? first)?.Focus(NavigationMethod.Directional);
        }, DispatcherPriority.Loaded);
    }
}

// ---- Wi-Fi ---------------------------------------------------------------

internal sealed class WifiPage : LivePage
{
    private readonly PageHost _host;
    private readonly Action _back;
    private readonly ISystem _more;
    private WifiValues? _now;
    private string? _wrong, _doing;
    private bool? _on;

    public WifiPage(PageHost host, Action back)
    {
        (_host, _back, _more) = (host, back, host.Machine.More);
        Show();
        Refresh();
    }

    public void Open() => _host.Open(_back, Page, Refresh);

    public void Refresh() => _ = Read(() => (_host.Machine.ReadWindows().Wifi, _more.ReadWifi()), v => { (_on, _now) = v; Show(); });

    private void Show() => Draw($"{_on} {_now?.Key()} {_wrong} {_doing}", () =>
    {
        var parts = new List<Control> { _host.Head("Wi-Fi", _doing ?? (_now is null ? "Looking…" : _now.Networks.FirstOrDefault(n => n.Connected) is { } c ? $"Connected to {c.Name}" : _on == false ? "Off" : _now.Hidden ? "" : "Not connected")) };
        if (_wrong is not null) parts.Add(Wrong(_wrong));
        if (_now is not { } now) return parts;
        if (_on is { } on) parts.Add(Ui.CardOf(Ui.Row("Wi-Fi", null, Named(Ui.Switch(on, to => Do(to ? "Turning on…" : "Turning off…", () => _host.Machine.SetRadios(to, null))), "Wi-Fi"))));
        else { parts.Add(Ui.Note("Windows finds no Wi-Fi here.")); return parts; }
        if (_on == false) return parts;
        if (now.Hidden)
        {
            parts.Add(Ui.CardOf(Ui.Row("Show the networks near you", "Windows asks for administrator rights", Named(Ui.Button("Allow", () => _host.Ask("", _more.AllowWifiList, "The networks can be shown"), true), "Allow"))));
            parts.Add(Ui.Note("Windows hides them while location is off, because networks can show where you are. This turns location on for apps and programs. “Back to stock” puts it back."));
            if (now.Networks.Count > 0) parts.Add(Ui.Head("Saved networks"));
        }
        if (now.Networks.Count > 0) parts.Add(Ui.CardOf(now.Networks.Select(n => Named(Ui.GoRow(n.Name, Sub(n), () => Choose(n)), n.Name))));
        else if (!now.Hidden) parts.Add(Ui.Note("No networks found yet. Looking goes on while this is open."));
        return parts;
    });

    private static string Sub(WifiNetwork n)
    {
        string[] words = [n.Connected ? "Connected" : n.Profile is not null ? "Saved" : n.Lock switch { WifiLock.Open => "Open, without a password", WifiLock.Work => "Needs a work or school account", _ => "Needs a password" }, .. n.Signal is { } s ? [WifiRules.Strength(s)] : Array.Empty<string>()];
        return string.Join("  ·  ", words);
    }

    private void Choose(WifiNetwork n)
    {
        if (n.Connected || n.Profile is not null) { Known(n); return; }
        if (n.Lock == WifiLock.Work) { _wrong = $"{n.Name} needs a work or school account. That only works in Windows Settings."; Show(); return; }
        if (n.Lock == WifiLock.Open) { Join(n, null); return; }
        new KeysPage(_host, $"Password for {n.Name}", "At least 8 characters", "Connect", WifiRules.Fits, false, password => { Open(); Join(n, password); }).Open(Again);
    }

    private void Again() { Open(); Refresh(); }

    private void Known(WifiNetwork n)
    {
        var rows = new List<Control>();
        if (n.Connected) rows.Add(Ui.Row("Connected", n.Signal is { } s ? WifiRules.Strength(s) : null, Named(Ui.Button("Disconnect", () => { Open(); Do("Disconnecting…", _more.Disconnect); }), "Disconnect")));
        else rows.Add(Ui.Row("Use this network", n.Signal is { } s2 ? WifiRules.Strength(s2) : null, Named(Ui.Button("Connect", () => { Open(); Join(n, null); }, true), "Connect")));
        if (n.Profile is { } profile) rows.Add(Ui.Row("Forget it", "Windows removes the password", Named(Ui.Button("Forget", () => { Open(); Do("Forgetting…", () => _more.Forget(profile)); }), "Forget")));
        _host.Open(Again, Ui.Stack(_host.Head(n.Name, "Saved in Windows"), Ui.CardOf(rows)), null);
    }

    private void Join(WifiNetwork n, string? password) { Want = n.Name; Do($"Connecting to {n.Name}…", () => _more.Connect(n, password)); }

    private async void Do(string doing, Func<string?> change)
    {
        if (_doing is not null) return;
        (_doing, _wrong) = (doing, null);
        Show();
        var wrong = await Task.Run(change);
        var v = await Task.Run(() => (_host.Machine.ReadWindows().Wifi, _more.ReadWifi()));
        (_doing, _wrong, (_on, _now)) = (null, wrong, v);
        Show();
    }
}

/// <summary>Keys on the panel, for a controller or a finger. A real keyboard works too.</summary>
internal sealed class KeysPage
{
    private static readonly string[][] Letters = [["1", "2", "3", "4", "5", "6", "7", "8", "9", "0"], ["q", "w", "e", "r", "t", "y", "u", "i", "o", "p"], ["a", "s", "d", "f", "g", "h", "j", "k", "l", "-"], ["z", "x", "c", "v", "b", "n", "m", ".", ",", "_"]];
    private static readonly string[][] Signs = [["1", "2", "3", "4", "5", "6", "7", "8", "9", "0"], ["!", "\"", "#", "$", "%", "&", "'", "(", ")", "*"], ["+", ",", "-", ".", "/", ":", ";", "<", "=", ">"], ["?", "@", "[", "\\", "]", "^", "_", "`", "{", "|"], ["}", "~"]];
    private static readonly string[][] Digits = [["1", "2", "3", "4", "5"], ["6", "7", "8", "9", "0"]];
    private readonly PageHost _host;
    private readonly StackPanel _page = new() { Spacing = 8 };
    private readonly StackPanel _keys = new() { Spacing = 5 };
    private readonly TextBox _text = new() { FontSize = 18, MinHeight = 46, VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 64, ContextMenu = null };
    private readonly Button _done;
    private readonly bool _digits;
    private bool _big, _signs;

    public KeysPage(PageHost host, string title, string sub, string done, Func<string, bool> fits, bool digits, Action<string> then, bool plainText = false, string initial = "")
    {
        (_host, _digits) = (host, digits);
        AutomationProperties.SetName(_text, title);
        // The password is on the screen only when the user wants to see it.
        if (!digits && !plainText) _text.PasswordChar = '•';
        if (plainText) { _text.MaxLength = 512; _text.Text = initial; _text.CaretIndex = initial.Length; }
        _done = LiveName(Ui.Button(done, () => { if (fits(_text.Text ?? "")) then(_text.Text!); }, true), done);
        _done.IsEnabled = fits(_text.Text ?? "");
        _text.TextChanged += (_, _) => _done.IsEnabled = fits(_text.Text ?? "");
        _text.KeyDown += (_, e) => { if (e.Key == Key.Enter && _done.IsEnabled) { e.Handled = true; then(_text.Text!); } };
        // Typed on a real keyboard while a key of the panel has the focus
        _page.AddHandler(InputElement.TextInputEvent, (_, e) =>
        {
            if (_text.IsFocused || e.Text is not { Length: > 0 } t || t.Any(char.IsControl)) return;
            e.Handled = true;
            _text.Focus();
            Type(t);
        }, RoutingStrategies.Bubble, true);
        _page.Children.Add(host.Head(title, sub));
        _page.Children.Add(_text);
        if (!digits && !plainText) _page.Children.Add(Ui.CardOf(Ui.Row("Show the password", null, LiveName(Ui.Switch(false, on => _text.PasswordChar = on ? default : '•'), "Show the password"))));
        _page.Children.Add(_keys);
        Keys();
        _done.HorizontalAlignment = HorizontalAlignment.Stretch;
        _page.Children.Add(_done);
    }

    public void Open(Action back)
    {
        _host.Open(back, _page, null);
        Dispatcher.UIThread.Post(() => At(_digits ? "1" : "q"), DispatcherPriority.Background);
    }

    private static T LiveName<T>(T c, string name) where T : Control { AutomationProperties.SetName(c, name); return c; }
    private void At(string name) => _keys.GetVisualDescendantsOf<Button>().FirstOrDefault(b => AutomationProperties.GetName(b) == name)?.Focus(NavigationMethod.Directional);

    private void Type(string t)
    {
        if ((_text.Text?.Length ?? 0) + t.Length > _text.MaxLength) return;
        _text.Text += t;
        _text.CaretIndex = _text.Text!.Length;
    }

    private void Delete() { if (_text.Text is { Length: > 0 } t) { _text.Text = t[..^1]; _text.CaretIndex = _text.Text.Length; } }

    private void Keys()
    {
        _keys.Children.Clear();
        foreach (var line in _digits ? Digits : _signs ? Signs : Letters)
        {
            var row = new UniformGrid { Rows = 1, Columns = _digits ? 5 : 10, ColumnSpacing = 4 };
            foreach (var k in line) { var t = _big && !_signs ? k.ToUpperInvariant() : k; row.Children.Add(Key(t, () => Type(t))); }
            _keys.Children.Add(row);
        }
        var last = new UniformGrid { Rows = 1, ColumnSpacing = 4 };
        if (!_digits)
        {
            var big = Key("Shift", () => { _big = !_big; Keys(); At("Shift"); });
            big.Classes.Set("accent", _big);
            big.IsEnabled = !_signs;
            last.Children.Add(big);
            last.Children.Add(Key(_signs ? "abc" : "#+=", () => { _signs = !_signs; Keys(); At(_signs ? "abc" : "#+="); }));
            last.Children.Add(Key("Space", () => Type(" ")));
        }
        last.Children.Add(Key("Delete", Delete));
        _keys.Children.Add(last);
        static Button Key(string name, Action press)
        {
            var b = LiveName(Ui.Button(name, press), name);
            // A single "_" would be read as a shortcut mark.
            b.Content = new TextBlock { Text = name, FontSize = name.Length == 1 ? 18 : 14, HorizontalAlignment = HorizontalAlignment.Center };
            (b.HorizontalAlignment, b.Padding, b.MinHeight) = (HorizontalAlignment.Stretch, new(0), 46);
            return b;
        }
    }
}

// ---- Bluetooth -----------------------------------------------------------

/// <summary>Looks for devices and pairs one of them.</summary>
internal sealed class PairPage : LivePage
{
    private readonly PageHost _host;
    private readonly Action _back;
    private List<FoundDevice>? _found;
    private string? _wrong, _doing;
    private PairQuestion? _question;
    private TaskCompletionSource<string?>? _answer;

    public PairPage(PageHost host, Action back) { (_host, _back) = (host, back); Show(); Refresh(); }

    public void Open() => _host.Open(() => { _answer?.TrySetResult(null); _back(); }, Page, Refresh);

    private void Refresh()
    {
        if (_doing is null) _ = Read(() => { try { return (_host.Machine.More.FindBluetooth(), (string?)null); } catch (Exception e) { return ([], e.Message); } }, v => { (_found, var wrong) = v; if (wrong is not null) _wrong = wrong; Show(); });
    }

    private void Show() => Draw($"{string.Join("|", _found ?? [])} {_wrong} {_doing} {_question}", () =>
    {
        var parts = new List<Control> { _host.Head("Add a Bluetooth device", _doing ?? "Put the device in pairing mode") };
        if (_wrong is not null) parts.Add(Wrong(_wrong));
        if (_question is { } q)
        {
            if (q.Ask == PairAsk.Same)
                parts.Add(Ui.CardOf(Ui.Row($"Does the device show {q.Pin}?", null, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Named(Ui.Button("Yes", () => Answer(""), true), "Yes"), Named(Ui.Button("No", () => Answer(null)), "No") } })));
            else parts.Add(Ui.CardOf(Ui.Row($"Type {q.Pin} on the device", "And then Enter")));
            return parts;
        }
        if (_doing is not null) return parts;
        if (_found is { Count: > 0 }) parts.Add(Ui.CardOf(_found.Select(f => Named(Ui.GoRow(f.Name, null, () => Pair(f)), f.Name))));
        parts.Add(Ui.Note(_found is { Count: > 0 } ? "Looking goes on while this is open." : "Looking… A controller has a small button for pairing. Hold it until the light blinks fast. For headphones, hold the power button."));
        return parts;
    });

    private void Answer(string? with) { _question = null; _answer?.TrySetResult(with); Show(); }

    private async void Pair(FoundDevice f)
    {
        (_doing, _wrong) = ($"Pairing with {f.Name}…", null);
        Show();
        var wrong = await Task.Run(() => _host.Machine.More.Pair(f.Id, Ask));
        (_doing, _question, _wrong) = (null, null, wrong);
        if (wrong is null && Body.IsLoaded) { _back(); return; }
        Show();
    }

    /// <summary>Windows waits for this on another thread.</summary>
    private string? Ask(PairQuestion q)
    {
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Invoke(() =>
        {
            _answer = answer;
            if (q.Ask == PairAsk.Type)
                new KeysPage(_host, "Code of the device", "Often 0000 or 1234", "Pair", t => t.Length is > 0 and <= 16, true, pin => { Open(); answer.TrySetResult(pin); }).Open(() => { answer.TrySetResult(null); Open(); });
            else { _question = q; Want = "Yes"; Show(); }
        });
        if (q.Ask == PairAsk.Show) return "";
        return answer.Task.Wait(TimeSpan.FromSeconds(60)) ? answer.Task.Result : null;
    }

    /// <summary>The page for one device that is paired.</summary>
    public static void Device(PageHost host, BluetoothThing t, Action back)
    {
        var wrong = Ui.Note("");
        (wrong.Foreground, wrong.IsVisible) = (Ui.Warn, false);
        Button remove = null!;
        remove = Named(Ui.Button("Remove", async () =>
        {
            remove.IsEnabled = false;
            var w = await Task.Run(() => host.Machine.More.Unpair(t.Address));
            if (w is null) { if (wrong.IsLoaded) back(); return; }
            (wrong.Text, wrong.IsVisible, remove.IsEnabled) = (w, true, true);
        }), "Remove");
        host.Open(back, Ui.Stack(host.Head(t.Name, t.Connected ? "Connected" : "Not connected"), wrong,
            Ui.CardOf(Ui.Row("Remove this device", t.Connected ? "It is in use now, and stops working here" : "To use it again, you have to pair it again", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Named(Ui.Button("Cancel", back), "Cancel"), remove } }))), null);
    }
}

// ---- Updates -------------------------------------------------------------

internal sealed class UpdatesPage : LivePage
{
    private readonly PageHost _host;
    private readonly Action _back, _restart;

    /// <param name="restart">Asks if Windows may restart.</param>
    public UpdatesPage(PageHost host, Action back, Action restart)
    {
        (_host, _back, _restart) = (host, back, restart);
        if (host.Machine.More.Updates.Step == UpdateStep.Nothing) host.Machine.More.LookForUpdates();
        Refresh();
    }

    public void Open() => _host.Open(_back, Page, Refresh);
    private void Refresh() { var u = _host.Machine.More.Updates; Draw(u.Key(), () => Parts(u)); }

    private List<Control> Parts(UpdateValues u)
    {
        var more = _host.Machine.More;
        var busy = u.Step is UpdateStep.Looking or UpdateStep.Installing;
        var parts = new List<Control> { _host.Head("Windows Update", u.Step switch { UpdateStep.Looking => "Looking… This can take a minute", UpdateStep.Installing => "Installing. You can close this", UpdateStep.Looked when u.Wrong is null => u.Titles.Count switch { 0 => "Windows is up to date", 1 => "1 update is waiting", var n => $"{n} updates are waiting" }, _ => "" }) };
        if (u.Wrong is not null) parts.Add(Wrong(u.Wrong));
        if (u.Step == UpdateStep.Installing && u.Doing is not null) parts.Add(Ui.CardOf(Ui.Row(u.Doing, "Keep the device on")));
        if (u.Restart && !busy) parts.Add(Ui.CardOf(Ui.Row("Restart to finish", "Save your game first", Named(Ui.Button("Restart", _restart, true), "Restart"))));
        if (u.Titles.Count > 0 && !busy)
        {
            parts.Add(Ui.CardOf(u.Titles.Select(t => Ui.Row(t, null))));
            var all = Named(Ui.Button("Install", () => _host.Ask("Installing updates", more.InstallUpdates, "The updates are installed"), !u.Restart), "Install");
            all.HorizontalAlignment = HorizontalAlignment.Stretch;
            parts.Add(all);
            parts.Add(Ui.Note("Windows asks for administrator rights. It can take a while, so connect the charger. Nothing restarts by itself."));
        }
        if (!busy) parts.Add(Named(Ui.Button("Look again", () => { more.LookForUpdates(); Refresh(); }), "Look again"));
        parts.Add(Ui.Note("Drivers and previews are not in this list. The Intel driver is under Graphics."));
        return parts;
    }
}

// ---- Startup, sleep, look ------------------------------------------------

internal sealed class StartupPage : LivePage
{
    private readonly PageHost _host;
    private readonly Action _back;
    private List<StartupApp>? _apps;
    private string? _wrong;
    private int _turn;

    public StartupPage(PageHost host, Action back) { (_host, _back) = (host, back); Show(); Look(); }
    public void Open() => _host.Open(_back, Page, null);
    private void Look() => _ = Read(_host.Machine.More.ReadStartup, a => { _apps = a; _turn++; Show(); });

    private void Show() => Draw($"{_turn}", () =>
    {
        var parts = new List<Control> { _host.Head("Apps that start with Windows", _apps is null ? "Looking…" : $"{_apps.Count(a => a.On)} of {_apps.Count} are on") };
        if (_wrong is not null) parts.Add(Wrong($"Not changed: {_wrong}"));
        if (_apps is not null) parts.Add(Ui.CardOf(_apps.Select(a => Ui.Row(a.Name, a.NeedsAdministrator ? "Windows asks for administrator rights" : null, Named(Ui.Switch(a.On, on => Set(a, on)), a.Name)))));
        parts.Add(Ui.Note("Fewer of them means more free memory and a faster start. It counts from the next sign-in. Atlas Control itself is in the app settings (Y)."));
        return parts;
    });

    private async void Set(StartupApp app, bool on)
    {
        if (app.NeedsAdministrator) { _host.Ask("", () => _host.Machine.More.SetStartup(app, on), $"{app.Name} is {(on ? "on" : "off")}"); return; }
        _wrong = await Task.Run(() => _host.Machine.More.SetStartup(app, on));
        Want = app.Name;
        Look();
    }
}

internal sealed class SleepPage : LivePage
{
    private static readonly int[] Times = [1, 2, 3, 5, 10, 15, 30, 60, 120, 0];
    private readonly PageHost _host;
    private readonly Action _back;
    private string? _wrong;

    public SleepPage(PageHost host, Action back) { (_host, _back) = (host, back); Look(() => null); }
    public void Open() => _host.Open(_back, Page, null);

    private async void Look(Func<string?> change)
    {
        var (wrong, t) = await Task.Run(() => (change(), _host.Machine.More.ReadSleep()));
        _wrong = wrong;
        Draw($"{t} {wrong}", () =>
        {
            var parts = new List<Control> { _host.Head("Screen off and sleep", "When nobody uses the device") };
            if (_wrong is not null) parts.Add(Wrong($"Not changed: {_wrong}"));
            if (t is null) { parts.Add(Ui.Note("These can't be read here.")); return parts; }
            parts.Add(Ui.Head("On battery"));
            parts.Add(Ui.CardOf(Row("Screen off after", SleepTime.ScreenBattery, t.ScreenBattery), Row("Sleep after", SleepTime.SleepBattery, t.SleepBattery)));
            parts.Add(Ui.Head("With the charger"));
            parts.Add(Ui.CardOf(Row("Screen off after ", SleepTime.ScreenCharger, t.ScreenCharger), Row("Sleep after ", SleepTime.SleepCharger, t.SleepCharger)));
            return parts;
        });
    }

    // The names differ by a space, so the controller stays at the right one of the two.
    private Control Row(string name, SleepTime which, int now) => Ui.Row(name.Trim(), null, new Drop(name, [.. Times.Append(now).Distinct().OrderBy(m => m == 0 ? int.MaxValue : m).Select(m => (m, m == 1 ? "1 minute" : WindowsRules.Time(m)))], now, now == 1 ? "1 minute" : WindowsRules.Time(now), to => Look(() => _host.Machine.More.SetSleep(which, to))));
}

internal static class ZonePage
{
    public static void Open(PageHost host, Action back)
    {
        var now = host.Machine.More.TimeZone;
        var wrong = Ui.Note("");
        (wrong.Foreground, wrong.IsVisible) = (Ui.Warn, false);
        // The nearest first, because most people are only a little off.
        var here = TimeZoneInfo.Local.BaseUtcOffset;
        var rows = TimeZoneInfo.GetSystemTimeZones().OrderByDescending(z => z.Id == now).ThenBy(z => Math.Abs((z.BaseUtcOffset - here).TotalMinutes)).ThenBy(z => z.BaseUtcOffset).ThenBy(z => z.DisplayName, StringComparer.Ordinal).Select(z =>
        {
            var row = Ui.GoRow(z.DisplayName, z.Id == now ? "Chosen now" : null, async () =>
            {
                var w = await Task.Run(() => host.Machine.More.SetTimeZone(z.Id));
                if (w is null) { back(); return; }
                (wrong.Text, wrong.IsVisible) = (w, true);
            });
            AutomationProperties.SetName(row, z.Id);
            return row;
        });
        host.Open(back, Ui.Stack(host.Head("Time zone", "The nearest are first"), wrong, Ui.CardOf(rows)), null);
    }
}
