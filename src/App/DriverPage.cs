using AtlasControl.Core;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;

namespace AtlasControl;

/// <summary>The page for Intel's graphics driver. The browser downloads it, and this page finds the file.</summary>
internal sealed class DriverPage
{
    private readonly IMachine _machine;
    private readonly Action<bool> _install;
    private readonly Action _web;
    private readonly StackPanel _page = new() { Spacing = 8 };
    private readonly Control _head;
    private DriverValues? _shown;

    /// <param name="web">Opens Intel's page.</param>
    /// <param name="install">Asked with true to go on without a restore point.</param>
    public DriverPage(IMachine machine, Action<bool> install, Action web, Control head)
    {
        (_machine, _install, _web, _head) = (machine, install, web, head);
        Refresh();
    }

    public Control Page => _page;

    public void Refresh()
    {
        _machine.LookForDriver();
        var v = _machine.Driver;
        if (v == _shown) return;
        _shown = v;
        Show(v);
    }

    private void Show(DriverValues v)
    {
        // Also when there was nothing to choose before
        var old = _page.GetVisualDescendantsOf<Control>().Where(c => Equals(c.Tag, Ui.Nav) && !c.Classes.Contains("pageback")).ToList();
        var focused = old.Count == 0 || old.Any(c => c.IsFocused);
        var rows = new List<Control> { Ui.Row("In use", null, Ui.Text(v.Now ?? "Not from Intel", color: Ui.Dim)) };
        if (v.Found is { } found) rows.Add(Ui.Row("In Downloads", null, Ui.Text(found.Version, color: Ui.Accent)));
        if (v.Before is { } before && before != v.Now) rows.Add(Ui.Row("Before the last update", null, Ui.Text(before, color: Ui.Dim)));
        var parts = new List<Control> { _head, Ui.CardOf(rows) };
        if (v.Problem is { } problem) { var w = Ui.Note(problem + "."); w.Foreground = Ui.Warn; parts.Add(w); }

        void Step(string title, string sub, string button, Action press) => parts.Add(Ui.CardOf(Ui.Row(title, sub, Ui.Button(button, press, true))));
        if (v.Step == DriverStep.Checking) parts.Add(Ui.Note("Checking who signed the file…"));
        else if (v.Step == DriverStep.Installing) parts.Add(Ui.Note("Intel's installer is open."));
        else if (v.Step == DriverStep.Ready)
        {
            if (v.NoPoint) Step("No restore point", "System Protection in Windows may be off", "Install anyway", () => _install(true));
            else Step("Ready to install", "Signed by Intel", "Install", () => _install(false));
            parts.Add(Ui.Note("Close games first. The screen goes black for a moment, and Windows can ask for a restart. Use touch in Intel's installer, or M1 + M2 for the mouse."));
        }
        else
        {
            Step("Get the newest driver", "About 1 GB, in your browser", "Intel's page", _web);
            parts.Add(Ui.Note("The page shows the newest version. Press Download there, and come back here when it is done. The file is found by itself."));
        }
        if (v.Step == DriverStep.Ready) parts.Add(Ui.CardOf(Ui.GoRow("Intel's page", "Release notes and older drivers", _web)));
        parts.Add(Ui.Note("This is Intel's own driver, not Acer's. It can lack something Acer changed. Nothing is updated without you."));
        _page.Children.Clear();
        _page.Children.AddRange(parts);
        if (!focused) return;
        Dispatcher.UIThread.Post(() => _page.GetVisualDescendantsOf<Control>().FirstOrDefault(c => Equals(c.Tag, Ui.Nav) && !c.Classes.Contains("pageback"))?.Focus(Avalonia.Input.NavigationMethod.Directional), DispatcherPriority.Loaded);
    }
}
