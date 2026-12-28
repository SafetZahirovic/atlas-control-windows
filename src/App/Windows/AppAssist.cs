namespace AtlasControl.Windows;

/// <summary>Temporary desktop controls for a handoff. Stop when another app takes focus.</summary>
internal sealed class AppAssist(AppTarget target, nint discordWindow = 0)
{
    private readonly long _deadline = Environment.TickCount64 + 30000;
    private nint _window;
    private bool _matched, _active;
    public bool Discord => target == AppTarget.Discord;
    public bool Finished { get; private set; }

    public bool Active()
    {
        var front = Native.GetForegroundWindow();
        if (front == 0) { _window = 0; return false; }
        if (front != _window)
        {
            _window = front;
            _active = Visit(Native.ProcessName(front), front);
        }
        if (!_matched && Environment.TickCount64 > _deadline) Finished = true;
        return _active && !Finished;
    }

    internal bool Visit(string name, nint window = 0)
    {
        if (Finished || name is "TextInputHost" or "TabTip") return false;
        var matches = target switch
        {
            AppTarget.Steam => name.Equals("steam", StringComparison.OrdinalIgnoreCase) || name.Equals("steamwebhelper", StringComparison.OrdinalIgnoreCase),
            AppTarget.Discord => window != 0 && window == discordWindow && name.Equals("Vesktop", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
        if (matches) _matched = true;
        else if (_matched) Finished = true;
        return matches;
    }
}
