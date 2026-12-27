using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AtlasControl.Core;
using static AtlasControl.Windows.Radios;

namespace AtlasControl.Windows;

/// <summary>Finds Bluetooth devices that are near, pairs them, and removes them again.</summary>
/// <remarks>Windows' library for this is called by hand, like in Radios.</remarks>
internal static unsafe class Pairing
{
    private const string Space = "Windows.Devices.Enumeration.";
    /// <summary>The same question as Windows' own functions ask, for both kinds of Bluetooth.</summary>
    /// <remarks>Without the last part Windows searches the air first, also for what is paired, and that takes half a minute.</remarks>
    private static string Which(bool paired) => "(System.Devices.Aep.ProtocolId:=\"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}\" OR System.Devices.Aep.ProtocolId:=\"{bb7bb05e-5972-42b5-94fc-76eaa7084d49}\") AND " +
        $"(System.Devices.Aep.IsPaired:=System.StructuredQueryType.Boolean#{paired} OR System.Devices.Aep.Bluetooth.IssueInquiry:=System.StructuredQueryType.Boolean#{!paired})";
    private const int Endpoint = 5;
    private static readonly Guid Statics2 = new("493b4f34-a84f-45fd-9167-15d1cb1bd1f9"), Info2 = new("f156a638-7997-48d9-a10c-269d46533f48"), Pairing2 = new("f68612fd-0aee-4328-85cc-1c742bb1790d");
    private static readonly string Info = Class("DeviceInformation", "aba0fb95-4398-489d-8e44-e6130927011f"), Update = Class("DeviceInformationUpdate", "8f315305-d972-44b7-a37e-9e822c78213b"),
        Watcher = Class("DeviceWatcher", "c9eab97d-8f6b-4f96-a9f4-abc814e22271"), Custom = Class("DeviceInformationCustomPairing", "85138c02-4ee6-4914-8370-107a39144c0e"), Args = Class("DevicePairingRequestedEventArgs", "f717fc56-de6b-487f-8376-0180aca69963");
    private static string Class(string name, string id) => $"rc({Space}{name};{{{id}}})";
    private static Guid HandlerOf(string from, string what) => PairRules.TypeId($"pinterface({{9de1c534-6ae1-11e0-84e1-18a905bcc53f}};{from};{what})");

    // ---- Looking ---------------------------------------------------------------

    private static readonly object Lock = new();
    private static readonly Dictionary<string, nint> Near = [];
    private static nint _watcher;
    private static long _asked, _started;
    private static Timer? _end;

    /// <summary>What was found until now. Looking begins with the first call, and stops a few seconds after the last one.</summary>
    public static List<FoundDevice> Found()
    {
        lock (Lock)
        {
            _asked = Environment.TickCount64;
            if (_watcher == 0) Start();
            // Windows looks for about half a minute. Then it needs to be asked again.
            else if (_asked - _started > 35000) { Stop(false); Start(); }
            return PairRules.Shown(Near.Select(n => new FoundDevice(n.Key, Text(n.Value, 7))));
        }
    }

    private static void Start()
    {
        nint made;
        var statics = Factory();
        try { made = WithText(Which(false), q => { nint w; Check(((delegate* unmanaged<nint, nint, nint, int, nint*, int>)Slot(statics, 9))(statics, q, 0, Endpoint, &w)); return w; }); }
        finally { Marshal.Release(statics); }
        void On(int slot, string what, Action<nint> then)
        {
            var handler = Handler.Make(HandlerOf(Watcher, what), (_, x) => { lock (Lock) then(x); });
            long token;
            var error = ((delegate* unmanaged<nint, nint, long*, int>)Slot(made, slot))(made, handler, &token);
            Marshal.Release(handler);
            Check(error);
        }
        try
        {
            On(6, Info, x => { var id = Text(x, 6); Marshal.AddRef(x); if (Near.Remove(id, out var old)) Marshal.Release(old); Near[id] = x; });
            On(8, Update, x => { if (Near.TryGetValue(Text(x, 6), out var known)) _ = ((delegate* unmanaged<nint, nint, int>)Slot(known, 12))(known, x); });
            On(10, Update, x => { if (Near.Remove(Text(x, 6), out var gone)) Marshal.Release(gone); });
            Check(((delegate* unmanaged<nint, int>)Slot(made, 17))(made));
        }
        catch { Marshal.Release(made); throw; }
        (_watcher, _started) = (made, Environment.TickCount64);
        _end ??= new Timer(_ => { lock (Lock) if (_watcher != 0 && Environment.TickCount64 - _asked > 5000) Stop(true); }, null, 2000, 2000);
    }

    private static void Stop(bool forget)
    {
        _ = ((delegate* unmanaged<nint, int>)Slot(_watcher, 18))(_watcher);
        Marshal.Release(_watcher);
        _watcher = 0;
        if (!forget) return;
        foreach (var x in Near.Values) Marshal.Release(x);
        Near.Clear();
        _end?.Dispose();
        _end = null;
    }

