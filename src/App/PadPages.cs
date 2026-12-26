using AtlasControl.Core;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Threading;

namespace AtlasControl;

/// <summary>The pages for buttons, vibration, sticks and triggers.</summary>
internal sealed class PadPages(IMachine machine, Action<Action, Control> setPage, Func<string, string, Control> head, Action home)
{
    public const int TrialSeconds = 15;
    /// <summary>Shorter in tests.</summary>
    internal static TimeSpan Second = TimeSpan.FromSeconds(1);
    private readonly DispatcherTimer _trial = new() { Interval = Second };
    private Dictionary<PadField, int>? _before;
    private int _left;
    private bool _wired;
    private string? _wrong;
    private Action? _count;
    private Control? _page;

    private Dictionary<PadField, int> Saved => machine.PowerSettings.Pad;

    /// <summary>What a button works as now, or null when it is itself.</summary>
    private string? WorksAs(PadField f, Dictionary<PadField, int>? now)
    {
        var code = Now.TryGetValue(f, out var v) ? v : now is not null && now.TryGetValue(f, out var r) ? r : (int?)null;
        return code is null || PadPlan.NameOf(code.Value) == PadPlan.Name(f) ? null : PadPlan.NameOf(code.Value);
    }

    private Dictionary<PadField, int> Now { get; set; } = [];

    public async void Buttons()
    {
        if (_before is null) Now = new(Saved);
        var read = await Task.Run(machine.ReadPad);
        ShowButtons(read);
    }

    private void ShowButtons(Dictionary<PadField, int>? read)
    {
        var parts = new List<Control> { head("Buttons", "Choose a button, then what it works as") };
        if (_wrong is not null) parts.Add(Warn($"Not changed: {_wrong}"));
        _wrong = null;
        if (read is null) parts.Add(Warn("The controller doesn't answer, so buttons can't be changed now."));
        if (_before is not null)
        {
            var text = Ui.Row("Keep these buttons?", "", Ui.Button("Keep", Keep, true));
            var sub = (TextBlock)((StackPanel)text.Children[0]).Children[1];
            _count = () => sub.Text = $"They go back by themselves in {_left} s";
            _count();
            parts.Add(Ui.CardOf(text));
        }
        parts.Add(Ui.CardOf(Ui.Row("Swap A with B, and X with Y", "Like on a Nintendo controller", Ui.Switch(IsSwapped(), Swap))));
        parts.Add(Ui.CardOf(Enum.GetValues<PadField>().Where(PadPlan.IsButton).Select(f =>
        {
            var b = Ui.Button(WorksAs(f, read) ?? "Itself", () => Pick(f, read));
            AutomationProperties.SetName(b, $"{PadPlan.Name(f)} works as");
            b.IsEnabled = read is not null;
            return (Control)Ui.Row(PadPlan.Name(f), f is PadField.M1 or PadField.M2 && machine.PowerSettings.Shortcuts ? "Used for shortcuts now" : null, b);
        })));
        if (Now.Keys.Any(PadPlan.IsButton)) parts.Add(Ui.CardOf(Ui.Row("All buttons back", "As they were before this app", Ui.Button("Put back", () => Try(Without(PadPlan.IsButton))))));
        parts.Add(Ui.Note("Works in every game. View, Menu, the Predator button and the button on the left can't be changed."));
        setPage(home, _page = Ui.Stack(parts));
    }

    private void Pick(PadField f, Dictionary<PadField, int>? read)
    {
        var grid = new UniformGrid { Columns = 3, ColumnSpacing = 6, RowSpacing = 6 };
        var now = WorksAs(f, read) ?? PadPlan.Name(f);
        foreach (var t in PadPlan.Targets)
        {
            var b = Ui.Button(t.Name, () => Try(new(Now) { [f] = t.Code }));
            (b.HorizontalAlignment, b.HorizontalContentAlignment, b.Padding, b.FontSize) = (HorizontalAlignment.Stretch, HorizontalAlignment.Center, new(2, 0), 13.5);
            b.Classes.Set("accent", t.Name == now);
            grid.Children.Add(b);
        }
        var parts = new List<Control> { head($"{PadPlan.Name(f)} works as", "The other button keeps its own job"), grid };
        var key = PadKeys.Name(read is not null && !Now.ContainsKey(f) ? read[f] : Now.GetValueOrDefault(f));
        parts.Add(Ui.CardOf(Ui.GoRow("Keyboard or mouse", key is null ? "Insert, F1, Ctrl + C and others" : $"Now {key}", () => PickKey(PadPlan.Name(f), Now.GetValueOrDefault(f), true, () => Pick(f, read), k => Try(new(Now) { [f] = k })))));
        if (Now.ContainsKey(f)) parts.Add(Ui.CardOf(Ui.Row("As before this app", null, Ui.Button("Put back", () => Try(Without(x => x == f))))));
        setPage(Buttons, _page = Ui.Stack(parts));
    }

