using System.Buffers.Binary;
using System.Runtime.InteropServices;
using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Hears the Predator button, M1 and M2 and the hotkeys, also while a game is in front.</summary>
/// <remarks>Uses Raw Input, so the controller itself is never opened or written to.</remarks>
internal sealed class ButtonListener
{
    private const uint WmInput = 0x00FF, WmHotkey = 0x0312, WmPowerBroadcast = 0x0218, PbtPowerSettingChange = 0x8013, InputSink = 0x100;
    private static readonly Guid DisplayState = new("6fe69556-704a-47a0-8f24-c28d936fda47");
    private const int HoldKey = 1, KeyboardKey = 2, FocusKey = 3;
    private readonly Native.WndProc _proc;
    private readonly Shortcuts _shortcuts;
    private string _last = "";
    private volatile bool _canFocus;
    private nint _bring;
    private readonly HashSet<ushort> _keysDown = [];

    public event Action<string>? OpenPanel;
    public event Action? LeftButton;
    public event Action? Activity;
    /// <summary>What the shortcut does: a Shortcut, or a keyboard key from PadKeys.</summary>
    public event Action<int>? Shortcut;
    /// <summary>Windows' display state: 0 off, 1 on, 2 dimmed.</summary>
    public event Action<int>? DisplayChanged;
    /// <summary>What is held together with M1 or M2, and the sticks meanwhile.</summary>
    public Pad Held { get; private set; }
    public PadState HeldSticks { get; private set; }

    /// <param name="does">What each shortcut of M1 and M2 does. Asked every time.</param>
    public ButtonListener(Func<string, int>? does = null) => (_proc, _shortcuts) = (OnMessage, new(does ?? BackCombos.Usual));

    public void Start(ManualResetEventSlim? ready = null) => new Thread(() => Run(ready)) { IsBackground = true, Name = "Buttons" }.Start();

    /// <summary>Gives a window the focus. Windows only lets a program do that after input meant for it, such as its own hotkey.</summary>
    public void BringToFront(nint window)
    {
        if (!_canFocus) { Sender.Nudge(); Native.SetForegroundWindow(window); return; }
        Interlocked.Exchange(ref _bring, window);
        Sender.Press(0x87);
    }

    private void Run(ManualResetEventSlim? ready)
    {
        var module = Native.GetModuleHandleW(null);
        var cls = new Native.WndClass { Proc = Marshal.GetFunctionPointerForDelegate(_proc), Instance = module, Name = "AtlasControlButtons" };
        Native.RegisterClassW(ref cls);
        // -3 is a window that only gets messages
        var hwnd = Native.CreateWindowExW(0, cls.Name, "", 0, 0, 0, 0, 0, -3, 0, module, 0);
        Native.RawDevice[] pages =
        [
            new() { Page = 0x0088, Usage = 0x0001, Flags = InputSink, Target = hwnd },
            new() { Page = 0xFFF1, Usage = 0x00F5, Flags = InputSink, Target = hwnd }
        ];
        Result("Listening to the Atlas buttons", Native.RegisterRawInputDevices(pages, 2, (uint)Marshal.SizeOf<Native.RawDevice>()));
        // Also watch ordinary input so a power button press can be told apart from it.
        var generic = new List<Native.RawDevice>
        {
            new() { Page = 0x0001, Usage = 0x0002, Flags = InputSink, Target = hwnd }, // mouse
            new() { Page = 0x0001, Usage = 0x0006, Flags = InputSink, Target = hwnd }, // keyboard
            new() { Page = 0x0001, Usage = 0x0080, Flags = InputSink, Target = hwnd }, // system control
            new() { Page = 0x000C, Usage = 0x0001, Flags = InputSink, Target = hwnd }, // consumer control
            new() { Page = 0x000D, Usage = 0x0004, Flags = InputSink, Target = hwnd }  // touch screen
        };
        while (generic.Count > 0 && !Native.RegisterRawInputDevices([.. generic], (uint)generic.Count, (uint)Marshal.SizeOf<Native.RawDevice>()))
            generic.RemoveAt(generic.Count - 1);
        Result("Listening to ordinary input", generic.Count > 0);
        // 0x4000: once per press, not again and again while it is held
        Result("Hotkey F22 (hold the Predator button)", Native.RegisterHotKey(hwnd, HoldKey, 0x4000, 0x85));
        Result("Hotkey Ctrl+Alt+A", Native.RegisterHotKey(hwnd, KeyboardKey, 0x4000 | 0x0001 | 0x0002, 'A'));
        // Only this app presses F24, see BringToFront
        _canFocus = Native.RegisterHotKey(hwnd, FocusKey, 0x4000, 0x87);
        Result("Hotkey F24 (for the focus)", _canFocus);
        var display = DisplayState;
        Result("Display power changes", Native.RegisterPowerSettingNotification(hwnd, ref display, 0) != 0);
        ready?.Set();
        while (Native.GetMessageW(out var m, 0, 0, 0) > 0) Native.DispatchMessageW(ref m);
    }

