using AtlasControl.Core;
using Avalonia.Controls;

namespace AtlasControl;

/// <summary>The tab for the performance overlay.</summary>
internal static class OverlayTab
{
    private static readonly string[] Levels = ["Nothing is shown, and nothing runs", "Level 1: frames a second", "Level 2: one line with load, power, memory, battery and frames", "Level 3: a box, also with heat, clock speeds and frame times", "Level 4: everything, also each core, fans, network and screen"];
    private static readonly string[] Places = ["Top left", "Top right", "Bottom left", "Bottom right"];

    public static Control Build(IMachine machine, Action changed, Action<bool> allowAsked, Action again)
    {
        var s = machine.PowerSettings.Overlay;
        void Save() { machine.SetOverlay(s); changed(); }

        var game = machine.Game?.Name;
        var level = s.LevelFor(game);
        var what = Ui.Note(Levels[level]);
        var levels = Ui.Segment("Overlay", [(0, "Off"), (1, "1"), (2, "2"), (3, "3"), (4, "4")], level, i => { s.SetLevel(game, i); what.Text = Levels[i]; Save(); }, true);
        var places = new Drop("Place", [.. Places.Select((p, i) => (i, p))], (int)s.Place, Places[(int)s.Place], i => { s.Place = (OverlayPlace)i; Save(); });
        var line = new Drop("Smooth line", [.. OverlaySettings.Rates.Select(r => (r, $"{r} a second"))], s.Smooth, $"{s.Smooth} a second", r => { s.Smooth = r; Save(); }, "In one test the overlay took 3 % of the frames at 30, 4 % at 60 and 9 % at 120.");

        Control Slider(string name, int min, int max, int step, int value, Action<int> set)
        {
            var x = Ui.Slide(name, min, max, step);
            x.Sub.IsVisible = false;
            x.Slider.Value = value;
            x.Value.Text = $"{value} %";
            x.Slider.ValueChanged += (_, e) => { x.Value.Text = $"{(int)e.NewValue} %"; set((int)e.NewValue); Save(); };
            return x.Row;
        }

        var parts = new List<Control> { Ui.Head("Performance overlay"), levels, what };
        if (game is not null)
        {
            var own = Ui.Switch(s.HasOwn(game), on => { if (on) s.Games[game] = s.Level; else s.Games.Remove(game); Save(); again(); });
            Avalonia.Automation.AutomationProperties.SetName(own, "Own level");
            parts.Insert(0, Ui.CardOf(Ui.Row($"Own level for {game}", s.HasOwn(game) ? "The level counts for this game only" : null, own)));
        }
        if (machine.FrameRight is not FrameRight.Had)
        {
            var on = machine.FrameRight != FrameRight.No;
            parts.Add(Ui.CardOf(Ui.Row("Count frames", machine.FrameRight switch
            {
                FrameRight.AfterSignIn => "Works after you sign out and in, or restart",
                FrameRight.Ours => "Your user is in Windows' group Performance Log Users",
                _ => "Without this there is no FPS. Windows asks for administrator rights"
            }, Ui.Switch(on, allowAsked))));
        }
        parts.AddRange([
            Ui.CardOf(Ui.Row("Place", null, places), Slider("Size", 70, 150, 10, s.Size, v => s.Size = v), Slider("Background", 0, 100, 10, s.Background, v => s.Background = v)),
            Ui.CardOf(Ui.Row("Only in games", "Hidden on the desktop", Ui.Switch(s.OnlyInGames, v => { s.OnlyInGames = v; Save(); })), Ui.Row("Smooth line", "More often costs a few frames", line)),
            Ui.Note("M1 + LB goes to the next level. If it doesn't show over a game, choose borderless in the game.")
        ]);
        return Ui.Stack(parts);
    }
}
