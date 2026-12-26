using AtlasControl.Core;
using AtlasControl.Windows;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace AtlasControl;

/// <summary>Tries everything that can be tried without an Atlas, and writes a report. Used by the build on GitHub.</summary>
internal static class Check
{
    public static int Run(string file)
    {
        var bad = new List<string>();
        void Must(bool ok, string what) { Log.Add($"{(ok ? "OK" : "FAILED")}: {what}"); if (!ok) bad.Add(what); }
        var machine = new WindowsMachine();
        try
        {
            machine.Live();
            Thread.Sleep(300);
            var v = machine.Live();
            Must(v.CpuPercent is >= 0 and <= 100 && v.MemoryUsedGB > 0 && v.MemoryTotalGB > v.MemoryUsedGB, $"live values {v}");
            Must(machine.Screen() is { Width: > 0 }, $"screen {machine.Screen()}");
            var rows = machine.Services();
            Must(rows.Count(r => r.Running) > 20 && rows.Any(r => r is { Running: true, MemoryMB: > 0 }), $"services: {rows.Count}, {rows.Count(r => r.Running)} running, memory known for {rows.Count(r => r.MemoryMB is not null)}");
            foreach (var r in rows.Where(r => r is { Risk: not Risk.NotJudged, Running: true })) Log.Add($"  {r.Risk}: {r.Name}, {r.MemoryMB} MB, shared with {r.SharedWith}");
            Must(System.Runtime.InteropServices.Marshal.SizeOf<Native.Input>() == 40, "size of input");
        }
        catch (Exception e) { Must(false, e.ToString()); }

        Program.Build().AfterSetup(_ => { }).SetupWithClassicDesktopLifetime([], l => l.ShutdownMode = ShutdownMode.OnExplicitShutdown);
        var done = new CancellationTokenSource();
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                await Task.Delay(500);
                var c = App.Current!;
                Must(c.IsOpen, "panel opens at start");
                await Task.Delay(1500);
                var w = c.Window!;
                Must(w.Bounds.Width * w.RenderScaling >= machine.Screen()!.Width - 2, $"panel covers the screen: {w.Bounds.Size} at {w.RenderScaling}");
                Must(Log.Last(200).Any(l => l.Contains("Panel has the focus")), "panel gets the focus at start");
                Must(Log.Last(200).Any(l => l.Contains("Listening to the Atlas buttons: ready")), "raw input");
                Must(Log.Last(200).Any(l => l.Contains("F22 (hold the Predator button): ready")), "hotkey F22");
                Log.Add($"Memory with the panel open: {Environment.WorkingSet / 1048576} MB");
                await Task.Delay(1500);
                c.Close();
                await Task.Delay(700);
                Must(!c.IsOpen && !w.IsVisible, "panel closes");
                c.Open("Check");
                await Task.Delay(700);
                Must(c.IsOpen, "panel opens again");
                c.Close();
                await Task.Delay(700);
                // Another program in front, as in real use
                using (var other = System.Diagnostics.Process.Start("conhost.exe", "cmd.exe /k title Check"))
                {
                    await Task.Delay(2500);
                    var front = Native.ProcessName(Native.GetForegroundWindow());
                    c.Open("Check with another program");
                    await Task.Delay(900);
                    Must(front != "AtlasControl" && Native.GetForegroundWindow() == w.TryGetPlatformHandle()!.Handle, $"panel takes the focus from {front}");
                    c.Close();
                    await Task.Delay(700);
                    Must(Native.ProcessName(Native.GetForegroundWindow()) == front, "the focus goes back");
                    other.Kill(true);
                }
                await TryPause(c, Must);
                await TryOverlay(c, Must);
                await TryKeys(Must);
                Toast.Show("Desktop mode is on", "Check");
                await Task.Delay(700);
                Log.Add(machine.ToggleKeyboard());
                await Task.Delay(1500);
                Log.Add($"Keyboard is {(TouchKeyboard.IsOpen() ? "open" : "not open")}");
                Log.Add($"Memory after closing: {Environment.WorkingSet / 1048576} MB");
            }
            catch (Exception e) { Must(false, e.ToString()); }
            done.Cancel();
        });
        Dispatcher.UIThread.MainLoop(done.Token);
        File.WriteAllText(file, Log.Report(machine) + "\n\n" + (bad.Count == 0 ? "ALL OK" : "FAILED: " + string.Join("; ", bad)));
        return bad.Count == 0 ? 0 : 1;
    }

    /// <summary>Keys that a shortcut of M1 and M2 can send.</summary>
    private static async Task TryKeys(Action<bool, string> must)
    {
        static bool Down(int key) => Native.GetAsyncKeyState(key) < 0;
        // Ctrl + Insert, and F9, which does nothing on the desktop
        foreach (var (choice, keys) in new (int, int[])[] { (Core.PadKeys.Make(122, [116]), [0x11, 0x2D]), (Core.PadKeys.Make(57, []), [0x78]) })
        {
            var tap = Sender.Tap(choice);
            await Task.Delay(30);
            var during = keys.All(Down);
            await tap;
            await Task.Delay(50);
            must(during && !keys.Any(Down), $"{Core.PadKeys.Name(choice)} is pressed and let go");
        }
    }

    private static async Task TryOverlay(Controller c, Action<bool, string> must)
    {
        bool Counting() { using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("logman.exe", $"query {FrameTrace.Usual} -ets") { CreateNoWindow = true })!; p.WaitForExit(); return p.ExitCode == 0; }
        c.Machine.SetOverlay(new() { Level = 4, OnlyInGames = true });
        c.Overlay.Apply();
        await Task.Delay(1500);
        must(!c.Overlay.IsVisible && !Counting(), "no overlay on the desktop, and nothing runs");
        c.Machine.SetOverlay(new() { Level = 4, OnlyInGames = false });
        await Task.Delay(2500);
        var text = c.Overlay.View?.Text ?? "";
        must(c.Overlay.IsVisible && Counting(), "the overlay shows, and frames are counted");
        must(System.Text.RegularExpressions.Regex.IsMatch(text, "CPU [0-9]+ %") && text.Contains("Cores ") && System.Text.RegularExpressions.Regex.IsMatch(text, "RAM [0-9.]+ GB"), $"overlay values: {text.Replace("\n", " | ")}");
        must(Native.ProcessName(Native.GetForegroundWindow()) != "AtlasControl", "the overlay doesn't take the focus");
        c.Machine.SetOverlay(new());
        await Task.Delay(1500);
        must(!c.Overlay.IsVisible && !Counting(), "the overlay is off, and nothing runs");
        must(FrameAccess.State == FrameRight.Had, $"right to count frames: {FrameAccess.State}");
    }

    /// <summary>Opens the panel over a stand-in for a game that is always busy.</summary>
    private static async Task TryPause(Controller c, Action<bool, string> must)
    {
        var folder = Path.Combine(Path.GetTempPath(), "steamapps", "common", "Check");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "StandIn.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), file, true);
        using var window = System.Diagnostics.Process.Start("conhost.exe", $"\"{file}\" /k for /L %i in (0,0,1) do @rem");
        await Task.Delay(2500);
        using var game = System.Diagnostics.Process.GetProcessesByName("StandIn").Single();
        async Task<double> Work()
        {
            game.Refresh();
            var before = game.TotalProcessorTime;
            await Task.Delay(1000);
            game.Refresh();
            return (game.TotalProcessorTime - before).TotalMilliseconds;
        }
        async Task Panel(bool open) { if (open) c.Open("Check with a game"); else c.Close(); await Task.Delay(1200); }
        try
        {
            await Panel(true);
            must(await Work() > 200, "without the setting the game works on");
            await Panel(false);
            c.Machine.PowerSettings.PauseGames = true;
            await Panel(true);
            var paused = await Work();
            must(c.Machine.Game is { Name: "StandIn", Paused: true } && paused == 0, $"game is paused: {c.Machine.Game}, {paused} ms work");
            await Panel(false);
            must(c.Machine.Game is { Paused: false } && await Work() > 200, "game goes on when the panel closes");
            must(Native.ProcessName(Native.GetForegroundWindow()) == "StandIn", "the focus goes back to the game");
            using (var other = System.Diagnostics.Process.Start(Environment.ProcessPath!, $"--pause-and-die {game.Id}"))
            {
                await other.WaitForExitAsync();
                must(other.ExitCode == 0 && await Work() > 200, $"game goes on when the program that paused it is gone, code {other.ExitCode}");
            }
            c.Machine.PowerSettings.LeftOut = ["standin"];
            await Panel(true);
            must(c.Machine.Game is { LeftOut: true, Paused: false } && await Work() > 200, "a game that is left out works on");
            await Panel(false);
            c.Machine.PowerSettings.LeftOut = [];
            c.Machine.PowerSettings.PauseGames = false;
        }
        finally { game.Kill(); window.Kill(true); }
    }

    /// <summary>Pauses a program and then ends without letting go, like a crash.</summary>
    public static int PauseAndDie(int id) => GamePause.Hold(id, out _, out _) == 0 ? 0 : 1;
}
