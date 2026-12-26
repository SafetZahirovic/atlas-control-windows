using AtlasControl.Core;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AtlasControl;

/// <summary>The Lights tab. Changes reach the lights a moment after the last step.</summary>
internal static class LightsTab
{
    private static readonly (LightEffect Effect, string Name)[] Effects =
    [
        (LightEffect.Solid, "Solid"), (LightEffect.Breathing, "Breathing"), (LightEffect.Flash, "Flash"), (LightEffect.Two, "Two colours"),
        (LightEffect.Chase, "Chase"), (LightEffect.Heartbeat, "Heartbeat"), (LightEffect.Cycle, "Colour cycle"), (LightEffect.Wave, "Wave"),
        (LightEffect.Rainbow, "Rainbow"), (LightEffect.Fire, "Fire"), (LightEffect.Off, "Lights off")
    ];
    private static readonly (string Name, string Colour)[] Quick =
        [("White", "#ffffff"), ("Red", "#ff0000"), ("Orange", "#ff5500"), ("Yellow", "#ffd500"), ("Green", "#00ff00"), ("Cyan", "#00ffff"), ("Blue", "#0000ff"), ("Purple", "#aa00ff")];
    private enum Part { Rings, Left, Right, Second, Back }

    public static Control Build(IMachine machine)
    {
        var s = LightSettings.Clean(machine.PowerSettings.Lights);
        var (part, filling, waiting, busy) = (Part.Rings, false, false, false);
        var (hue, strength) = (0.0, 0.0);
        var wrong = Ui.Note("");
        wrong.Foreground = Ui.Warn;
        wrong.IsVisible = false;
        var acer = Ui.Note("PredatorSense is on, and can change the lights too.");
        acer.IsVisible = machine.Acer == AcerState.On;
        var later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };

        var effects = new UniformGrid { Columns = 3, ColumnSpacing = 6, RowSpacing = 6 };
        var parts = new UniformGrid { Rows = 1, ColumnSpacing = 6 };
        var quick = new UniformGrid { Rows = 1, ColumnSpacing = 4 };
        var sample = new Border { Width = 44, Height = 26, CornerRadius = new(6), BorderBrush = Ui.Line, BorderThickness = new(1) };
        var colour = Ui.Slide("Colour", 0, 355, 5);
        var strong = Ui.Slide("Strength of the colour", 0, 100, 5);
        var speed = Ui.Slide("Speed", 0, 20, 1);
        var rings = Ui.Slide("Rings", 0, 100, 5);
        var back = Ui.Slide("Back light", 0, 100, 5);
        foreach (var slide in new[] { colour, strong, speed, rings, back }) slide.Sub.IsVisible = false;
        // Made first and filled below, because every change shows and hides some of them.
        StackPanel colours = Ui.Stack(), bright = Ui.Stack(), own = Ui.Stack();
        var speedCard = Ui.CardOf(speed.Row);
        var each = Ui.Switch(s.EachRing, _ => { });
        var eachCard = Ui.CardOf(Ui.Row("Each ring by itself", null, each));

        each.IsCheckedChanged += (_, _) =>
        {
            if (filling) return;
            s.EachRing = each.IsChecked == true;
            s.Right = s.Left;
            part = s.EachRing ? Part.Left : Part.Rings;
            Changed();
        };
        foreach (var e in Effects) effects.Children.Add(Wide(Ui.Button(e.Name, () => { s.Effect = e.Effect; Changed(); })));
        foreach (var p in Enum.GetValues<Part>()) parts.Children.Add(Wide(Ui.Button(p switch { Part.Second => "Second", Part.Back => "Back", _ => p.ToString() }, () => { part = p; Fill(); })));
        foreach (var q in Quick)
        {
            var b = Wide(Ui.Button("", () => { Put(q.Colour); (hue, strength) = Rgb.Read(q.Colour)!.Value.Place(); Changed(); }));
            b.Content = new Border { Width = 24, Height = 24, CornerRadius = new(12), Background = Brush.Parse(q.Colour) };
            AutomationProperties.SetName(b, q.Name);
            quick.Children.Add(b);
        }
        colour.Slider.ValueChanged += (_, e) => { if (filling) return; hue = e.NewValue / 360; if (strength == 0) strength = 1; Put(Rgb.Of(hue, strength).ToString()); Changed(); };
        strong.Slider.ValueChanged += (_, e) => { if (filling) return; strength = e.NewValue / 100; Put(Rgb.Of(hue, strength).ToString()); Changed(); };
        speed.Slider.ValueChanged += (_, e) => { if (filling) return; s.Speed = (int)e.NewValue; Changed(); };
        rings.Slider.ValueChanged += (_, e) => { if (filling) return; s.Brightness = (int)e.NewValue; Changed(); };
        back.Slider.ValueChanged += (_, e) => { if (filling) return; s.LogoBrightness = (int)e.NewValue; Changed(); };
        later.Tick += async (_, _) => { later.Stop(); await Send(); };

