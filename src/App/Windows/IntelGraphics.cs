using System.Runtime.InteropServices;
using System.Text;
using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Intel's own library, which comes with the graphics driver. Started once for all who use it.</summary>
internal static unsafe class IntelLibrary
{
    private static readonly Lock Lock = new();
    private static int _users;
    private static nint _api, _device;

    /// <summary>The graphics. Each Open needs a Close.</summary>
    public static nint Open()
    {
        lock (Lock)
        {
            if (_users == 0) Start();
            _users++;
            return _device;
        }
    }

    public static void Close()
    {
        lock (Lock)
        {
            if (_users == 0 || --_users > 0) return;
            ctlClose(_api);
            (_api, _device) = (0, 0);
        }
    }

    private static void Start()
    {
        // ctl_init_args_t: size, version, the library version we know (1.1), flags
        var init = stackalloc byte[36];
        new Span<byte>(init, 36).Clear();
        *(uint*)init = 36;
        *(uint*)(init + 8) = 1 << 16 | 1;
        nint api;
        Check(ctlInit(init, &api), "start");
        try
        {
            uint n = 0;
            Check(ctlEnumerateDevices(api, &n, null), "count");
            if (n == 0) throw new InvalidOperationException("no Intel graphics");
            var all = new nint[n];
            fixed (nint* p = all) Check(ctlEnumerateDevices(api, &n, p), "list");
            (_api, _device) = (api, all[0]);
        }
        catch { ctlClose(api); throw; }
    }

    public static void Check(uint error, string what) { if (error != 0) throw new InvalidOperationException($"Intel graphics, {what}: 0x{error:X8}"); }

    [DllImport("ControlLib")] private static extern uint ctlInit(byte* args, nint* api);
    [DllImport("ControlLib")] private static extern uint ctlClose(nint api);
    [DllImport("ControlLib")] private static extern uint ctlEnumerateDevices(nint api, uint* count, nint* devices);
}

/// <summary>Reads and sets what a game gets from the graphics driver. The driver keeps it, so Intel's app shows the same.</summary>
internal sealed unsafe class IntelGraphics : IDisposable
{
    private const int NotThere = 0x40000014;
    // ctl_3d_feature_t and the kind of value: 2 a number that can be off, 4 a choice, 5 a structure of its own
    private static readonly Dictionary<GraphicsField, (uint Id, uint Kind)> Features = new()
    {
        [GraphicsField.FrameLimit] = (2, 2), [GraphicsField.LowLatency] = (16, 4), [GraphicsField.FrameSync] = (9, 4), [GraphicsField.FrameGeneration] = (17, 4), [GraphicsField.Endurance] = (1, 5), [GraphicsField.Edges] = (4, 4)
    };

    private readonly nint _device = IntelLibrary.Open();
    private bool _closed;

    /// <param name="program">The game's file name, or null.</param>
    public GraphicsValues Read(string? program, string? game, DrawsWith draws)
    {
        // ctl_3d_feature_caps_t, first only to count
        var caps = stackalloc byte[24];
        new Span<byte>(caps, 24).Clear();
        *(uint*)caps = 24;
        IntelLibrary.Check(ctlGetSupported3DCapabilities(_device, caps), "settings");
        var n = (int)Math.Min(*(uint*)(caps + 8), 64);
        // ctl_3d_feature_details_t has 72 bytes: number at 0, kind at 4, values at 8, kinds of games at 64
        var all = new byte[72 * Math.Max(n, 1)];
        var now = new Dictionary<GraphicsField, int>();
        var works = new Dictionary<GraphicsField, DrawsWith>();
        Dictionary<GraphicsField, int> own = [];
        var syncs = 0;
        fixed (byte* a = all)
        {
            *(byte**)(caps + 16) = a;
            IntelLibrary.Check(ctlGetSupported3DCapabilities(_device, caps), "settings");
            for (var i = 0; i < n; i++)
            {
                var d = a + 72 * i;
                var field = Features.Where(f => f.Value == (*(uint*)d, *(uint*)(d + 4))).Select(f => (GraphicsField?)f.Key).FirstOrDefault();
                if (field is not { } known) continue;
                works[known] = (DrawsWith)(*(ushort*)(d + 64) & 15);
                if (known == GraphicsField.FrameSync) syncs = (int)*(ulong*)(d + 8);
                now[known] = Get(known, null) ?? GraphicsRules.Usual(known);
                if (program is not null && Get(known, program) is { } mine) own[known] = mine;
            }
        }
        var most = 0;
        if (Screen() is { } s)
        {
            most = s.Most;
            now[GraphicsField.Sharpness] = Sharpness(s.Output);
        }
        return new(now, own.Count > 0 ? own : null, works, game, draws, syncs, most);
    }

    /// <summary>Null when nothing was ever chosen.</summary>
    private int? Get(GraphicsField field, string? program)
    {
        int first = 0, second = 0;
        var error = Call(field, program, false, ref first, ref second);
        if (error == NotThere) return null;
        IntelLibrary.Check(error, $"{field}");
        return field switch
        {
            GraphicsField.FrameLimit => (first & 0xFF) != 0 ? second : 0,
            GraphicsField.Endurance => first switch { 0 => 0, 1 => second + 1, _ => GraphicsRules.EnduranceAutomatic },
            _ => first
        };
    }

