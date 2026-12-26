using AtlasControl.Core;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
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
    private readonly DispatcherTimer _later = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private int _slid;

    /// <param name="setUp">Asked with true to set RTSS up, with false to take that away.</param>
    public GraphicsTab(IMachine machine, Action<bool> setUp)
    {
        (_machine, _setUp) = (machine, setUp);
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

    private IEnumerable<Control> Limit(LimiterState limiter, bool? staysOut, int intel)
    {
        yield return Ui.Head("FPS limit");
        if (limiter != LimiterState.Ready)
        {
            var go = Ui.Button("Set up", () => _setUp(true), true);
            AutomationProperties.SetName(go, "Set up the FPS limit");
            yield return Ui.CardOf(Ui.Row(limiter == LimiterState.NotInstalled ? "Needs RTSS" : "RTSS isn't ready yet", limiter == LimiterState.NotInstalled ? "Free, from Guru3D. Windows asks once" : "Adds what is missing. Windows asks once", go));
            yield return Ui.Note("RivaTuner Statistics Server limits frames inside the game, so it works in nearly all of them. This downloads what is missing from its makers' own servers: RTSS from Guru3D, and a runtime from Microsoft.");
            yield break;
        }
        var now = _machine.PowerSettings.FpsLimit;
        var grid = new UniformGrid { Columns = 4, ColumnSpacing = 6, RowSpacing = 6 };
        foreach (var fps in FpsLimit.Quick)
        {
            var b = Ui.Button(fps == 0 ? "Off" : $"{fps}", () => { _later.Stop(); _ = Do(() => _machine.SetFpsLimit(fps)); });
            (b.HorizontalAlignment, b.Padding, b.FontSize) = (HorizontalAlignment.Stretch, new(2, 0), 14);
            AutomationProperties.SetName(b, $"FPS limit {(fps == 0 ? "Off" : fps)}");
            b.Classes.Set("accent", fps == now);
            grid.Children.Add(b);
        }
        yield return grid;
        var any = Ui.Slide("Any limit", FpsLimit.Lowest, FpsLimit.Highest, 1);
        any.Sub.IsVisible = false;
        any.Slider.Value = now == 0 ? 60 : now;
        any.Value.Text = now == 0 ? "Off" : $"{now} FPS";
        any.Slider.ValueChanged += (_, e) => { _slid = (int)e.NewValue; any.Value.Text = $"{_slid} FPS"; _later.Stop(); _later.Start(); };
        yield return Ui.CardOf(any.Row);
        if (staysOut is { } o && _machine.Game is { } game)
        {
            if (Games.Protected(game)) yield return Ui.CardOf(Ui.Row($"Not in {game.Name}", $"{game.Never}. RTSS stays out of it"));
            else
            {
                var use = Ui.Switch(!o, on => _ = Do(() => _machine.SetLimiterStaysOut(!on)));
                AutomationProperties.SetName(use, "Limit this game");
                yield return Ui.CardOf(Ui.Row($"Limit {game.Name} too", "Counts after the game restarts", use));
            }
        }
        if (intel > 0)
        {
            var clear = Ui.Button("Turn off", () => _ = Do(() => _machine.SetGraphics(GraphicsField.FrameLimit, 0)));
            AutomationProperties.SetName(clear, "Turn off Intel's limit");
            yield return Ui.CardOf(Ui.Row($"Intel's own limit is {intel} FPS", "It holds some games back too", clear));
        }
        var gone = Ui.Button("Remove", () => _setUp(false));
        AutomationProperties.SetName(gone, "Remove the FPS limit");
        yield return Ui.Note("For all games. A change can take 20 seconds after the game starts. RTSS puts a file of its own into the games. Leave out online games with anti-cheat that aren't known here.");
        yield return Ui.CardOf(Ui.Row("Without RTSS", "It stays installed, but isn't used", gone));
    }

    private void Show(GraphicsValues? v, LimiterState limiter, bool? staysOut)
    {
        // The same button keeps the controller, because the page is drawn again.
        var at = _page.GetVisualDescendantsOf<Control>().FirstOrDefault(c => c.IsFocused) is { } f ? AutomationProperties.GetName(f) : null;
        var parts = new List<Control>();
        if (_wrong is not null) { var w = Ui.Note($"Not changed: {_wrong}"); w.Foreground = Ui.Warn; parts.Add(w); }
        _wrong = null;
        parts.AddRange(Limit(limiter, staysOut, v?.Now(GraphicsField.FrameLimit) ?? 0));
        if (v is null || v.All.Count == 0)
        {
            parts.AddRange([Ui.Head("Intel graphics"), Ui.Note("Intel's graphics driver doesn't answer, so nothing can be shown or changed here.")]);
            _page.Children.Clear();
            _page.Children.AddRange(parts);
            return;
        }

        if (v.Game is { } game)
        {
            var own = Ui.Switch(v.Own is not null, on => _ = Do(() => _machine.SetOwnGraphics(on)));
            AutomationProperties.SetName(own, "Own settings");
            parts.Add(Ui.CardOf(Ui.Row($"Own settings for {game}", v.Own is not null ? "Changes count for this game only" : "Now the same as all games", own)));
        }
        else parts.Add(Ui.Note("For all games. Open the panel over a game to give it settings of its own."));

        void Add(GraphicsField f, string title, string note, IEnumerable<(int Value, string Name)> choices, int columns)
        {
            if (!v.Has(f)) return;
            var now = v.Now(f);
            var grid = new UniformGrid { Columns = columns, ColumnSpacing = 6, RowSpacing = 6 };
            foreach (var (value, name) in choices)
            {
                var b = Ui.Button(name, () => _ = Do(() => _machine.SetGraphics(f, value)));
                (b.HorizontalAlignment, b.Padding, b.FontSize) = (HorizontalAlignment.Stretch, new(2, 0), 14);
                AutomationProperties.SetName(b, $"{title} {name}");
                b.Classes.Set("accent", value == now);
                grid.Children.Add(b);
            }
            parts.AddRange([Ui.Head(title), grid]);
            if (choices.All(c => c.Value != now)) note = $"Now automatic, chosen in another app. {note}";
            var line = Ui.Note(note);
            if (GraphicsRules.Misses(f, v))
            {
                line.Text = $"Not for {v.Game}: it uses {GraphicsRules.Names(v.GameDraws)}, and Intel offers this for {GraphicsRules.Names(v.Works[f])}.";
                line.Foreground = Ui.Warn;
            }
            parts.Add(line);
        }

        string For(GraphicsField f) => v.Works.TryGetValue(f, out var w) && w != 0 ? $"Works with {GraphicsRules.Names(w)}." : "";
        Add(GraphicsField.LowLatency, "Low latency", $"The game reacts faster to buttons. Boost also keeps the clock up, which costs power. {For(GraphicsField.LowLatency)}", GraphicsRules.Latency, 3);
        // The driver only takes this for one game at a time.
        if (v.Own is not null) Add(GraphicsField.FrameGeneration, "XeSS frame generation", "Only in games that have it, when it is on in the game. Counts after the game restarts.", GraphicsRules.Generation, 4);
        else if (v.Has(GraphicsField.FrameGeneration)) parts.AddRange([Ui.Head("XeSS frame generation"), Ui.Note("2x, 3x or 4x can be chosen for one game, with own settings.")]);
        Add(GraphicsField.FrameSync, "Frame sync", $"Smooth hides torn pictures without VSync's delay. Screen limit stops at the screen's refresh rate. {For(GraphicsField.FrameSync)}", GraphicsRules.Syncs.Where(s => (v.Syncs & s.Value) != 0), 4);
        Add(GraphicsField.Endurance, "Endurance Gaming", $"Fewer frames for a longer battery, only without charger. Counts after the game restarts. {For(GraphicsField.Endurance)}", GraphicsRules.Endurance, 4);
        if (v.MostSharp > 0) Add(GraphicsField.Sharpness, "Sharpness of the screen", "For everything on the screen, not only this game.", Enumerable.Range(0, v.MostSharp + 1).Select(i => (i, i == 0 ? "Off" : $"{i}")), v.MostSharp + 1);
        parts.Add(Ui.Note("The driver keeps these settings itself. Intel's app shows the same, and they stay without Atlas Control."));

        _page.Children.Clear();
        _page.Children.AddRange(parts);
        if (at is null) return;
        Dispatcher.UIThread.Post(() => _page.GetVisualDescendantsOf<Control>().FirstOrDefault(c => Equals(c.Tag, Ui.Nav) && AutomationProperties.GetName(c) == at)?.Focus(Avalonia.Input.NavigationMethod.Directional), DispatcherPriority.Loaded);
    }
}

internal static class Visuals
{
    public static IEnumerable<T> GetVisualDescendantsOf<T>(this Avalonia.Visual v) => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(v).OfType<T>();
}
