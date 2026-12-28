using AtlasControl.Core;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;

namespace AtlasControl;

/// <summary>The tab for Intel's graphics driver. It shows what the driver says, and never its own memory.</summary>
internal sealed class GraphicsTab
{
    private readonly IMachine _machine;
    private readonly StackPanel _page = new() { Spacing = 8 };
    private readonly SemaphoreSlim _one = new(1, 1);
    private string? _game, _wrong;
    private bool _known;
    private readonly Action<bool> _setUp;
    private readonly Action _driver, _opti;
    private readonly DispatcherTimer _later = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly Action<Control> _open;
    private readonly Func<string, string, Control> _head;
    private const int Another = -1;
    private int _slid;
    private bool _own, _rtss, _fresh = true;

    /// <param name="setUp">Asked with true to set RTSS up, with false to take that away.</param>
    /// <param name="open">Shows a page that B leaves again.</param>
    /// <param name="driver">Opens the page for the driver.</param>
    /// <param name="opti">Opens the page for OptiScaler.</param>
    public GraphicsTab(IMachine machine, Action<bool> setUp, Action<Control> open, Func<string, string, Control> head, Action driver, Action opti)
    {
        (_machine, _setUp, _open, _head, _driver, _opti) = (machine, setUp, open, head, driver, opti);
        _later.Tick += (_, _) => { _later.Stop(); _ = Do(() => _machine.SetFpsLimit(_slid)); };
        _page.Children.Add(Ui.Head("Intel graphics"));
        Read();
    }

    public Control Page => _page;

    /// <summary>The game is found a moment after the panel opens.</summary>
    public void Refresh() { if (_known && _machine.Game?.Name != _game) Read(); }

    private async void Read() => await Do(() => null);

    /// <summary>One change at a time, and then everything is read again.</summary>
    private async Task Do(Func<string?> change)
    {
        await _one.WaitAsync();
        try
        {
            (_known, _game) = (true, _machine.Game?.Name);
            var (wrong, now, limiter, staysOut) = await Task.Run(() => (change(), _machine.ReadGraphics(), _machine.Limiter, _machine.LimiterStaysOut));
            if (wrong is not null) _wrong = wrong;
            // The slider moved again meanwhile. The next change shows everything.
            if (!_later.IsEnabled) Show(now, limiter, staysOut);
        }
        finally { _one.Release(); }
    }

    /// <summary>Only RTSS limits. Without it there is no limiter, only the way to get it.</summary>
    private Control Limit(LimiterState limiter, bool? staysOut)
    {
        if (limiter != LimiterState.Ready)
        {
            var go = Ui.Button("Set up", () => _setUp(true));
            AutomationProperties.SetName(go, "Set up the FPS limit");
            return Ui.CardOf(Ui.Row("FPS limit", limiter == LimiterState.NotInstalled ? "Needs RTSS, a free download" : "RTSS isn't set up yet", go));
        }
        var now = _machine.PowerSettings.FpsLimit;
        var own = _own || !FpsLimit.Quick.Contains(now);
        var game = _machine.Game;
        var where = game is null || staysOut is null ? "For all games" : Games.Protected(game) ? $"Not in {game.Name}, because of anti-cheat" : staysOut.Value ? $"Off in {game.Name}" : "For all games";
        var rows = new List<Control>
        {
            Ui.Row("FPS limit", where, new Drop("FPS limit", [.. FpsLimit.Quick.Select(f => (f, Fps(f))), (Another, "Another number")], own ? Another : now, Fps(now), fps =>
            {
                _later.Stop();
                _own = fps == Another;
                _ = Do(() => fps == Another ? null : _machine.SetFpsLimit(fps));
            }, "Can take 20 seconds just after a game starts."))
        };
        if (own)
        {
            var any = Ui.Slide("Another number", FpsLimit.Lowest, FpsLimit.Highest, 1);
            any.Sub.IsVisible = false;
            any.Slider.Value = now == 0 ? 60 : now;
            any.Value.Text = Fps(now);
            any.Slider.ValueChanged += (_, e) => { _slid = (int)e.NewValue; any.Value.Text = Fps(_slid); _later.Stop(); _later.Start(); };
            rows.Add(any.Row);
        }
        rows.Add(Ui.GoRow("RTSS", "Leave a game out, or remove it", () => { (_rtss, _fresh) = (true, true); _page.Children.Clear(); _open(_page); Read(); }));
        return Ui.CardOf(rows);
        static string Fps(int fps) => fps == 0 ? "Off" : $"{fps} FPS";
    }

    private IEnumerable<Control> RtssPage(bool? staysOut)
    {
        yield return _head("RTSS", "Limits the FPS inside the game");
        if (staysOut is { } o && _machine.Game is { } game)
        {
            if (Games.Protected(game)) yield return Ui.CardOf(Ui.Row($"Not in {game.Name}", $"{game.Never}. RTSS stays out of it"));
            else
            {
                var use = Ui.Switch(!o, on => _ = Do(() => _machine.SetLimiterStaysOut(!on)));
                AutomationProperties.SetName(use, "Limit this game");
                yield return Ui.CardOf(Ui.Row($"Limit {game.Name}", "Counts after the game restarts", use));
            }
        }
        var gone = Ui.Button("Remove", () => _setUp(false));
        AutomationProperties.SetName(gone, "Remove the FPS limit");
        yield return Ui.CardOf(Ui.Row("Don't use RTSS", "Then there is no FPS limit. RTSS stays installed", gone));
        yield return Ui.Note("RTSS puts a file of its own into games. It stays out of games where anti-cheat is found. Leave out other online games yourself: open the panel over the game, and turn it off here.");
    }