    /// <summary>Sets it and reads it back. Returns what went wrong, or null.</summary>
    public string? Set(GraphicsField field, int value, string? program)
    {
        if (field == GraphicsField.Sharpness) return SetSharpness(value);
        var (first, second) = field switch
        {
            GraphicsField.FrameLimit => (value > 0 ? 1 : 0, value),
            GraphicsField.Endurance => value switch { 0 => (0, 0), GraphicsRules.EnduranceAutomatic => (2, 1), _ => (1, value - 1) },
            _ => (value, 0)
        };
        var error = Call(field, program, true, ref first, ref second);
        if (error != 0) return $"the driver says 0x{error:X8}";
        return Get(field, program) == value ? null : "the driver kept the old value";
    }

    private uint Call(GraphicsField field, string? program, bool set, ref int first, ref int second)
    {
        var (id, kind) = Features[field];
        // ctl_3d_feature_getset_t, and room for ctl_endurance_gaming_t
        var f = stackalloc byte[56];
        new Span<byte>(f, 56).Clear();
        var custom = stackalloc int[4] { first, second, 0, 0 };
        var name = Encoding.UTF8.GetBytes((program ?? "") + "\0");
        fixed (byte* p = name)
        {
            *(uint*)f = 56;
            *(uint*)(f + 8) = id;
            *(byte**)(f + 16) = p;
            f[24] = (byte)(name.Length - 1);
            f[25] = (byte)(set ? 1 : 0);
            *(uint*)(f + 28) = kind;
            if (kind == 5) { *(int*)(f + 40) = 8; *(int**)(f + 48) = custom; }
            else { *(int*)(f + 32) = first; *(int*)(f + 36) = second; }
            var error = ctlGetSet3DFeature(_device, f);
            (first, second) = kind == 5 ? (custom[0], custom[1]) : (*(int*)(f + 32), *(int*)(f + 36));
            return error;
        }
    }

    // ---- The screen --------------------------------------------------------

    /// <summary>The connection with a screen that can be made sharper. The driver lists empty ones too.</summary>
    private (nint Output, int Most)? Screen()
    {
        uint n = 0;
        if (ctlEnumerateDisplayOutputs(_device, &n, null) != 0 || n is 0 or > 64) return null;
        var all = new nint[n];
        fixed (nint* p = all) if (ctlEnumerateDisplayOutputs(_device, &n, p) != 0) return null;
        // ctl_sharpness_caps_t, with room for a few filters of 20 bytes: kind, least, most, step, usual
        var caps = stackalloc byte[24];
        var filters = stackalloc byte[80];
        foreach (var o in all.Where(o => o != 0))
        {
            new Span<byte>(caps, 24).Clear();
            new Span<byte>(filters, 80).Clear();
            *(uint*)caps = 24;
            if (ctlGetSharpnessCaps(o, caps) != 0 || caps[12] is 0 or > 4) continue;
            *(byte**)(caps + 16) = filters;
            if (ctlGetSharpnessCaps(o, caps) != 0) continue;
            // On the Atlas the filter calls itself the other kind, but the flags are right.
            if ((*(uint*)(caps + 8) & Adaptive) != 0) return (o, (int)Math.Clamp(*(float*)(filters + 8), 0, 10));
        }
        return null;
    }

    private const uint Adaptive = 2;

    private static int Sharpness(nint output)
    {
        var s = stackalloc byte[16];
        new Span<byte>(s, 16).Clear();
        *(uint*)s = 16;
        IntelLibrary.Check(ctlGetCurrentSharpness(output, s), "sharpness");
        return s[5] != 0 ? (int)Math.Round(*(float*)(s + 12)) : 0;
    }

    private string? SetSharpness(int value)
    {
        if (Screen() is not { } screen || value < 0 || value > screen.Most) return "the screen doesn't allow it";
        var s = stackalloc byte[16];
        new Span<byte>(s, 16).Clear();
        *(uint*)s = 16;
        s[5] = (byte)(value > 0 ? 1 : 0);
        *(uint*)(s + 8) = Adaptive;
        *(float*)(s + 12) = value;
        var error = ctlSetCurrentSharpness(screen.Output, s);
        if (error != 0) return $"the driver says 0x{error:X8}";
        return Sharpness(screen.Output) == value ? null : "the driver kept the old value";
    }

    public void Dispose()
    {
        if (_closed) return;
        _closed = true;
        IntelLibrary.Close();
    }

    [DllImport("ControlLib")] private static extern uint ctlGetSupported3DCapabilities(nint device, byte* caps);
    [DllImport("ControlLib")] private static extern uint ctlGetSet3DFeature(nint device, byte* feature);
    [DllImport("ControlLib")] private static extern uint ctlEnumerateDisplayOutputs(nint device, uint* count, nint* outputs);
    [DllImport("ControlLib")] private static extern uint ctlGetSharpnessCaps(nint output, byte* caps);
    [DllImport("ControlLib")] private static extern uint ctlGetCurrentSharpness(nint output, byte* settings);
    [DllImport("ControlLib")] private static extern uint ctlSetCurrentSharpness(nint output, byte* settings);
}
