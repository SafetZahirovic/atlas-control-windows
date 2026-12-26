using Avalonia;

namespace AtlasControl;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--check", var file]) return Check.Run(file);
        using var one = new Mutex(true, @"Local\AtlasControlWindows", out var first);
        if (!first) return 0;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Add($"Crash: {e.ExceptionObject}");
        return Build().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder Build() => AppBuilder.Configure<App>().UsePlatformDetect();
}
