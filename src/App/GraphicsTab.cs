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

    public GraphicsTab(IMachine machine)
    {
        _machine = machine;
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
            var (wrong, now) = await Task.Run(() => (change(), _machine.ReadGraphics()));
            if (wrong is not null) _wrong = wrong;
            Show(now);
        }
        finally { _one.Release(); }
    }

    private void Show(GraphicsValues? v)
    {
        // The same button keeps the controller, because the page is drawn again.
        var at = _page.GetVisualDescendantsOf<Control>().FirstOrDefault(c => c.IsFocused) is { } f ? AutomationProperties.GetName(f) : null;
        var parts = new List<Control>();
        if (_wrong is not null) { var w = Ui.Note($"Not changed: {_wrong}"); w.Foreground = Ui.Warn; parts.Add(w); }
        _wrong = null;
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
            if (choices.All(c => c.Value != now)) note = $"Now {(f == GraphicsField.FrameLimit ? $"{now} FPS" : "automatic")}, chosen in another app. {note}";
            var line = Ui.Note(note);
            if (GraphicsRules.Misses(f, v))
            {
                line.Text = $"Not for {v.Game}: it uses {GraphicsRules.Names(v.GameDraws)}, and Intel offers this for {GraphicsRules.Names(v.Works[f])}.";
                line.Foreground = Ui.Warn;
            }
            parts.Add(line);
        }

        string For(GraphicsField f) => v.Works.TryGetValue(f, out var w) && w != 0 ? $"Works with {GraphicsRules.Names(w)}." : "";
        Add(GraphicsField.FrameLimit, "Frame rate limit", $"{For(GraphicsField.FrameLimit)} In other games, use the game's own limit.", GraphicsRules.Limits.Select(l => (l, l == 0 ? "Off" : $"{l}")), 4);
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
