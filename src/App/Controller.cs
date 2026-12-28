using System.Diagnostics;
using AtlasControl.Core;
using AtlasControl.Windows;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace AtlasControl;

/// <summary>Opens and closes the panel, and connects the buttons to it.</summary>
public sealed class Controller(IMachine machine, Action exit)
{
    private readonly ButtonListener _buttons = new(c => BackCombos.For(machine.PowerSettings.ShortcutKeys, c));
    private Overlay _overlay = null!;
    private PadReader? _pads;
    private readonly DiscordClient _discord = DiscordClient.Shared;
    private DownloadModeService? _downloadMode;
    private DispatcherTimer? _heartbeat;
    private PanelView? _view;
    private Window? _window;
    private nint _before;
    private bool _open, _moving, _mixBusy;
    private string? _mixProblem;
    private readonly DispatcherTimer _audioMix = new() { Interval = TimeSpan.FromSeconds(2) };
    private long _lastToggle = -1000, _lastBar = -1000, _lastDownloadWake = -1000;
    // Windows can bring the taskbar back at any time, for example when it loses the focus.
    private readonly DispatcherTimer _taskbar = new() { Interval = TimeSpan.FromMilliseconds(100) };

    public IMachine Machine => machine;
    public Window? Window => _window;
    internal Overlay Overlay => _overlay;
    private void Preview() => _overlay.Preview = _open && !_moving && _view!.Tab == "Overlay";
    public bool IsOpen => _open;

