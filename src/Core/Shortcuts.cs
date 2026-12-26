namespace AtlasControl.Core;

/// <summary>What a shortcut does. A larger number is a keyboard key, see PadKeys.</summary>
public enum Shortcut { None, DesktopMode, Keyboard, NextOverlay, Panel }

/// <summary>What M1 and M2 do as shortcuts: alone, together, or with one other button.</summary>
public static class BackCombos
{
    // A press of the left stick doesn't arrive while M1 or M2 is held.
    private static readonly (Pad Button, string Name)[] Others =
    [
        (Pad.A, "A"), (Pad.B, "B"), (Pad.X, "X"), (Pad.Y, "Y"), (Pad.LB, "LB"), (Pad.RB, "RB"), (Pad.Up, "D-pad up"), (Pad.Down, "D-pad down"), (Pad.Left, "D-pad left"), (Pad.Right, "D-pad right"),
        (Pad.View, "View"), (Pad.Menu, "Menu"), (Pad.RightStick, "Right stick press")
    ];
    public const string Both = "M1 + M2";
    public static readonly string[] Names = ["M1", "M2", Both, .. new[] { "M1", "M2" }.SelectMany(m => Others.Select(o => $"{m} + {o.Name}"))];

    public static readonly (Shortcut Does, string Name)[] Actions = [(Shortcut.None, "Nothing"), (Shortcut.DesktopMode, "Desktop mode"), (Shortcut.Keyboard, "Open the keyboard"), (Shortcut.NextOverlay, "Next overlay level"), (Shortcut.Panel, "Open Atlas Control")];

    /// <summary>PredatorSense itself uses M1 and M2 with the D-pad, A, B, X and Y, so the usual ones stay away from those.</summary>
    public static int Usual(string combo) => (int)(combo switch { Both => Shortcut.DesktopMode, "M1 + RB" => Shortcut.Keyboard, "M1 + LB" => Shortcut.NextOverlay, _ => Shortcut.None });

    /// <param name="own">Only what the user changed.</param>
    public static int For(IReadOnlyDictionary<string, int> own, string combo) => own.TryGetValue(combo, out var v) ? v : Usual(combo);

    public static bool Allowed(string combo, int does) => Names.Contains(combo) && (Enum.IsDefined((Shortcut)does) || PadKeys.IsKeyboard(does));

    public static string NameOf(int does) => Actions.FirstOrDefault(a => (int)a.Does == does).Name ?? PadKeys.Name(does) ?? "Nothing";

    /// <summary>Null while only M1 or M2 is held, or when it isn't clear.</summary>
    public static string? Of(Pad held)
    {
        var back = held & (Pad.M1 | Pad.M2);
        if (back == (Pad.M1 | Pad.M2)) return Both;
        if (back == 0) return null;
        var other = Others.FirstOrDefault(o => (held & o.Button) != 0).Name;
        return other is null ? null : $"{(back == Pad.M1 ? "M1" : "M2")} + {other}";
    }

    public static Dictionary<string, int> Clean(Dictionary<string, int>? own) => (own ?? []).Where(x => Allowed(x.Key, x.Value) && x.Value != Usual(x.Key)).ToDictionary();
}

/// <summary>Finds shortcuts in what is held. Each one fires once, until everything is let go.</summary>
/// <param name="does">What each one does, by its name.</param>
public sealed class Shortcuts(Func<string, int> does)
{
    public static readonly TimeSpan HoldTime = TimeSpan.FromSeconds(1);
    private bool _backDone;
    private bool _holdDone;
    private TimeSpan? _holdSince;
    // M1 or M2 when nothing else was pressed with it so far
    private string? _alone;

    public Shortcuts() : this(BackCombos.Usual) { }

    /// <summary>M1 or M2 alone counts when it is let go, because until then another button can follow.</summary>
    public int Back(Pad held)
    {
        if ((held & (Pad.M1 | Pad.M2)) == 0)
        {
            var alone = _alone;
            (_backDone, _alone) = (false, null);
            return alone is null ? 0 : does(alone);
        }
        if (_backDone) return 0;
        if (BackCombos.Of(held) is not { } combo)
        {
            _alone = held.HasFlag(Pad.M1) ? "M1" : "M2";
            return 0;
        }
        _alone = null;
        var found = does(combo);
        _backDone = true;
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
