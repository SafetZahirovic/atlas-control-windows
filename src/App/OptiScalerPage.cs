using AtlasControl.Core;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;

namespace AtlasControl;

/// <summary>The page that adds OptiScaler to a game, and changes its settings there.</summary>
internal sealed class OptiScalerPage
{
    private static readonly (OptiUpscaler, string)[] Upscalers = [(OptiUpscaler.Xess, "XeSS"), (OptiUpscaler.Fsr, "FSR 4.1.2"), (OptiUpscaler.FsrLite, "FSR 4.1.2 Lite")];
    private static readonly (int Value, string Name)[] Ratios = [(0, "Game decides"), (100, "Native"), (130, "Ultra Quality"), (150, "Quality"), (170, "Balanced"), (200, "Performance"), (300, "Ultra Performance")];
    private static readonly (int Value, string Name)[] SourceNames = [(0, "DLSS in the game"), (1, "FSR in the game"), (2, "OptiScaler's own")];
    // Stays when the panel is closed and opened again
    private static string? _last;

    private readonly IMachine _machine;
    private readonly Control _head;
    private readonly StackPanel _page = new() { Spacing = 8 };
    private readonly SemaphoreSlim _one = new(1, 1);
    private List<OptiGame> _games = [];
    private OptiLook? _look;
    private OptiUpscaler _upscaler;
    private bool _nightly, _setup, _reading;
    private string? _wrong, _step, _folder, _dll;

    public OptiScalerPage(IMachine machine, Control head)
    {
        (_machine, _head) = (machine, head);
        _page.Children.AddRange([head, Ui.Note("Looking at your games…")]);
        Read(null);
    }

    public Control Page => _page;

    /// <summary>Another page can have started it, before the panel was closed.</summary>
    public void Refresh()
    {
        if (_machine.OptiStep == _step) return;
        var done = _machine.OptiStep is null;
        _step = _machine.OptiStep;
        if (done && !_reading) Read(null); else if (_look is not null || _step is not null) Show();
    }

    private void Read(string? folder, bool fresh = true) => _ = Do(() => { }, folder, fresh);

    /// <summary>One change at a time, and then the game is looked at again.</summary>
    private async Task Do(Action change, string? folder = null, bool fresh = false)
    {
        await _one.WaitAsync();
        _reading = true;
        try
        {
            var want = folder ?? _last;
            var (wrong, games, look) = await Task.Run(() =>
            {
                string? wrong = null;
                try { change(); }
                catch (Exception e) when (e is OptiProblem or IOException or UnauthorizedAccessException) { Log.Add($"OptiScaler: {wrong = e.Message}"); }
                var (all, now) = (new List<OptiGame>(), (OptiLook?)null);
                try
                {
                    all = _machine.Opti.All();
                    var game = all.FirstOrDefault(g => g.Folder == want) ?? _machine.Opti.Open(all) ?? all.FirstOrDefault();
                    if (game is not null) now = _machine.Opti.Look(game);
                }
                catch (Exception e) when (e is OptiProblem or IOException or UnauthorizedAccessException) { Log.Add($"OptiScaler: {wrong ??= e.Message}"); }
                return (wrong, all, now);
            });
            if (look?.Game.Folder != _look?.Game.Folder || fresh)
                (_upscaler, _nightly, _folder, _dll) = (look?.Installed?.Upscaler ?? OptiUpscaler.Xess, look?.Installed?.Nightly ?? false, look?.Installed?.Folder ?? look?.Folders.FirstOrDefault(), look?.Free.FirstOrDefault());
            if (look?.Installed is { } i) (_upscaler, _nightly) = (i.Upscaler, fresh ? i.Nightly : _nightly);
            (_wrong, _games, _look, _step) = (wrong, games, look, _machine.OptiStep);
        }
        finally { _reading = false; _one.Release(); }
        Show();
    }

    private void Add()
    {
        if (_look is not { } look || _folder is null || _dll is null) return;
        var (upscaler, nightly, folder, dll) = (_upscaler, _nightly, _folder, look.Installed?.Dll == _dll || look.Free.Contains(_dll) ? _dll : look.Free.FirstOrDefault() ?? _dll);
        (_last, _step) = (look.Game.Folder, "Starting…");
        Show();
        _ = Do(() => { if (_machine.AddOptiScaler(look.Game, folder, dll, upscaler, nightly) is { } wrong) throw new OptiProblem(wrong); }, look.Game.Folder, true);
    }

