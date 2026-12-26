namespace AtlasControl.Core;

/// <summary>What Acer's software asked its launcher to do.</summary>
public static class LauncherCall
{
    public const string FileName = "PredatorHandheldLauncher.exe";
    public const string RunningName = @"Local\AtlasControlWindows";

    /// <summary>The words after the launcher's name. Empty means a short press of the Predator button.</summary>
    /// <param name="commandLine">Our whole command line: our own path, then the one Windows was asked to run.</param>
    public static string Arguments(string commandLine)
    {
        var at = commandLine.LastIndexOf(FileName, StringComparison.OrdinalIgnoreCase);
        if (at >= 0) return commandLine[(at + FileName.Length)..].TrimStart('"').Trim();
        // Some programs leave out the name, and only pass the words.
        var rest = commandLine.TrimStart();
        var end = rest.StartsWith('"') ? rest.IndexOf('"', 1) + 1 : rest.IndexOf(' ');
        return end <= 0 ? "" : rest[end..].Trim();
    }

    public static bool Skip(string arguments, bool atlasControlRuns) => atlasControlRuns && arguments.Length == 0;
}