    public void Start()
    {
        var i = machine.Info;
        Log.Add($"Start: {i.Model}, BIOS {i.Bios}, Windows {i.Windows}, drawing with the {(Program.UseGraphicsCard ? "graphics card" : "CPU")}");
        _overlay = new(machine, () => _window?.Screens);
        _view = new PanelView(machine);
        _view.CloseAsked += Close;
        _view.AppAsked += OpenApp;
        _view.ExitAsked += async () => { Watchdog.CleanExit(); _downloadMode?.Dispose(); await Task.Run(machine.ReleasePower); exit(); };
        _view.KeyboardAsked += () => { Close(); DispatcherTimer.RunOnce(Keyboard, TimeSpan.FromMilliseconds(450)); };
        _view.SaveAsked += Save;
        _view.OnlyAtlasControlAsked += OnlyAtlasControl;
        _view.FanControlAsked += FanControl;
        _view.AcerAsked += Acer;
        _view.OverlayChanged += _overlay.Apply;
        _view.FrameRightAsked += FrameRights;
        _view.LimiterAsked += Limiter;
        _view.DriverAsked += Driver;
        _view.ChangeAsked += Change;
        _view.StockAsked += Stock;
        _view.TabShown += Preview;
        _view.DesktopModeAsked += on => Desktop(on, false);
        // Made once and then kept, so it opens at once.
        _window = new Window
        {
            Title = "Atlas Control", WindowDecorations = WindowDecorations.None, CanResize = false, ShowInTaskbar = false, Topmost = true, ShowActivated = true,
            Background = Brushes.Transparent, TransparencyLevelHint = [WindowTransparencyLevel.Transparent], Content = _view, WindowStartupLocation = WindowStartupLocation.Manual
        };
        // Another resolution, or a TV: the panel keeps filling the screen.
        _window.Screens.Changed += (_, _) => { if (_open) Place(_window); };
        _window.KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; _view.Back(); } };
        _window.Closing += (_, e) => { if (e.CloseReason == WindowCloseReason.WindowClosing) { e.Cancel = true; Close(); } };

        if (!OperatingSystem.IsWindows()) return;
        _audioMix.Tick += async (_, _) =>
        {
            var settings = machine.PowerSettings;
            if (_mixBusy || !settings.DiscordEnabled || settings.DiscordVolume is null && settings.OtherAppsVolume is null) return;
            _mixBusy = true;
            try
            {
                await Task.Run(() => Sound.Mix(settings.DiscordVolume, settings.OtherAppsVolume, true));
                _mixProblem = null;
            }
            catch (Exception e)
            {
                if (_mixProblem != e.Message) Log.Add("Discord audio mix: " + e.Message);
                _mixProblem = e.Message;
            }
            finally { _mixBusy = false; }
        };
        _audioMix.Start();
        Taskbar.Back();
        _taskbar.Tick += (_, _) => TaskbarAway();
        // Also when the app is closed from the panel.
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Taskbar.Back();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => Taskbar.Back();
        machine.KeepPower();
        _overlay.Apply();
        if (Environment.GetCommandLineArgs() is [.., "--overlay-bench", var file]) _ = OverlayBench.Run(machine, _overlay, file);
        _buttons.OpenPanel += from => Dispatcher.UIThread.Post(() => Toggle(from));
        _buttons.Shortcut += s => Dispatcher.UIThread.Post(() => OnShortcut(s));
        _buttons.LeftButton += () => Dispatcher.UIThread.Post(GameBar);
        if (OperatingSystem.IsWindows())
        {
            Watchdog.Beat();
            _heartbeat = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _heartbeat.Tick += (_, _) => Watchdog.Beat();
            _heartbeat.Start();
            _downloadMode = new DownloadModeService(machine);
            _buttons.DisplayChanged += state => _downloadMode?.DisplayState(state);
            _buttons.Activity += () => { if (_downloadMode?.WakeDisplay() == true) _lastDownloadWake = Environment.TickCount64; };
            _downloadMode.Start();
            AppDomain.CurrentDomain.ProcessExit += (_, _) => _downloadMode?.Dispose();
        }
        _buttons.Start();
        _pads = new PadReader(_buttons);
        _pads.Activity += () => { if (_downloadMode?.WakeDisplay() == true) _lastDownloadWake = Environment.TickCount64; };
        if (_downloadMode is not null) _downloadMode.DarkChanged += on => { if (_pads is not null) _pads.WakeListening = on; };
        _pads.OpenPanel += () => Dispatcher.UIThread.Post(() => Toggle("View + Menu"));
        _pads.KeyboardKey += () => Dispatcher.UIThread.Post(Keyboard);
        _pads.Panel += p => Dispatcher.UIThread.Post(() => { if (_open) _view.Press(p); });
        _pads.Start();
        if (OperatingSystem.IsWindows() && !machine.PowerSettings.DiscordEnabled && DiscordClient.Shared.Installed)
            _ = Task.Run(async () => { try { await DiscordClient.Shared.Uninstall(); } catch (Exception e) { Log.Add("Discord uninstall: " + e.Message); } });
        else _discord.Watch();
    }

    private void OnShortcut(int does)
    {
        // Not into the panel: a key is meant for the game.
        if (PadKeys.IsKeyboard(does)) { if (!_open) _ = Sender.Tap(does); return; }
        var s = (Shortcut)does;
        if (s == Shortcut.DesktopMode) Desktop(!_view!.DesktopModeOn, true);
        else if (s == Shortcut.Keyboard) Keyboard();
        else if (s == Shortcut.NextOverlay) NextOverlay();
        else if (s == Shortcut.Panel) Toggle("M1 or M2");
    }

    /// <summary>The left button. Acer's software opens its widget in Game Bar with it, so without that software it does nothing by itself.</summary>
    private async void GameBar()
    {
        // Waking the dark download screen with Guide should not also open Game Bar.
        if (Environment.TickCount64 - _lastDownloadWake < 1200) return;
        // The button has no release, and Game Bar needs a moment.
        if (Environment.TickCount64 - _lastBar < 500) return;
        _lastBar = Environment.TickCount64;
        if (await Task.Run(() => machine.Acer) is not (AcerState.Off or AcerState.NotInstalled)) return;
        if (_open) { Close(); await Task.Delay(450); }
        Log.Add("Game Bar");
        Sender.GameBar();
    }

    private void NextOverlay()
    {
        var s = machine.PowerSettings.Overlay.Copy();
        var game = _overlay.Game;
        var level = (s.LevelFor(game) + 1) % 5;
        s.SetLevel(game, level);
        machine.SetOverlay(s);
        _overlay.Apply();
        // Nothing else would show that it worked.
        if (level == 0 || !_overlay.IsVisible) Toast.Show(level == 0 ? "The overlay is off" : $"Overlay level {level}", level == 0 ? "M1 + LB turns it on" : "It shows in games");
        if (_open && _view!.Tab == "Overlay") _view.Show("Overlay");
    }

    private async void Limiter(bool on)
    {
        // Windows' question must not be behind the panel.
        Close();
        await Task.Delay(400);
        if (on) Toast.Show("Setting up the FPS limit", "Say yes to Windows. It can take a minute");
        var wrong = await Task.Run(() => machine.SetUpLimiter(on));
        Log.Add($"RTSS set up, {(on ? "on" : "off")}: {wrong ?? "done"}");
        _view!.Show(_view.Tab);
        Toast.Show(wrong is not null ? "Nothing changed" : on ? "The FPS limit is ready" : "The FPS limit is gone", wrong ?? (on ? "Choose it under Graphics" : "RTSS itself is still installed"));
    }

    private async void Driver(bool noPoint)
    {
        // Windows' question and Intel's installer must not be behind the panel.
        Close();
        await Task.Delay(400);
        var wrong = await Task.Run(() => machine.InstallDriver(noPoint));
        if (_open) _view!.Driver();
        Toast.Show(wrong is null ? "The Intel driver is updated" : "The driver was not updated", wrong ?? "Restart if Windows asks for it");
    }

    private async void Change(string doing, Func<string?> change, string done)
    {
        // Windows' question must not be behind the panel.
        Close();
        await Task.Delay(400);
        if (doing.Length > 0) Toast.Show(doing, "This can take a moment");
        var wrong = await Task.Run(change);
        if (done.Length > 0 || wrong is not null) Log.Add($"{(wrong is null ? done : "Not changed")}{(wrong is null ? "" : $": {wrong}")}");
        _view!.Show(_view.Tab);
        if (wrong is not null) Toast.Show("Nothing changed", wrong); else if (done.Length > 0) Toast.Show(done, "You can change this under Windows");
    }

    private async void Stock()
    {
        Close();
        await Task.Delay(400);
        var wrong = await Task.Run(machine.BackToStock);
        Log.Add($"Back to stock: {wrong ?? "done"}");
        _view!.Show(_view.Tab);
        Toast.Show(wrong is null ? "Everything is as before" : "Not everything went back", wrong ?? "Atlas Control closes now");
        if (wrong is not null) return;
        await Task.Delay(2500);
        exit();
    }

    private async void FrameRights(bool on)
    {
        // Windows' question must not be behind the panel.
        Close();
        await Task.Delay(400);
        var wrong = await Task.Run(() => machine.SetFrameRight(on));
        Log.Add($"Counting frames {(on ? "on" : "off")}: {wrong ?? "done"}");
        _view!.Show(_view.Tab);
        Toast.Show(wrong is not null ? "Nothing changed" : on ? "Frames can be counted" : "Frames are not counted", wrong ?? "It works after you sign out and in");
    }

    private void Desktop(bool on, bool say)
    {
        _view!.DesktopModeOn = on;
        if (_pads is not null) _pads.DesktopOn = on;
        Log.Add($"Desktop mode {(on ? "on" : "off")}");
        if (say) Toast.Show($"Desktop mode is {(on ? "on" : "off")}", $"M1 + M2 turns it {(on ? "off" : "on")}");
        if (_open) _view.Show(_view.Tab);
    }

    private async void OnlyAtlasControl(bool on)
    {
        // Windows' question must not be behind the panel.
        Close();
        await Task.Delay(400);
        var wrong = await Task.Run(() => machine.SetOnlyAtlasControl(on));
        Log.Add($"Predator button opens only Atlas Control, {(on ? "on" : "off")}: {wrong ?? "done"}");
        _view!.Show(_view.Tab);
        Toast.Show(wrong is not null ? "Nothing changed" : on ? "The Predator button opens only Atlas Control" : "The Predator button opens PredatorSense too", wrong ?? "You can change this under Controls");
    }

    private async void FanControl(bool on)
    {
        // Windows' question must not be behind the panel.
        Close();
        await Task.Delay(400);
        var wrong = await Task.Run(() => machine.SetFanControl(on));
        Log.Add($"Fan control {(on ? "on" : "off")}: {wrong ?? "done"}");
        _view!.Show(_view.Tab);
        Toast.Show(wrong is not null ? "Nothing changed" : on ? "Fan control is ready" : "Fan control is removed", wrong ?? (on ? "Choose the fans under Power" : "The device decides again"));
    }

    private async void Acer(bool on)
    {
        // Windows' question must not be behind the panel.
        Close();
        await Task.Delay(400);
        Toast.Show(on ? "Turning PredatorSense on" : "Turning PredatorSense off", "This can take a minute");
        var wrong = await Task.Run(() => machine.SetAcer(on));
        Log.Add($"PredatorSense {(on ? "on" : "off")}: {wrong ?? "done"}");
        _view!.Show(_view.Tab);
        Toast.Show(wrong is not null ? "PredatorSense was not changed" : on ? "PredatorSense is on again" : "PredatorSense is off", wrong ?? "You can change this under Controls");
    }

    private void Keyboard()
    {
        Log.Add(machine.ToggleKeyboard());
        if (OperatingSystem.IsWindows()) DispatcherTimer.RunOnce(() => Log.Add($"Keyboard is {(TouchKeyboard.IsOpen() ? "open" : "not open")}"), TimeSpan.FromSeconds(1));
    }

    private void Toggle(string from)
    {
        // Holding the Predator button can send both a press and F22.
        if (Environment.TickCount64 - _lastToggle < 700) return;
        _lastToggle = Environment.TickCount64;
        if (_open) Close(); else Open(from);
    }

    public void Open(string from)
    {
        if (_open || _moving) return;
        _open = true;
        var clock = Stopwatch.StartNew();
        var window = _window!;
        if (OperatingSystem.IsWindows())
        {
            _before = Native.GetForegroundWindow();
            Native.SHQueryUserNotificationState(out var state);
            Native.GetWindowRect(_before, out var r);
            // 3 is a game in exclusive fullscreen
            Log.Add($"Open from {from}. In front: {Native.ProcessName(_before)}, {r.Right - r.Left} x {r.Bottom - r.Top}{(state == 3 ? ", exclusive fullscreen" : "")}");
        }
        Place(window);
        window.Show();
        Place(window);
        window.Activate();
        if (_pads is not null) _pads.PanelOpen = true;
        _view!.SlideIn();
        _overlay.PanelOpen = true;
        Preview();
        Log.Add($"Panel shown after {clock.ElapsedMilliseconds} ms");
        CountFrames(window);
        if (OperatingSystem.IsWindows()) { TaskbarAway(); _taskbar.Start(); _ = TakeFocus(); }
    }

    private void Place(Window window)
    {
        PixelPoint? at = null;
        if (OperatingSystem.IsWindows() && Native.GetWindowRect(_before, out var r) && r.Right > r.Left) at = new((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
        // The screen where the game is, else the main one.
        var screen = (at is { } p ? window.Screens.ScreenFromPoint(p) : null) ?? window.Screens.Primary ?? window.Screens.All.FirstOrDefault();
        if (screen is null) return;
        window.Position = screen.Bounds.Position;
        window.Width = screen.Bounds.Width / screen.Scaling;
        window.Height = screen.Bounds.Height / screen.Scaling;
    }

    private void TaskbarAway() { if (_window?.TryGetPlatformHandle()?.Handle is { } me && Native.GetWindowRect(me, out var r)) Taskbar.Away(r); }

    private async Task TakeFocus()
    {
        if (_window?.TryGetPlatformHandle()?.Handle is not { } me) return;
        var clock = Stopwatch.StartNew();
        for (var tries = 0; _open && !_moving; tries++)
        {
            if (Native.GetForegroundWindow() == me) { Log.Add($"Panel has the focus after {clock.ElapsedMilliseconds} ms, {tries} tries"); await Pause(); return; }
            if (tries == 8) { Log.Add($"Panel did NOT get the focus. In front: {Native.ProcessName(Native.GetForegroundWindow())}"); return; }
            // The taskbar doesn't let go the usual way, and would cover the panel.
            if (tries >= 2 || Native.IsTaskbar(Native.GetForegroundWindow())) Native.TakeOver(me); else _buttons.BringToFront(me);
            await Task.Delay(60);
        }
    }

    private async Task Pause()
    {
        // The game first gets a moment to notice that it isn't in front any more.
        await Task.WhenAll(Task.Delay(120), Task.Run(() => machine.LookAtGame(_before)));
        if (_open && !_moving) machine.PauseGame();
    }

    /// <summary>Counts the pictures drawn while the panel slides, to see if it is smooth.</summary>
    private void CountFrames(Window window)
    {
        var clock = Stopwatch.StartNew();
        var (count, last, longest) = (0, 0L, 0L);
        void Frame(TimeSpan _)
        {
            var now = clock.ElapsedMilliseconds;
            (count, longest, last) = (count + 1, Math.Max(longest, now - last), now);
            if (now < 250) window.RequestAnimationFrame(Frame);
            else Log.Add($"Slide: {count} frames in {now} ms, longest {longest} ms");
        }
        window.RequestAnimationFrame(Frame);
    }

    private async void OpenApp(AppRequest request)
    {
        if (!_open || _moving || !OperatingSystem.IsWindows()) return;
        var steam = request.Target == AppTarget.Steam;
        if (!(steam ? machine.PowerSettings.SteamInstallEnabled : machine.PowerSettings.DiscordEnabled)) return;
        await ClosePanel();
        try
        {
            if (steam)
            {
                await Task.Run(() => SteamInstall.Check(request.Account, request.Game!));
                if (_open || !machine.PowerSettings.SteamInstallEnabled) return;
                Process.Start(new ProcessStartInfo(request.Game!.InstallUri) { UseShellExecute = true })?.Dispose();
                _pads?.Assist(AppTarget.Steam);
            }
            else
            {
                var window = await _discord.Login(request.QrLogin);
                if (_open || !machine.PowerSettings.DiscordEnabled) return;
                _pads?.Assist(AppTarget.Discord, window);
                _buttons.BringToFront(window);
                if (request.QrLogin) _ = WaitForDiscordLogin(window);
            }
            Toast.Show(steam ? "Confirm in Steam" : "Discord", request.QrLogin ? "Scan with the Discord mobile app and approve on your phone" : "Right stick moves · RT clicks · X opens the keyboard");
        }
        catch (AppProblem problem) { Toast.Show(steam ? "Couldn’t install" : "Discord", problem.Message); }
        catch (Exception) { Toast.Show("Couldn’t open the app", "Check that it’s installed and signed in."); }
    }

    private async Task WaitForDiscordLogin(nint window)
    {
        for (var i = 0; i < 150 && !_open && machine.PowerSettings.DiscordEnabled; i++)
        {
            await Task.Delay(2000);
            if (_open) return;
            try
            {
                var state = await _discord.Call("qr");
                if (!state.TryGetProperty("signedIn", out var signedIn) || !signedIn.GetBoolean()) continue;
                var wasFront = Native.GetForegroundWindow() == window;
                // Close the login window to the tray; the client keeps running for calls.
                await _discord.Call("close");
                if (wasFront && !_open)
                {
                    _view!.Show("Discord");
                    Toggle("Discord signed in");
                }
                return;
            }
            catch (Exception) { /* Login can briefly navigate or reconnect. */ }
        }
    }

    public async void Close() => await ClosePanel();

    private async Task ClosePanel()
    {
        if (!_open || _moving) return;
        _moving = true;
        _overlay.PanelOpen = _overlay.Preview = false;
        if (_pads is not null) _pads.PanelOpen = false;
        await _view!.SlideOut();
        // Else the game gets the press that closed the panel.
        if (machine.Game is { Paused: true }) for (var i = 0; i < 100 && _pads is { AnyHeld: true }; i++) await Task.Delay(20);
        machine.GameGoesOn();
        var mine = OperatingSystem.IsWindows() && _window!.TryGetPlatformHandle()?.Handle == Native.GetForegroundWindow();
        // Give the focus back only if the user has not gone somewhere else.
        // Not to the taskbar: it stays on the screen as long as it is the active one.
        if (mine && _before != 0 && Native.IsWindowVisible(_before) && !Native.IsTaskbar(_before)) Native.SetForegroundWindow(_before);
        _window!.Hide();
        _taskbar.Stop();
        if (OperatingSystem.IsWindows()) Taskbar.Back();
        _open = _moving = false;
        if (OperatingSystem.IsWindows()) DispatcherTimer.RunOnce(() => Log.Add($"Panel closed. In front: {Native.ProcessName(Native.GetForegroundWindow())}"), TimeSpan.FromMilliseconds(150));
    }

    private void Save()
    {
        try
        {
            var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), $"AtlasControl-test-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            File.WriteAllText(file, Log.Report(machine));
            _view!.LastSaved = $"Saved in Documents as {Path.GetFileName(file)}";
        }
        catch (Exception e) { _view!.LastSaved = $"Could not save: {e.Message}"; }
    }
}

