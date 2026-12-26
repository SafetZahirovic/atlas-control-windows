using AtlasControl.Core;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace AtlasControl;

/// <summary>The tab for the performance overlay.</summary>
internal static class OverlayTab
{
    private static readonly string[] Levels = ["Nothing is shown, and nothing runs", "Level 1: frames a second", "Level 2: one line with load, power, memory, battery and frames", "Level 3: a box, also with heat, clock speeds and frame times", "Level 4: everything, also each core, fans, network and screen"];
    private static readonly string[] Places = ["Top left", "Top right", "Bottom left", "Bottom right"];

    public static Control Build(IMachine machine, Action changed, Action<bool> allowAsked)
    {
        var s = machine.PowerSettings.Overlay;
        void Save() { machine.SetOverlay(s); changed(); }

        var what = Ui.Note(Levels[s.Level]);
        var levels = Pick(["Off", "1", "2", "3", "4"], s.Level, "Overlay", i => { s.Level = i; if (i > 0) s.Last = i; what.Text = Levels[i]; Save(); });
        var places = Pick(Places, (int)s.Place, "Place", i => { s.Place = (OverlayPlace)i; Save(); });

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
            Ui.Head("Place"), places,
            Ui.CardOf(Slider("Size", 70, 150, 10, s.Size, v => s.Size = v), Slider("Background", 0, 100, 10, s.Background, v => s.Background = v)),
            Ui.Head("The line moves this often in a second"), Pick([.. OverlaySettings.Rates.Select(r => $"{r}")], Array.IndexOf(OverlaySettings.Rates, s.Smooth), "Line", i => { s.Smooth = OverlaySettings.Rates[i]; Save(); }),
            Ui.Note("Smoother costs a little: in one test the whole overlay took 3 % of the frames at 30, 4 % at 60 and 9 % at 120."),
            Ui.CardOf(Ui.Row("Only in games", "Hidden on the desktop", Ui.Switch(s.OnlyInGames, v => { s.OnlyInGames = v; Save(); }))),
            Ui.Note("M1 + LB goes to the next level without opening the panel, when M1 and M2 are shortcuts. With frame generation, FPS counts the generated frames too. Over a game in exclusive fullscreen it can't be seen: choose borderless in the game.")
        ]);
        return Ui.Stack(parts);
    }

    private static UniformGrid Pick(string[] names, int now, string what, Action<int> chosen)
    {
        var grid = new UniformGrid { Rows = 1, ColumnSpacing = 6 };
        for (var i = 0; i < names.Length; i++)
        {
            var n = i;
            var b = Ui.Button(names[i], () =>
            {
                for (var j = 0; j < names.Length; j++) grid.Children[j].Classes.Set("accent", j == n);
                chosen(n);
            });
            (b.HorizontalAlignment, b.Padding, b.FontSize) = (HorizontalAlignment.Stretch, new(2, 0), 14);
            AutomationProperties.SetName(b, $"{what} {names[i]}");
            b.Classes.Set("accent", i == now);
            grid.Children.Add(b);
        }
        return grid;
    }
}
