using System.Diagnostics;
using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Reads the built-in controller and others that work like an Xbox controller.</summary>
internal sealed class PadReader(ButtonListener buttons)
{
    private readonly DesktopMode _desktop = new();
    private readonly DesktopNotes _notes = new();
    private readonly Shortcuts[] _shortcuts = [new(), new(), new(), new()];
    private readonly PadState?[] _pads = new PadState?[4];
    private volatile bool _panelOpen, _desktopOn;
    private int _active;
    private AppAssist? _assist;

    public void Assist(AppTarget target, nint window = 0) => Volatile.Write(ref _assist, new AppAssist(target, window));

    private volatile bool _held;
    /// <summary>If a button is held on any controller.</summary>
    public bool AnyHeld => _held;

    public event Action<Pad>? Panel;
    public event Action? OpenPanel, KeyboardKey, Activity;
    public bool PanelOpen { get => _panelOpen; set { if (value) Volatile.Write(ref _assist, null); _panelOpen = value; } }
    public bool DesktopOn { get => _desktopOn; set => _desktopOn = value; }
    private volatile bool _wakeListening;
    public bool WakeListening { get => _wakeListening; set => _wakeListening = value; }

    public void Start() => new Thread(Run) { IsBackground = true, Name = "Controller" }.Start();