    private void Show(GraphicsValues? v, LimiterState limiter, bool? staysOut)
    {
        // The same button keeps the controller, because the page is drawn again.
        var at = _page.GetVisualDescendantsOf<Control>().FirstOrDefault(c => c.IsFocused) is { } f ? AutomationProperties.GetName(f) : null;
        var parts = new List<Control>();
        if (_rtss) parts.AddRange(RtssPage(staysOut));
        if (_wrong is not null) { var w = Ui.Note($"Not changed: {_wrong}"); w.Foreground = Ui.Warn; parts.Add(w); }
        _wrong = null;
        if (!_rtss)
        {
            parts.Add(Limit(limiter, staysOut));
            parts.AddRange(Intel(v));
            var other = Ui.GoRow("OptiScaler", "XeSS and frame generation in more games", _opti);
            AutomationProperties.SetName(other, "OptiScaler");
            parts.Add(Ui.CardOf(other));
            if (_machine.Driver.Now is { } driver)
            {
                var go = Ui.GoRow("Graphics driver", $"{driver}. Get a newer one", _driver);
                AutomationProperties.SetName(go, "Graphics driver");
                parts.Add(Ui.CardOf(go));
            }
        }
        _page.Children.Clear();
        _page.Children.AddRange(parts);
        var fresh = _fresh;
        _fresh = false;
        if (at is null && !fresh) return;
        Dispatcher.UIThread.Post(() =>
        {
            var all = _page.GetVisualDescendantsOf<Control>().Where(c => Equals(c.Tag, Ui.Nav)).ToList();
            var first = all.FirstOrDefault(c => !c.Classes.Contains("pageback"));
            (all.FirstOrDefault(c => at is not null && AutomationProperties.GetName(c) == at) ?? (fresh ? first : null))?.Focus(Avalonia.Input.NavigationMethod.Directional);
        }, DispatcherPriority.Loaded);
    }

    private IEnumerable<Control> Intel(GraphicsValues? v)
    {
        if (v is null || v.All.Count == 0)
        {
            yield return Ui.Head("Intel graphics");
            yield return Ui.Note("Intel's graphics driver doesn't answer, so nothing can be shown or changed here.");
            yield break;
        }
        if (v.Game is { } game)
        {
            var own = Ui.Switch(v.Own is not null, on => _ = Do(() => _machine.SetOwnGraphics(on)));
            AutomationProperties.SetName(own, "Own settings");
            yield return Ui.CardOf(Ui.Row($"Own settings for {game}", v.Own is not null ? "Intel changes now count for this game only" : "Now the same as all games", own));
        }

        Grid Line(GraphicsField f, string title, string? sub, Control right)
        {
            var miss = GraphicsRules.Misses(f, v);
            var row = Ui.Row(title, miss ? $"Not in {GraphicsRules.Names(v.GameDraws)} games" : sub, right);
            if (miss) Ui.SubOf(row).Foreground = Ui.Warn;
            return row;
        }
        Drop List(GraphicsField f, string title, IEnumerable<(int Value, string Name)> choices, string? note = null)
        {
            var (now, list) = (v.Now(f), choices.ToList());
            // Another app can choose what isn't offered here.
            return new Drop(title, list, now, list.FirstOrDefault(c => c.Value == now).Name ?? "Automatic", value => _ = Do(() => _machine.SetGraphics(f, value)), note);
        }

        var rows = new List<Control>();
        if (v.Has(GraphicsField.LowLatency)) rows.Add(Line(GraphicsField.LowLatency, "Low latency", "Boost uses more power", Ui.Segment("Low latency", GraphicsRules.Latency, v.Now(GraphicsField.LowLatency), value => _ = Do(() => _machine.SetGraphics(GraphicsField.LowLatency, value)))));
        if (v.Has(GraphicsField.FrameGeneration))
        {
            // The driver only takes this for one game at a time.
            var drop = List(GraphicsField.FrameGeneration, "XeSS frame generation", GraphicsRules.Generation, "Counts after the game restarts.");
            drop.IsEnabled = v.Own is not null;
            rows.Add(Line(GraphicsField.FrameGeneration, "XeSS frame generation", v.Own is null ? "Needs own settings for a game" : "Only in games that have it", drop));
        }
        if (v.Has(GraphicsField.FrameSync)) rows.Add(Line(GraphicsField.FrameSync, "Frame sync", null, List(GraphicsField.FrameSync, "Frame sync", GraphicsRules.Syncs.Where(s => (v.Syncs & s.Value) != 0), "Smooth hides torn pictures without VSync's delay.")));
        if (v.Has(GraphicsField.Endurance)) rows.Add(Line(GraphicsField.Endurance, "Endurance Gaming", "Saves battery, only without charger", List(GraphicsField.Endurance, "Endurance Gaming", GraphicsRules.Endurance, "Counts after the game restarts.")));
        if (rows.Count > 0) { yield return Ui.Head("Intel graphics"); yield return Ui.CardOf(rows); }
        var looks = new List<Control>();
        if (v.Has(GraphicsField.Sharpness) && v.MostSharp > 0)
            looks.Add(Ui.Row("Sharpness", "For the whole screen", List(GraphicsField.Sharpness, "Sharpness", Enumerable.Range(0, v.MostSharp + 1).Select(i => (i, i == 0 ? "Off" : $"{i}")))));
        if (v.Has(GraphicsField.Edges)) looks.Add(Line(GraphicsField.Edges, "Smooth edges", "Intel calls this CMAA", List(GraphicsField.Edges, "Smooth edges", GraphicsRules.Edges, "Counts after the game restarts.")));
        if (looks.Count > 0) { yield return Ui.Head("Image quality"); yield return Ui.CardOf(looks); }
    }
}

internal static class Visuals
{
    public static IEnumerable<T> GetVisualDescendantsOf<T>(this Avalonia.Visual v) => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(v).OfType<T>();
}