    /// <summary>The keys of a keyboard, with Ctrl, Alt, Shift and Windows to hold.</summary>
    private void PickKey(string name, int now, bool mouse, Action back, Action<int> chosen)
    {
        var parts = PadKeys.Parts(now);
        var held = new HashSet<int>(parts?[..^1].Select(p => p.Code) ?? []);
        UniformGrid Grid(int columns, IEnumerable<Button> buttons)
        {
            var g = new UniformGrid { Columns = columns, ColumnSpacing = 6, RowSpacing = 6 };
            foreach (var b in buttons) { (b.HorizontalAlignment, b.Padding, b.FontSize) = (HorizontalAlignment.Stretch, new(2, 0), 13.5); g.Children.Add(b); }
            return g;
        }
        var all = new List<Control> { head($"{name} as a key", "Hold keys first if you want them, then choose the key"), Ui.Head("Hold with it"), Grid(4, PadKeys.Held.Select(h =>
        {
            Button b = null!;
            b = Ui.Button(h.Name, () => { if (!held.Remove(h.Code) && held.Count < 3) held.Add(h.Code); b.Classes.Set("accent", held.Contains(h.Code)); });
            AutomationProperties.SetName(b, $"Hold {h.Name}");
            b.Classes.Set("accent", held.Contains(h.Code));
            return b;
        })) };
        foreach (var group in PadKeys.All.Where(k => mouse || k.Group != PadKeys.Mouse).GroupBy(k => k.Group))
            all.AddRange([Ui.Head(group.Key), Grid(group.Key is "Letters" or "Numbers" or "F keys" ? 6 : 4, group.Select(k =>
            {
                var b = Ui.Button(k.Name, () => chosen(PadKeys.Make(k.Code, held)));
                AutomationProperties.SetName(b, $"Key {k.Name}");
                b.Classes.Set("accent", parts?[^1].Code == k.Code);
                return b;
            }))]);
        all.Add(Ui.Note("Letters are places on an English keyboard. On another layout the letter can be a different one."));
        setPage(back, _page = Ui.Stack(all));
    }

    // ---- M1 and M2 as shortcuts ----------------------------------------

    private int Does(string combo) => BackCombos.For(machine.PowerSettings.ShortcutKeys, combo);

    public async void Shortcuts()
    {
        var mode = await Task.Run(machine.BackKeys);
        var parts = new List<Control> { head("M1 and M2", "The game doesn't get the buttons you press with them") };
        if (_wrong is not null) parts.Add(Warn($"Not changed: {_wrong}"));
        _wrong = null;
        var use = Ui.Switch(mode == BackKeyMode.Shortcuts, async on => { _wrong = await Task.Run(() => machine.SetShortcuts(on)); Shortcuts(); });
        use.IsEnabled = mode is not null;
        AutomationProperties.SetName(use, "M1 and M2 as shortcuts");
        parts.Add(Ui.CardOf(Ui.Row("Use them as shortcuts", mode is null ? "The controller doesn't answer" : "Off gives them to the game as buttons", use)));
        if (mode != BackKeyMode.Shortcuts) { setPage(home, _page = Ui.Stack(parts)); return; }
        Control Row(string combo)
        {
            var b = Ui.Button(BackCombos.NameOf(Does(combo)), () => PickAction(combo));
            AutomationProperties.SetName(b, $"{combo} does");
            return Ui.Row(combo is "M1" or "M2" ? $"{combo} alone" : combo, null, b);
        }
        parts.Add(Ui.CardOf(BackCombos.Names.Take(3).Select(Row)));
        foreach (var m in new[] { "M1", "M2" }) parts.AddRange([Ui.Head($"{m} with another button"), Ui.CardOf(BackCombos.Names.Skip(3).Where(n => n.StartsWith(m)).Select(Row))]);
        if (machine.PowerSettings.ShortcutKeys.Count > 0) parts.Add(Ui.CardOf(Ui.Row("All as they were", null, Ui.Button("Put back", () => { machine.SetShortcutKeys([]); Shortcuts(); }))));
        if (machine.Acer is AcerState.On or AcerState.PartlyOff) parts.Add(Ui.Note("PredatorSense is on, and uses M1 and M2 with the D-pad, A, B, X and Y too. Then both things happen."));
        parts.AddRange([Ui.Head("In desktop mode"), Ui.Note("Right stick: pointer. Left stick: scroll. RT: click. LT: right click. A: Enter. B: Escape. X: keyboard. Y: Start menu. LB and RB: change tab.")]);
        parts.Add(Ui.Note("M1 or M2 alone counts when you let go. Keys go to the game or program in front, not into this panel."));
        setPage(home, _page = Ui.Stack(parts));
    }