    // ---- Pairing ---------------------------------------------------------------

    /// <param name="ask">Asked on another thread. Null is no, and empty is yes.</param>
    public static string? Pair(string id, Func<PairQuestion, string?> ask)
    {
        nint info;
        lock (Lock)
        {
            if (!Near.TryGetValue(id, out info)) return "It isn't there any more";
            Marshal.AddRef(info);
        }
        try
        {
            var status = 0;
            OnPairing(info, pairing =>
            {
                nint custom, asked = 0, result = 0;
                int said;
                Check(((delegate* unmanaged<nint, nint*, int>)Slot(pairing, 7))(pairing, &custom));
                long token = 0;
                try
                {
                    token = Listen(custom, ask);
                    // Only yes, show a code, type a code, and compare a code
                    Check(((delegate* unmanaged<nint, uint, nint*, int>)Slot(custom, 6))(custom, 15, &asked));
                    Wait(asked, 90000);
                    Check(((delegate* unmanaged<nint, nint*, int>)Slot(asked, 8))(asked, &result));
                    Check(((delegate* unmanaged<nint, int*, int>)Slot(result, 6))(result, &said));
                    status = said;
                }
                finally
                {
                    if (token != 0) _ = ((delegate* unmanaged<nint, long, int>)Slot(custom, 10))(custom, token);
                    foreach (var p in new[] { result, asked, custom }) if (p != 0) Marshal.Release(p);
                }
            });
            return PairRules.Wrong(status);
        }
        finally { Marshal.Release(info); }
    }

    private static long Listen(nint custom, Func<PairQuestion, string?> ask)
    {
        var handler = Handler.Make(HandlerOf(Custom, Args), (_, args) =>
        {
            int kind;
            Check(((delegate* unmanaged<nint, int*, int>)Slot(args, 7))(args, &kind));
            void Yes() => Check(((delegate* unmanaged<nint, int>)Slot(args, 9))(args));
            switch (kind)
            {
                case 1: Yes(); break;
                // It goes on while the code is shown, so this one doesn't wait for an answer.
                case 2: ask(new(PairAsk.Show, Text(args, 8))); Yes(); break;
                case 4: if (ask(new(PairAsk.Type, "")) is { Length: > 0 } pin) WithText(pin, p => { Check(((delegate* unmanaged<nint, nint, int>)Slot(args, 10))(args, p)); return 0; }); break;
                case 8: if (ask(new(PairAsk.Same, Text(args, 8))) is not null) Yes(); break;
            }
        });
        long token;
        var error = ((delegate* unmanaged<nint, nint, long*, int>)Slot(custom, 9))(custom, handler, &token);
        Marshal.Release(handler);
        Check(error);
        return token;
    }

    /// <summary>A device can be there twice, once for each kind of Bluetooth.</summary>
    public static string? Remove(string address)
    {
        var (seen, wrong) = (0, 0);
        EachPaired((id, info) =>
        {
            if (PairRules.Address(id) != address) return;
            seen++;
            OnPairing(info, pairing =>
            {
                nint asked, result = 0;
                int status;
                Check(((delegate* unmanaged<nint, nint*, int>)Slot(pairing, 9))(pairing, &asked));
                try
                {
                    Wait(asked, 30000);
                    Check(((delegate* unmanaged<nint, nint*, int>)Slot(asked, 8))(asked, &result));
                    Check(((delegate* unmanaged<nint, int*, int>)Slot(result, 6))(result, &status));
                    // 1 is that it was gone already
                    if (status > 1) wrong = status;
                }
                finally { foreach (var p in new[] { result, asked }) if (p != 0) Marshal.Release(p); }
            });
        });
        return seen == 0 ? "Windows doesn't know it any more" : wrong == 0 ? null : $"Windows couldn't remove it ({wrong})";
    }

    private static void EachPaired(Action<string, nint> with)
    {
        var statics = Factory();
        nint asked = 0, list = 0;
        try
        {
            asked = WithText(Which(true), q => { nint a; Check(((delegate* unmanaged<nint, nint, nint, int, nint*, int>)Slot(statics, 8))(statics, q, 0, Endpoint, &a)); return a; });
            Wait(asked, 20000);
            Check(((delegate* unmanaged<nint, nint*, int>)Slot(asked, 8))(asked, &list));
            uint n;
            Check(((delegate* unmanaged<nint, uint*, int>)Slot(list, 7))(list, &n));
            for (uint i = 0; i < n; i++)
            {
                nint info;
                Check(((delegate* unmanaged<nint, uint, nint*, int>)Slot(list, 6))(list, i, &info));
                try { with(Text(info, 6), info); } finally { Marshal.Release(info); }
            }
        }
        finally { foreach (var p in new[] { list, asked, statics }) if (p != 0) Marshal.Release(p); }
    }

