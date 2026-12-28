using AtlasControl.Core;
using AtlasControl.Windows;
using Avalonia;

namespace AtlasControl;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--watchdog", var watchdogPid] && int.TryParse(watchdogPid, out var pid)) return Watchdog.Run(pid);
        if (args is ["--exit"])
        {
            Watchdog.SignalExit();
            return 0;
        }
        if (args is ["--check", var file, ..]) return Check.Run(file);
        // The test report without opening anything
        if (args is ["--report", var to])
        {
            var machine = new WindowsMachine();
            // Beside the app that is running
            using (var overlay = new OverlayReader(machine.Power, machine.Screen, FrameTrace.Usual + "Report"))
                for (var i = 0; i < 4; i++)
                {
                    var v = overlay.Read(4, true);
                    if (i == 3) Log.Add("Overlay shows: " + string.Join(" | ", OverlayText.Box(v, 4).Select(r => $"{r.Name} {string.Join(" ", r.Cells.Where(c => c.Length > 0))}")));
                    Thread.Sleep(400);
                }
            File.WriteAllText(to, Log.Report(machine));
            return 0;
        }
        if (args is ["--graphics-try", var tried]) return GraphicsTry.Run(tried);
        if (args is ["--driver-try", var found, .. var signed]) return GraphicsDriver.Try(found, signed);
        if (args is ["--driver", "point" or "now", var setup]) return GraphicsDriver.Run(args[1] == "now", setup);
        if (args is ["--screen-try", var seen]) return ScreenTry.Run(seen);
        if (args is ["--service", "on" or "off", var service]) return ServiceSwitch.Set(service, args[1] == "on");
        if (args is ["--services-back"]) return ServiceSwitch.AllBack();
        if (args is ["--hibernate", "on" or "off"]) return PowerPlans.AllowHibernate(args[1] == "on");
        if (args is ["--location", "on" or "off"]) return Wifi.SetLocation(args[1] == "on");
        if (args is ["--startup", "on" or "off", var place, var starts]) return Startup.SetForAll(place, starts, args[1] == "on");
        if (args is ["--updates", "look" or "install"]) return Updates.Run(args[1] == "install");
        if (args is ["--system-try", var system]) return SystemTry.Run(system);
        if (args is ["--stock", var who, .. var parts]) return WindowsMachine.Stock(who, parts);
        if (args is ["--optiscaler-look", var games]) return OptiPackage.LookAtAll(games);
        if (args is ["--optiscaler-try", var opti, var library]) return OptiPackage.Try(opti, library);
        if (args is ["--ambilight-try", var glow]) return Ambilight.Try(glow);
        if (args is ["--windows-try", var looked]) return WindowsTry.Run(looked);
        if (args is ["--button", "on" or "off"]) return ButtonSwitch.Set(args[1] == "on");
        if (args is ["--fans", "on" or "off"]) return FanService.Set(args[1] == "on");
        if (args is ["--acer", "on" or "off"]) return AcerSoftware.Set(args[1] == "on");
        if (args is ["--limiter-try", var limits, .. var more]) return LimiterTry.Run(limits, more is ["set-up"]);
        if (args is ["--limiter", "on" or "off", var player]) return Rtss.SetUp(args[1] == "on", player);
        if (args is ["--frames", "on" or "off", var user]) return FrameAccess.Set(args[1] == "on", user);
        // For the build on GitHub only
        if (args is ["--pause-and-die", var id] && int.TryParse(id, out var number)) return Check.PauseAndDie(number);
        using var one = new Mutex(true, LauncherCall.RunningName, out var first);
        if (!first) return 0;
        Log.Keep(Log.Usual);
        Watchdog.Start();
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Add($"Crash: {e.ExceptionObject}");
        return Build().StartWithClassicDesktopLifetime(args);
    }

    /// <summary>Without the graphics card the driver isn't loaded, which saves memory.</summary>
    public static bool UseGraphicsCard { get; private set; }

    public static AppBuilder Build()
    {
        var args = Environment.GetCommandLineArgs();
        UseGraphicsCard = args.Contains("--gpu");
        var app = AppBuilder.Configure<App>().UsePlatformDetect();
        return UseGraphicsCard ? app : app.With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software], CompositionMode = [Win32CompositionMode.RedirectionSurface] });
    }
}