    private void Run()
    {
        var clock = Stopwatch.StartNew();
        using var background = new BackgroundPad();
        TimeSpan last = default, look = default, keyboard = default, repeat = default;
        Pad before = 0;
        bool wasOpen = false, wasDesktop = false, typing = false, wait = false, padOn = false;
        Pad lastButtons = 0;
        while (true)
        {
            try
            {
                var now = clock.Elapsed;
                // Asking for controllers that aren't there is slow, so that is done every two seconds.
                var all = now >= look;
                if (all) look = now + TimeSpan.FromSeconds(2);
                var assist = Volatile.Read(ref _assist);
                var helping = assist?.Active() == true;
                if (assist?.Finished == true) Interlocked.CompareExchange(ref _assist, null, assist);
                // Keep the shared HID stream open while Download Mode guards the device or a panel needs
                // the controller, so input is still seen when the Xbox app is in front and XInput reports nothing.
                var wantPad = _panelOpen || _desktopOn || helping || _wakeListening || AtlasControl.DownloadModeService.Current?.Engaged == true;
                if (all || wantPad != padOn)
                {
                    padOn = wantPad;
                    background.Enable(wantPad && Native.XboxMode);
                }
                for (var i = 0; i < 4; i++)
                {
                    if (!all && _pads[i] is null) continue;
                    var had = _pads[i] is not null;
                    _pads[i] = Read(i);
                    if (had != _pads[i] is not null) Log.Add($"Controller {i + 1} {(had ? "gone" : "found")}");
                    if (_pads[i] is not { } p) continue;
                    if (p.Buttons != 0 || Math.Abs(p.RightX) + Math.Abs(p.RightY) + Math.Abs(p.LeftX) + Math.Abs(p.LeftY) + p.LeftTrigger + p.RightTrigger > 0.5f) _active = i;
                    if (_shortcuts[i].Any(p.Buttons, now) == Shortcut.Panel)
                    {
                        Log.Add($"View + Menu held on controller {i + 1}, front program {Native.ProcessName(Native.GetForegroundWindow())}");
                        OpenPanel?.Invoke();
                    }
                }
                var pad = _pads[_active] ?? default;
                var direct = background.Latest;
                // Keep external controllers and independent XInput triggers when XInput works.
                var useDirect = direct.HasValue && pad.Buttons == 0 && pad.LeftTrigger < .1f && pad.RightTrigger < .1f
                    && Math.Max(Math.Abs(pad.LeftX), Math.Abs(pad.LeftY)) < .1f
                    && Math.Max(Math.Abs(pad.RightX), Math.Abs(pad.RightY)) < .1f;
                if (useDirect) pad = direct.GetValueOrDefault();
                _held = pad.Buttons != 0 || _pads.Any(p => p is { } x && x.Buttons != 0);
                var active = _held || Math.Abs(pad.LeftX) > .6f || Math.Abs(pad.LeftY) > .6f
                    || Math.Abs(pad.RightX) > .6f || Math.Abs(pad.RightY) > .6f || pad.LeftTrigger > .5f || pad.RightTrigger > .5f;
                if (active) InputWatch.Saw();
                var buttonDown = (pad.Buttons & ~lastButtons) != 0;
                if (buttonDown) InputWatch.Press();
                lastButtons = pad.Buttons;
                // Stick drift and triggers must not wake the dark Download Mode screen.
                if (_wakeListening && buttonDown) Activity?.Invoke();

                if (_panelOpen)
                {
                    var held = pad.Buttons | Stick(pad);
                    if (!wasOpen) wait = true;
                    if (wait && held == 0) wait = false;
                    if (!wait)
                    {
                        const Pad arrows = Pad.Up | Pad.Down | Pad.Left | Pad.Right;
                        var pressed = held & ~before;
                        if (pressed != 0) { repeat = now + TimeSpan.FromMilliseconds(400); Panel?.Invoke(pressed); }
                        else if ((held & arrows) != 0 && now >= repeat) { repeat = now + TimeSpan.FromMilliseconds(110); Panel?.Invoke(held & arrows); }
                    }
                    before = held;
                }
                wasOpen = _panelOpen;

                var desktop = (_desktopOn || helping) && !_panelOpen;
                if (desktop)
                {
                    if (!wasDesktop) _notes.Start();
                    if (now >= keyboard) { typing = TouchKeyboard.IsOpen(); keyboard = now + TimeSpan.FromMilliseconds(250); }
                    // The normal controller stands still while M1 or M2 is held.
                    var heldBack = buttons.Held != 0;
                    var use = heldBack ? buttons.HeldSticks : typing ? pad with { Buttons = 0 } : pad;
                    var step = _desktop.Update(use, (float)(now - last).TotalSeconds, helping && assist!.Discord);
                    var source = useDirect ? "Atlas HID" : $"controller {_active + 1}";
                    if (!helping) _notes.Add(now, use, step, heldBack ? "M1 or M2 held" : $"{source}{(typing ? ", keyboard open" : "")}");
                    Sender.Send(step.X, step.Y, step.Wheel, step.Keys.Where(k => k.Key != DesktopKey.Keyboard));
                    if (step.Keys.Contains(new KeyChange(DesktopKey.Keyboard, true))) KeyboardKey?.Invoke();
                }
                else if (wasDesktop)
                {
                    Sender.Send(0, 0, 0, _desktop.Stop().Where(k => k.Key != DesktopKey.Keyboard));
                }
                wasDesktop = desktop;
                last = now;
            }
            catch (Exception e) { Log.Add($"Controller error: {e.Message}"); Thread.Sleep(1000); }
            Thread.Sleep(_panelOpen || wasDesktop ? 8 : 50);
        }
    }

    private static Pad Stick(PadState p) =>
        MathF.Abs(p.LeftX) > MathF.Abs(p.LeftY)
            ? p.LeftX > 0.6f ? Pad.Right : p.LeftX < -0.6f ? Pad.Left : 0
            : p.LeftY > 0.6f ? Pad.Up : p.LeftY < -0.6f ? Pad.Down : 0;

    private static PadState? Read(int slot)
    {
        if (Native.XInputGetState((uint)slot, out var s) != 0) return null;
        var g = s.Pad;
        // XInput includes Guide/Share bits here that are not part of Pad; they still mean input.
        if (g.Buttons != 0) InputWatch.Saw();
        static float Axis(short v) => Math.Max(v / 32767f, -1);
        return new PadState((Pad)(g.Buttons & 0xF3FF), Axis(g.LX), Axis(g.LY), Axis(g.RX), Axis(g.RY), g.LT / 255f, g.RT / 255f);
    }
}