    private void PickAction(string combo)
    {
        var now = Does(combo);
        void Set(int does) { machine.SetShortcutKeys(new(machine.PowerSettings.ShortcutKeys) { [combo] = does }); Shortcuts(); }
        var grid = new UniformGrid { Columns = 2, ColumnSpacing = 6, RowSpacing = 6 };
        foreach (var a in BackCombos.Actions)
        {
            var b = Ui.Button(a.Name, () => Set((int)a.Does));
            (b.HorizontalAlignment, b.Padding, b.FontSize) = (HorizontalAlignment.Stretch, new(2, 0), 13.5);
            b.Classes.Set("accent", (int)a.Does == now);
            grid.Children.Add(b);
        }
        setPage(Shortcuts, _page = Ui.Stack([head(combo is "M1" or "M2" ? $"{combo} alone" : combo, "Choose what it does"), grid,
            Ui.CardOf(Ui.GoRow("Keyboard key", PadKeys.Name(now) is { } key ? $"Now {key}" : "Insert, F1, Ctrl + C and others", () => PickKey(combo, now, false, () => PickAction(combo), Set)))]));
    }

    private Dictionary<PadField, int> Without(Func<PadField, bool> which) => Now.Where(v => !which(v.Key)).ToDictionary();

    private static readonly (PadField Button, int As)[] Swapped = [(PadField.A, 10), (PadField.B, 9), (PadField.X, 12), (PadField.Y, 11)];
    private bool IsSwapped() => Swapped.All(s => Now.TryGetValue(s.Button, out var v) && v == s.As);

    private void Swap(bool on)
    {
        var to = Without(f => Swapped.Any(s => s.Button == f));
        if (on) foreach (var s in Swapped) to[s.Button] = s.As;
        Try(to);
    }

    /// <summary>Uses new buttons, and goes back by itself unless they are kept: a mistake could make the panel unusable.</summary>
    private async void Try(Dictionary<PadField, int> to)
    {
        if (!_wired) { _wired = true; _trial.Tick += (_, _) => Tick(); }
        _trial.Stop();
        var before = _before ?? new(Saved);
        _wrong = await Task.Run(() => machine.SetPad(to, false));
        if (_wrong is null) (_before, Now, _left) = (before, to, TrialSeconds);
        if (_before is not null) _trial.Start();
        Buttons();
    }

    private void Tick()
    {
        _left--;
        _count?.Invoke();
        if (_left <= 0) _ = Finish();
    }

    private async Task GoBack()
    {
        _trial.Stop();
        if (_before is not { } before) return;
        _wrong = await Task.Run(() => machine.SetPad(before, false));
        (_before, Now, _count) = (null, before, null);
    }

    private async Task Finish()
    {
        // Not when the user is somewhere else in the panel by now
        var open = _page is not null && TopLevel.GetTopLevel(_page) is not null;
        await GoBack();
        if (open) Buttons();
    }

    private async void Keep()
    {
        _trial.Stop();
        if (_before is null) return;
        _before = null;
        _count = null;
        var to = Now;
        _wrong = await Task.Run(() => machine.SetPad(to, true));
        Buttons();
    }

