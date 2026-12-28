using AtlasControl.Core;
using AtlasControl.Windows;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace AtlasControl;

public sealed class App : Application
{
    internal static new Controller? Current { get; private set; }

    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme { Palettes = { [ThemeVariant.Dark] = new ColorPaletteResources { Accent = Color.Parse("#5FD0C5") } } });
        foreach (var state in new[] { "", "PointerOver", "Pressed" }) Resources["AccentButtonForeground" + state] = Ui.OnAccent;
        // Sliders like in the mockups: a thicker line, and a dot with a ring
        (Resources["SliderTrackThemeHeight"], Resources["SliderHorizontalThumbWidth"], Resources["SliderHorizontalThumbHeight"], Resources["SliderThumbCornerRadius"]) = (4.0, 22.0, 22.0, new CornerRadius(11));
        foreach (var state in new[] { "", "PointerOver", "Pressed" }) Resources["SliderTrackFill" + state] = Brush.Parse("#767D89");
        AddStyles(Styles);
    }

    private static void AddStyles(Styles styles)
    {
        static Style Make(Func<Selector?, Selector> s, params Setter[] set) { var x = new Style(s); foreach (var i in set) x.Setters.Add(i); return x; }
        var content = Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty;
        styles.Add(Make(x => x.OfType<Button>().Class("tab"), new(Button.BackgroundProperty, Brushes.Transparent), new(content, Ui.Dim), new(Button.PaddingProperty, new Thickness(0, 7, 0, 9)), new(Button.CornerRadiusProperty, new CornerRadius(0)), new(Button.BorderThicknessProperty, new Thickness(0, 0, 0, 3)), new(Button.BorderBrushProperty, Brushes.Transparent)));
        styles.Add(Make(x => x.OfType<Button>().Class("tab").Class("on"), new(content, Brushes.White), new(Button.BorderBrushProperty, Ui.Accent), new(Button.FontWeightProperty, FontWeight.SemiBold)));
        styles.Add(Make(x => x.OfType<Button>().Class("accent"), new(content, Ui.OnAccent), new(Button.FontWeightProperty, FontWeight.SemiBold)));
        // Only while they aren't chosen, so the chosen one gets the accent colour.
        styles.Add(Make(x => x.OfType<Button>().Class("tile").Not(y => y.Class("accent")), new(Button.BackgroundProperty, Ui.Card), new(Button.BorderBrushProperty, Ui.Line), new(Button.BorderThicknessProperty, new Thickness(1))));
        styles.Add(Make(x => x.OfType<Button>().Class("flat").Not(y => y.Class("accent")), new Setter(Button.BackgroundProperty, Brushes.Transparent)));
        styles.Add(Make(x => x.OfType<Slider>().Descendant().OfType<Avalonia.Controls.Primitives.Thumb>(), new Setter(Avalonia.Controls.Primitives.TemplatedControl.TemplateProperty,
            new Avalonia.Controls.Templates.FuncControlTemplate<Avalonia.Controls.Primitives.Thumb>((_, _) => new Border { Background = Ui.Accent, BorderBrush = Brush.Parse("#454B57"), BorderThickness = new(4), CornerRadius = new(11) }))));
        // PanelView draws its own frame around the chosen item.
        styles.Add(Make(x => x.Is<Control>(), new Setter(Control.FocusAdornerProperty, null)));
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime life)
        {
            life.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            IMachine machine = OperatingSystem.IsWindows() ? new WindowsMachine() : new ExampleMachine();
            var controller = new Controller(machine, () => life.Shutdown());
            controller.Start();
            Current = controller;
            var open = new NativeMenuItem("Open the panel");
            open.Click += (_, _) => controller.Open("Tray");
            var exit = new NativeMenuItem("Exit");
            exit.Click += async (_, _) => { Watchdog.CleanExit(); await Task.Run(machine.ReleasePower); life.Shutdown(); };
            TrayIcon.SetIcons(this, [new TrayIcon { Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://AtlasControl/icon.ico"))), ToolTipText = "Atlas Control (test build)", Menu = [open, exit] }]);
            // The first start shows the panel, so nobody has to guess the button.
            if (!Environment.GetCommandLineArgs().Contains("--quiet")) Dispatcher.UIThread.Post(() => controller.Open("Start"));
        }
        base.OnFrameworkInitializationCompleted();
    }
}
