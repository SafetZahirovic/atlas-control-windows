using System.Runtime.InteropServices;
using AtlasControl.Core;
using AtlasControl.Windows;
using Avalonia.Threading;

namespace AtlasControl;

/// <summary>Keeps the Atlas awake while a game downloads, with a progress splash, a dark screen, and a clean way out.</summary>
internal sealed class DownloadModeService : IDisposable
{
    private readonly IMachine _machine;
    private readonly System.Threading.Timer _timer;
    private readonly System.Threading.Timer _input;
    private readonly Lock _gate = new();
    private readonly PressCounter _presses = new(PressWindow, PressGap);
    private readonly HashSet<string> _dismissedItems = [];
    private IntPtr _request;
    private bool _system, _execution, _away, _display, _low, _guard, _dark, _splash, _completing, _disposed, _loggedRequestError;
    private bool _hasDownload, _wasActive, _engaged;
    private List<DownloadItem> _lastItems = [];
    private int _splashVersion, _completeVersion;
    private uint _lastIdle;
    private bool _idlePending;
    private long _idleResetAt, _lastPoll = Environment.TickCount64, _resumeAt = Environment.TickCount64, _activeSince = Environment.TickCount64;

    internal static TimeSpan SplashTime { get; set; } = TimeSpan.FromSeconds(5);
    internal static TimeSpan CompleteTime { get; set; } = TimeSpan.FromSeconds(3);
    internal static TimeSpan TickTime { get; set; } = TimeSpan.FromSeconds(1);
    internal static TimeSpan PressWindow { get; set; } = TimeSpan.FromSeconds(3);
    internal static TimeSpan PressGap { get; set; } = TimeSpan.FromSeconds(1.2);
    internal static DownloadModeService? Current { get; private set; }

    public DownloadModeService(IMachine machine)
    {
        _machine = machine;
        Current = this;
        _timer = new System.Threading.Timer(_ => Tick(), null, Timeout.Infinite, Timeout.Infinite);
        _input = new System.Threading.Timer(_ => PollInput(), null, Timeout.Infinite, Timeout.Infinite);
        InputWatch.ButtonPressed += OnButtonPressed;
    }

    public void Start()
    {
        _timer.Change(200, (int)TickTime.TotalMilliseconds);
        _input.Change(100, 100);
    }

    /// <summary>True while the screen is dark or showing the progress splash; controller buttons can wake it.</summary>
    public event Action<bool>? DarkChanged;

    /// <summary>True while Download Mode is guarding this download or showing its overlay.</summary>
    public bool Engaged => _engaged;

    public void DisplayState(int state)
    {
        if (!OperatingSystem.IsWindows() || _disposed) return;
        ThreadPool.QueueUserWorkItem(_ => HandleDisplay(state));
    }

    /// <summary>Leaves Download Mode for the current download, from the Atlas panel too.</summary>
    public void LeaveNow()
    {
        if (_disposed) return;
        _ = Task.Run(() =>
        {
            if (_completing) FinishCompletion("button");
            else if (_dark || _splash || RequestsActive || _low || _guard) ExitDownloadMode();
        });
    }

