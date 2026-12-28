namespace AtlasControl.Core;

public enum DesktopKey { LeftClick, RightClick, Enter, Escape, StartMenu, Up, Down, Left, Right, NextTab, PreviousTab, Keyboard, NextControl, PreviousControl, Space }

public readonly record struct KeyChange(DesktopKey Key, bool Down);

/// <summary>Turns a controller into a mouse and some keys. Only does the maths, it sends nothing itself.</summary>
public sealed class DesktopMode
{
    private const float DeadZone = 0.15f, PointerSpeed = 1500, ScrollSpeed = 1400;
    private readonly HashSet<DesktopKey> _down = [];
    private float _x, _y, _scroll;
    private bool _waitForRelease = true;

    /// <summary>How far to move the pointer in pixels and the wheel in wheel units (120 is one click).</summary>
    public readonly record struct Step(int X, int Y, int Wheel, IReadOnlyList<KeyChange> Keys);

    public Step Update(PadState pad, float seconds, bool browser = false)
    {
        seconds = Math.Clamp(seconds, 0, 0.05f);
        // Buttons still held from the shortcut must not count as clicks.
        if (_waitForRelease)
        {
            if (Keys(pad, browser).Any() || pad.Buttons != Pad.None) return new Step(0, 0, 0, []);
            _waitForRelease = false;
        }
        var (rx, ry) = Curve(pad.RightX, pad.RightY);
        var (_, ly) = Curve(pad.LeftX, pad.LeftY);
        var step = new Step(Whole(ref _x, rx * PointerSpeed * seconds), Whole(ref _y, -ry * PointerSpeed * seconds),
            Whole(ref _scroll, ly * ScrollSpeed * seconds), Changes(Keys(pad, browser).ToHashSet()));
        return step;
    }

    /// <summary>Lets go of everything, so no mouse button or key stays down.</summary>
    public IReadOnlyList<KeyChange> Stop()
    {
        _waitForRelease = true;
        _x = _y = _scroll = 0;
        return Changes([]);
    }

    private IEnumerable<DesktopKey> Keys(PadState pad, bool browser)
    {
        // The trigger must go well back before it counts as let go, or a drag would break.
        if (pad.RightTrigger > (_down.Contains(DesktopKey.LeftClick) ? 0.25f : 0.5f)) yield return DesktopKey.LeftClick;
        if (pad.LeftTrigger > (_down.Contains(DesktopKey.RightClick) ? 0.25f : 0.5f)) yield return DesktopKey.RightClick;
        foreach (var (button, key) in Map)
            if (pad.Buttons.HasFlag(button))
                yield return browser ? key switch
                {
                    DesktopKey.PreviousTab => DesktopKey.PreviousControl,
                    DesktopKey.NextTab => DesktopKey.NextControl,
                    DesktopKey.StartMenu => DesktopKey.Space,
                    _ => key
                } : key;
    }

    private static readonly (Pad, DesktopKey)[] Map =
    [
        (Pad.A, DesktopKey.Enter), (Pad.B, DesktopKey.Escape), (Pad.X, DesktopKey.Keyboard), (Pad.Y, DesktopKey.StartMenu),
        (Pad.Up, DesktopKey.Up), (Pad.Down, DesktopKey.Down), (Pad.Left, DesktopKey.Left), (Pad.Right, DesktopKey.Right),
        (Pad.LB, DesktopKey.PreviousTab), (Pad.RB, DesktopKey.NextTab)
    ];

    private List<KeyChange> Changes(HashSet<DesktopKey> now)
    {
        var list = _down.Except(now).Select(k => new KeyChange(k, false)).Concat(now.Except(_down).Select(k => new KeyChange(k, true))).ToList();
        _down.Clear();
        _down.UnionWith(now);
        return list;
    }

    private static (float X, float Y) Curve(float x, float y)
    {
        var length = MathF.Sqrt(x * x + y * y);
        if (length < DeadZone) return (0, 0);
        var strength = MathF.Pow(Math.Min((length - DeadZone) / (1 - DeadZone), 1), 2);
        return (x / length * strength, y / length * strength);
    }

    private static int Whole(ref float rest, float add)
    {
        rest += add;
        var whole = (int)rest;
        rest -= whole;
        return whole;
    }
}