        colours.Children.AddRange([Ui.Head("Colour"), parts, quick, Ui.CardOf(Ui.Row("Chosen colour", null, sample), colour.Row, strong.Row), eachCard]);
        bright.Children.AddRange([Ui.Head("Brightness"), Ui.CardOf(rings.Row, back.Row)]);
        own.Children.AddRange([Ui.Head("Effect"), effects, bright, speedCard, colours]);
        var on = Ui.Switch(s.Enabled, x => { s.Enabled = x; Changed(); });
        Fill();
        return Ui.Stack(Ui.CardOf(Ui.Row("Own lights", "Off puts the rings back as they were", on)), wrong, acer, own,
            Ui.Note("The controller plays the effects by itself, so they use no power from the processor. The back light joins in where it can, and is steady otherwise."));

        static Button Wide(Button b) { (b.HorizontalAlignment, b.HorizontalContentAlignment, b.Padding) = (HorizontalAlignment.Stretch, HorizontalAlignment.Center, new(2, 0)); return b; }

        bool UsesColours() => s.Effect is LightEffect.Solid or LightEffect.Breathing or LightEffect.Flash or LightEffect.Two or LightEffect.Chase or LightEffect.Heartbeat;
        bool Has(Part p) => p switch { Part.Rings => UsesColours() && !s.EachRing, Part.Left or Part.Right => UsesColours() && s.EachRing, Part.Second => s.Effect == LightEffect.Two, _ => true };
        string Get() => part switch { Part.Right => s.Right, Part.Second => s.Second, Part.Back => s.Logo, _ => s.Left };

        void Put(string c)
        {
            if (part == Part.Back) s.Logo = c;
            else if (part == Part.Second) s.Second = c;
            else if (part == Part.Right) s.Right = c;
            else if (part == Part.Left) s.Left = c;
            else (s.Left, s.Right) = (c, c);
        }

        void Changed()
        {
            later.Stop();
            later.Start();
            Fill();
        }

        async Task Send()
        {
            // One at a time. What changed meanwhile is sent after it.
            waiting = true;
            if (busy) return;
            busy = true;
            while (waiting)
            {
                waiting = false;
                var now = LightSettings.Clean(s);
                var why = await Task.Run(() => machine.SetLights(now));
                wrong.Text = $"Not changed. {why}";
                wrong.IsVisible = why is not null;
            }
            busy = false;
        }

        void Fill()
        {
            filling = true;
            own.IsVisible = s.Enabled;
            for (var i = 0; i < Effects.Length; i++) effects.Children[i].Classes.Set("accent", Effects[i].Effect == s.Effect);
            if (!Has(part)) part = Enum.GetValues<Part>().First(Has);
            foreach (var p in Enum.GetValues<Part>())
            {
                parts.Children[(int)p].IsVisible = Has(p);
                parts.Children[(int)p].Classes.Set("accent", p == part);
            }
            var c = Rgb.Read(Get())!.Value;
            // White has no colour of its own, so the slider keeps its place.
            if (Rgb.Of(hue, strength) != c) (hue, strength) = c.Place() is { Strength: 0 } ? (hue, 0) : c.Place();
            sample.Background = Brush.Parse(c.ToString());
            colour.Slider.Value = Math.Round(hue * 72) % 72 * 5;
            colour.Value.Text = $"{colour.Slider.Value}°";
            strong.Slider.Value = Math.Round(strength * 20) * 5;
            strong.Value.Text = $"{strong.Slider.Value} %";
            colours.IsVisible = bright.IsVisible = s.Effect != LightEffect.Off;
            eachCard.IsVisible = UsesColours();
            each.IsChecked = s.EachRing;
            speedCard.IsVisible = s.Effect is not (LightEffect.Solid or LightEffect.Off);
            speed.Slider.Value = s.Speed;
            speed.Value.Text = $"{s.Speed * 5} %";
            (rings.Slider.Value, back.Slider.Value) = (s.Brightness, s.LogoBrightness);
            (rings.Value.Text, back.Value.Text) = ($"{s.Brightness} %", $"{s.LogoBrightness} %");
            filling = false;
        }
    }
}