    private void Save(Func<OptiSettings, OptiSettings> change) { if (_look is { } l) _ = Do(() => _machine.Opti.Save(l.Game, change(l.Settings!))); }

    /// <param name="next">What gets the focus, else what had it.</param>
    private void Show(string? next = null)
    {
        // The same button keeps the controller, because the page is drawn again.
        var old = _page.GetVisualDescendantsOf<Control>().Where(c => Equals(c.Tag, Ui.Nav) && !c.Classes.Contains("pageback")).ToList();
        var at = old.FirstOrDefault(c => c.IsFocused) is { } f ? next ?? AutomationProperties.GetName(f) ?? "" : null;
        var parts = new List<Control> { _head };
        if (_wrong is not null) { var w = Ui.Note(_wrong + "."); w.Foreground = Ui.Warn; parts.Add(w); }
        if (_look is not { } look) { if (_wrong is null) parts.Add(Ui.Note("No games from Steam were found.")); }
        else if (_step is not null) parts.Add(Ui.CardOf(Ui.Row(look.Game.Name, _step)));
        else parts.AddRange(Rows(look));
        _page.Children.Clear();
        _page.Children.AddRange(parts);
        if (at is null && old.Count > 0) return;
        Dispatcher.UIThread.Post(() =>
        {
            // The back button at the top stays reachable but does not take the first focus.
            var all = _page.GetVisualDescendantsOf<Control>().Where(c => Equals(c.Tag, Ui.Nav) && !c.Classes.Contains("pageback")).ToList();
            var first = all.FirstOrDefault();
            (at is { Length: > 0 } and not "Back" ? all.FirstOrDefault(c => AutomationProperties.GetName(c) == at) ?? first : first)?.Focus(Avalonia.Input.NavigationMethod.Directional);
        }, DispatcherPriority.Loaded);
    }

    private static Drop List(string title, IReadOnlyList<(int Value, string Name)> all, int now, Action<int> chosen, string? note = null) => new(title, all, now, all.FirstOrDefault(c => c.Value == now).Name ?? "Another", chosen, note);
    private static Button Press(string name, string words, Action press, bool main = false) { var b = Ui.Button(words, press, main); AutomationProperties.SetName(b, name); return b; }

