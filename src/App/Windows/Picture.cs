using System.Runtime.InteropServices;
using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>HDR, and the colours of the main screen.</summary>
internal static unsafe class Picture
{
    /// <summary>Null when the main screen has no HDR, or Windows is too old to say.</summary>
    public static bool? Hdr => Target() is { } t && Info(t) is { } v && (v & 16) != 0 && (v & 8) == 0 ? (v & 32) != 0 : null;

    public static string? SetHdr(bool on)
    {
        if (Target() is not { } t) return "there is no screen";
        var set = Head(16, 24, t);
        set[5] = on ? 1u : 0;
        int error;
        fixed (uint* p = set) error = DisplayConfigSetDeviceInfo(p);
        return error != 0 ? $"Windows says {error}" : Hdr == on ? null : "Windows kept the old setting";
    }

    // DISPLAYCONFIG_DEVICE_INFO_HEADER: what, size, adapter (two numbers), id
    private static uint[] Head(uint what, uint size, (uint Low, uint High, uint Id) t) { var h = new uint[size / 4]; (h[0], h[1], h[2], h[3], h[4]) = (what, size, t.Low, t.High, t.Id); return h; }

    private static uint? Info((uint, uint, uint) t)
    {
        var get = Head(15, 36, t);
        fixed (uint* p = get) return DisplayConfigGetDeviceInfo(p) == 0 ? get[5] : null;
    }

    // -3 reads the size of text and apps, and -4 sets it. Windows Settings uses the same, but Microsoft has not documented it.
    private static int[]? Sizes()
    {
        if (Target(true) is not { } s) return null;
        var get = Head(unchecked((uint)-3), 32, s);
        fixed (uint* p = get) return DisplayConfigGetDeviceInfo(p) == 0 ? [(int)get[5], (int)get[6], (int)get[7]] : null;
    }

    public static (int[] Scales, int Now)? Scale => Sizes() is [var least, var now, var most] ? SizeRules.From(least, now, most) : null;

    public static string? SetScale(int percent)
    {
        if (Target(true) is not { } s || Sizes() is not [var least, _, var most]) return "it can't be read";
        if (SizeRules.Step(least, most, percent) is not { } step) return "this screen doesn't have that size";
        var set = Head(unchecked((uint)-4), 24, s);
        set[5] = unchecked((uint)step);
        int error;
        fixed (uint* p = set) error = DisplayConfigSetDeviceInfo(p);
        return error != 0 ? $"Windows says {error}" : Scale?.Now == percent ? null : "Windows kept the old size";
    }

    /// <param name="source">The picture itself, else the screen that shows it.</param>
    private static (uint, uint, uint)? Target(bool source = false)
    {
        // 2 is only what is in use. A path has 72 bytes, a mode 64.
        if (GetDisplayConfigBufferSizes(2, out var paths, out var modes) != 0 || paths == 0) return null;
        var (p, m) = (new uint[18 * paths], new uint[16 * Math.Max(modes, 1)]);
        fixed (uint* a = p) fixed (uint* b = m) if (QueryDisplayConfig(2, &paths, a, &modes, b, 0) != 0 || paths == 0) return null;
        // The main screen starts at 0, 0. Its place is in the mode of the source, after width, height and format.
        for (var i = 0; i < paths; i++)
        {
            var mode = p[18 * i + 3];
            if (mode < modes && m[16 * mode] == 1 && m[16 * mode + 7] == 0 && m[16 * mode + 8] == 0) return source ? (p[18 * i], p[18 * i + 1], p[18 * i + 2]) : (p[18 * i + 5], p[18 * i + 6], p[18 * i + 7]);
        }
        return null;
    }

    /// <summary>Windows forgets it with a restart, and sometimes with another resolution.</summary>
    public static string? SetLook(PictureLook look, bool night = false)
    {
        var dc = GetDC(0);
        if (dc == 0) return "there is no screen";
        try
        {
            var ramp = PictureLooks.Ramp(look, night);
            if (!SetDeviceGammaRamp(dc, ramp)) return "Windows didn't allow it";
            var now = new ushort[768];
            // The graphics card can round a little.
            return GetDeviceGammaRamp(dc, now) && ramp.Zip(now).All(x => Math.Abs(x.First - x.Second) <= 512) ? null : "the screen kept the old colours";
        }
        finally { _ = ReleaseDC(0, dc); }
    }

    public static ushort[]? Ramp()
    {
        var dc = GetDC(0);
        try { var now = new ushort[768]; return GetDeviceGammaRamp(dc, now) ? now : null; }
        finally { _ = ReleaseDC(0, dc); }
    }

    public static bool SetRamp(ushort[] ramp)
    {
        var dc = GetDC(0);
        try { return SetDeviceGammaRamp(dc, ramp); }
        finally { _ = ReleaseDC(0, dc); }
    }

    [DllImport("user32")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32")] private static extern int QueryDisplayConfig(uint flags, uint* paths, uint* path, uint* modes, uint* mode, nint topology);
    [DllImport("user32")] private static extern int DisplayConfigGetDeviceInfo(uint* packet);
    [DllImport("user32")] private static extern int DisplayConfigSetDeviceInfo(uint* packet);
    [DllImport("user32")] private static extern nint GetDC(nint window);
    [DllImport("user32")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32")] private static extern bool SetDeviceGammaRamp(nint dc, ushort[] ramp);
    [DllImport("gdi32")] private static extern bool GetDeviceGammaRamp(nint dc, [Out] ushort[] ramp);
}
