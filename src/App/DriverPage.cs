using AtlasControl.Core;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;

namespace AtlasControl;

/// <summary>The page for Intel's graphics driver. It looks online when it opens, and downloads only after a press.</summary>
internal sealed class DriverPage
{
    private readonly IMachine _machine;
    private readonly Action<bool> _install;
    private readonly Action _web;
    private readonly StackPanel _page = new() { Spacing = 8 };
    private readonly Control _head;
    private DriverValues? _shown;
    private TextBlock? _percent;

    /// <param name="web">Opens Intel's page.</param>
    /// <param name="install">Asked with true to go on without a restore point.</param>
    public DriverPage(IMachine machine, Action<bool> install, Action web, Control head)
    {
        (_machine, _install, _web, _head) = (machine, install, web, head);
        _machine.LookForDriver();
        Refresh();
    }

    public Control Page => _page;

    public void Refresh()
    {
        var v = _machine.Driver;
        if (v == _shown) return;
        // Only the number moves while it loads, so the buttons stay.
        if (_shown is { Step: DriverStep.Loading } && v.Step == DriverStep.Loading && _shown.Bytes == v.Bytes && _percent is not null) { (_shown, _percent.Text) = (v, Loaded(v)); return; }
        _shown = v;
        Show(v);
    }

    private static string Loaded(DriverValues v) => v.Bytes > 0 ? $"{v.Percent} % of {v.Bytes / 1_000_000:N0} MB".Replace(',', ' ') : "Starting";

    private void Show(DriverValues v)
    {
        var focused = _page.GetVisualDescendantsOf<Control>().Any(c => c.IsFocused) || _page.Children.Count == 0;
        _percent = null;
        var rows = new List<Control> { Ui.Row("In use", null, Ui.Text(v.Now ?? "Not from Intel", color: Ui.Dim)) };
        if (v.Newest is { } newest) rows.Add(Ui.Row("Newest from Intel", null, Ui.Text(newest.Version, color: v.IsNewer ? Ui.Accent : Ui.Dim)));
        if (v.Before is { } before && before != v.Now) rows.Add(Ui.Row("Before the last update", null, Ui.Text(before, color: Ui.Dim)));
        var parts = new List<Control> { _head, Ui.CardOf(rows) };
        if (v.Problem is { } problem) { var w = Ui.Note(problem + "."); w.Foreground = Ui.Warn; parts.Add(w); }

        Control Do(string title, string? sub, string button, Action press, bool main = true)
        {
            var row = Ui.Row(title, sub, Ui.Button(button, press, main));
            if (v.Step == DriverStep.Loading) _percent = Ui.SubOf(row);
            return Ui.CardOf(row);
        }
        switch (v.Step)
        {
            case DriverStep.Looking: parts.Add(Ui.Note("Looking at Intel's page…")); break;
            case DriverStep.Loading: parts.Add(Do("Downloading", Loaded(v), "Stop", () => { _machine.StopDriver(); Refresh(); }, false)); parts.Add(Ui.Note("You can close the panel and play on. A message comes when it is ready.")); break;
            case DriverStep.Installing: parts.Add(Ui.Note("Intel's installer is open.")); break;
            case DriverStep.Ready when v.NoPoint: parts.Add(Do("No restore point", "System Protection in Windows may be off", "Install anyway", () => _install(true))); break;
            case DriverStep.Ready: parts.Add(Do("Ready to install", "Downloaded, and signed by Intel", "Install", () => _install(false))); break;
            case DriverStep.Nothing when v.IsNewer: parts.Add(Do("A newer driver is there", "About 1 GB from Intel", "Download", () => { _machine.LoadDriver(); Refresh(); })); break;
            case DriverStep.Nothing when v.Newest is not null: parts.Add(Ui.Note("You have the newest driver.")); break;
        }
        if (v.IsNewer && v.Step is DriverStep.Nothing or DriverStep.Ready)
            parts.Add(Ui.Note("Close games first. The screen goes black for a moment, and Windows can ask for a restart. Use touch in Intel's installer, or M1 + M2 for the mouse."));
        parts.Add(Ui.CardOf(Ui.GoRow("Intel's page", "Release notes and older drivers", _web)));
        parts.Add(Ui.Note("This is Intel's own driver, not Acer's. It can lack something Acer changed. Nothing is updated without you."));
        _page.Children.Clear();
        _page.Children.AddRange(parts);
        if (!focused) return;
        Dispatcher.UIThread.Post(() => _page.GetVisualDescendantsOf<Control>().FirstOrDefault(c => Equals(c.Tag, Ui.Nav))?.Focus(Avalonia.Input.NavigationMethod.Directional), DispatcherPriority.Loaded);
    }
}
