using AtlasControl;
using AtlasControl.Core;
using AtlasControl.Windows;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

public class PanelTests
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(PanelTests));

    private static Task Run(Func<PanelView, Window, Task> test, IMachine? machine = null) => Session.Dispatch(async () =>
    {
        var view = new PanelView(machine ?? new ExampleMachine());
        var window = new Window { Width = 1280, Height = 800, Content = view, Background = Brush.Parse("#2F6F73") };
        window.Show();
        view.SlideIn();
        await Settle(400);
        await test(view, window);
        window.Close();
        return true;
    }, CancellationToken.None);

    private static async Task Settle(int ms = 80)
    {
        for (var end = Environment.TickCount64 + ms; Environment.TickCount64 < end;)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(15);
        }
    }

    private static void Picture(Window w, string name)
    {
        if (Environment.GetEnvironmentVariable("PICTURES") is not { Length: > 0 } folder) return;
        w.CaptureRenderedFrame()!.Save(Path.Combine(folder, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    private static string AllText(Visual v) => string.Join("\n", v.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));

    [Fact]
    public Task Every_tab_opens_with_the_bumpers() => Run(async (view, window) =>
    {
        foreach (var tab in PanelView.Tabs)
        {
            Assert.Equal(tab, view.Tab);
            Picture(window, tab);
            view.Press(Pad.RB);
            await Settle();
        }
        Assert.Equal("Power", view.Tab);
        view.Press(Pad.LB);
        Assert.Equal("Windows", view.Tab);
    });

    [Fact]
    public Task Services_open_with_a_controller_and_B_goes_back() => Run(async (view, window) =>
    {
        view.Show("Windows");
        await Settle(400);
        for (var i = 0; i < 12 && Avalonia.Automation.AutomationProperties.GetName(view.GetVisualDescendants().OfType<Control>().First(c => c.IsFocused)) != "Windows services"; i++) { view.Press(Pad.Down); await Settle(30); }
        view.Press(Pad.A);
        await Settle(500);
        Assert.True(view.HasPage);
        Assert.Contains("Print Spooler", AllText(view));
        Assert.Contains("You lose: Printing", AllText(view));
        Picture(window, "Services");
        for (var i = 0; i < 9; i++) { view.Press(Pad.Down); await Settle(30); }
        Picture(window, "Services-down");
        view.Press(Pad.B);
        await Settle();
        Assert.False(view.HasPage);
        Assert.Equal("Windows", view.Tab);
        var closed = false;
        view.CloseAsked += () => closed = true;
        view.Press(Pad.B);
        Assert.True(closed);
    });

    [Fact]
    public Task The_frame_shows_where_the_controller_is() => Run(async (view, window) =>
    {
        foreach (var tab in new[] { "Windows", "Controls" })
        {
            view.Show(tab);
            await Settle(600);
            Picture(window, "Frame-" + tab);
            var item = Assert.Single(view.GetVisualDescendants().OfType<Control>(), c => c.IsFocused);
            var frame = view.Frame!.Value;
            Assert.Equal(item.Bounds.Width + 6, frame.Width, 1.0);
            Assert.Equal(item.Bounds.Height + 6, frame.Height, 1.0);
        }
        window.MouseDown(new Point(1000, 740), Avalonia.Input.MouseButton.Left);
        Assert.Null(view.Frame);
        view.Press(Pad.Down);
        Assert.NotNull(view.Frame);
    });

    [Fact]
    public Task Desktop_mode_and_keyboard_can_be_reached() => Run(async (view, window) =>
    {
        bool? desktop = null;
        var keyboard = false;
        view.DesktopModeAsked += on => desktop = on;
        view.KeyboardAsked += () => keyboard = true;
        view.Show("Controls");
        await Settle();
        view.Press(Pad.A);
        Assert.True(desktop);
        view.Press(Pad.Down);
        await Settle();
        view.Press(Pad.A);
        Assert.True(keyboard);
    });

    [Fact]
    public Task The_Predator_button_switch_can_be_reached() => Run(async (view, window) =>
    {
        bool? only = null;
        view.OnlyAtlasControlAsked += on => only = on;
        view.Show("Controls");
        await Settle();
        await Settle(200);
        // The last row opens PredatorSense's own page.
        for (var i = 0; i < 9; i++) { view.Press(Pad.Down); await Settle(30); }
        view.Press(Pad.A);
        await Settle(100);
        Assert.True(view.HasPage);
        view.Press(Pad.Down);
        await Settle(30);
        Picture(window, "Button-switch");
        view.Press(Pad.A);
        Assert.True(only);
    });

    [Theory]
    [InlineData(@"""C:\Program Files\AtlasControl\AtlasControl.Launcher.exe"" ""C:\Program Files\PredatorHandheld\Prerequisites\PredatorHandheldLauncher.exe""", "")]
    [InlineData(@"""C:\Program Files\AtlasControl\AtlasControl.Launcher.exe"" C:\Program Files\PredatorHandheld\Prerequisites\PredatorHandheldLauncher.exe", "")]
    [InlineData(@"""C:\Program Files\AtlasControl\AtlasControl.Launcher.exe"" ""C:\Program Files\PredatorHandheld\Prerequisites\PredatorHandheldLauncher.exe"" /launch-widget", "/launch-widget")]
    [InlineData(@"""C:\Program Files\AtlasControl\AtlasControl.Launcher.exe"" C:\Program Files\PredatorHandheld\Prerequisites\PredatorHandheldLauncher.exe /navigate gamepadcustom/Gamepad", "/navigate gamepadcustom/Gamepad")]
    [InlineData(@"""C:\Program Files\AtlasControl\AtlasControl.Launcher.exe""  /launch-widget", "/launch-widget")]
    [InlineData(@"""C:\Program Files\AtlasControl\AtlasControl.Launcher.exe"" ", "")]
    public void Only_a_short_press_is_kept_from_the_launcher(string line, string arguments)
    {
        Assert.Equal(arguments, LauncherCall.Arguments(line));
        Assert.Equal(arguments == "", LauncherCall.Skip(arguments, true));
        Assert.False(LauncherCall.Skip(arguments, false));
    }

    [Fact]
    public Task Power_mode_and_limits_change_with_a_controller()
    {
        var machine = new CountingMachine();
        return Run(async (view, window) =>
        {
            await Settle(200);
            Picture(window, "Power-now");
            Assert.Empty(machine.Asked);
            // Waits for the change itself, because a build machine can be slow.
            var seen = 0;
            async Task Next(string expected)
            {
                for (var end = Environment.TickCount64 + 8000; machine.Asked.Count == seen && Environment.TickCount64 < end;) await Settle(20);
                var at = view.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.IsFocused);
                Assert.True(machine.Asked.Count == ++seen && machine.Asked[^1] == expected,
                    $"Expected {expected}, asked: {string.Join(", ", machine.Asked)}. Focus: {at?.GetType().Name} {(at is null ? "" : Avalonia.Automation.AutomationProperties.GetName(at))}");
                await Settle(100);
            }
            // The presses count from the first button, so it must have the focus.
            Control? At() => view.GetVisualDescendants().OfType<Button>().FirstOrDefault(c => c.IsFocused && c.IsEffectivelyVisible);
            for (var i = 0; i < 100 && At() is null; i++) await Settle(50);
            Assert.NotNull(At());
            foreach (var press in new[] { Pad.Right, Pad.Right, Pad.A }) { view.Press(press); await Settle(50); }
            await Next("Balanced 15/15");
            view.Press(Pad.Down); await Settle(50); view.Press(Pad.A);
            await Next("Custom 15/15");
            // Three quick steps are one change, and short bursts follow the steady limit.
            view.Press(Pad.Down); await Settle(50);
            for (var i = 0; i < 3; i++) view.Press(Pad.Right);
            await Next("Custom 18/18");
            view.Press(Pad.Down); await Settle(50);
            for (var i = 0; i < 2; i++) view.Press(Pad.Right);
            await Next("Custom 18/20");
            view.Press(Pad.Left); view.Press(Pad.Left); view.Press(Pad.Left);
            await Next("Custom 18/18");
            Picture(window, "Power-custom");
            // The first one below is for the fans, then the CPU boost, and the next one for the battery.
            view.Press(Pad.Down); await Settle(50);
            view.Press(Pad.Down); await Settle(50);
            view.Press(Pad.Down); await Settle(50);
            view.Press(Pad.A); await Settle(100);
            Picture(window, "Power-list");
            for (var i = 0; i < 3; i++) { view.Press(Pad.Up); await Settle(30); }
            view.Press(Pad.A);
            await Next("80 %");
            Assert.Contains("Starts again below 75 %", AllText(view));
            await Settle(1300);
            Assert.Equal(6, machine.Asked.Count);
        }, machine);
    }

    [Fact]
    public Task Fans_can_be_chosen_after_the_service_is_there()
    {
        var machine = new CountingMachine();
        return Run(async (view, window) =>
        {
            bool? asked = null;
            view.FanControlAsked += on => asked = on;
            Button Find(string text) => view.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && Equals(b.Content, text));
            Button Named(string name) => view.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b) == name);
            async Task Choose(string name) { Named("Fans").Focus(); view.Press(Pad.A); await Settle(60); Named($"Fans {name}").Focus(); view.Press(Pad.A); await Settle(60); }
            async Task Press(string text) { Find(text).Focus(); await Settle(30); view.Press(Pad.A); await Settle(60); }
            view.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && AllText(b).StartsWith("Fans")).Focus();
            view.Press(Pad.A);
            await Settle(100);
            Assert.Contains("changes nothing but the speed of the two fans", AllText(view));
            await Press("Turn on");
            Picture(window, "Fans-off");
            Assert.True(asked);
            Assert.Empty(machine.Asked);

            machine.FanControl = true;
            view.Show("Power");
            await Settle(200);
            await Choose("Balance (fastest)");
            Assert.Equal("Balance 30/30/30/30/35/45/60/75/100", machine.Asked[^1]);
            Assert.Contains("% at 61 °C", AllText(view));
            await Choose("Your own curve");
            Picture(window, "Fans-own");
            // The points after it go up too
            Control Point(int degrees) => view.GetVisualDescendants().OfType<CurvePoint>().First(p => Avalonia.Automation.AutomationProperties.GetName(p) == $"Fans at {degrees} °C");
            view.Press(Pad.Down); await Settle(50);
            Assert.Contains(view.GetVisualDescendants().OfType<CurvePoint>(), p => p.IsFocused);
            for (var i = 0; i < 9 && !Point(50).IsFocused; i++) view.Press(Pad.Left);
            Assert.True(Point(50).IsFocused);
            // Down leaves the curve as long as no point is held.
            view.Press(Pad.Down); await Settle(50);
            Assert.Equal("Reset", (view.GetVisualDescendants().OfType<Button>().First(c => c.IsFocused)).Content);
            view.Press(Pad.Down); await Settle(50);
            Assert.StartsWith("CPU boost", Avalonia.Automation.AutomationProperties.GetName(view.GetVisualDescendants().OfType<Control>().First(c => c.IsFocused)));
            Point(50).Focus();
            view.Press(Pad.A); await Settle(50);
            Assert.Contains("50 °C: 35 %. Up and down", AllText(view));
            for (var i = 0; i < 12; i++) view.Press(Pad.Up);
            Assert.True(Point(50).IsFocused);
            await Settle(50);
            Picture(window, "Fans-hold");
            var closed = false;
            view.CloseAsked += () => closed = true;
            // B lets go of the point first.
            view.Press(Pad.B);
            Assert.False(closed);
            for (var end = Environment.TickCount64 + 8000; machine.Asked.Count == 2 && Environment.TickCount64 < end;) await Settle(20);
            Assert.Equal("Own 30/30/30/30/47/47/60/75/100", machine.Asked[^1]);
            Assert.Equal(3, machine.Asked.Count);
            // With a finger: the one at 80 °C up to the top
            var p80 = Point(80);
            var from = p80.TranslatePoint(new(17, 17), window)!.Value;
            window.MouseDown(from, Avalonia.Input.MouseButton.Left);
            window.MouseMove(from.WithY(from.Y - 60));
            window.MouseUp(from.WithY(from.Y - 60), Avalonia.Input.MouseButton.Left);
            for (var end = Environment.TickCount64 + 8000; machine.Asked.Count == 3 && Environment.TickCount64 < end;) await Settle(20);
            Assert.Equal("Own 30/30/30/30/47/47/60/100/100", machine.Asked[^1]);
            await Press("Reset");
            Assert.Equal("Own 30/30/30/30/35/45/60/75/100", machine.Asked[^1]);
        }, machine);
    }

    [Fact]
    public Task PredatorSense_can_be_turned_off()
    {
        var machine = new CountingMachine();
        return Run(async (view, window) =>
        {
            bool? asked = null;
            view.AcerAsked += on => asked = on;
            ToggleSwitch Find(string name) => view.GetVisualDescendants().OfType<Grid>().Where(g => g.IsEffectivelyVisible && AllText(g).StartsWith(name)).SelectMany(g => g.GetVisualDescendants().OfType<ToggleSwitch>()).First();
            async Task Press(string name) { Find(name).Focus(); await Settle(30); view.Press(Pad.A); await Settle(120); }
            async Task Open(string name) { await Settle(50); view.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && AllText(b).StartsWith(name)).Focus(); view.Press(Pad.A); await Settle(120); }
            view.Show("Controls");
            await Settle(200);
            Assert.Empty(machine.Asked);
            await Open("M1 and M2");
            await Press("Use them as shortcuts");
            Assert.Equal(["Shortcuts True"], machine.Asked);
            Assert.True(Find("Use them as shortcuts").IsChecked);
            view.Show("Controls");
            await Open("PredatorSense");
            Assert.Contains("Nothing is removed", AllText(view));
            await Press("Use Atlas Control without it");
            Picture(window, "Predator");
            Assert.False(asked);
            machine.Acer = AcerState.Off;
            view.Show("Controls");
            await Settle(200);
            Assert.Contains("Turned off", AllText(view));
            await Open("PredatorSense");
            Assert.True(Find("Use Atlas Control without it").IsChecked);
            await Press("Use Atlas Control without it");
            Assert.True(asked);
            machine.Acer = AcerState.PartlyOff;
            view.Show("Controls");
            await Settle(100);
            Assert.Contains("Some of it came back", AllText(view));
            // A freshly installed Windows
            machine.Acer = AcerState.NotInstalled;
            view.Show("Controls");
            await Settle(100);
            Assert.DoesNotContain("PredatorSense", AllText(view));
            Assert.Single(machine.Asked);
        }, machine);
    }

    [Fact]
    public Task Lights_can_be_chosen_with_a_controller()
    {
        var machine = new CountingMachine();
        return Run(async (view, window) =>
        {
            Button Named(string name) => view.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && (b.Content as string == name || Avalonia.Automation.AutomationProperties.GetName(b) == name));
            async Task Press(string name) { Named(name).Focus(); await Settle(30); view.Press(Pad.A); await Settle(500); }
            view.Show("Lights");
            await Settle(100);
            Assert.DoesNotContain("Rainbow", AllText(view));
            view.GetVisualDescendants().OfType<ToggleSwitch>().First(t => t.IsEffectivelyVisible).Focus();
            view.Press(Pad.A);
            await Settle(500);
            Assert.Equal("Lights True Solid #00aaff #00aaff #00aaff 60 10", machine.Asked.Single());
            Picture(window, "Lights-on");
            // Brightness is seen without scrolling, and reached with the controller.
            foreach (var name in new[] { "Rings", "Back light" })
            {
                var s = view.GetVisualDescendants().OfType<Slider>().First(x => Avalonia.Automation.AutomationProperties.GetName(x) == name);
                Assert.True(s.TranslatePoint(new(0, s.Bounds.Height), view)!.Value.Y < 750, name);
            }
            for (var i = 0; i < 5; i++) { view.Press(Pad.Down); await Settle(30); }
            Assert.Equal("Rings", view.GetVisualDescendants().OfType<Slider>().Where(x => x.IsFocused).Select(Avalonia.Automation.AutomationProperties.GetName).SingleOrDefault());
            await Press("Red");
            Assert.Equal("Lights True Solid #ff0000 #ff0000 #00aaff 60 10", machine.Asked[^1]);
            await Press("Back");
            await Press("Green");
            Assert.Equal("Lights True Solid #ff0000 #ff0000 #00ff00 60 10", machine.Asked[^1]);
            var before = machine.Asked.Count;
            var slider = view.GetVisualDescendants().OfType<Slider>().First(s => s.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(s) == "Rings");
            slider.Focus();
            for (var i = 0; i < 4; i++) { view.Press(Pad.Right); await Settle(30); }
            // A busy computer can need longer. Then a moment more, because only one may come.
            for (var i = 0; i < 50 && machine.Asked.Count == before; i++) await Settle(100);
            await Settle(500);
            Assert.Equal((before + 1, "Lights True Solid #ff0000 #ff0000 #00ff00 80 10"), (machine.Asked.Count, machine.Asked[^1]));
            await Press("Two colours");
            Picture(window, "Lights-two");
            Assert.NotNull(Named("Second"));
            await Press("Ambilight");
            Assert.StartsWith("Lights True Screen", machine.Asked[^1]);
            Assert.DoesNotContain("Speed", AllText(view));
            Picture(window, "Lights-ambilight");
            await Press("Lights off");
            Assert.DoesNotContain("Brightness", AllText(view));
        }, machine);
    }

    [Fact]
    public Task Pad_buttons_go_back_unless_they_are_kept()
    {
        PadPages.Second = TimeSpan.FromMilliseconds(250);
        var machine = new CountingMachine();
        return Run(async (view, window) =>
        {
            Button Named(string name) => view.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && (b.Content as string == name || Avalonia.Automation.AutomationProperties.GetName(b) == name || b.Content is Visual v && AllText(v).StartsWith(name)));
            async Task Press(string name) { Named(name).Focus(); await Settle(30); view.Press(Pad.A); await Settle(300); }
            view.Show("Controls");
            await Settle(100);
            await Press("Buttons");
            Picture(window, "Pad-buttons");
            await Press("M1 works as");
            Picture(window, "Pad-pick");
            await Press("A");
            Assert.Equal(["Try M1=9"], machine.Asked);
            Assert.Contains("Keep these buttons?", AllText(view));
            Picture(window, "Pad-keep");
            // Keep is chosen already, so A is enough.
            view.Press(Pad.A);
            await Settle(300);
            Assert.Equal(["Try M1=9", "Keep M1=9"], machine.Asked);
            Assert.DoesNotContain("Keep these buttons?", AllText(view));
            view.GetVisualDescendants().OfType<ToggleSwitch>().First(t => t.IsEffectivelyVisible).IsChecked = true;
            await Settle(300);
            Assert.Equal("Try M1=9 A=10 B=9 X=12 Y=11", machine.Asked[^1]);
            Assert.Equal([PadField.M1], machine.PowerSettings.Pad.Keys);
            // Somewhere else in the panel meanwhile
            view.Show("Lights");
            await Settle(PadPages.TrialSeconds * 250 + 1000);
            Assert.Equal("Try M1=9", machine.Asked[^1]);
            Assert.Equal("Lights", view.Tab);
            Assert.Contains("Own lights", AllText(view));
        }, machine);
    }

    [Fact]
    public Task Keyboard_keys_and_shortcuts_can_be_chosen()
    {
        PadPages.Second = TimeSpan.FromMilliseconds(250);
        var machine = new CountingMachine();
        return Run(async (view, window) =>
        {
            Button Named(string name) => view.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && (b.Content as string == name || Avalonia.Automation.AutomationProperties.GetName(b) == name || b.Content is Visual v && AllText(v).StartsWith(name)));
            async Task Press(string name) { Named(name).Focus(); await Settle(30); view.Press(Pad.A); await Settle(300); }
            view.Show("Controls");
            await Settle(100);
            await Press("M1 and M2");
            Assert.DoesNotContain("M1 + RB", AllText(view));
            view.GetVisualDescendants().OfType<ToggleSwitch>().Single(t => t.IsEffectivelyVisible).Focus();
            view.Press(Pad.A);
            await Settle(300);
            Picture(window, "Keys-list");
            Assert.Equal(["Shortcuts True"], machine.Asked);
            Assert.Contains("M1 + RB", AllText(view));
            await Press("M2 does");
            await Press("Keyboard key");
            Picture(window, "Keys-pick");
            await Press("Key Insert");
            Assert.Equal("Keys M2=122", machine.Asked[^1]);
            Assert.Equal("Insert", Named("M2 does").Content);
            await Press("M1 + X does");
            await Press("Keyboard key");
            await Press("Hold Ctrl");
            await Press("Key C");
            Assert.Equal("Ctrl + C", Named("M1 + X does").Content);
            await Press("M1 + RB does");
            Picture(window, "Keys-action");
            await Press("Nothing");
            Assert.Equal(0, machine.PowerSettings.ShortcutKeys["M1 + RB"]);
            Assert.DoesNotContain("Left click", AllText(view));
            view.Press(Pad.B);
            await Settle(100);
            // The controller sends these itself.
            await Press("Buttons");
            await Press("Right stick press works as");
            await Press("Keyboard or mouse");
            Assert.Contains("Left click", AllText(view));
            await Press("Key F10");
            Assert.Equal("Try RightStickPress=60", machine.Asked[^1]);
            Assert.Equal("F10", Named("Right stick press works as").Content);
            view.Press(Pad.A);
            await Settle(300);
            Assert.Equal("Keep RightStickPress=60", machine.Asked[^1]);
        }, machine);
    }

    [Fact]
    public void Events_are_kept_in_a_file()
    {
        var folder = Directory.CreateTempSubdirectory("atlas-events").FullName;
        var file = Path.Combine(folder, "new", "events.txt");
        try
        {
            Log.Keep(file);
            Log.Add("First run");
            // Can be read while the app runs, and a second start adds to it.
            Assert.Contains("First run", Read(file));
            Log.Keep(file);
            Log.Add("Second run");
            Assert.Matches(@"\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3}  First run[\s\S]*Second run", Read(file));
            Log.Add(new string('x', 600_000));
            Log.Keep(file);
            Log.Add("Third run");
            Assert.DoesNotContain("First run", Read(file));
            Assert.Contains("Second run", Read(Path.Combine(folder, "new", "events.before.txt")));
        }
        finally
        {
            Log.Keep(Path.Combine(folder, "end.txt"));
            Directory.Delete(Path.Combine(folder, "new"), true);
        }

        static string Read(string f) { using var r = new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)); return r.ReadToEnd(); }
    }

    [Fact]
    public Task Overlay_can_be_chosen()
    {
        var machine = new CountingMachine();
        return Run(async (view, window) =>
        {
            Button Named(string name) => view.GetVisualDescendants().OfType<Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == name);
            async Task Press(string name) { Named(name).Focus(); await Settle(30); view.Press(Pad.A); await Settle(100); }
            var changed = 0;
            view.OverlayChanged += () => changed++;
            view.Show("Overlay");
            await Settle(400);
            await Press("Overlay 3");
            Picture(window, "Overlay-tab");
            await Press("Place");
            await Press("Place Top right");
            view.GetVisualDescendants().OfType<Slider>().First().Focus();
            view.Press(Pad.Right);
            await Settle(100);
            Assert.Equal(["Overlay 3 TopLeft 100 60 True", "Overlay 3 TopRight 100 60 True", "Overlay 3 TopRight 110 60 True"], machine.Asked);
            Assert.Equal(3, changed);
            await Press("Smooth line");
            Picture(window, "Overlay-list");
            await Press("Smooth line 120 a second");
            Assert.Equal(120, machine.PowerSettings.Overlay.Smooth);
            Assert.DoesNotContain("Count frames", AllText(view));
            machine.FrameRight = FrameRight.No;
            bool? asked = null;
            view.FrameRightAsked += on => asked = on;
            view.Show("Overlay");
            await Settle(100);
            Picture(window, "Overlay-right");
            view.GetVisualDescendants().OfType<ToggleSwitch>().First(t => t.IsEffectivelyVisible).IsChecked = true;
            Assert.True(asked);
        }, machine);
    }

    [Fact]
    public Task Overlay_has_four_levels() => Run(async (_, window) =>
    {
        var stack = new StackPanel { Spacing = 12, Margin = new(12), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        window.Content = stack;
        window.Height = 1100;
        var views = new List<OverlayView>();
        foreach (var (level, background) in new[] { (1, 60), (2, 60), (2, 0), (3, 60), (4, 0) })
        {
            var v = new OverlayView { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
            v.Update(ExampleMachine.Overlay, new() { Level = level, Background = background });
            views.Add(v);
            stack.Children.Add(v);
        }
        await Settle(200);
        Picture(window, "Overlay-levels");
        Assert.Equal("FPS 60", views[0].Text);
        Assert.Contains("GPU 82 % 14 W 2,050 MHz", views[3].Text);
        Assert.Contains("Cores 44 % 38 % 29 % 21 %", views[4].Text);
        Assert.Contains("FPS 60 low 52 16.7 ms", views[4].Text);
        Assert.True(views[1].Bounds.Width < 1280 / 1.0, "the line fits on the screen of the Atlas");
        var before = views[3].Bounds.Size;
        views[3].Update(ExampleMachine.Overlay, new() { Level = 3, Size = 150 });
        views[3].Update(ExampleMachine.Overlay with { Frames = null, BatteryLeft = null }, new() { Level = 3, Size = 150 });
        await Settle(100);
        Assert.Equal(before.Width * 1.5, views[3].Bounds.Width, 1.0);
    });

    [Fact]
    public Task Overlay_line_moves_without_new_text() => Run((_, _) =>
    {
        var view = new OverlayView();
        var second = System.Diagnostics.Stopwatch.Frequency;
        foreach (var (level, size) in new[] { (2, 100), (3, 100), (4, 150) })
        {
            view.Update(ExampleMachine.Overlay, new() { Level = level, Size = size });
            var p = OverlayPicture.Of(view, 1.5);
            using var bitmap = new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(p.Width, p.Height, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Premul));
            using var canvas = new SkiaSharp.SKCanvas(bitmap);
            System.Runtime.InteropServices.Marshal.Copy(p.Pixels, 0, bitmap.GetPixels(), p.Pixels.Length);
            var at = ExampleMachine.Overlay.Frames!.At;
            double normal = 0;
            byte[] Paint(double later) { p.PaintLine(bitmap.GetPixels(), canvas, at, at[^1] + (long)(later * second), ref normal); return bitmap.Bytes; }
            var (first, same, next, gone) = (Paint(0), Paint(0), Paint(1 / 120.0), Paint(4));
            if (Environment.GetEnvironmentVariable("PICTURES") is { Length: > 0 } folder)
            {
                Paint(0.15);
                using var file = File.Create(Path.Combine(folder, $"Overlay-real-{level}.png"));
                bitmap.Encode(file, SkiaSharp.SKEncodedImageFormat.Png, 100);
            }
            Assert.NotEqual(p.Pixels, first);
            Assert.Equal(first, same);
            // One step on a screen with 120 pictures a second
            Assert.NotEqual(first, next);
            // Only the line's own place changes, and nothing stays behind.
            Assert.All(Enumerable.Range(0, first.Length / 4).Where(i => !first.AsSpan(i * 4, 4).SequenceEqual(p.Pixels.AsSpan(i * 4, 4))), i => Assert.True(p.Line.Contains(i % p.Width, i / p.Width)));
            Assert.Equal(p.Pixels, gone);
        }
        view.Update(ExampleMachine.Overlay, new() { Level = 2, Size = 150 });
        Assert.InRange(OverlayPicture.Of(view, 2, 1904).Width, 1890, 1904);
        Assert.True(OverlayPicture.Moves([0, 1, 2], second));
        Assert.False(OverlayPicture.Moves([0, 1, 2], 5 * second));
        view.Update(ExampleMachine.Overlay, new() { Level = 1 });
        Assert.Equal(0, OverlayPicture.Of(view, 1.5).Line.Width);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Pad_vibration_and_sticks()
    {
        var machine = new CountingMachine();
        return Run(async (view, window) =>
        {
            Button Named(string name) => view.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && (b.Content as string == name || b.Content is Visual v && AllText(v).StartsWith(name)));
            async Task Press(string name) { Named(name).Focus(); await Settle(30); view.Press(Pad.A); await Settle(300); }
            async Task Move(string name, Pad to, int times)
            {
                view.GetVisualDescendants().OfType<Slider>().First(s => Avalonia.Automation.AutomationProperties.GetName(s) == name).Focus();
                // Without waiting, because on a slow computer that would be more than one change.
                var before = machine.Asked.Count;
                for (var i = 0; i < times; i++) view.Press(to);
                // The change comes a moment later, and on a slow computer later than that.
                for (var end = Environment.TickCount64 + 8000; machine.Asked.Count == before && Environment.TickCount64 < end;) await Settle(50);
                await Settle(700);
            }
            view.Show("Controls");
            await Settle(100);
            await Press("Vibration");
            Picture(window, "Pad-vibration");
            await Move("Left motor", Pad.Right, 3);
            Assert.Equal(["Keep VibrationLeft=65"], machine.Asked);
            await Move("Left motor", Pad.Left, 20);
            Assert.Equal("Keep VibrationLeft=1", machine.Asked[^1]);
            await Press("Test");
            Assert.Equal("Test", machine.Asked[^1]);
            view.Press(Pad.B);
            await Settle(100);
            Assert.Contains("Desktop mode", AllText(view));
            await Press("Sticks and triggers");
            Picture(window, "Pad-sticks");
            await Move("Right stick Still in the middle", Pad.Right, 4);
            Assert.Equal("Keep VibrationLeft=1 RightStickDead=9", machine.Asked[^1]);
            await Press("Put back");
            Assert.Equal("Keep VibrationLeft=1", machine.Asked[^1]);
            Assert.Equal(5, view.GetVisualDescendants().OfType<Slider>().First(s => Avalonia.Automation.AutomationProperties.GetName(s) == "Right stick Still in the middle").Value);
        }, machine);
    }

    [Fact]
    public Task Games_can_be_paused_and_left_out()
    {
        var machine = new CountingMachine();
        return Run(async (view, window) =>
        {
            ToggleSwitch? Find(string name) => view.GetVisualDescendants().OfType<Grid>().Where(g => g.IsEffectivelyVisible && AllText(g).StartsWith(name)).SelectMany(g => g.GetVisualDescendants().OfType<ToggleSwitch>()).FirstOrDefault();
            async Task Press(string name) { Find(name)!.Focus(); await Settle(30); view.Press(Pad.A); await Settle(1300); }
            view.Show("Controls");
            await Settle(200);
            Assert.False(Find("Pause the game while")!.IsChecked);
            machine.Game = new("Example Game", false, false, null);
            await Press("Pause the game while");
            Assert.Contains("Paused now", AllText(view));
            Assert.True(Find("Pause the game while")!.IsFocused);
            Picture(window, "Pause");
            await Press("Pause Example Game");
            Assert.Equal(["Pause True", "Leave out Example Game True"], machine.Asked);
            Assert.Contains("Keeps running", AllText(view));
            Assert.True(Find("Pause Example Game")!.IsFocused);
            machine.Game = new("Example Game", false, false, "It has anti-cheat");
            await Settle(1300);
            Assert.Contains("Never paused. It has anti-cheat", AllText(view));
            Assert.Null(Find("Pause Example Game"));
        }, machine);
    }

    private sealed class CountingMachine : IMachine
    {
        private readonly ExampleMachine _m = new();
        public readonly List<string> Asked = [];
        public string? Choose(PowerChoice choice, int steady, int brief) { Asked.Add($"{choice} {steady}/{brief}"); return _m.Choose(choice, steady, brief); }
        public PowerSettings PowerSettings => _m.PowerSettings;
        public void KeepPower() { }
        public ISystem More => _m.More; public ExampleSystem Example => (ExampleSystem)_m.More;
        public void ReleasePower() { }
        public bool? FanControl { get; set; } = false;
        public bool FanControlIsOld => false;
        public string? SetFanControl(bool on) => null;
        public FanStatus? Fans => _m.Fans;
        public void SetFans(FanChoice choice, int[] own) { Asked.Add($"{choice} {string.Join("/", own)}"); _m.SetFans(choice, own); }
        public BackKeyMode? BackKeys() => _m.BackKeys();
        public string? SetShortcuts(bool on) { Asked.Add($"Shortcuts {on}"); return _m.SetShortcuts(on); }
        public void SetShortcutKeys(Dictionary<string, int> own) { Asked.Add($"Keys {string.Join(" ", own.Select(x => $"{x.Key}={x.Value}"))}"); _m.SetShortcutKeys(own); }
        public LimiterState Limiter { get => _m.Limiter; set => _m.Limiter = value; }
        public string? SetUpLimiter(bool on) => _m.SetUpLimiter(on);
        public string? LimitProblem;
        public string? SetFpsLimit(int fps) { Asked.Add($"Limit {fps}"); return LimitProblem ?? _m.SetFpsLimit(fps); }
        public bool? LimiterStaysOut => _m.LimiterStaysOut;
        public string? SetLimiterStaysOut(bool on) { Asked.Add($"Stays out {on}"); return _m.SetLimiterStaysOut(on); }
        public AcerState Acer { get; set; } = AcerState.On;
        public string? SetAcer(bool on) => null;
        public bool StartsWithWindows { get; set; }
        public string? SetLights(LightSettings l) { Asked.Add($"Lights {l.Enabled} {l.Effect} {l.Left} {l.Right} {l.Logo} {l.Brightness} {l.Speed}"); return _m.SetLights(l); }
        public Dictionary<PadField, int>? ReadPad() => _m.ReadPad();
        public string? SetPad(Dictionary<PadField, int> v, bool keep) { Asked.Add($"{(keep ? "Keep" : "Try")} {string.Join(" ", v.Select(x => $"{x.Key}={x.Value}"))}".Trim()); return _m.SetPad(v, keep); }
        public void TestVibration() => Asked.Add("Test");
        public OverlayValues ReadOverlay(int level, bool preview) => _m.ReadOverlay(level, preview);
        public FrameValues? ReadFrames() => _m.ReadFrames();
        public void StopOverlay() { }
        public void SetOverlay(OverlaySettings o) { Asked.Add($"Overlay {o.Level} {o.Place} {o.Size} {o.Background} {o.OnlyInGames}"); _m.SetOverlay(o); }
        public FrameRight FrameRight { get => _m.FrameRight; set => _m.FrameRight = value; }
        public string? SetFrameRight(bool on) => _m.SetFrameRight(on);
        public DrawsWith GameDraws { set => _m.GameDraws = value; }
        public GraphicsValues? ReadGraphics() => _m.ReadGraphics();
        public string? SetGraphics(GraphicsField f, int v) { Asked.Add($"{f} {v}"); return _m.SetGraphics(f, v); }
        public string? SetOwnGraphics(bool on) { Asked.Add($"Own {on}"); return _m.SetOwnGraphics(on); }
        public GameBehind? Game { get => _m.Game; set => _m.Game = value; }
        public void SetPauseGames(bool on) { Asked.Add($"Pause {on}"); _m.SetPauseGames(on); }
        public void SetLeftOut(string game, bool leftOut) { Asked.Add($"Leave out {game} {leftOut}"); _m.SetLeftOut(game, leftOut); }
        public void LookAtGame(nint window) { }
        public void PauseGame() { }
        public void GameGoesOn() { }
        public string? SetCharge(int percent) { Asked.Add($"{percent} %"); return _m.SetCharge(percent); }
        public MachineInfo Info => _m.Info;
        public LiveValues Live() => _m.Live();
        public PowerValues? Power() => _m.Power();
        public ScreenInfo? Screen() => _m.Screen();
        public DriverValues Driver { get => _m.Driver; set => _m.Driver = value; }
        public void LookForDriver() { }
        public string? InstallDriver(bool noPoint) => _m.InstallDriver(noPoint);
        public void OpenDriverPage() => Asked.Add("Page");
        public bool OtherScreen { set => _m.OtherScreen = value; }
        public ScreenValues ReadScreen() => _m.ReadScreen();
        public string? SetScreen(ScreenMode mode, bool keep) { Asked.Add($"{mode.Width} {mode.Height} {mode.Hz} {(keep ? "keep" : "try")}"); return _m.SetScreen(mode, keep); }
        public string? SetBrightness(int percent) { Asked.Add($"Bright {percent}"); return _m.SetBrightness(percent); }
        public string? SetVrr(bool on) { Asked.Add($"VRR {on}"); return _m.SetVrr(on); }
        public List<ServiceRow> Services() => _m.Services();
        public WindowsValues Windows { set => _m.Windows = value; }
        public WindowsValues ReadWindows() => _m.ReadWindows();
        public string? SetRadios(bool? wifi, bool? bluetooth) { Asked.Add($"Radios {wifi?.ToString() ?? "-"} {bluetooth?.ToString() ?? "-"}"); return _m.SetRadios(wifi, bluetooth); }
        public List<BluetoothThing> BluetoothThings() => _m.BluetoothThings();
        public string? SetVolume(int percent) { Asked.Add($"Volume {percent}"); return _m.SetVolume(percent); }
        public string? SetMicrophone(bool on) { Asked.Add($"Mic {on}"); return _m.SetMicrophone(on); }
        public string? SetOutput(string id) { Asked.Add($"Output {id}"); return _m.SetOutput(id); }
        public string? SetHdr(bool on) { Asked.Add($"HDR {on}"); return _m.SetHdr(on); }
        public string? SetHibernate(int minutes) { Asked.Add($"Hibernate {minutes}"); return _m.SetHibernate(minutes); }
        public string? Leave(Leaving how) { Asked.Add($"{how}"); return null; }
        public string? SetService(string? id, bool on) { Asked.Add($"Service {id ?? "all"} {on}"); return _m.SetService(id, on); }
        public bool? CpuBoost => _m.CpuBoost;
        public string? SetCpuBoost(bool on) { Asked.Add($"Boost {on}"); return _m.SetCpuBoost(on); }
        public string? SetPicture(PictureLook look) { Asked.Add($"Picture {look}"); return _m.SetPicture(look); }
        public void SetDocked(PowerChoice choice) { Asked.Add($"Docked {choice}"); _m.SetDocked(choice); }
        public OptiScaler Opti => _m.Opti;
        public string? OptiStep { get => _m.OptiStep; set => _m.OptiStep = value; }
        public string? AddOptiScaler(OptiGame game, string folder, string dll, OptiUpscaler u, bool nightly) { Asked.Add($"Add {game.Name} {folder} {dll} {u} {nightly}"); return _m.AddOptiScaler(game, folder, dll, u, nightly); }
        public string? BackToStock() { Asked.Add("Stock"); return null; }
        public string ToggleKeyboard() => "";
        public void OpenSettings(string page) { }
        public IReadOnlyList<string> Details() => [];
        public bool? OnlyAtlasControl => null;
        public string? SetOnlyAtlasControl(bool on) => null;
    }

    [Fact]
    public Task Windows_settings_change_with_a_controller()
    {
        var machine = new CountingMachine();
        return Run(async (view, window) =>
        {
            Control Named(string name) => view.GetVisualDescendants().OfType<Control>().First(b => Equals(b.Tag, Ui.Nav) && b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b) == name);
            async Task Press(string name) { Named(name).Focus(); await Settle(30); view.Press(Pad.A); await Settle(300); }
            List<string> asked = [];
            // What the app does with it: out of the way, and then the change
            view.ChangeAsked += (doing, change, done) => { asked.Add(done); change(); };
            view.Show("Windows");
            await Settle(400);
            Picture(window, "Windows-tab");
            // Something is connected, so Bluetooth asks. Keep has the focus.
            await Press("Bluetooth");
            Assert.Contains("Keep Bluetooth off?", AllText(view));
            Assert.True(Named("Keep").IsFocused);
            Picture(window, "Windows-keep");
            await Press("Turn on");
            Assert.True(!AllText(view).Contains("Keep Bluetooth off?") && Named("Bluetooth").IsFocused);
            Assert.Equal(["Radios - False", "Radios - True"], machine.Asked);
            machine.Asked.Clear();
            // Nothing is connected now, so nothing is asked.
            await Press("Flight mode");
            Assert.DoesNotContain("Keep Bluetooth off?", AllText(view));
            await Press("Flight mode");
            Named("Volume").Focus(); await Settle(30);
            view.Press(Pad.Right); await Settle(200);
            await Press("Microphone");
            await Press("Sound comes from"); await Press("Sound comes from Headphones (Example)");
            await Press("HDR");
            Assert.Equal(["Radios False False", "Radios True True", "Volume 50", "Mic False", "Output b", "HDR True"], machine.Asked);
            machine.Asked.Clear();
            // The first time it needs administrator rights.
            await Press("Hibernate after sleep"); await Press("Hibernate after sleep 2 hours");
            Assert.True(asked is ["Hibernation is on"] && machine.Asked is ["Hibernate 120"]);
            view.Show("Windows"); await Settle(300);
            await Press("Hibernate after sleep"); await Press("Hibernate after sleep Never");
            Assert.True(asked.Count == 1 && machine.Asked is [_, "Hibernate 0"]);
            // One press is not enough to turn it off.
            await Press("Shut down");
            Picture(window, "Windows-off");
            // A second press of A must not turn it off.
            Assert.True(view.HasPage && machine.Asked.Count == 2 && Named("Cancel").IsFocused);
            await Press("Cancel");
            Assert.True(!view.HasPage && machine.Asked.Count == 2);
            await Press("Shut down"); await Press("Shut down now");
            Assert.Equal("ShutDown", machine.Asked[^1]);
            view.Show("Windows"); await Settle(300);
            await Press("Bluetooth devices");
            Assert.Contains("Last battery 65 %", AllText(view));
            Picture(window, "Bluetooth");
            // Removing asks first, and Cancel has the controller.
            await Press("Headphones");
            Assert.True(Named("Cancel").IsFocused);
            await Press("Remove");
            Assert.Equal("Unpair CC", machine.Example.Asked[^1]);
            await Press("Add a device");
            Picture(window, "Bluetooth-add");
            // One needs an answer, and No is not a pairing.
            await Press("Example keyboard");
            Assert.True(AllText(view).Contains("Does the device show 481 516?") && Named("Yes").IsFocused);
            Picture(window, "Bluetooth-code");
            await Press("No");
            Assert.Contains("You said no", AllText(view));
            await Press("Example keyboard"); await Press("Yes");
            Assert.Equal("Pair 1-bb", machine.Example.Asked[^1]);
            Assert.Contains("Your devices", AllText(view));
            view.Press(Pad.B); await Settle(100);
            Assert.True(view.Tab == "Windows" && !view.HasPage);
        }, machine);
    }

    [Fact]
    public Task Windows_settings_stay_in_the_panel()
    {
        var machine = new CountingMachine();
        var asked = machine.Example.Asked;
        return Run(async (view, window) =>
        {
            Control Named(string name) => view.GetVisualDescendants().OfType<Control>().First(b => Equals(b.Tag, Ui.Nav) && b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b) == name);
            async Task Press(string name) { Named(name).Focus(); await Settle(30); view.Press(Pad.A); await Settle(250); }
            List<string> done = [];
            view.ChangeAsked += (_, change, what) => { if (change() is null) done.Add(what); view.Show(view.Tab); };

            // Wi-Fi: a wrong password, then the right one, typed with a controller
            view.Show("Windows"); await Settle(300);
            await Press("Wi-Fi networks");
            Assert.Contains("Connected to Example home", AllText(view));
            Picture(window, "Wifi");
            await Press("Office");
            Assert.Contains("needs a work or school account", AllText(view));
            await Press("Neighbour"); await Settle(100);
            Assert.True(Named("q").IsFocused && !Named("Connect").IsEffectivelyEnabled);
            foreach (var k in "wrong") await Press($"{k}");
            await Press("Space");
            foreach (var k in "passworx") await Press($"{k}");
            await Press("Delete"); await Press("d");
            Assert.DoesNotContain("wrong", AllText(view));
            Picture(window, "Wifi-keys");
            await Press("Connect");
            Assert.True(asked[^1] == "Connect Neighbour wrong password" && AllText(view).Contains("Check the password"));
            await Press("Neighbour"); await Settle(100);
            await Press("Shift"); await Press("A"); await Press("Shift");
            await Press("#+="); await Press("&"); await Press("_"); await Press("abc");
            // The rest on a real keyboard
            window.KeyTextInput("ab c123"); await Settle(50);
            Picture(window, "Wifi-keys-2");
            await Press("Connect");
            Assert.Equal("Connect Neighbour A&_ab c123", asked[^1]);
            Assert.Contains("Connected to Neighbour", AllText(view));
            await Press("Example phone"); await Press("Forget");
            Assert.Equal("Forget Example phone", asked[^1]);
            await Press("Neighbour"); await Press("Disconnect");
            Assert.Contains("Not connected", AllText(view));

            // Hidden, because location is off
            machine.Example.Hidden = true;
            view.Show("Windows"); await Settle(300);
            await Press("Wi-Fi networks");
            Picture(window, "Wifi-hidden");
            await Press("Allow");
            Assert.Equal(["The networks can be shown"], done);

            await Settle(200);
            await Press("Windows Update"); await Settle(1200);
            Assert.Contains("2 updates are waiting", AllText(view));
            Picture(window, "Updates");
            await Press("Install");
            await Press("Windows Update"); await Settle(200);
            Assert.True(done[^1] == "The updates are installed" && AllText(view).Contains("Restart to finish"));
            await Press("Restart");
            Assert.True(Named("Cancel").IsFocused);
            await Press("Cancel");

            await Press("Apps that start with Windows");
            Picture(window, "Startup");
            await Press("Steam");
            Assert.True(asked[^1] == "Startup Steam False" && Named("Steam").IsFocused);
            await Press("Example updater");
            Assert.Equal("Example updater is off", done[^1]);

            view.Show("Windows"); await Settle(300);
            await Press("Screen off and sleep");
            Picture(window, "Sleep");
            await Press("Sleep after "); await Press("Sleep after  1 hour");
            Assert.True(asked[^1] == "SleepCharger 60" && Named("Sleep after ").IsFocused);
            view.Press(Pad.B); await Settle(300);
            await Press("Dark mode");
            Assert.Equal("Dark True", asked[^1]);
            Picture(window, "Windows-more");
            await Press("Time zone");
            Picture(window, "Zone");
            view.Press(Pad.Down); view.Press(Pad.A); await Settle(300);
            Assert.StartsWith("Zone ", asked[^1]);

            view.Show("Screen"); await Settle(300);
            await Press("Size of text and apps"); await Press("Size of text and apps 125 %");
            await Press("Night light"); await Press("Night light Always on");
            Picture(window, "Screen-more");
            Assert.Equal(["Scale 125", "Night On"], asked[^2..]);
            Assert.DoesNotContain("Opens in Windows", AllText(view));
        }, machine);
    }

    [Fact]
    public Task Volume_buttons_show_in_the_panel_and_keep_the_place()
    {
        var machine = new CountingMachine();
        return Run(async (view, _) =>
        {
            view.Show("Windows");
            await Settle(400);
            var row = view.GetVisualDescendants().OfType<Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Wi-Fi networks");
            row.Focus();
            machine.Windows = machine.ReadWindows() with { Volume = 77, Hdr = null, Wifi = null };
            await Settle(1400);
            Assert.Contains("77 %", AllText(view));
            Assert.DoesNotContain("HDR", AllText(view));
            Assert.Equal("Wi-Fi networks", Avalonia.Automation.AutomationProperties.GetName(view.GetVisualDescendants().OfType<Button>().First(b => b.IsFocused)));
        }, machine);
    }

    [Fact]
    public Task Services_can_be_turned_off_and_all_back_on()
    {
        var machine = new CountingMachine();
        return Run(async (view, window) =>
        {
            ToggleSwitch Switch(string name) => view.GetVisualDescendants().OfType<ToggleSwitch>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == name);
            async Task Open()
            {
                view.Show("Windows"); await Settle(400);
                view.GetVisualDescendants().OfType<Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Windows services").Focus();
                view.Press(Pad.A); await Settle(400);
            }
            view.ChangeAsked += (_, change, _) => change();
            await Open();
            Switch("Print Spooler").Focus(); view.Press(Pad.A); await Settle(100);
            Assert.Equal(["Service Spooler False"], machine.Asked);
            await Open();
            Assert.True(Switch("Print Spooler").IsChecked == false && AllText(view).Contains("Turned off here: 1"));
            Picture(window, "Services-off");
            // High risk has no switch at all.
            view.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "High").Focus(); view.Press(Pad.A); await Settle(200);
            Assert.True(view.GetVisualDescendants().OfType<ToggleSwitch>().Count() == 0 && AllText(view).Contains("always stay on"));
            view.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Turn all back on").Focus(); view.Press(Pad.A); await Settle(100);
            Assert.Equal("Service all True", machine.Asked[^1]);
            await Open();
            Assert.DoesNotContain("Turned off here", AllText(view));
        }, machine);
    }

    [Fact]
    public Task Overlay_level_can_be_different_for_one_game()
    {
        var machine = new CountingMachine();
        return Run(async (view, window) =>
        {
            Control Named(string name) => view.GetVisualDescendants().OfType<Control>().First(b => Equals(b.Tag, Ui.Nav) && b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b) == name);
            async Task Press(string name) { Named(name).Focus(); await Settle(30); view.Press(Pad.A); await Settle(200); }
            OverlaySettings Now() => machine.PowerSettings.Overlay;
            view.Show("Overlay"); await Settle(300);
            await Press("Overlay 2");
            Assert.DoesNotContain("Own level", AllText(view));
            machine.Game = new("Example game", false, false, null);
            await Settle(1400);
            await Press("Own level");
            await Press("Overlay 4");
            Picture(window, "Overlay-own");
            Assert.True(Now().Level == 2 && Now().LevelFor("Example game") == 4 && Now().LevelFor("Another") == 2);
            await Press("Own level");
            Assert.True(Now().Games.Count == 0 && Named("Overlay 2").Classes.Contains("accent"));
        }, machine);
    }

    [Fact]
    public Task OptiScaler_can_be_added_and_removed()
    {
        var machine = new CountingMachine();
        return Run(async (view, window) =>
        {
            Control Named(string name) => view.GetVisualDescendants().OfType<Control>().First(b => Equals(b.Tag, Ui.Nav) && b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b) == name);
            async Task Press(string name) { Named(name).Focus(); await Settle(30); view.Press(Pad.A); await Settle(400); }
            view.Show("Graphics"); await Settle(300);
            await Press("OptiScaler");
            // The first by name has XeSS itself.
            Assert.Contains("XeSS is there already", AllText(view));
            await Press("Game"); await Press("Game Example game");
            Picture(window, "Opti-add");
            await Press("Add");
            Assert.Equal("Add Example game bin/x64 dxgi Xess False", machine.Asked[^1]);
            await Press("Frame generation 3x");
            await Press("Render resolution"); await Press("Render resolution Quality");
            Picture(window, "Opti-in");
            var game = machine.Opti.All().First(g => g.Name == "Example game");
            Assert.Equal(new OptiSettings(-1, 1.5, false, 3, "dlssg", false), machine.Opti.Look(game).Settings);
            Assert.True(Named("Render resolution").IsFocused);
            view.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Content is Visual v && AllText(v).StartsWith("If something")).Focus();
            view.Press(Pad.A); await Settle(300);
            Assert.True(Named("Show an NVIDIA card").IsFocused);
            Picture(window, "Opti-setup");
            await Press("Remove");
            Assert.Null(machine.Opti.Look(game).Installed);
            await Press("Game"); await Press("Game Online game");
            Assert.Contains("Anti-cheat was found", AllText(view));
            Assert.DoesNotContain("Add to this game", AllText(view));
            Picture(window, "Opti-no");
            machine.OptiStep = "Downloading OptiScaler, about 70 MB…"; await Settle(1300);
            Assert.Contains("Downloading", AllText(view));
            view.Press(Pad.B); await Settle();
            Assert.Contains("Intel graphics", AllText(view));
        }, machine);
    }

    [Fact]
    public Task Boost_picture_edges_and_stock_can_be_reached()
    {
        var machine = new CountingMachine();
        return Run(async (view, window) =>
        {
            Control Named(string name) => view.GetVisualDescendants().OfType<Control>().First(b => Equals(b.Tag, Ui.Nav) && b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b) == name);
            async Task Press(string name) { Named(name).Focus(); await Settle(30); view.Press(Pad.A); await Settle(300); }
            view.Show("Power"); await Settle(300);
            await Press("CPU boost Off");
            Picture(window, "Power-boost");
            view.Show("Screen"); await Settle(400);
            await Press("Picture preset"); await Press("Picture preset Warm");
            Picture(window, "Screen-picture");
            Assert.False(Named("Power when docked").IsEnabled);
            machine.PowerSettings.Choice = PowerChoice.Balanced;
            view.Show("Screen"); await Settle(400);
            await Press("Power when docked"); await Press("Power when docked Turbo");
            Picture(window, "Screen-docked");
            view.Show("Graphics"); await Settle(400);
            await Press("Smooth edges"); await Press("Smooth edges Instead of MSAA");
            Picture(window, "Graphics-edges");
            Assert.Equal(["Boost False", "Picture Warm", "Docked Turbo", "Edges 1"], machine.Asked);
            var stock = 0;
            view.StockAsked += () => stock++;
            view.Press(Pad.Y); await Settle(200);
            view.GetVisualDescendants().OfType<Button>().First(b => AllText(b).StartsWith("Back to stock")).Focus(); view.Press(Pad.A); await Settle(200);
            Assert.Equal(0, stock);
            Picture(window, "Stock");
            view.Press(Pad.A); await Settle(100);
            Assert.Equal(1, stock);
        }, machine);
    }

    [Fact]
    public Task Driver_is_found_and_installed_only_after_a_press()
    {
        var machine = new CountingMachine();
        return Run(async (view, window) =>
        {
            var (asked, closed) = (new List<bool>(), 0);
            view.DriverAsked += asked.Add;
            view.CloseAsked += () => closed++;
            view.Show("Graphics");
            await Settle(400);
            view.GetVisualDescendants().OfType<Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Graphics driver").Focus();
            await Settle(50);
            view.Press(Pad.A); await Settle(300);
            Assert.Empty(machine.Asked);
            Picture(window, "Driver-get");
            view.Press(Pad.A); await Settle(100);
            Assert.True(closed == 1 && machine.Asked is ["Page"]);
            // The browser has it now.
            machine.Driver = machine.Driver with { Found = new("32.0.101.9261", "x"), Step = DriverStep.Checking };
            await Settle(1300);
            Picture(window, "Driver-check");
            machine.Driver = machine.Driver with { Step = DriverStep.Ready };
            await Settle(1300);
            Assert.Empty(asked);
            Picture(window, "Driver-ready");
            Assert.True(view.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Install").IsFocused);
            view.Press(Pad.A); await Settle(100);
            machine.Driver = machine.Driver with { NoPoint = true, Problem = "Windows could not make a restore point" };
            await Settle(1300);
            Picture(window, "Driver-point");
            view.Press(Pad.A); await Settle(100);
            Assert.Equal([false, true], asked);
            machine.Driver = new("32.0.101.9261", null, DriverStep.Nothing, null, "32.0.101.8826", false);
            await Settle(1300);
            Assert.Contains("Before the last update", AllText(view));
            view.Press(Pad.B); await Settle(100);
            Assert.True(view.Tab == "Graphics" && !view.HasPage);
        }, machine);
    }

    [Fact]
    public Task Screen_can_be_changed_with_a_controller()
    {
        var machine = new CountingMachine();
        return Run(async (view, window) =>
        {
            Control Named(string name) => view.GetVisualDescendants().OfType<Control>().First(b => Equals(b.Tag, Ui.Nav) && b.IsEffectivelyVisible && (Avalonia.Automation.AutomationProperties.GetName(b) ?? (b as Button)?.Content as string) == name);
            async Task Press(string name) { Named(name).Focus(); await Settle(30); view.Press(Pad.A); await Settle(300); }
            view.Show("Screen");
            await Settle(300);
            Assert.True(Named("Brightness").IsFocused);
            Picture(window, "Screen");
            view.Press(Pad.Right); await Settle(200);
            view.Press(Pad.Left); await Settle(200);
            Assert.Equal(["Bright 75", "Bright 70"], machine.Asked);
            // Nothing is dark while the brightness changes.
            await Settle(200);
            Picture(window, "Screen-bright");
            await Press("Refresh rate 60");
            Assert.True(Named("Refresh rate 60").IsFocused);
            await Press("Resolution");
            Picture(window, "Screen-list");
            Assert.DoesNotContain("1366", AllText(view));
            await Press("Resolution 1280 × 800");
            await Press("VRR");
            Assert.Contains("always runs at its full rate", AllText(view));
            Assert.Equal(["1920 1200 60 keep", "1280 800 60 keep", "VRR False"], machine.Asked[2..]);
            // Another screen can stay black, so it asks.
            machine.OtherScreen = true;
            view.Show("Screen");
            await Settle(300);
            await Press("Refresh rate 120");
            Assert.True(Named("Keep").IsFocused);
            Picture(window, "Screen-keep");
            view.Press(Pad.Right); await Settle(50);
            view.Press(Pad.A); await Settle(300);
            await Press("Refresh rate 100");
            await Press("Keep");
            Assert.Equal(["1280 800 120 try", "1280 800 60 try", "1280 800 100 try", "1280 800 100 keep"], machine.Asked[5..]);
            Assert.DoesNotContain("Keep this", AllText(view));
            await Press("FPS limit");
            Assert.Equal("Graphics", view.Tab);
        }, machine);
    }

    [Fact]
    public Task Graphics_can_be_chosen_for_all_games_or_one()
    {
        var machine = new CountingMachine();
        return Run(async (view, window) =>
        {
            Control Named(string name) => view.GetVisualDescendants().OfType<Control>().First(b => Equals(b.Tag, Ui.Nav) && b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b) == name);
            async Task Press(string name) { Named(name).Focus(); await Settle(30); view.Press(Pad.A); await Settle(300); }
            async Task Choose(string name, string value) { await Press(name); await Press($"{name} {value}"); }
            bool Shows(string name, string value) => AllText(Named(name)) == value;
            view.Show("Graphics");
            await Settle(400);
            Assert.False(Named("XeSS frame generation").IsEnabled);
            await Press("Frame sync");
            Assert.True(Named("Frame sync Game decides").IsFocused);
            Picture(window, "Graphics-list");
            // B closes the list first, and changes nothing.
            view.Press(Pad.B);
            await Settle(100);
            Assert.True(!view.HasPage && view.Tab == "Graphics" && Named("Frame sync").IsFocused && !AllText(view).Contains("Smooth hides"));
            await Press("Frame sync");
            view.Press(Pad.Down); await Settle(50);
            view.Press(Pad.A); await Settle(300);
            await Press("Low latency Boost");
            Assert.Equal(["FrameSync 4", "LowLatency 2"], machine.Asked);
            Assert.True(Shows("Frame sync", "VSync") && Named("Low latency Boost").Classes.Contains("accent") && Named("Low latency Boost").IsFocused);
            Picture(window, "Graphics-all");
            // The game is found later, without a press.
            machine.Game = new("Example game", true, false, null);
            await Settle(1400);
            Assert.Contains("Now the same as all games", AllText(view));
            await Press("Own settings");
            await Press("Low latency Off");
            await Choose("XeSS frame generation", "2x");
            Assert.Equal(["Own True", "LowLatency 0", "FrameGeneration 1"], machine.Asked[2..]);
            Assert.DoesNotContain("Not in", AllText(view));
            Assert.True(Named("XeSS frame generation").IsFocused);
            Picture(window, "Graphics-own");
            machine.GameDraws = DrawsWith.DirectX12;
            view.Show("Graphics");
            await Settle(400);
            Assert.Contains("Not in DirectX 12 games", AllText(view));
            Picture(window, "Graphics-12");
            await Press("Sharpness");
            Picture(window, "Graphics-low-list");
            await Press("Sharpness 2");
            await Press("Own settings");
            Assert.True(Named("Low latency Boost").Classes.Contains("accent") && Shows("Sharpness", "2"));
            // Another tab takes an open list away.
            await Press("Frame sync");
            view.Press(Pad.RB);
            await Settle(100);
            Assert.True(view.Tab == "Overlay" && !AllText(view).Contains("Smooth hides"));
        }, machine);
    }

    [Fact]
    public Task The_FPS_limit_can_be_set_up_and_chosen()
    {
        var machine = new CountingMachine();
        return Run(async (view, window) =>
        {
            Control Named(string name) => view.GetVisualDescendants().OfType<Control>().First(b => Equals(b.Tag, Ui.Nav) && b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b) == name);
            async Task Press(string name) { Named(name).Focus(); await Settle(30); view.Press(Pad.A); await Settle(300); }
            async Task Choose(string value) { await Press("FPS limit"); await Press($"FPS limit {value}"); }
            string Shown() => AllText(Named("FPS limit"));
            bool? asked = null;
            view.LimiterAsked += on => asked = on;
            // Without RTSS there is no limiter at all, not even Intel's.
            machine.SetGraphics(GraphicsField.FrameLimit, 30);
            machine.Asked.Clear();
            view.Show("Graphics");
            await Settle(400);
            Assert.Contains("Needs RTSS", AllText(view));
            Assert.DoesNotContain("30 FPS", AllText(view));
            Picture(window, "Limit-setup");
            await Press("Set up the FPS limit");
            Assert.True(asked);
            Assert.Empty(machine.Asked);

            machine.Limiter = LimiterState.Ready;
            view.Show("Graphics");
            await Settle(400);
            Assert.Equal("Off", Shown());
            await Press("FPS limit");
            Picture(window, "Limit-list");
            await Press("FPS limit 40 FPS");
            Assert.True(Shown() == "40 FPS" && Named("FPS limit").IsFocused);
            Assert.Equal(0, machine.ReadGraphics()!.Now(GraphicsField.FrameLimit));
            // Several steps are one change.
            await Choose("Another number");
            Named("Another number").Focus();
            for (var i = 0; i < 3; i++) view.Press(Pad.Right);
            await Settle(1200);
            Assert.Equal(["Limit 40", "Limit 43"], machine.Asked);
            Assert.True(Shown() == "43 FPS" && Named("Another number").IsFocused);

            machine.Game = new("Example game", false, false, null);
            await Settle(1400);
            Picture(window, "Limit-game");
            Named("Another number").Focus();
            view.Press(Pad.Down); await Settle(50);
            view.Press(Pad.A); await Settle(400);
            Assert.True(view.HasPage && Named("Limit this game").IsFocused);
            Picture(window, "Limit-rtss");
            await Press("Limit this game");
            Assert.Equal("Stays out True", machine.Asked[^1]);
            view.Press(Pad.B); await Settle(400);
            Assert.True(!view.HasPage);
            Assert.Contains("Off in Example game", AllText(view));
            machine.Game = new("Online example", false, false, Games.HasGuard);
            await Settle(1400);
            Assert.Contains("because of anti-cheat", AllText(view));

            machine.LimitProblem = "RTSS doesn't start (1)";
            await Choose("60 FPS");
            Assert.Contains("Not changed: RTSS doesn't start (1)", AllText(view));
            Assert.Equal("43 FPS", Shown());
            Assert.DoesNotContain("Remove", AllText(view));
            view.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && AllText(b).StartsWith("RTSS")).Focus();
            view.Press(Pad.A); await Settle(400);
            await Press("Remove the FPS limit");
            Assert.False(asked);
        }, machine);
    }

    [Fact]
    public Task App_settings_open_with_Y() => Run(async (view, window) =>
    {
        view.Show("Lights");
        view.Press(Pad.Y);
        await Settle();
        Assert.Contains("Save what happened", AllText(view));
        Picture(window, "Settings");
        var exit = false;
        view.ExitAsked += () => exit = true;
        for (var i = 0; i < 2; i++) { view.Press(Pad.Down); await Settle(); }
        view.Press(Pad.A);
        Assert.True(exit);
        view.Press(Pad.B);
        Assert.Equal("Lights", view.Tab);
    });

    [Fact]
    public Task A_click_on_the_dark_part_closes() => Run(async (view, window) =>
    {
        var closed = false;
        view.CloseAsked += () => closed = true;
        window.MouseDown(new Point(1000, 760), Avalonia.Input.MouseButton.Left);
        window.MouseUp(new Point(1000, 760), Avalonia.Input.MouseButton.Left);
        Assert.False(closed);
        window.MouseDown(new Point(200, 400), Avalonia.Input.MouseButton.Left);
        Assert.True(closed);
        await Task.CompletedTask;
    });

    [Fact]
    public void Real_reports_become_shortcuts()
    {
        var b = new ButtonListener();
        var opened = new List<string>();
        var found = new List<int>();
        b.OpenPanel += opened.Add;
        b.Shortcut += found.Add;
        b.OnReport(Convert.FromHexString("3781FF"));
        b.OnReport(Convert.FromHexString("370000"));
        b.OnReport(Convert.FromHexString("9A0200000000000000000000000000"));
        b.OnReport(Convert.FromHexString("9A0600000000000000000000000000"));
        Assert.Equal(Pad.M1 | Pad.M2, b.Held);
        b.OnReport(Convert.FromHexString("9A0000000000000000000000000000"));
        Assert.Single(opened);
        Assert.Equal([(int)Shortcut.DesktopMode], found);
        Assert.Equal(Pad.None, b.Held);
    }
}
