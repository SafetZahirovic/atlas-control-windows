using System.Runtime.InteropServices;
using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Brightness, resolution, refresh rate and VRR. Needs no administrator rights.</summary>
internal static unsafe class ScreenSettings
{
    // The panel in the Atlas 8
    private const string AtlasPanel = "BOE0CFF";

    // ---- Resolution and refresh rate ----------------------------------------

    private static Native.DevMode Empty => new() { Size = (ushort)Marshal.SizeOf<Native.DevMode>() };

    public static ScreenMode? Now()
    {
        var m = Empty;
        return Native.EnumDisplaySettingsW(null, -1, ref m) ? new((int)m.Width, (int)m.Height, (int)m.Hz) : null;
    }

    public static List<ScreenMode> All()
    {
        var all = new List<ScreenMode>();
        var m = Empty;
        for (var i = 0; Native.EnumDisplaySettingsW(null, i, ref m); i++) if (m.Bits == 32) all.Add(new((int)m.Width, (int)m.Height, (int)m.Hz));
        return [.. all.Distinct()];
    }

    public static bool BuiltIn()
    {
        for (uint i = 0; ; i++)
        {
            var card = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
            if (!EnumDisplayDevicesW(null, i, ref card, 0)) return false;
            // 4 is the main screen
            if ((card.Flags & 4) == 0) continue;
            var screen = new DisplayDevice { Size = card.Size };
            return EnumDisplayDevicesW(card.Name, 0, ref screen, 0) && screen.Id.Contains(AtlasPanel, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>If a TV or monitor shows a picture now.</summary>
    public static bool Another()
    {
        if (GetDisplayConfigBufferSizes(2, out var paths, out var modes) != 0 || paths == 0) return false;
        // A path has 72 bytes. The kind of plug is the tenth number.
        var (p, m) = (new uint[18 * paths], new uint[16 * Math.Max(modes, 1)]);
        fixed (uint* a = p) fixed (uint* b = m) if (QueryDisplayConfig(2, &paths, a, &modes, b, 0) != 0) return false;
        // These three are screens inside the device.
        for (var i = 0; i < paths; i++) if (p[18 * i + 9] is not (0x80000000 or 11 or 13)) return true;
        return false;
    }

    [DllImport("user32")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32")] private static extern int QueryDisplayConfig(uint flags, uint* paths, uint* path, uint* modes, uint* mode, nint topology);

    /// <param name="keep">Also after the next sign-in. Without it, Windows forgets it then.</param>
    public static string? Set(ScreenMode mode, bool keep)
    {
        if (!All().Contains(mode)) return "Windows doesn't offer this";
        var m = Empty;
        // Width, height and refresh rate
        (m.Width, m.Height, m.Hz, m.Fields) = ((uint)mode.Width, (uint)mode.Height, (uint)mode.Hz, 0x80000 | 0x100000 | 0x400000);
        // 2 only asks if it would work, 1 keeps it
        var answer = ChangeDisplaySettingsExW(null, ref m, 0, 2, 0);
        if (answer == 0) answer = ChangeDisplaySettingsExW(null, ref m, 0, keep ? 1u : 0, 0);
        if (answer != 0) return $"Windows says {answer}";
        return Now() == mode ? null : $"the screen is at {Now()}";
    }

    // ---- Brightness ----------------------------------------------------------

    public static int? Brightness()
    {
        // Which one counts (1 charger, 2 battery), then the value for each
        var b = new byte[3];
        return Lcd(0x230498, null, b) ? b[0] == 2 ? b[2] : b[1] : null;
    }

    public static string? SetBrightness(int percent, bool allowOff = false)
    {
        var p = (byte)Math.Clamp(percent, allowOff ? 0 : ScreenRules.Darkest, 100);
        if (!Lcd(0x23049C, [3, p, p], null)) return "the screen doesn't take it";
        // It takes a moment until the screen says the new value.
        int? now = null;
        for (var i = 0; i < 25; i++) { if ((now = Brightness()) == p) return null; Thread.Sleep(20); }
        return $"the screen says {now}";
    }

    private static bool Lcd(uint what, byte[]? give, byte[]? get)
    {
        var h = CreateFileW(@"\\.\LCD", 0, 3, 0, 3, 0, 0);
        if (h == -1) return false;
        try { return DeviceIoControl(h, what, give, give?.Length ?? 0, get, get?.Length ?? 0, out var n, 0) && (get is null || n == get.Length); }
        finally { Native.CloseHandle(h); }
    }

    // ---- VRR -----------------------------------------------------------------

    private const uint Off = 5, Usual = 1, Standard = 6;

    /// <summary>What the driver has now, to go back to: profile, highest, lowest, and how fast it may change.</summary>
    public static float[]? Vrr()
    {
        var device = IntelLibrary.Open();
        try { return Output(device) is { } o ? Get(o) : null; }
        finally { IntelLibrary.Close(); }
    }

    public static VrrValues? Values(float[]? v) => v is null ? null : new(v[2] < v[1], (int)Math.Round(v[2]), (int)Math.Round(v[1]));

    /// <param name="before">What it was before it was turned off, or null.</param>
    public static string? SetVrr(bool on, float[]? before)
    {
        var device = IntelLibrary.Open();
        try
        {
            if (Output(device) is not { } o) return "the driver doesn't say which screen";
            float[][] tries = !on ? [[Off, 0, 0, 0, 0]] : [.. before is { Length: 5 } b && b[2] < b[1] ? new[] { b } : [], [Standard, 0, 0, 0, 0], [Usual, 0, 0, 0, 0]];
            var wrong = "";
            var p = stackalloc byte[28];
            foreach (var t in tries)
            {
                Fill(p, t);
                var error = ctlSetIntelArcSyncProfile(o, p);
                if (error != 0) { wrong = $"the driver says 0x{error:X8}"; continue; }
                if (Values(Get(o))?.On == on) return null;
                wrong = "the driver kept the old value";
            }
            return wrong;
        }
        finally { IntelLibrary.Close(); }
    }

    // ctl_intel_arc_sync_profile_params_t: size, version, profile, highest and lowest rate, microseconds up and down
    private static void Fill(byte* p, float[] v)
    {
        new Span<byte>(p, 28).Clear();
        *(uint*)p = 28;
        *(uint*)(p + 8) = (uint)v[0];
        *(float*)(p + 12) = v[1];
        *(float*)(p + 16) = v[2];
        *(uint*)(p + 20) = (uint)v[3];
        *(uint*)(p + 24) = (uint)v[4];
    }

    private static float[]? Get(nint output)
    {
        var p = stackalloc byte[28];
        Fill(p, new float[5]);
        return ctlGetIntelArcSyncProfile(output, p) != 0 || *(uint*)(p + 8) == 0 ? null : [*(uint*)(p + 8), *(float*)(p + 12), *(float*)(p + 16), *(uint*)(p + 20), *(uint*)(p + 24)];
    }

    /// <summary>The only connection with a screen that can do VRR. The driver lists empty ones too.</summary>
    private static nint? Output(nint device)
    {
        uint n = 0;
        if (ctlEnumerateDisplayOutputs(device, &n, null) != 0 || n is 0 or > 64) return null;
        var all = new nint[n];
        fixed (nint* p = all) if (ctlEnumerateDisplayOutputs(device, &n, p) != 0) return null;
        var can = all.Where(o => o != 0 && Get(o) is not null).ToList();
        return can.Count == 1 ? can[0] : null;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool EnumDisplayDevicesW(string? device, uint number, ref DisplayDevice d, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int ChangeDisplaySettingsExW(string? device, ref Native.DevMode m, nint window, uint flags, nint more);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateFileW(string name, uint access, uint share, nint security, uint open, uint flags, nint template);
    [DllImport("kernel32", SetLastError = true)] private static extern bool DeviceIoControl(nint h, uint code, byte[]? give, int giveSize, byte[]? get, int getSize, out int n, nint wait);
    [DllImport("ControlLib")] private static extern uint ctlEnumerateDisplayOutputs(nint device, uint* count, nint* outputs);
    [DllImport("ControlLib")] private static extern uint ctlGetIntelArcSyncProfile(nint output, byte* profile);
    [DllImport("ControlLib")] private static extern uint ctlSetIntelArcSyncProfile(nint output, byte* profile);
}

/// <summary>Tries the screen settings on a real device and puts them back at once. Started by hand, with --screen-try and a file.</summary>
internal static class ScreenTry
{
    public static int Run(string file)
    {
        var lines = new List<string>();
        var bad = 0;
        void Must(bool ok, string what) { lines.Add($"{(ok ? "OK" : "FAILED")}: {what}"); if (!ok) bad++; }
        try
        {
            var (now, all, light, vrr) = (ScreenSettings.Now()!, ScreenSettings.All(), ScreenSettings.Brightness(), ScreenSettings.Vrr());
            var values = new ScreenValues(now, all, ScreenSettings.BuiltIn(), light, ScreenSettings.Values(vrr));
            lines.Add($"{now}, built-in {values.BuiltIn}, another screen {ScreenSettings.Another()}, brightness {light}, VRR {values.Vrr} ({(vrr is null ? "" : string.Join(" ", vrr))})");
            lines.Add($"Sizes: {string.Join(", ", ScreenRules.Sizes(values))}. Rates: {string.Join(", ", ScreenRules.Rates(values))}");
            if (light is { } l)
            {
                try { foreach (var p in new[] { 30, 50 }) { var t = System.Diagnostics.Stopwatch.StartNew(); var wrong = ScreenSettings.SetBrightness(p); Must(wrong is null, $"brightness {p} after {t.ElapsedMilliseconds} ms {wrong}"); } }
                finally { ScreenSettings.SetBrightness(l); }
                Must(ScreenSettings.Brightness() == l, $"brightness back at {l}");
            }
            Must(vrr is not null || !values.BuiltIn, "VRR can be read. It can't while the screen is off");
            if (vrr is not null && values.Vrr!.On)
            {
                try
                {
                    Must(ScreenSettings.SetVrr(false, null) is null, "VRR off");
                    Must(ScreenSettings.SetVrr(true, null) is null, $"VRR on without knowing what it was: {ScreenSettings.Values(ScreenSettings.Vrr())}");
                }
                finally { ScreenSettings.SetVrr(true, vrr); }
                Must(ScreenSettings.Vrr()!.SequenceEqual(vrr), "VRR as before");
            }
            // A short look at another refresh rate and another size, never kept
            try
            {
                foreach (var m in new[] { all.Where(m => (m.Width, m.Height) == (now.Width, now.Height) && m.Hz != now.Hz).MinBy(m => Math.Abs(m.Hz - 60)), ScreenRules.Sizes(values).Where(s => s != (now.Width, now.Height)).Select(s => ScreenRules.Resized(values, s.Width, s.Height)).FirstOrDefault() })
                    if (m is not null) { var wrong = ScreenSettings.Set(m, false); Must(wrong is null, $"{m} {wrong}"); Thread.Sleep(1500); }
            }
            finally { ScreenSettings.Set(now, false); }
            Must(ScreenSettings.Now() == now, "size and refresh rate as before");
        }
        catch (Exception e) { Must(false, e.ToString()); }
        lines.Add(bad == 0 ? "ALL OK" : $"{bad} FAILED");
        File.WriteAllLines(file, lines);
        return bad == 0 ? 0 : 1;
    }
}
