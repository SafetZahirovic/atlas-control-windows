using AtlasControl.Core;
using AtlasControl.Windows;
using Avalonia;

namespace AtlasControl;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--check", var file, ..]) return Check.Run(file);
        // The test report without opening anything
        if (args is ["--report", var to]) { File.WriteAllText(to, Log.Report(new WindowsMachine())); return 0; }
        if (args is ["--button", "on" or "off"]) return ButtonSwitch.Set(args[1] == "on");
        if (args is ["--fans", "on" or "off"]) return FanService.Set(args[1] == "on");
        if (args is ["--acer", "on" or "off"]) return AcerSoftware.Set(args[1] == "on");
        // For the build on GitHub only
        if (args is ["--pause-and-die", var id] && int.TryParse(id, out var number)) return Check.PauseAndDie(number);
        using var one = new Mutex(true, LauncherCall.RunningName, out var first);
        if (!first) return 0;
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
