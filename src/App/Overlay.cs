using AtlasControl.Core;
using AtlasControl.Windows;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace AtlasControl;

/// <summary>The window with the overlay. While it is off, nothing runs.</summary>
internal sealed class Overlay(IMachine machine)
{
    private Window? _window;
    private OverlayView? _view;
    private bool _running, _preview, _panelOpen;
    private OverlayValues _values = new();
    private long _onTop;

    /// <summary>Also on the desktop, while its tab is open. Else nobody sees what they choose.</summary>
    public bool Preview { get => _preview; set { _preview = value; _onTop = 0; Show(); } }
    /// <summary>Then the overlay stays below the panel, except for a preview.</summary>
    public bool PanelOpen { get => _panelOpen; set { _panelOpen = value; _onTop = 0; Show(); } }
    public bool IsVisible => _window is { IsVisible: true };
    public OverlayView? View => _view;

    private OverlaySettings Now => machine.PowerSettings.Overlay;

    /// <summary>After the start, and after a setting changed.</summary>
    public async void Apply()
    {
        Show();
        if (_running || Now.Level == 0) return;
        _running = true;
        var frames = Frames();
        var wrong = "";
        while (Now.Level > 0)
        {
            var (level, next) = (Now.Level, Environment.TickCount64 + 500);
            try { _values = await Task.Run(() => machine.ReadOverlay(level, _preview)); }
            catch (Exception e) { if (e.Message != wrong) Log.Add($"Overlay: {wrong = e.Message}"); }
            Show();
            // Evenly, however long the reading took
            await Task.Delay((int)Math.Clamp(next - Environment.TickCount64, 50, 500));
        }
        await frames;
        await Task.Run(machine.StopOverlay);
        _running = false;
        // It can be turned on again while it was stopping.
        if (Now.Level > 0) Apply(); else Show();
    }

    /// <summary>Frames are read much more often than the rest, for a line that moves smoothly.</summary>
    private async Task Frames()
    {
        for (var turn = 0; Now.Level > 0; turn++)
        {
            await Task.Delay(Now.Level == 1 ? 250 : 50);
            if (!IsVisible) { await Task.Delay(200); continue; }
            var now = await Task.Run(machine.ReadFrames);
            _values = _values with { Frames = now };
            _view!.Times.Update(now?.At ?? []);
            if (Now.Level == 1 || turn % 5 == 0) _view.Update(_values, Now);
        }
    }

    private void Show()
    {
        var s = Now;
        if (s.Level == 0 || !(_values.InGame || !s.OnlyInGames || _preview)) { _window?.Hide(); return; }
        if (_window is null)
        {
            _view = new();
            _window = new Window
            {
                Title = "Atlas Control overlay", WindowDecorations = WindowDecorations.None, ShowInTaskbar = false, Topmost = true, ShowActivated = false, Focusable = false, CanResize = false, SizeToContent = SizeToContent.WidthAndHeight,
                Background = Brushes.Transparent, TransparencyLevelHint = [WindowTransparencyLevel.Transparent], WindowStartupLocation = WindowStartupLocation.Manual, Content = _view
            };
            if (OperatingSystem.IsWindows()) _window.Opened += (_, _) => { if (_window.TryGetPlatformHandle()?.Handle is { } h) Native.LetThrough(h); };
        }
        _view!.Update(_values, s);
        if (!_window.IsVisible) { _window.Show(); _onTop = 0; }
        _window.UpdateLayout();
        if (_window.Screens.Primary is not { } screen) return;
        var (w, h) = ((int)(_view.DesiredSize.Width * screen.Scaling), (int)(_view.DesiredSize.Height * screen.Scaling));
        var edge = (int)((s.Level == 2 ? 4 : 12) * screen.Scaling);
        var b = screen.Bounds;
        // Beside the panel, not on it
        if (_preview) b = b.WithWidth(b.Width - (int)(PanelView.PanelWidth * screen.Scaling));
        var at = new PixelPoint(s.Place is OverlayPlace.TopLeft or OverlayPlace.BottomLeft ? b.X + edge : Math.Max(b.X, b.Right - w - edge), s.Place is OverlayPlace.TopLeft or OverlayPlace.TopRight ? b.Y + edge : b.Bottom - h - edge);
        if (_window.Position != at) _window.Position = at;
        // Games can put themselves on top. Not every time, because Windows has work with it.
        if (Environment.TickCount64 - _onTop < 2000) return;
        _onTop = Environment.TickCount64;
        if ((!_panelOpen || _preview) && OperatingSystem.IsWindows() && _window.TryGetPlatformHandle()?.Handle is { } me) Native.SetWindowPos(me, -1, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);
    }
}