    internal void Tick()
    {
        if (_disposed) return;
        var uptime = Environment.TickCount64;
        if (uptime - _lastPoll > 3000) _resumeAt = uptime;
        var enabled = _machine.PowerSettings.DownloadModeEnabled;
        if (OperatingSystem.IsWindows())
        {
            if (enabled) SteamWatch.StartBackground();
            else SteamWatch.StopBackground();
        }
        if (!enabled && !RequestsActive && !_low && !_dark && !_splash && !_completing)
        {
            _hasDownload = false;
            _engaged = false;
            return;
        }

        List<DownloadItem> items;
        try { items = DownloadMonitor.Snapshot(); }
        catch (Exception e) { Log.Add($"Download mode: {e.Message}"); return; }

        bool active;
        List<DownloadItem> guarded;
        lock (_gate)
        {
            if (_disposed) return;
            if (!enabled) _dismissedItems.Clear();
            if (items.Count == 0) _dismissedItems.Clear();
            else
            {
                var keys = items.Select(x => x.Key).ToHashSet();
                _dismissedItems.RemoveWhere(k => !keys.Contains(k));
            }
            guarded = items.Where(x => !_dismissedItems.Contains(x.Key)).ToList();
            active = enabled && guarded.Count > 0;
            if (active) _lastItems = guarded;
        }

        if (_completing)
        {
            if (!active) return;
            FinishCompletion("new download");
        }

        if (active)
        {
            _hasDownload = true;
            if (!_wasActive) _activeSince = uptime;
            _wasActive = true;
            _engaged = true;
            var showSplash = false;
            var toDark = false;
            lock (_gate)
            {
                if (_disposed) return;
                EnsureGuardLocked();
                if (!RequestsActive) EnsureRequestsLocked();
                if (_splash) showSplash = true;
                else if (!_dark && ScreenTimeoutReached()) toDark = true;
            }
            if (showSplash)
            {
                var glance = CaptureGlance(guarded);
                DownloadSplash.Update(guarded, glance);
            }
            else if (toDark)
            {
                Log.Add("Download mode: screen timeout reached");
                StartDark();
            }
            return;
        }

        _hasDownload = false;
        var wasActive = _wasActive;
        _wasActive = false;
        if (_completing) return;

        if (wasActive && items.Count == 0 && (_dark || _splash))
        {
            StartComplete(_lastItems);
            return;
        }

        if (wasActive || RequestsActive || _low || _dark || _splash || _guard || PersistedGuard) EndDownloadMode();
    }

    private void PollInput()
    {
        if (_disposed) return;
        var now = Environment.TickCount64;
        if (now - _lastPoll > 3000)
        {
            _resumeAt = now;
            _idlePending = false;
            _lastIdle = InputWatch.IdleMilliseconds();
            _lastPoll = now;
            return;
        }
        _lastPoll = now;
        var idle = InputWatch.IdleMilliseconds();
        if (idle + 500 < _lastIdle)
        {
            _idlePending = true;
            _idleResetAt = Environment.TickCount64;
        }
        _lastIdle = idle;
        if (!_idlePending || Environment.TickCount64 - _idleResetAt < 120) return;
        _idlePending = false;
        if (_disposed) return;
        // Ordinary keyboard, mouse, touch and controller input is reported separately.
        // A reset with no such report is the power button, which the guard set to do nothing.
        // Input-driven shell transitions (Game Bar, Steam, Xbox app) can reset Windows' idle counter
        // a moment after the last real button press. Only a quiet period counts as the power button.
        if (InputWatch.RecentRaw(2500))
        {
            if (_dark && !_splash && !_completing) WakeDisplay();
            return;
        }
        if (!_hasDownload && !_completing) return;
        if (!_completing && !_machine.PowerSettings.DownloadModeEnabled) return;
        if (_dark)
        {
            if (_completing || _splash) OnButtonPressed();
            else WakeDisplay();
        }
        else if (_hasDownload)
        {
            Log.Add("Download mode: power button pressed");
            StartDark();
        }
    }

    private void OnButtonPressed()
    {
        var exit = false;
        var wake = false;
        var complete = false;
        var presses = 0;
        var now = Environment.TickCount64;
        lock (_gate)
        {
            if (_disposed) return;
            if (_completing) complete = true;
            else if (_dark)
            {
                if (_splash)
                {
                    presses = _presses.Add(now);
                    if (presses >= 4) exit = true;
                }
                else wake = true;
            }
            else return;
        }
        if (complete) FinishCompletion("button");
        else if (exit)
        {
            DownloadSplash.SetPresses(4);
            ExitDownloadMode();
        }
        else if (wake) WakeDisplay();
        else if (presses > 0) DownloadSplash.SetPresses(presses);
    }

