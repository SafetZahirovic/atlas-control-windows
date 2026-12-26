using System.Runtime.InteropServices;
using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Hears from Windows when a program shows a frame. Nothing is put into the game.</summary>
/// <remarks>Windows allows it for administrators and for users in the group Performance Log Users.</remarks>
internal sealed unsafe class FrameTrace : IDisposable
{
    public const string Usual = "AtlasControlFrames";
    private readonly string _name;
    // DirectX 10 to 12, DirectX 9, and Windows' graphics kernel for everything else
    private static readonly Guid Dxgi = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9"), D3D9 = new("783ACA0A-790E-4D7F-8451-AA850511C6B9"), Kernel = new("802EC45A-1E99-4B83-9920-87C98277BA9D");
    private readonly EventCallback _callback;
    private readonly ulong _open;
    private readonly long _session;
    private bool _ended;

    public FrameLog Frames { get; } = new();

    /// <param name="name">Windows has only one with each name.</param>
    public FrameTrace(string name = Usual)
    {
        _name = name;
        _callback = Heard;
        // A crash can leave the old one running.
        Stop(0);
        var p = Properties();
        try
        {
            Check(StartTraceW(out _session, _name, p), "start");
            try
            {
                Listen(Dxgi, 0, 42, 55);
                Listen(D3D9, 0, 1);
                Listen(Kernel, 0x8000000, 184);
                // EVENT_TRACE_LOGFILEW: name at 8, mode at 28, callback at 424
                var log = stackalloc byte[448];
                new Span<byte>(log, 448).Clear();
                fixed (char* text = _name)
                {
                    *(char**)(log + 8) = text;
                    // Live, as records, with the raw clock
                    *(uint*)(log + 28) = 0x100 | 0x10000000 | 0x1000;
                    *(nint*)(log + 424) = Marshal.GetFunctionPointerForDelegate(_callback);
                    _open = OpenTraceW(log);
                }
                if (_open is ulong.MaxValue or 0xFFFFFFFF) throw new System.ComponentModel.Win32Exception();
            }
            catch { Stop(_session); throw; }
        }
        finally { NativeMemory.Free(p); }
        new Thread(() => { var h = _open; ProcessTrace(&h, 1, 0, 0); }) { IsBackground = true, Name = "Frames" }.Start();
    }

    private void Heard(byte* e)
    {
        if (_ended) return;
        var provider = *(Guid*)(e + 24);
        var source = provider == Dxgi ? FrameSource.Dxgi : provider == D3D9 ? FrameSource.D3D9 : provider == Kernel ? FrameSource.Kernel : (FrameSource?)null;
        if (source is { } s) Frames.Add(*(uint*)(e + 12), s, *(long*)(e + 16));
    }

    /// <summary>Brings what Windows still holds back.</summary>
    public void Flush() { var p = Properties(); ControlTraceW(_session, null, p, 3); NativeMemory.Free(p); }

    // Only the events that are needed, so it stays cheap
    private void Listen(Guid provider, ulong keyword, params ushort[] ids)
    {
        var list = stackalloc ushort[2 + ids.Length];
        (list[0], list[1]) = (1, (ushort)ids.Length);
        for (var i = 0; i < ids.Length; i++) list[2 + i] = ids[i];
        var filter = new Filter { Data = (ulong)list, Size = (uint)(4 + ids.Length * 2), Type = 0x80000200 };
        var options = new EnableOptions { Version = 2, Filters = (nint)(&filter), Count = 1 };
        Check(EnableTraceEx2(_session, &provider, 1, 4, keyword, 0, 0, &options), "listen");
    }

    private static byte* Properties()
    {
        // EVENT_TRACE_PROPERTIES, then room for the name
        const int size = 120, all = size + 256;
        var p = (byte*)NativeMemory.AllocZeroed(all);
        *(uint*)p = all;
        *(uint*)(p + 40) = 1;
        *(uint*)(p + 44) = 0x20000;
        *(uint*)(p + 48) = 16;
        *(uint*)(p + 64) = 0x100;
        *(uint*)(p + 68) = 1;
        *(uint*)(p + 116) = size;
        return p;
    }

    private void Stop(long session) { var p = Properties(); ControlTraceW(session, session == 0 ? _name : null, p, 1); NativeMemory.Free(p); }

    private static void Check(uint error, string what) { if (error != 0) throw new System.ComponentModel.Win32Exception((int)error, $"{what}: {new System.ComponentModel.Win32Exception((int)error).Message}"); }

    public void Dispose()
    {
        if (_ended) return;
        _ended = true;
        Stop(_session);
        CloseTrace(_open);
        GC.KeepAlive(_callback);
    }

    [StructLayout(LayoutKind.Sequential)] private struct Filter { public ulong Data; public uint Size, Type; }
    [StructLayout(LayoutKind.Sequential)] private struct EnableOptions { public uint Version, Property, Control; public Guid Source; public nint Filters; public uint Count; }
    private delegate void EventCallback(byte* record);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] private static extern uint StartTraceW(out long session, string name, byte* properties);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] private static extern uint ControlTraceW(long session, string? name, byte* properties, uint what);
    [DllImport("advapi32")] private static extern uint EnableTraceEx2(long session, Guid* provider, uint what, byte level, ulong any, ulong all, uint timeout, EnableOptions* options);
    [DllImport("advapi32", SetLastError = true)] private static extern ulong OpenTraceW(byte* log);
    [DllImport("advapi32")] private static extern uint ProcessTrace(ulong* open, uint count, nint from, nint to);
    [DllImport("advapi32")] private static extern uint CloseTrace(ulong open);
}
