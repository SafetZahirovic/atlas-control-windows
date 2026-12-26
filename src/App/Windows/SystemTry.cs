using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Tries the rest of Windows' settings and puts them back at once. Started by hand, with --system-try and a file.</summary>
/// <remarks>Wi-Fi is only read, because this can be started over the network. No names of networks or devices are written down.</remarks>
internal static class SystemTry
{
    public static int Run(string file)
    {
        var lines = new List<string>();
        var bad = 0;
        void Must(bool ok, string what) { lines.Add($"{(ok ? "OK" : "FAILED")}: {what}"); if (!ok) bad++; }
        void Part(string name, Action part) { var clock = System.Diagnostics.Stopwatch.StartNew(); try { part(); } catch (Exception e) { Must(false, $"{name}: {e.Message}"); } lines.Add($"   {name}: {clock.ElapsedMilliseconds} ms"); }

        var updates = Task.Run(Updates.Ask);
        Part("wifi", () =>
        {
            WifiValues v;
            try { v = Wifi.Read(true); } catch (Exception e) { lines.Add($"Wi-Fi can't be tried here: {e.Message}"); return; }
            Must(v.Hidden || v.Networks.Count > 0, $"Wi-Fi: hidden {v.Hidden}, {v.Networks.Count} networks, {v.Networks.Count(n => n.Profile is not null)} saved, connected {v.Networks.Any(n => n.Connected)}");
        });
        Part("pairing", () =>
        {
            if (Radios.Read().Bluetooth != true) { lines.Add("Bluetooth is off or not there, so it is not tried"); return; }
            var (paired, listened) = Pairing.Try();
            Must(paired == listened, $"{paired} paired, Windows takes our handler for {listened}");
            List<FoundDevice> near = [];
            for (var i = 0; i < 24; i++) { near = Pairing.Found(); Thread.Sleep(500); }
            lines.Add($"{near.Count} devices with a name are near");
        });
        Part("screen", () =>
        {
            if (Picture.Scale is not { } s) { lines.Add("The size of text can't be read on this screen"); return; }
            Must(s.Scales.Contains(s.Now), $"size {s.Now} % of {string.Join("/", s.Scales)}");
            var other = s.Scales.FirstOrDefault(x => x != s.Now);
            if (other != 0)
                try { var wrong = Picture.SetScale(other); Must(wrong is null, $"size {other} % {wrong}"); Thread.Sleep(1200); }
                finally { Picture.SetScale(s.Now); }
            Must(Picture.Scale?.Now == s.Now, "size as before");
            var before = Picture.Ramp()!;
            try { var wrong = Picture.SetLook(PictureLook.Standard, true); Must(wrong is null, $"night light {wrong}"); Thread.Sleep(800); }
            finally { Picture.SetRamp(before); }
            Must(Picture.Ramp()!.SequenceEqual(before), "colours as before");
        });
        Part("sleep", () =>
        {
            var before = PowerPlans.Times!.Value;
            try { var wrong = PowerPlans.SetTimes(true, [1260, 1320]) ?? PowerPlans.SetTimes(false, [2460, 2520]); Must(wrong is null, $"screen and sleep times {wrong}"); }
            finally { PowerPlans.SetTimes(true, before.Screen); PowerPlans.SetTimes(false, before.Sleep); }
            var now = PowerPlans.Times!.Value;
            Must(now.Screen.SequenceEqual(before.Screen) && now.Sleep.SequenceEqual(before.Sleep), $"times as before: {string.Join("/", before.Screen)} and {string.Join("/", before.Sleep)}");
        });
        Part("startup", () =>
        {
            var all = Startup.Read();
            Must(all.Count > 0 || Environment.GetEnvironmentVariable("CI") is not null, $"{all.Count} start with Windows, {all.Count(a => a.On)} on, {all.Count(a => a.NeedsAdministrator)} need an administrator");
            // One of our own, so nothing of the user is touched
            const string Name = "AtlasControlTry", Run = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", Notes = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Run);
            try
            {
                key.SetValue(Name, "none");
                var off = Startup.Set(new(StartupPlace.User, Name, Name, true), false);
                var on = Startup.Set(new(StartupPlace.User, Name, Name, false), true);
                Must(off is null && on is null, $"off and on {off} {on}");
            }
            finally { key.DeleteValue(Name, false); using var notes = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Notes, true); notes?.DeleteValue(Name, false); }
        });
        Part("clock", () =>
        {
            var before = TimeZoneInfo.Local.Id;
            var system = new SystemSettings(new(), (_, change) => change(), () => null);
            string? wrong;
            try { wrong = system.SetTimeZone(before == "UTC" ? "W. Europe Standard Time" : "UTC"); } finally { system.SetTimeZone(before); }
            Must(wrong is null && TimeZoneInfo.Local.Id == before, $"time zone {wrong}");
        });
        Part("updates", () =>
        {
            var u = updates.Result;
            Must(u.Wrong is null, $"Windows Update: {u.Titles.Count} waiting, restart needed {u.Restart} {u.Wrong}");
        });
        lines.Add(bad == 0 ? "ALL OK" : $"{bad} FAILED");
        File.WriteAllLines(file, lines);
        return bad == 0 ? 0 : 1;
    }
}