    private void ExitDownloadMode()
    {
        lock (_gate)
        {
            if (_disposed) return;
            IEnumerable<DownloadItem> current;
            try { current = DownloadMonitor.Snapshot(); }
            catch (Exception) { current = _lastItems; }
            foreach (var item in current.Count() > 0 ? current : _lastItems) _dismissedItems.Add(item.Key);
            _splash = false;
            _splashVersion++;
            _dark = false;
            _completing = false;
            _completeVersion++;
            _presses.Reset();
            _hasDownload = false;
            _wasActive = false;
            _engaged = false;
            if (_low)
            {
                _low = false;
                var wrong = _machine.SetDownloading(false);
                if (wrong is not null) Log.Add($"Download mode power off: {wrong}");
            }
            ReleaseGuardLocked();
            ClearRequestsLocked();
        }
        RestoreBrightness();
        DownloadSplash.Hide();
        Log.Add("Download mode left after four presses");
        DarkChanged?.Invoke(false);
        Dispatcher.UIThread.Post(() => Toast.Show("Left Download mode", "Your download continues in the background"));
    }

    private void EndDownloadMode()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _splash = false;
            _splashVersion++;
            _dark = false;
            _completing = false;
            _completeVersion++;
            _presses.Reset();
            _engaged = false;
            if (_low)
            {
                _low = false;
                var wrong = _machine.SetDownloading(false);
                if (wrong is not null) Log.Add($"Download mode power off: {wrong}");
            }
            ReleaseGuardLocked();
            ClearRequestsLocked();
        }
        RestoreBrightness();
        DownloadSplash.Hide();
        Log.Add("Download mode ended");
        DarkChanged?.Invoke(false);
    }

    private void StartComplete(List<DownloadItem> items)
    {
        int version;
        List<DownloadItem> completed;
        lock (_gate)
        {
            if (_disposed) return;
            _completing = true;
            _dark = true;
            _splash = false;
            _splashVersion++;
            _presses.Reset();
            version = ++_completeVersion;
            completed = items.Count > 0 ? [.. items] : _lastItems;
            if (_low)
            {
                _low = false;
                var wrong = _machine.SetDownloading(false);
                if (wrong is not null) Log.Add($"Download mode power off: {wrong}");
            }
        }
        RestoreBrightness();
        var glance = CaptureGlance(completed);
        DownloadSplash.ShowComplete(completed, glance, (int)Math.Ceiling(CompleteTime.TotalSeconds));
        Log.Add("Download mode: downloads complete");
        _ = RunComplete(version);
    }

    private async Task RunComplete(int version)
    {
        var seconds = Math.Max(1, (int)Math.Ceiling(CompleteTime.TotalSeconds));
        for (var left = seconds; left > 0; left--)
        {
            lock (_gate) if (_disposed || !_completing || version != _completeVersion) return;
            DownloadSplash.CompleteCountdown(left);
            await Task.Delay(1000);
        }
        lock (_gate) if (_disposed || !_completing || version != _completeVersion) return;
        FinishCompletion("done");
    }

    private void FinishCompletion(string why)
    {
        lock (_gate)
        {
            if (_disposed || !_completing) return;
            _completing = false;
            _completeVersion++;
            _dark = false;
            _splash = false;
            _splashVersion++;
            _presses.Reset();
            _engaged = false;
            if (_low)
            {
                _low = false;
                var wrong = _machine.SetDownloading(false);
                if (wrong is not null) Log.Add($"Download mode power off: {wrong}");
            }
            ReleaseGuardLocked();
            ClearRequestsLocked();
        }
        RestoreBrightness();
        DownloadSplash.Hide();
        Log.Add(why == "button" ? "Download mode: completion dismissed" : "Download mode ended");
        DarkChanged?.Invoke(false);
        if (why == "done") _ = SleepAfterDownloadAsync();
    }

    private async Task SleepAfterDownloadAsync()
    {
        await Task.Delay(500);
        if (_disposed || _hasDownload) return;
        try
        {
            Log.Add("Download mode: sleeping after download");
            var wrong = _machine.Leave(Leaving.Sleep);
            if (wrong is not null) Log.Add($"Download mode sleep: {wrong}");
        }
        catch (Exception e) { Log.Add($"Download mode sleep: {e.Message}"); }
    }

    private void HandleDisplay(int state)
    {
        if (state == 0)
        {
            // Windows can announce display-off while controller-only use looks idle to it.
            if (!_hasDownload || _dark) return;
            if (!ScreenTimeoutReached())
            {
                Log.Add("Download mode: display state 0 before timeout, ignored");
                return;
            }
            Log.Add("Download mode: screen timeout reached");
            StartDark();
            return;
        }
        if (state == 2) return;
        if (_dark && !_splash && !_completing) WakeDisplay();
    }

    private void StartDark()
    {
        if (_disposed || !OperatingSystem.IsWindows()) return;
        List<DownloadItem> items;
        int version;
        string? wrong = null;
        lock (_gate)
        {
            if (_disposed || _dark || !_machine.PowerSettings.DownloadModeEnabled) return;
            try { items = DownloadMonitor.Snapshot().Where(x => !_dismissedItems.Contains(x.Key)).ToList(); }
            catch (Exception) { return; }
            if (items.Count == 0) return;
            _lastItems = items;
            _dark = true;
            _splash = true;
            _presses.Reset();
            version = ++_splashVersion;
            EnsureGuardLocked();
            EnsureRequestsLocked();
            if (!_low)
            {
                _low = true;
                wrong = _machine.SetDownloading(true);
            }
        }
        if (wrong is not null) Log.Add($"Download mode power on: {wrong}");
        var glance = CaptureGlance(items);
        DownloadSplash.Show(items, glance);
        Log.Add("Download mode: showing download progress");
        DarkChanged?.Invoke(true);
        _ = RunSplash(version);
    }

    private async Task RunSplash(int version)
    {
        var seconds = Math.Max(1, (int)Math.Ceiling(SplashTime.TotalSeconds));
        for (var left = seconds; left > 0; left--)
        {
            lock (_gate) if (_disposed || version != _splashVersion || !_splash) return;
            DownloadSplash.Countdown(left, seconds);
            try
            {
                List<DownloadItem> items;
                lock (_gate) items = DownloadMonitor.Snapshot().Where(x => !_dismissedItems.Contains(x.Key)).ToList();
                if (items.Count > 0) DownloadSplash.Update(items, CaptureGlance(items));
            }
            catch (Exception e) { Log.Add($"Download mode: {e.Message}"); }
            await Task.Delay(1000);
        }
        lock (_gate)
        {
            if (_disposed || version != _splashVersion || !_splash) return;
            _splash = false;
        }
        DownloadSplash.Countdown(0, seconds);
        Darken();
        DownloadSplash.Dark();
        Log.Add("Download mode: screen dark, still downloading");
    }

    /// <summary>Guide, A, the controller and other input wake the dark screen with the progress splash.</summary>
    public bool WakeDisplay()
    {
        List<DownloadItem> items;
        int version;
        lock (_gate)
        {
            if (_disposed || !_dark || _splash || _completing) return false;
            try { items = DownloadMonitor.Snapshot().Where(x => !_dismissedItems.Contains(x.Key)).ToList(); } catch { return false; }
            if (items.Count == 0) return false;
            _lastItems = items;
            _splash = true;
            _presses.Reset();
            version = ++_splashVersion;
        }
        RestoreBrightness();
        var glance = CaptureGlance(items);
        DownloadSplash.Show(items, glance);
        Log.Add("Download mode: showing download progress");
        _ = RunSplash(version);
        return true;
    }

    private GlanceSnapshot CaptureGlance(IReadOnlyList<DownloadItem> items)
    {
        try { return SystemGlance.Capture(_machine, items.FirstOrDefault()); }
        catch (Exception e) { Log.Add($"Download mode glance: {e.Message}"); return GlanceSnapshot.Empty; }
    }

    private void Darken()
    {
        try
        {
            if (_machine.PowerSettings.DownloadBrightnessBefore is null)
            {
                var original = _machine.ReadScreen().Brightness;
                if (original is > 0)
                {
                    _machine.PowerSettings.DownloadBrightnessBefore = original;
                    Settings.Save(_machine.PowerSettings);
                    var wrong = _machine.SetBrightness(0, allowOff: true);
                    if (wrong is not null)
                    {
                        Log.Add($"Download mode screen off: {wrong}");
                        _machine.SetBrightness(1);
                    }
                }
            }
        }
        catch (Exception e) { Log.Add($"Download mode screen: {e.Message}"); }
        try
        {
            if (_machine.PowerSettings.DownloadLightsBefore is null)
            {
                var original = LightSettings.Clean(_machine.PowerSettings.Lights);
                _machine.PowerSettings.DownloadLightsBefore = original;
                Settings.Save(_machine.PowerSettings);
                var off = LightSettings.Clean(original);
                off.Enabled = true;
                off.Effect = LightEffect.Off;
                off.Brightness = 0;
                off.LogoBrightness = 0;
                var wrong = _machine.SetLights(off);
                Log.Add($"Download mode lights off: {wrong ?? "done"}");
            }
        }
        catch (Exception e) { Log.Add($"Download mode lights: {e.Message}"); }
    }

    private void RestoreBrightness()
    {
        try
        {
            if (_machine.PowerSettings.DownloadBrightnessBefore is { } original)
            {
                _machine.SetBrightness(original);
                _machine.PowerSettings.DownloadBrightnessBefore = null;
                Settings.Save(_machine.PowerSettings);
            }
        }
        catch (Exception e) { Log.Add($"Download mode screen back: {e.Message}"); }
        try
        {
            if (_machine.PowerSettings.DownloadLightsBefore is { } saved)
            {
                var lights = LightSettings.Clean(saved);
                _machine.PowerSettings.DownloadLightsBefore = null;
                Settings.Save(_machine.PowerSettings);
                var wrong = _machine.SetLights(lights);
                if (wrong is not null) Log.Add($"Download mode lights back: {wrong}");
            }
        }
        catch (Exception e) { Log.Add($"Download mode lights back: {e.Message}"); }
    }

    private bool ScreenTimeoutReached()
    {
        try
        {
            if (PowerPlans.Times is not { } times) return false;
            var status = new byte[12];
            var ac = GetSystemPowerStatus(status) && status[0] == 1;
            var seconds = ac ? times.Screen[0] : times.Screen[1];
            if (seconds is 0 or > 86400) return false;
            var now = Environment.TickCount64;
            // GetLastInputInfo does not see controller use, and starting a download must not darken at once.
            var raw = unchecked((uint)Math.Clamp(now - InputWatch.LastRaw, 0, uint.MaxValue));
            var idle = Math.Min(InputWatch.IdleMilliseconds(), raw);
            var awake = unchecked((uint)Math.Clamp(now - _resumeAt, 0, uint.MaxValue));
            var active = unchecked((uint)Math.Clamp(now - _activeSince, 0, uint.MaxValue));
            return Math.Min(Math.Min(idle, awake), active) >= seconds * 1000;
        }
        catch (Exception) { return false; }
    }

    private bool RequestsActive => _system || _execution || _away || _display;

    private void EnsureGuardLocked()
    {
        if (_guard) return;
        _guard = true;
        _engaged = true;
        var wrong = _machine.SetDownloadGuard(true);
        if (wrong is not null) Log.Add($"Download mode guard: {wrong}");
    }

    private bool PersistedGuard => _machine.PowerSettings.DownloadSleepBefore is not null || _machine.PowerSettings.DownloadButtonBefore is not null;

    private void ReleaseGuardLocked()
    {
        if (!_guard && !PersistedGuard) return;
        _guard = false;
        var wrong = _machine.SetDownloadGuard(false);
        if (wrong is not null) Log.Add($"Download mode guard off: {wrong}");
    }

    private void EnsureRequestsLocked()
    {
        if (RequestsActive) return;
        if (_request == IntPtr.Zero) _request = CreateRequest();
        if (_request != IntPtr.Zero)
        {
            var system = PowerSetRequest(_request, PowerRequestType.SystemRequired);
            var execution = PowerSetRequest(_request, PowerRequestType.ExecutionRequired);
            var away = PowerSetRequest(_request, PowerRequestType.AwayModeRequired);
            var display = PowerSetRequest(_request, PowerRequestType.DisplayRequired);
            _system = system;
            _execution = execution;
            _away = away;
            _display = display;
            if (RequestsActive)
            {
                Log.Add($"Download mode: keeping the device awake (system {system}, execution {execution}, away {away}, display {display})");
                return;
            }
        }
        if (!_loggedRequestError)
        {
            _loggedRequestError = true;
            Log.Add($"Download mode: Windows did not keep the device awake ({Marshal.GetLastWin32Error()})");
        }
    }

    private void ClearRequestsLocked()
    {
        if (!RequestsActive || _request == IntPtr.Zero) return;
        if (_display) PowerClearRequest(_request, PowerRequestType.DisplayRequired);
        if (_away) PowerClearRequest(_request, PowerRequestType.AwayModeRequired);
        if (_execution) PowerClearRequest(_request, PowerRequestType.ExecutionRequired);
        if (_system) PowerClearRequest(_request, PowerRequestType.SystemRequired);
        _system = _execution = _away = _display = false;
        Log.Add("Download mode: normal sleep is allowed again");
    }

    private static IntPtr CreateRequest()
    {
        var text = Marshal.StringToHGlobalUni("Atlas Control is downloading a game");
        try
        {
            var context = new ReasonContext { Version = 0, Flags = PowerRequestContextSimpleString, SimpleReasonString = text };
            return PowerCreateRequest(ref context);
        }
        finally { Marshal.FreeHGlobal(text); }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _splashVersion++;
            _completeVersion++;
            _completing = false;
            _dark = false;
            _splash = false;
            _engaged = false;
            if (_low)
            {
                _low = false;
                _machine.SetDownloading(false);
            }
            ReleaseGuardLocked();
            ClearRequestsLocked();
            if (_request != IntPtr.Zero) { CloseHandle(_request); _request = IntPtr.Zero; }
        }
        InputWatch.ButtonPressed -= OnButtonPressed;
        if (ReferenceEquals(Current, this)) Current = null;
        SteamWatch.StopBackground();
        _timer.Dispose();
        _input.Dispose();
        RestoreBrightness();
        DownloadSplash.Hide();
    }

    private const uint PowerRequestContextSimpleString = 1;
    private enum PowerRequestType { DisplayRequired, SystemRequired, AwayModeRequired, ExecutionRequired }

    [StructLayout(LayoutKind.Explicit, CharSet = CharSet.Unicode)]
    private struct ReasonContext
    {
        [FieldOffset(0)] public uint Version;
        [FieldOffset(4)] public uint Flags;
        [FieldOffset(8)] public IntPtr SimpleReasonString;
    }

    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr PowerCreateRequest(ref ReasonContext context);
    [DllImport("kernel32", SetLastError = true)] private static extern bool PowerSetRequest(IntPtr request, PowerRequestType type);
    [DllImport("kernel32", SetLastError = true)] private static extern bool PowerClearRequest(IntPtr request, PowerRequestType type);
    [DllImport("kernel32", SetLastError = true)] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32", SetLastError = true)] private static extern bool GetSystemPowerStatus([Out] byte[] status);
}

/// <summary>Four deliberate presses on the splash screen, without counting slow accidental ones.</summary>
internal sealed class PressCounter(TimeSpan window, TimeSpan gap)
{
    private readonly long _windowMs = (long)window.TotalMilliseconds, _gapMs = (long)gap.TotalMilliseconds;
    private long _first, _last;
    private int _count;

    internal int Count => _count;

    internal int Add(long nowMs)
    {
        if (_count == 0 || nowMs - _first > _windowMs || nowMs - _last > _gapMs)
        {
            _count = 1;
            _first = nowMs;
        }
        else _count++;
        _last = nowMs;
        return _count;
    }

    internal void Reset()
    {
        _count = 0;
        _first = _last = 0;
    }
}
