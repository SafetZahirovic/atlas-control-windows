namespace AtlasControl.Core;

public enum Shortcut { None, DesktopMode, Keyboard, NextOverlay, Panel }

/// <summary>Finds shortcuts in what is held. Each one fires once, until everything is let go.</summary>
public sealed class Shortcuts
{
    public static readonly TimeSpan HoldTime = TimeSpan.FromSeconds(1);
    private bool _backDone;
    private bool _holdDone;
    private TimeSpan? _holdSince;

    /// <summary>M1 + M2, M1 + X and M1 + Y on the Atlas.</summary>
    public Shortcut Back(Pad held)
    {
        if ((held & (Pad.M1 | Pad.M2)) == 0) { _backDone = false; return Shortcut.None; }
        if (_backDone) return Shortcut.None;
        var found = held switch
        {
            _ when held.HasFlag(Pad.M1 | Pad.M2) => Shortcut.DesktopMode,
            _ when held.HasFlag(Pad.M1 | Pad.X) => Shortcut.Keyboard,
            _ when held.HasFlag(Pad.M1 | Pad.Y) => Shortcut.NextOverlay,
            _ => Shortcut.None
        };
        _backDone = found != Shortcut.None;
        return found;
    }

    /// <summary>View + Menu for a second, on any controller. The game sees these two as well.</summary>
    public Shortcut Any(Pad held, TimeSpan now)
    {
        if (held != (Pad.View | Pad.Menu)) { _holdSince = null; _holdDone = false; return Shortcut.None; }
        _holdSince ??= now;
        if (_holdDone || now - _holdSince < HoldTime) return Shortcut.None;
        _holdDone = true;
        return Shortcut.Panel;
    }
}