    /// <summary>For trying it: how many are paired, and if Windows takes our handler. Changes nothing.</summary>
    public static (int Paired, int Listened) Try()
    {
        var (paired, listened) = (0, 0);
        EachPaired((_, info) =>
        {
            paired++;
            OnPairing(info, pairing =>
            {
                nint custom;
                Check(((delegate* unmanaged<nint, nint*, int>)Slot(pairing, 7))(pairing, &custom));
                try { Check(((delegate* unmanaged<nint, long, int>)Slot(custom, 10))(custom, Listen(custom, _ => null))); listened++; }
                finally { Marshal.Release(custom); }
            });
        });
        return (paired, listened);
    }

    // ---- Helpers ---------------------------------------------------------------

    private static void OnPairing(nint info, Action<nint> with)
    {
        nint pairing;
        Check(Marshal.QueryInterface(info, in Info2, out var info2));
        try { Check(((delegate* unmanaged<nint, nint*, int>)Slot(info2, 7))(info2, &pairing)); }
        finally { Marshal.Release(info2); }
        try
        {
            Check(Marshal.QueryInterface(pairing, in Pairing2, out var second));
            try { with(second); } finally { Marshal.Release(second); }
        }
        finally { Marshal.Release(pairing); }
    }

    private static nint Factory()
    {
        _ = RoInitialize(1);
        var kind = Statics2;
        return WithText(Space + "DeviceInformation", name => { Check(RoGetActivationFactory(name, ref kind, out var made)); return made; });
    }

    private static nint WithText(string text, Func<nint, nint> with)
    {
        Check(WindowsCreateString(text, (uint)text.Length, out var made));
        try { return with(made); } finally { _ = WindowsDeleteString(made); }
    }

    private static string Text(nint of, int slot)
    {
        nint text;
        Check(((delegate* unmanaged<nint, nint*, int>)Slot(of, slot))(of, &text));
        try { return Marshal.PtrToStringUni(WindowsGetStringRawBuffer(text, out var length), (int)length); }
        finally { _ = WindowsDeleteString(text); }
    }

    [DllImport("combase")] private static extern nint WindowsGetStringRawBuffer(nint text, out uint length);

    /// <summary>What Windows calls when something happens: a small object of its own kind, made by hand.</summary>
    private struct Handler
    {
        // Windows reads this one: it has to be the first.
#pragma warning disable CS0414
        private nint _table;
#pragma warning restore CS0414
        private int _users;
        private nint _what;
        private Guid _kind;
        private static readonly nint Table = MakeTable();

        private static nint MakeTable()
        {
            var t = (nint*)NativeMemory.Alloc(4, (nuint)sizeof(nint));
            t[0] = (nint)(delegate* unmanaged<Handler*, Guid*, nint*, int>)&Query;
            t[1] = (nint)(delegate* unmanaged<Handler*, uint>)&Add;
            t[2] = (nint)(delegate* unmanaged<Handler*, uint>)&Drop;
            t[3] = (nint)(delegate* unmanaged<Handler*, nint, nint, int>)&Call;
            return (nint)t;
        }

        public static nint Make(Guid kind, Action<nint, nint> what)
        {
            var h = (Handler*)NativeMemory.Alloc((nuint)sizeof(Handler));
            *h = new Handler { _table = Table, _users = 1, _what = GCHandle.ToIntPtr(GCHandle.Alloc(what)), _kind = kind };
            return (nint)h;
        }

        [UnmanagedCallersOnly]
        private static int Query(Handler* me, Guid* kind, nint* to)
        {
            // Itself, IUnknown, and IAgileObject: it may be called on any thread.
            if (*kind != me->_kind && *kind != new Guid("00000000-0000-0000-C000-000000000046") && *kind != new Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90")) { *to = 0; return unchecked((int)0x80004002); }
            Interlocked.Increment(ref me->_users);
            *to = (nint)me;
            return 0;
        }

        [UnmanagedCallersOnly] private static uint Add(Handler* me) => (uint)Interlocked.Increment(ref me->_users);

        [UnmanagedCallersOnly]
        private static uint Drop(Handler* me)
        {
            var left = Interlocked.Decrement(ref me->_users);
            if (left == 0) { GCHandle.FromIntPtr(me->_what).Free(); NativeMemory.Free(me); }
            return (uint)left;
        }

        [UnmanagedCallersOnly]
        private static int Call(Handler* me, nint from, nint what)
        {
            try { ((Action<nint, nint>)GCHandle.FromIntPtr(me->_what).Target!)(from, what); }
            catch (Exception e) { Log.Add($"Bluetooth: {e.Message}"); }
            return 0;
        }
    }
}