    private IEnumerable<Control> Rows(OptiLook look)
    {
        var (installed, settings) = (look.Installed, look.Settings);
        var names = _games.Select((g, i) => (i, g.Name)).ToList();
        yield return Ui.CardOf(
            Ui.Row("Game", null, List("Game", names, _games.FindIndex(g => g.Folder == look.Game.Folder), i => { _last = _games[i].Folder; Read(_last); }, "Games from Steam. Close a game before you add or remove OptiScaler.")),
            Ui.Row("It has", look.Upscalers.Count == 0 ? "No DLSS, FSR or XeSS files were found. OptiScaler needs one of them" : look.Upscalers.Contains("XeSS") && installed is null ? "XeSS is there already. Try it in the game's own settings first" : null,
                Ui.Text(look.Upscalers.Count == 0 ? "Nothing" : string.Join(", ", look.Upscalers), color: Ui.Dim)));

        if (look.Refused is { } refused)
        {
            var no = Ui.Row("Not for this game", refused + ".");
            ((TextBlock)((StackPanel)no.Children[0]).Children[0]).Foreground = Ui.Warn;
            yield return Ui.CardOf(no);
            if (installed is not null) yield return Ui.CardOf(Remove(look));
            yield break;
        }

        var choices = Upscalers.Where(u => u.Item1 == OptiUpscaler.Xess || look.CanFsr).Select(u => ((int)u.Item1, u.Item2)).ToList();
        var rows = new List<Control>
        {
            Ui.Row("Upscaler", choices.Count > 1 ? "FSR needs DirectX 12" : null, List("Upscaler", choices, (int)_upscaler, u =>
            {
                _upscaler = (OptiUpscaler)u;
                if (installed is null) return;
                // Without the files, "Update or repair" brings them.
                if (_upscaler != OptiUpscaler.Xess && !installed.HasFsr) { Add(); return; }
                _ = Do(() => _machine.Opti.Choose(look.Game, _upscaler));
            }))
        };
        if (settings is not null)
        {
            (int, string)[] times = [(0, "Off"), (2, "2x"), (3, "3x"), (4, "4x")];
            var now = settings.FrameGen;
            rows.Add(Ui.Row("Frame generation", now < 0 ? "Set in OptiScaler's own menu" : null, Ui.Segment("Frame generation", times, now, n => Save(s => s with { FrameGen = n }), small: true)));
            if (now > 0) rows.Add(Ui.Row("Made from", settings.Source == "upscaler" ? "Text and menus can flicker" : "Turn it on in the game too", List("Made from", [.. SourceNames.Where(s => s.Value == 2 || look.FrameGen.Contains(OptiIni.Sources[s.Value]) || OptiIni.Sources[s.Value] == settings.Source)], Array.IndexOf(OptiIni.Sources, settings.Source), i => Save(s => s with { Source = OptiIni.Sources[i] }))));
            rows.Add(Ui.Row("Render resolution", null, List("Render resolution", Ratios, (int)Math.Round(settings.Ratio * 100), r => Save(s => s with { Ratio = r / 100.0 }))));
            rows.Add(Ui.Row("Sharpness", null, List("Sharpness", [(-1, "Game decides"), .. Enumerable.Range(0, 11).Select(i => (i * 10, $"{i * 10} %"))], settings.Sharpness, n => Save(s => s with { Sharpness = n }))));
        }
        yield return Ui.CardOf(rows);

        if (installed is null) { var add = Press("Add", "Add to this game", Add, true); add.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch; yield return add; }
        else yield return Ui.Note("Changes count after the game restarts. In the game, turn on DLSS, FSR or XeSS. The Insert key opens OptiScaler's own menu.");

        var warn = Ui.Row("Not for online games", "It changes game files, and anti-cheat can ban your account. Not every anti-cheat can be found.");
        ((TextBlock)((StackPanel)warn.Children[0]).Children[0]).Foreground = Ui.Warn;
        yield return Ui.CardOf(warn);

        if (installed is not null) yield return Ui.CardOf(Ui.Row("Update or repair", $"In the game now: {installed.Version}", Press("Repair", "Get files", Add)), Remove(look));

        if (!_setup) { yield return Ui.CardOf(Ui.GoRow("If something doesn't work", "Version, file name and what the game sees", () => { _setup = true; Show(settings is null ? "Version Normal" : "Show an NVIDIA card"); })); yield break; }
        yield return Ui.Head("If something doesn't work");
        var more = new List<Control>();
        if (settings is not null)
        {
            var card = Ui.Switch(settings.Nvidia, on => Save(s => s with { Nvidia = on }));
            AutomationProperties.SetName(card, "Show an NVIDIA card");
            more.Add(Ui.Row("Show an NVIDIA card", "Only if the game doesn't offer DLSS", card));
        }
        more.Add(Ui.Row("Version", "Nightly isn't finished, and can crash", Ui.Segment("Version", [(0, "Normal"), (1, "Nightly")], _nightly ? 1 : 0, n => _nightly = n == 1)));
        var free = look.Free.Select(d => (Array.IndexOf(OptiScaler.Dlls, d), d + ".dll")).ToList();
        more.Add(Ui.Row("Load as", "Try another if the game doesn't start", List("Load as", free, Array.IndexOf(OptiScaler.Dlls, _dll), i => _dll = OptiScaler.Dlls[i])));
        if (look.Folders.Count > 1) more.Add(Ui.Row("Folder", null, List("Folder", [.. look.Folders.Select((x, i) => (i, Short(x)))], look.Folders.IndexOf(_folder!), i => _folder = look.Folders[i])));
        yield return Ui.CardOf(more);
        if (installed is not null) yield return Ui.Note("After another version, file name or folder, press Get files.");
        if (installed?.Linux == true) yield return Ui.Note("Linux uses this game too. Its extra files stay in place when you get files again.");
    }

    // Long paths only show their end.
    private static string Short(string folder) => folder == "." ? "Main folder" : folder.Length <= 30 ? folder : "…" + folder[^29..];

    private Grid Remove(OptiLook look) => Ui.Row("Remove from this game", "Puts the original files back", Press("Remove", "Remove", () => _ = Do(() => _machine.Opti.Remove(look.Game), look.Game.Folder, true)));
}