/// <summary>A short message at the top that never takes the focus.</summary>
internal static class Toast
{
    private static Window? _window;
    private static TextBlock? _title, _text;
    private static int _shown;

    public static void Show(string title, string text)
    {
        if (_window is null)
        {
            _title = Ui.Text("", 16, bold: true);
            _text = Ui.Text("", 14, Ui.Dim);
            _title.HorizontalAlignment = _text.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
            _window = new Window
            {
                WindowDecorations = WindowDecorations.None, ShowInTaskbar = false, Topmost = true, ShowActivated = false, Focusable = false, CanResize = false, SizeToContent = SizeToContent.WidthAndHeight,
                Background = Brushes.Transparent, TransparencyLevelHint = [WindowTransparencyLevel.Transparent], WindowStartupLocation = WindowStartupLocation.Manual,
                Content = new Border { Background = Ui.Back, CornerRadius = new(10), Padding = new(20, 10), Child = new StackPanel { Children = { _title, _text } } }
            };
            // Clicks go through it, and it never comes to the front.
            if (OperatingSystem.IsWindows())
                _window.Opened += (_, _) => { if (_window.TryGetPlatformHandle()?.Handle is { } h) Native.LetThrough(h); };
        }
        _title!.Text = title;
        _text!.Text = text;
        _window.Show();
        if (_window.Screens.Primary is { } s) _window.Position = new(s.Bounds.X + (int)(s.Bounds.Width - _window.Bounds.Width * s.Scaling) / 2, s.Bounds.Y + (int)(18 * s.Scaling));
        var mine = ++_shown;
        DispatcherTimer.RunOnce(() => { if (mine == _shown) _window.Hide(); }, TimeSpan.FromSeconds(2));
    }
}
