namespace AtlasControl;

/// <summary>What happened. The app that is running also keeps it in a file on this device, so a crash can be traced later. Nothing is sent.</summary>
public static class Log
{
    private const int Max = 1500;
    private static readonly Queue<string> Lines = new();
    public static event Action? Added;
    private const long MaxFile = 512 * 1024;
    private static StreamWriter? _file;

    public static string Usual => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AtlasControl", "events.txt");

    /// <summary>Also writes everything from now on to this file. When it is large, it becomes the one before, and that one goes.</summary>
    public static void Keep(string file)
    {
        lock (Lines)
        {
            try
            {
                _file?.Dispose();
                _file = null;
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                if (File.Exists(file) && new FileInfo(file).Length > MaxFile) File.Move(file, Path.ChangeExtension(file, ".before.txt"), true);
                _file = new(new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { AutoFlush = true };
                _file.WriteLine();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _file = null; }
        }
    }

    public static void Add(string text)
    {
        lock (Lines)
        {
            var now = DateTime.Now;
            Lines.Enqueue($"{now:HH:mm:ss.fff}  {text}");
            // A full disk must not stop anything else.
            try { _file?.WriteLine($"{now:yyyy-MM-dd HH:mm:ss.fff}  {text}"); }
            catch (IOException) { _file = null; }
            while (Lines.Count > Max) Lines.Dequeue();
        }
        Added?.Invoke();
    }

    public static string[] Last(int count) { lock (Lines) return Lines.TakeLast(count).ToArray(); }

    private static string Graphics(Core.GraphicsValues? v) => v is null ? "no answer" : string.Join(", ", v.All.Select(x => $"{x.Key} {x.Value}{(v.Works.TryGetValue(x.Key, out var w) ? $" ({Core.GraphicsRules.Names(w)})" : "")}")) + $", syncs 0x{v.Syncs:X}, sharpest {v.MostSharp}";

    public static string Report(IMachine machine)
    {
        var i = machine.Info;
        return string.Join(Environment.NewLine,
        [
            "Atlas Control test report", $"Version {typeof(Log).Assembly.GetName().Version}",
            "Read this before you share it. It has program names, but no files, network names or accounts.", "",
            $"Model: {i.Maker} {i.Model}", $"BIOS: {i.Bios}", $"Windows: {i.Windows}", $"Screen: {machine.Screen()}", $"Power: {machine.Power()}",
            $"Predator button opens only Atlas Control: {machine.OnlyAtlasControl?.ToString() ?? "not available"}",
            $"Lights: {(OperatingSystem.IsWindows() && machine.Info.IsAtlas8 ? Windows.Lights.Look() : "not here")}",
            $"Controller: {(OperatingSystem.IsWindows() && machine.Info.IsAtlas8 ? Windows.PadSetup.Look() : "not here")}",
            $"Overlay: level {machine.PowerSettings.Overlay.Level}, counting frames: {machine.FrameRight}",
            $"Graphics: {Graphics(machine.ReadGraphics())}",
            $"FPS limit: {machine.PowerSettings.FpsLimit}, RTSS: {machine.Limiter}",
            $"Pause games: {machine.PowerSettings.PauseGames}, left out: {string.Join(", ", machine.PowerSettings.LeftOut)}",
            $"PredatorSense: {machine.Acer}, M1 and M2: {machine.BackKeys()?.ToString() ?? "unknown"}, starts with Windows: {machine.StartsWithWindows}",
            $"Fan service: {(machine.FanControl is { } f ? f ? "installed" : "not installed" : "not available")}, {machine.PowerSettings.Fans}, {machine.Fans?.ToString() ?? "not in use"}",
            $"This app uses: {Environment.WorkingSet / 1048576} MB", "",
            "Devices and programs", .. machine.Details(), "", "What happened", .. Last(Max)
        ]);
    }
}