    public async void Vibration()
    {
        // Buttons that are only being tried go back first, so they can't get mixed up with this.
        await GoBack();
        var read = await Task.Run(machine.ReadPad);
        setPage(home, Ui.Stack([head("Vibration", "How strong the motors are, in every game"),
            .. Sliders(read, [(null, [(PadField.VibrationLeft, "Left motor", 5), (PadField.VibrationRight, "Right motor", 5)])]),
            Ui.CardOf(Ui.Row("Try it", "The left motor, then the right one", Ui.Button("Test", () => Task.Run(machine.TestVibration)))),
            Ui.Note("50 % is the factory setting. 1 % is as good as nothing.")]));
    }

    public async void Sticks()
    {
        // Buttons that are only being tried go back first, so they can't get mixed up with this.
        await GoBack();
        var read = await Task.Run(machine.ReadPad);
        setPage(home, Ui.Stack([head("Sticks and triggers", "For sticks that drift, and shorter triggers"),
            .. Sliders(read,
            [
                ("Left stick", [(PadField.LeftStickDead, "Still in the middle", 1), (PadField.LeftStickFull, "Full from", 5)]),
                ("Right stick", [(PadField.RightStickDead, "Still in the middle", 1), (PadField.RightStickFull, "Full from", 5)]),
                ("Left trigger", [(PadField.LeftTriggerStart, "Starts at", 5), (PadField.LeftTriggerFull, "Full from", 5)]),
                ("Right trigger", [(PadField.RightTriggerStart, "Starts at", 5), (PadField.RightTriggerFull, "Full from", 5)])
            ]),
            Ui.Note("Still in the middle: higher helps when something moves by itself in a game. Full from: lower means you don't have to push or pull all the way.")]));
    }

    private IEnumerable<Control> Sliders(Dictionary<PadField, int>? read, (string? Title, (PadField Field, string Name, int Step)[] Rows)[] groups)
    {
        var wrong = Warn(read is null ? "The controller doesn't answer, so this can't be changed now." : "");
        wrong.IsVisible = read is null;
        yield return wrong;
        if (read is null) yield break;
        var fields = groups.SelectMany(g => g.Rows.Select(r => r.Field)).ToArray();
        var values = fields.ToDictionary(f => f, f => read[f]);
        var changed = new HashSet<PadField>();
        var later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        var busy = false;
        var fills = new List<Action>();
        foreach (var (title, rows) in groups)
        {
            if (title is not null) yield return Ui.Head(title);
            yield return Ui.CardOf(rows.Select(r =>
            {
                var (least, most) = PadPlan.Range(r.Field);
                var s = Ui.Slide(r.Name, r.Step == 1 ? least : least / r.Step * r.Step, most, r.Step);
                AutomationProperties.SetName(s.Slider, $"{title} {r.Name}".Trim());
                s.Sub.IsVisible = false;
                var filling = false;
                void Fill() { filling = true; s.Slider.Value = values[r.Field]; s.Value.Text = $"{values[r.Field]} %"; filling = false; }
                fills.Add(Fill);
                Fill();
                s.Slider.ValueChanged += (_, e) =>
                {
                    if (filling) return;
                    values[r.Field] = Math.Clamp((int)e.NewValue, least, most);
                    changed.Add(r.Field);
                    s.Value.Text = $"{values[r.Field]} %";
                    later.Stop();
                    later.Start();
                };
                return s.Row;
            }));
        }
        yield return Ui.CardOf(Ui.Row("As before this app", null, Ui.Button("Put back", async () =>
        {
            later.Stop();
            changed.Clear();
            await Send(Saved.Where(v => !fields.Contains(v.Key)).ToDictionary());
            if (await Task.Run(machine.ReadPad) is not { } again) return;
            foreach (var f in fields) values[f] = again[f];
            fills.ForEach(f => f());
        })));
        later.Tick += async (_, _) =>
        {
            if (busy) return;
            later.Stop();
            var to = new Dictionary<PadField, int>(Saved);
            foreach (var f in changed) to[f] = values[f];
            await Send(to);
        };

        async Task Send(Dictionary<PadField, int> to)
        {
            busy = true;
            // Buttons that are only being tried stay out of what is saved.
            var why = await Task.Run(() => machine.SetPad(to, true));
            wrong.Text = $"Not changed: {why}";
            wrong.IsVisible = why is not null;
            busy = false;
        }
    }

    private static TextBlock Warn(string text) { var t = Ui.Note(text); t.Foreground = Ui.Warn; return t; }
}
