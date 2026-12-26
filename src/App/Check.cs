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
}
