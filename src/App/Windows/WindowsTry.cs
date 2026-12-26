using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Tries what the Windows tab can change on a real device, and puts it back at once. Started by hand, with --windows-try and a file.</summary>
/// <remarks>Wi-Fi is only read, because this can be started over the network.</remarks>
internal static class WindowsTry
{
    public static int Run(string file)
    {
        var lines = new List<string>();
        var bad = 0;
        void Must(bool ok, string what) { lines.Add($"{(ok ? "OK" : "FAILED")}: {what}"); if (!ok) bad++; }
        void Part(string name, Action part) { try { part(); } catch (Exception e) { Must(false, $"{name}: {e.Message}"); } }

        Part("radios", () =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var (wifi, bluetooth) = Radios.Read();
            var things = Radios.Paired();
            Must(wifi is not null && bluetooth is not null, $"Wi-Fi {wifi}, Bluetooth {bluetooth}, read in {clock.ElapsedMilliseconds} ms");
            lines.Add($"Paired: {string.Join(", ", things.Select(t => $"connected {t.Connected}, battery {t.Battery}"))}");
            if (bluetooth != true || things.Any(t => t.Connected)) { lines.Add("Bluetooth is off or in use, so it is not tried"); return; }
            string? off, on;
            bool? seen;
            try { off = Radios.Set(null, false); Thread.Sleep(1500); seen = Radios.Read().Bluetooth; }
            finally { on = Radios.Set(null, true); }
            Thread.Sleep(1500);
            Must(off is null && on is null && seen == false && Radios.Read().Bluetooth == true, $"Bluetooth off and on {off} {on}");
        });
        Part("sound", () =>
        {
            var before = Sound.Read();
            Must(before.Outputs.Count > 0 && before.Output is not null, $"{before.Outputs.Count} outputs, volume {before.Volume}, microphone {before.Microphone}");
            if (before.Volume is > 0 and var v)
            {
                try { Sound.SetVolume(v == 10 ? 12 : 10); Must(Sound.Read().Volume == (v == 10 ? 12 : 10), "volume changed"); }
                finally { Sound.SetVolume(v); }
                Must(Sound.Read().Volume == v, $"volume back at {v}");
            }
            if (before.Microphone is { } m)
            {
                try { Sound.SetMicrophone(!m); Must(Sound.Read().Microphone == !m, "microphone changed"); }
                finally { Sound.SetMicrophone(m); }
                Must(Sound.Read().Microphone == m, "microphone as before");
            }
            if (before.Output is not { } o) return;
            var other = before.Outputs.FirstOrDefault(x => x.Id != o)?.Id;
            try { Sound.SetOutput(other ?? o); Must(Sound.Read().Output == (other ?? o), other is null ? "the only output can be chosen" : "another output chosen"); }
            finally { Sound.SetOutput(o); }
            Must(Sound.Read().Output == o, "output as before");
        });
        Part("picture", () =>
        {
            lines.Add($"HDR: {Picture.Hdr?.ToString() ?? "not on this screen"}");
            var before = Picture.Ramp()!;
            try { foreach (var look in Enum.GetValues<PictureLook>()) { var wrong = Picture.SetLook(look); Must(wrong is null, $"picture {look} {wrong}"); Thread.Sleep(400); } }
            finally { Picture.SetRamp(before); }
            Must(Picture.Ramp()!.SequenceEqual(before), "picture as before");
        });
        Part("boost", () =>
        {
            var before = PowerPlans.Boost!;
            try { var wrong = PowerPlans.SetBoost([0, 0]); Must(wrong is null, $"CPU boost off {wrong}"); }
            finally { PowerPlans.SetBoost(before); }
            Must(PowerPlans.Boost!.SequenceEqual(before), $"CPU boost as before: {string.Join("/", before)}");
        });
        Part("hibernate", () =>
        {
            var before = PowerPlans.Hibernate!;
            try { var wrong = PowerPlans.SetHibernate([7200, 7200]); Must(wrong is null, $"hibernate time {wrong}"); }
            finally { PowerPlans.SetHibernate(before); }
            Must(PowerPlans.Hibernate!.SequenceEqual(before), $"hibernate time as before: {string.Join("/", before)}, turned on in Windows: {PowerPlans.HibernateReady}");
        });
        lines.Add(bad == 0 ? "ALL OK" : $"{bad} FAILED");
        File.WriteAllLines(file, lines);
        return bad == 0 ? 0 : 1;
    }
}
