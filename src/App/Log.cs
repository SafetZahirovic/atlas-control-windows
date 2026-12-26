namespace AtlasControl;

/// <summary>What happened since the start. Only in memory, until the user saves the test report.</summary>
public static class Log
{
    private const int Max = 1500;
    private static readonly Queue<string> Lines = new();
    public static event Action? Added;

    public static void Add(string text)
    {
        lock (Lines)
        {
            Lines.Enqueue($"{DateTime.Now:HH:mm:ss.fff}  {text}");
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
            $"Pause games: {machine.PowerSettings.PauseGames}, left out: {string.Join(", ", machine.PowerSettings.LeftOut)}",
            $"PredatorSense: {machine.Acer}, M1 and M2: {machine.BackKeys()?.ToString() ?? "unknown"}, starts with Windows: {machine.StartsWithWindows}",
            $"Fan service: {(machine.FanControl is { } f ? f ? "installed" : "not installed" : "not available")}, {machine.PowerSettings.Fans}, {machine.Fans?.ToString() ?? "not in use"}",
            $"This app uses: {Environment.WorkingSet / 1048576} MB", "",
            "Devices and programs", .. machine.Details(), "", "What happened", .. Last(Max)
        ]);
    }
}
