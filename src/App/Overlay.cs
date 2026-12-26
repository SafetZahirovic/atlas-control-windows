using AtlasControl.Core;
using AtlasControl.Windows;
using Avalonia.Controls;

namespace AtlasControl;

/// <summary>The window with the overlay. While it is off, nothing runs.</summary>
internal sealed class Overlay(IMachine machine, Func<Screens?> screens)
{
    private OverlayWindow? _window;
    private OverlayView? _view;
    private long _asked;
    private bool _running, _preview, _panelOpen;
    private OverlayValues _values = new();
    private long _onTop;

    /// <summary>Also on the desktop, while its tab is open. Else nobody sees what they choose.</summary>
    public bool Preview { get => _preview; set { _preview = value; _onTop = 0; Show(); } }
    /// <summary>Then the overlay stays below the panel, except for a preview.</summary>
    public bool PanelOpen { get => _panelOpen; set { _panelOpen = value; _onTop = 0; Show(); } }
    public bool IsVisible => _window is { IsShown: true };
    public List<long>? Drawn { get => _window?.Drawn; set { if (_window is not null) _window.Drawn = value; } }
    public OverlayView? View => _view;

    private OverlaySettings Now => machine.PowerSettings.Overlay;
    /// <summary>The game in front, or the last one while the panel is over it.</summary>
    public string? Game => _values.Game ?? (_panelOpen ? machine.Game?.Name : null);
    private int Level => Now.LevelFor(Game);

    /// <summary>After the start, and after a setting changed.</summary>
    public async void Apply()
    {
        Show();
        if (_running || !Now.Needed) return;
        _running = true;
        var frames = Frames();
        var wrong = "";
        while (Now.Needed)
        {
            var (level, next) = (Level, Environment.TickCount64 + 500);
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
        if (Now.Needed) Apply(); else Show();
    }

    /// <summary>Frames are read much more often than the rest, for a line that moves smoothly.</summary>
    private async Task Frames()
    {
        for (var turn = 0; Now.Needed; turn++)
        {
            await Task.Delay(Level == 1 ? 250 : 50);
            if (!IsVisible) { await Task.Delay(200); continue; }
            var now = await Task.Run(machine.ReadFrames);
            _values = _values with { Frames = now };
            _window?.Frames(now?.At ?? []);
            if (Level == 1 || turn % 5 == 0) Show();
        }
    }

    private void Show()
    {
        var s = Now;
        if (Level != s.Level) { s = s.Copy(); s.Level = Level; }
        if (s.Level == 0 || !(_values.InGame || !s.OnlyInGames || _preview) || !OperatingSystem.IsWindows() || screens()?.Primary is not { } screen) { _window?.Hide(); return; }
        _window ??= new();
        _window.Rate = s.Smooth;
        (_view ??= new()).Update(_values, s);
        var edge = (int)((s.Level == 2 ? 4 : 12) * screen.Scaling);
        var b = screen.Bounds;
        // Beside the panel, not on it
        if (_preview) b = b.WithWidth(b.Width - (int)(PanelView.PanelWidth * screen.Scaling));
        // On a screen with large letters, the line can be wider than the screen.
        var picture = OverlayPicture.Of(_view, screen.Scaling, b.Width - 2 * edge);
        var top = Environment.TickCount64 - _onTop >= 2000;
        if (!_window.IsShown) top = true;
        if (Environment.TickCount64 - _asked > 2000) { _asked = Environment.TickCount64; _window.ScreenHz = machine.Screen()?.Hz ?? 60; }
        _window.Show(picture, s.Place is OverlayPlace.TopLeft or OverlayPlace.BottomLeft ? b.X + edge : Math.Max(b.X, b.Right - picture.Width - edge), s.Place is OverlayPlace.TopLeft or OverlayPlace.TopRight ? b.Y + edge : b.Bottom - picture.Height - edge);
        // Games can put themselves on top. Not every time, because Windows has work with it.
        if (!top || _panelOpen && !_preview) return;
        _onTop = Environment.TickCount64;
        _window.ToTop();
    }
}
