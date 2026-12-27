using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Writes down what desktop mode gets from the controller and what the pointer does, to find problems. Only sums, once a second at most and only when something changes.</summary>
internal sealed class DesktopNotes
{
    private TimeSpan _next;
    private float _sticks;
    private Pad _buttons;
    private int _asked, _lines;
    private string _last = "";

    public void Start() => (_next, _sticks, _buttons, _asked, _lines, _last) = (default, 0, 0, 0, 0, "");

    public void Add(TimeSpan now, PadState pad, DesktopMode.Step step, string from)
    {
        if (_lines >= 20) return;
        _sticks = Math.Max(_sticks, Math.Max(Math.Abs(pad.RightX) + Math.Abs(pad.RightY), Math.Abs(pad.LeftX) + Math.Abs(pad.LeftY)));
        _buttons |= pad.Buttons;
        _asked += Math.Abs(step.X) + Math.Abs(step.Y);
        if (now < _next) return;
        _next = now + TimeSpan.FromSeconds(1);
        var c = new Native.CursorInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf<Native.CursorInfo>() };
        Native.GetCursorInfo(ref c);
        var line = $"Desktop mode: sticks {_sticks:0.0}, buttons {_buttons}, asked {_asked} px, pointer {c.X},{c.Y} {(c.Flags == 1 ? "shown" : $"hidden ({c.Flags})")}, from {from}, Xbox mode {Native.XboxMode}, front {Native.ProcessName(Native.GetForegroundWindow())}";
        (_sticks, _buttons, _asked) = (0, 0, 0);
        if (line == _last) return;
        _last = line;
        _lines++;
        Log.Add(line);
    }
}