    private static void Result(string what, bool ok) => Log.Add(ok ? $"{what}: ready" : $"{what}: failed, error {Marshal.GetLastPInvokeError()}");

    private nint OnMessage(nint hwnd, uint msg, nint w, nint l)
    {
        try
        {
            if (msg == WmHotkey && w == FocusKey)
            {
                var window = Interlocked.Exchange(ref _bring, 0);
                if (window != 0) Native.SetForegroundWindow(window);
            }
            else if (msg == WmHotkey)
            {
                var name = w == HoldKey ? "Predator button held (F22)" : "Ctrl+Alt+A";
                Log.Add(name);
                OpenPanel?.Invoke(name);
            }
            else if (msg == WmInput)
            {
                InputWatch.Saw();
                ReadRaw(l);
            }
            else if (msg == WmPowerBroadcast && w == PbtPowerSettingChange && l != 0)
            {
                if (Marshal.PtrToStructure<Guid>(l) == DisplayState && Marshal.ReadInt32(l, 16) >= 1)
                    DisplayChanged?.Invoke(Marshal.ReadByte(l, 20));
            }
        }
        catch (Exception e) { Log.Add($"Button error: {e.Message}"); }
        return Native.DefWindowProcW(hwnd, msg, w, l);
    }

    private void ReadRaw(nint raw)
    {
        var header = 8 + 2 * nint.Size;
        uint size = 0;
        Native.GetRawInputData(raw, 0x10000003, null, ref size, (uint)header);
        if (size < header) return;
        var data = new byte[size];
        if (Native.GetRawInputData(raw, 0x10000003, data, ref size, (uint)header) != size) return;
        var type = BitConverter.ToUInt32(data, 0);
        if (type == 0) { OnKeyboardRaw(data.AsSpan(header)); return; }
        if (type == 1) { OnMouseRaw(data.AsSpan(header)); return; }
        if (type != 2) return;
        int one = BitConverter.ToInt32(data, header), count = BitConverter.ToInt32(data, header + 4);
        for (var i = 0; i < count; i++)
            if (header + 8 + (i + 1) * one <= data.Length)
                OnReport(data.AsSpan(header + 8 + i * one, one).ToArray());
    }

    internal void OnKeyboardRaw(ReadOnlySpan<byte> raw)
    {
        if (KeyboardPress(raw, _keysDown)) InputWatch.Press();
    }

    internal void OnMouseRaw(ReadOnlySpan<byte> raw)
    {
        if (MousePress(raw)) InputWatch.Press();
    }

    internal static bool KeyboardPress(ReadOnlySpan<byte> raw, HashSet<ushort> keysDown)
    {
        if (raw.Length < 10) return false;
        var flags = BinaryPrimitives.ReadUInt16LittleEndian(raw[2..]);
        var vkey = BinaryPrimitives.ReadUInt16LittleEndian(raw[6..]);
        if (vkey is 0 or >= 0xFE) return false;
        if ((flags & 0x0001) != 0) { keysDown.Remove(vkey); return false; }
        // Repeats while a key is held are not new presses.
        return keysDown.Add(vkey);
    }

    internal static bool MousePress(ReadOnlySpan<byte> raw)
    {
        if (raw.Length < 6) return false;
        // RAWMOUSE: USHORT usFlags, padding, then the USHORT button flags in the union.
        var buttons = BinaryPrimitives.ReadUInt16LittleEndian(raw[4..]);
        const ushort down = 0x0001 | 0x0002 | 0x0004 | 0x0040 | 0x0080;
        return (buttons & down) != 0;
    }

    internal void OnReport(byte[] r)
    {
        if (AtlasReports.Sticks(r) is { } sticks) { HeldSticks = sticks; return; }
        if (r is [0x9B, ..]) return;
        var hex = Convert.ToHexString(r);
        if (AtlasReports.PredatorButton(r) is { } down)
        {
            Log.Add($"Predator button {(down ? "down" : "up")} ({hex})");
            if (down) { InputWatch.Press(); Activity?.Invoke(); OpenPanel?.Invoke("Predator button"); }
        }
        else if (AtlasReports.BackButtons(r) is { } held)
        {
            if (held != Held)
            {
                Log.Add($"Back buttons: {held} ({hex})");
                if (held != Pad.None) { InputWatch.Press(); Activity?.Invoke(); }
            }
            Held = held;
            if (held == Pad.None) HeldSticks = default;
            var found = _shortcuts.Back(held);
            if (found != 0) { Log.Add($"Shortcut: {BackCombos.NameOf(found)}"); Shortcut?.Invoke(found); }
        }
        else if (AtlasReports.IsLeftButton(r))
        {
            Log.Add($"Left button ({hex})");
            InputWatch.Press();
            Activity?.Invoke();
            LeftButton?.Invoke();
        }
        else if (hex != _last && r.Length is 3 or 15 or 16 && r[0] is 0x37 or 0x9A or 0x9B or 0x9E) Log.Add($"Unknown button report ({hex})");
        _last = hex;
    }
}
