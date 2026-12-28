using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using AtlasControl.Core;
using Microsoft.Win32;

namespace AtlasControl.Windows;

internal sealed partial class WindowsMachine : IMachine
{
    private long _idle, _total;
    private readonly PowerController _power = new();
    private readonly ChipPower _chip = new();
    private readonly PowerKeeper _keeper;
    private Timer? _keeping, _blowing, _keys;
    private readonly FanService _fans = new();

    public PowerSettings PowerSettings { get; } = Settings.Load();

    public WindowsMachine() => _keeper = new(_power, PowerSettings, () => Settings.Save(PowerSettings), Log.Add);

    public void KeepPower()
    {
        if (NotAllowed is not null) return;
        if (PowerSettings.DownloadSleepBefore is not null || PowerSettings.DownloadButtonBefore is not null) SetDownloadGuard(false);
        if (PowerSettings.DownloadBrightnessBefore is { } bright)
        {
            ScreenSettings.SetBrightness(bright);
            PowerSettings.DownloadBrightnessBefore = null;
            Settings.Save(PowerSettings);
        }
        if (PowerSettings.DownloadLightsBefore is { } savedLights)
        {
            PowerSettings.Lights = LightSettings.Clean(savedLights);
            PowerSettings.DownloadLightsBefore = null;
            Settings.Save(PowerSettings);
            Windows.Lights.Set(PowerSettings.Lights);
        }
        // Each check starts the next one, so they never pile up.
        _keeping = new Timer(_ =>
        {
            try { _keeper.Check(DateTime.UtcNow); } catch (Exception e) { Log.Add($"Power mode: {e.Message}"); }
            _keeping?.Change(3000, Timeout.Infinite);
        }, null, 0, Timeout.Infinite);
        _fans.Recover();
        if (PowerSettings.FpsLimit > 0) System.Threading.Tasks.Task.Run(() => SetFpsLimit(PowerSettings.FpsLimit));
        // The controller forgets it, for example when it loses its power.
        var last = DateTime.UtcNow;
        bool first = true, backFirst = true;
        _keys = new Timer(_ =>
        {
            var now = DateTime.UtcNow;
            var woke = now - last > TimeSpan.FromSeconds(30);
            last = now;
            // Until it worked once, because the controller can come later than the app.
            if (PowerSettings.Shortcuts && (first || woke)) first = Windows.BackKeys.Set(BackKeyMode.Shortcuts) is not null;
            // Mapped M1 and M2 need the controller's mapping mode, not System Hotkeys.
            if (!PowerSettings.Shortcuts && (backFirst || woke) && PowerSettings.Pad.Keys.Any(f => f is PadField.M1 or PadField.M2))
                backFirst = Windows.BackKeys.Set(BackKeyMode.Buttons) is not null;
            // Twice, because the controller can still be starting. Not forever, if it never works.
            if (woke) { (_lightTurns, _lightTries) = (2, 0); (_padTurns, _padTries) = (2, 0); }
            if (_padTurns > 0 && PowerSettings.Pad.Count > 0 && _padTries++ < 12) lock (_padLock) if (PadSetup.Set(PowerSettings.Pad, []) is null) { _padSet = PowerSettings.Pad; _padTurns--; }
            if (_lightTurns > 0 && PowerSettings.Lights.Enabled && _lightTries++ < 12 && Windows.Lights.Set(PowerSettings.Lights) is null) _lightTurns--;
            if (Follows && NotAllowed is null) _ambilight.Start();
            KeepLimit();
            KeepPicture();
            _keys?.Change(5000, Timeout.Infinite);
        }, null, 0, Timeout.Infinite);
        _blowing = new Timer(_ =>
        {
            try { _fans.Tell(_fansFree ? null : FanCurve.Points(PowerSettings.Fans, PowerSettings.FanPoints, PowerSettings.Active)); } catch (Exception e) { Log.Add($"Fans: {e.Message}"); }
            _blowing?.Change(1000, Timeout.Infinite);
        }, null, 0, Timeout.Infinite);
    }

    private GamePause? _games;
    private GamePause Pausing => _games ??= new(PowerSettings);
    public GameBehind? Game => Pausing.Behind;
    public void LookAtGame(nint window)
    {
        Pausing.Look(window);
        if (Game is { } g && Games.Protected(g) && Rtss.StaysOut(g.Name) == false) Log.Add($"RTSS stays out of {g.Name}: {Rtss.StayOut(g.Name, true) ?? "done"}");
    }

    private volatile int _tell, _free;

    /// <summary>To call every 5 seconds.</summary>
    private void KeepLimit()
    {
        try
        {
            if (_tell > 0) { _tell--; Rtss.Tell(); }
            if (PowerSettings.FpsLimit > 0 || !PowerSettings.LimiterIsOurs || _tell > 0) return;
            // Not every time, because it looks through the programs.
            if (_free++ % 6 != 0 || !Rtss.CloseIfFree()) return;
            PowerSettings.LimiterIsOurs = false;
            Settings.Save(PowerSettings);
            Log.Add("RTSS closed");
        }
        catch (Exception e) { Log.Add($"RTSS: {e.Message}"); }
    }

    public LimiterState Limiter => Rtss.State;

    public string? SetUpLimiter(bool on)
    {
        if (on) return Rtss.Ask(true);
        SetFpsLimit(0);
        // Without the setup this app could not close it any more.
        if (PowerSettings.LimiterIsOurs && !Rtss.CloseIfFree()) return "Close the game first";
        PowerSettings.LimiterIsOurs = false;
        Settings.Save(PowerSettings);
        return Rtss.Ask(false);
    }

    public string? SetFpsLimit(int fps)
    {
        // Two limits at once only make it uneven.
        if (fps > 0) ChangeGraphics((g, now, game) =>
            (now.All.GetValueOrDefault(GraphicsField.FrameLimit) == 0 ? null : g.Set(GraphicsField.FrameLimit, 0, null))
            ?? (game is null || (now.Own?.GetValueOrDefault(GraphicsField.FrameLimit) ?? 0) == 0 ? null : g.Set(GraphicsField.FrameLimit, 0, game)));
        var ours = PowerSettings.LimiterIsOurs;
        var wrong = Rtss.Set(fps, ref ours);
        Log.Add($"FPS limit {(fps == 0 ? "off" : fps)}: {wrong ?? "done"}");
        PowerSettings.LimiterIsOurs = ours;
        _tell = wrong is null ? FpsLimit.TellAgain : 0;
        _free = 0;
        if (wrong is null) PowerSettings.FpsLimit = fps;
        Settings.Save(PowerSettings);
        return wrong;
    }

    public bool? LimiterStaysOut => Game is { } g ? Rtss.StaysOut(g.Name) : null;
    public string? SetLimiterStaysOut(bool on)
    {
        if (Game is not { } g) return "there is no game";
        var wrong = Rtss.StayOut(g.Name, on);
        Log.Add($"RTSS {(on ? "stays out of" : "is for")} {g.Name}: {wrong ?? "done"}");
        return wrong;
    }

    public void PauseGame() => Pausing.Pause();
    public void GameGoesOn() => Pausing.GoOn();

    public void SaveOptionalApps() => Settings.Save(PowerSettings);

    public string? SetDownloading(bool on)
    {
        if (NotAllowed is { } not) return not;
        var wrong = _keeper.SetDownloading(on);
        Log.Add($"Download mode power {(on ? "on" : "off")}: {wrong ?? "done"}");
        return wrong;
    }

    public string? SetDownloadGuard(bool on)
    {
        if (on)
        {
            if (PowerSettings.DownloadSleepBefore is null && PowerPlans.Times is { } times) PowerSettings.DownloadSleepBefore = times.Sleep;
            if (PowerSettings.DownloadButtonBefore is null && PowerPlans.PowerButtonAction is { } firstButton) PowerSettings.DownloadButtonBefore = firstButton;
            Settings.Save(PowerSettings);
            string? wrong = null;
            if (PowerSettings.DownloadSleepBefore is { Length: 2 }) wrong ??= PowerPlans.SetTimes(false, [0, 0]);
            if (PowerSettings.DownloadButtonBefore is { Length: 2 }) wrong ??= PowerPlans.SetPowerButtonAction([0, 0]);
            var button = PowerSettings.DownloadButtonBefore is { Length: 2 } b ? $"{b[0]}/{b[1]} -> do nothing" : "unavailable";
            Log.Add($"Download mode guard on: sleep never, power button {button}: {wrong ?? "done"}");
            return wrong;
        }
        var sleep = PowerSettings.DownloadSleepBefore;
        var savedButton = PowerSettings.DownloadButtonBefore;
        if (sleep is null && savedButton is null) return null;
        PowerSettings.DownloadSleepBefore = null;
        PowerSettings.DownloadButtonBefore = null;
        Settings.Save(PowerSettings);
        string? back = null;
        if (sleep is { Length: 2 }) back ??= PowerPlans.SetTimes(false, sleep);
        if (savedButton is { Length: 2 }) back ??= PowerPlans.SetPowerButtonAction(savedButton);
        Log.Add($"Download mode guard off: {back ?? "done"}");
        return back;
    }

    public void SetPauseGames(bool on)
    {
        PowerSettings.PauseGames = on;
        ChangedPause();
    }

    public void SetLeftOut(string game, bool leftOut)
    {
        PowerSettings.LeftOut = [.. PowerSettings.LeftOut.Where(g => !g.Equals(game, StringComparison.OrdinalIgnoreCase)), .. leftOut ? [game] : Array.Empty<string>()];
        ChangedPause();
    }

    private void ChangedPause()
    {
        Settings.Save(PowerSettings);
        // A little later, so the game doesn't get the press that changed this.
        _ = Task.Delay(400).ContinueWith(_ => Pausing.Again());
    }

    public BackKeyMode? BackKeys() => NotAllowed is null ? Windows.BackKeys.Read() : null;

    public string? SetShortcuts(bool on)
    {
        if (NotAllowed is { } not) return not;
        if (on && !PowerSettings.Shortcuts) PowerSettings.StockKeys = Windows.BackKeys.Read();
        var wanted = on ? BackKeyMode.Shortcuts : PowerSettings.StockKeys is { } before and not BackKeyMode.Shortcuts ? before : BackKeyMode.Buttons;
        if (Windows.BackKeys.Set(wanted) is { } wrong) return wrong;
        PowerSettings.Shortcuts = on;
        Settings.Save(PowerSettings);
        return null;
    }

    public void SetShortcutKeys(Dictionary<string, int> own)
    {
        PowerSettings.ShortcutKeys = BackCombos.Clean(own);
        Settings.Save(PowerSettings);
    }

    private int _lightTurns = 2, _lightTries, _padTurns = 2, _padTries;
    private readonly Lock _padLock = new();
    // What this app set last, which can be something that is only being tried
    private Dictionary<PadField, int> _padSet = [];

    public Dictionary<PadField, int>? ReadPad()
    {
        if (NotAllowed is not null) return null;
        try { var p = PadSetup.Read(); return Enum.GetValues<PadField>().ToDictionary(f => f, f => PadPlan.Get(p, f)); }
        catch (Exception e) { Log.Add($"Controller settings: {e.Message}"); return null; }
    }

    public string? SetPad(Dictionary<PadField, int> values, bool keep)
    {
        if (NotAllowed is { } not) return not;
        lock (_padLock)
        {
            var to = PadPlan.Clean(values);
            var back = _padSet.Keys.Union(PowerSettings.Pad.Keys).Where(f => !to.ContainsKey(f)).ToList();
            if (PadSetup.Set(to, back) is { } wrong) return wrong;
            if (!PowerSettings.Shortcuts && to.Keys.Any(f => f is PadField.M1 or PadField.M2) && Windows.BackKeys.Set(BackKeyMode.Buttons) is { } modeWrong) return modeWrong;
            _padSet = to;
            // Already set, so nothing has to be done again after the start.
            _padTurns = 0;
            if (!keep) return null;
            PowerSettings.Pad = to;
            Settings.Save(PowerSettings);
            return null;
        }
    }

    public void TestVibration() => PadSetup.Shake();

    private OverlayReader? _overlay;
    public OverlayValues ReadOverlay(int level, bool preview)
    {
        _overlay ??= new(Power, Screen, levelFor: game => PowerSettings.Overlay.LevelFor(game));
        _overlay.AlwaysOn = !PowerSettings.Overlay.OnlyInGames;
        return _overlay.Read(level, preview);
    }
    public FrameValues? ReadFrames() => _overlay?.Frames();
    public void StopOverlay() => _overlay?.Dispose();

    public void SetOverlay(OverlaySettings overlay)
    {
        PowerSettings.Overlay = OverlaySettings.Clean(overlay);
        Settings.Save(PowerSettings);
    }

    public FrameRight FrameRight => FrameAccess.State;
    public string? SetFrameRight(bool on) => FrameAccess.Ask(on);

    public string? SetLights(LightSettings lights)
    {
        if (NotAllowed is { } not) return not;
        PowerSettings.Lights = LightSettings.Clean(lights);
        Settings.Save(PowerSettings);
        if (!Follows) _ambilight.Stop();
        var wrong = Windows.Lights.Set(PowerSettings.Lights);
        if (Follows) _ambilight.Start();
        return wrong;
    }

    private readonly Ambilight _ambilight = new();
    private bool Follows => PowerSettings.Lights is { Enabled: true, Effect: LightEffect.Screen };

    public AcerState Acer => Info.IsAtlas8 ? AcerSoftware.State : AcerState.NotInstalled;

    public string? SetAcer(bool on)
    {
        if (NotAllowed is { } not) return not;
        var (choice, steady, brief) = (PowerSettings.Active, PowerSettings.Steady, PowerSettings.Short);
        if (AcerSoftware.Ask(on) is { } wrong) return wrong;
        if (!on)
        {
            // Without PredatorSense, this app has to be there for the buttons.
            if (SetShortcuts(true) is { } keys) Log.Add($"M1 and M2 not ready yet: {keys}");
            StartsWithWindows = true;
        }
        // Acer's programs can change things while they stop or start.
        if (choice != PowerChoice.None) _keeper.Choose(choice, steady, brief);
        _fans.Afresh();
        (_lightTurns, _lightTries) = (2, 0);
        (_padTurns, _padTries) = (2, 0);
        return null;
    }

    public bool StartsWithWindows { get => StartWithWindows.IsOn; set => StartWithWindows.Set(value); }

    public bool? FanControl => NotAllowed is null ? FanService.IsInstalled : null;
    public bool FanControlIsOld => FanService.IsOld;
    public FanStatus? Fans => _fans.Status;

    /// <summary>While the service is changed, nothing may ask it for a speed.</summary>
    private volatile bool _fansFree;

    public string? SetFanControl(bool on)
    {
        if (NotAllowed is { } not) return not;
        // The service must be free to go
        _fansFree = true;
        _fans.Tell(null);
        string? wrong;
        try { wrong = FanService.Ask(on); } finally { _fansFree = false; }
        if (!on && wrong is null) PowerSettings.Fans = FanChoice.Automatic;
        Settings.Save(PowerSettings);
        return wrong;
    }

    public void SetFans(FanChoice choice, int[] own)
    {
        (PowerSettings.Fans, PowerSettings.FanPoints) = (choice, FanCurve.Clean(own));
        Settings.Save(PowerSettings);
        _fans.Afresh();
        Log.Add($"Fans chosen: {choice} {string.Join("/", FanCurve.Points(choice, own, PowerSettings.Active) ?? [])}");
    }

    public void ReleasePower()
    {
        if (PowerSettings.DownloadSleepBefore is not null || PowerSettings.DownloadButtonBefore is not null) SetDownloadGuard(false);
        if (PowerSettings.DownloadBrightnessBefore is { } bright)
        {
            ScreenSettings.SetBrightness(bright);
            PowerSettings.DownloadBrightnessBefore = null;
            Settings.Save(PowerSettings);
        }
        if (PowerSettings.DownloadLightsBefore is { } savedLights)
        {
            PowerSettings.Lights = LightSettings.Clean(savedLights);
            PowerSettings.DownloadLightsBefore = null;
            Settings.Save(PowerSettings);
            Windows.Lights.Set(PowerSettings.Lights);
        }
        _overlay?.Dispose();
        _keeping?.Dispose();
        _keeping = null;
        _keys?.Dispose();
        _keys = null;
        _blowing?.Dispose();
        _blowing = null;
        if (_coloured) Picture.SetLook(PictureLook.Standard);
        if (PowerSettings.FpsLimit > 0) SetFpsLimit(0);
        if (PowerSettings.LimiterIsOurs && Rtss.CloseIfFree()) PowerSettings.LimiterIsOurs = false;
        PowerSettings.Fans = FanChoice.Automatic;
        _fans.Tell(null);
        Settings.Save(PowerSettings);
        if (NotAllowed is null) _keeper.Release();
    }

    // Only on the model it is known for
    public PowerValues? Power() => Info.IsAtlas8 ? _power.Read() : null;

    private string? NotAllowed => !Info.IsAtlas8 ? "Not an Atlas 8" : !PowerCommand.IsKnownBios(Info.Bios) ? $"Not tested with BIOS {Info.Bios}" : null;
    public string? Choose(PowerChoice choice, int steady, int brief) => NotAllowed ?? _keeper.Choose(choice, steady, brief);
    public string? SetCharge(int percent) => NotAllowed ?? _power.SetCharge(percent);

    public MachineInfo Info { get; } = ReadInfo();

    private static MachineInfo ReadInfo()
    {
        using var bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        using var win = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        string Get(RegistryKey? k, string n) => k?.GetValue(n)?.ToString()?.Trim() ?? "";
        return new(Get(bios, "SystemManufacturer"), Get(bios, "SystemProductName"), Get(bios, "BIOSVersion"),
            $"{Get(win, "DisplayVersion")}, build {Get(win, "CurrentBuild")}.{Get(win, "UBR")}");
    }

    public LiveValues Live()
    {
        var mem = new Native.Memory { Length = (uint)Marshal.SizeOf<Native.Memory>() };
        Native.GlobalMemoryStatusEx(ref mem);
        double? cpu = null;
        if (Native.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            // Kernel time has idle time in it
            var total = kernel + user;
            if (_total != 0 && total > _total) cpu = Math.Clamp(100.0 * (1 - (double)(idle - _idle) / (total - _total)), 0, 100);
            (_idle, _total) = (idle, total);
        }
        int? percent = null;
        double? watts = null;
        var charging = false;
        if (Native.CallNtPowerInformation(5, 0, 0, out var b, (uint)Marshal.SizeOf<Native.Battery>()) == 0 && b.Present != 0 && b.Max > 0)
        {
            percent = (int)Math.Round(100.0 * b.Remaining / b.Max);
            charging = b.Charging != 0;
            if (b.Rate is not (0 or int.MinValue)) watts = Math.Abs(b.Rate / 1000.0);
        }
        const double gb = 1024.0 * 1024 * 1024;
        return new(percent, watts, charging, cpu, _chip.Watts(), (mem.Total - mem.Free) / gb, mem.Total / gb);
    }

    private readonly GraphicsDriver _driver = new();
    public DriverValues Driver => _driver.Values(PowerSettings.DriverBefore);
    public void LookForDriver() { if (Info.IsAtlas8) _driver.Look(); }
    public void OpenDriverPage() => Process.Start(new ProcessStartInfo(Drivers.Page.AbsoluteUri) { UseShellExecute = true })?.Dispose();

    public string? InstallDriver(bool noPoint)
    {
        var live = Live();
        if (Drivers.NotNow(Rtss.GameRuns() is { } game ? Games.Name(Path.GetFileName(game)) : null, live.Charging == true, live.BatteryPercent) is { } wait) return wait;
        var before = GraphicsDriver.Current();
        var wrong = _driver.Install(noPoint);
        if (GraphicsDriver.Current() is { } now && now != before) { PowerSettings.DriverBefore = before; Settings.Save(PowerSettings); }
        return wrong;
    }

    public ScreenValues ReadScreen()
    {
        VrrValues? vrr = null;
        if (NotAllowed is null)
            lock (_graphicsLock)
                try { vrr = ScreenSettings.Values(ScreenSettings.Vrr()); }
                catch (Exception e) { Log.Add($"VRR: {e.Message}"); }
        return new(ScreenSettings.Now(), ScreenSettings.All(), ScreenSettings.BuiltIn(), ScreenSettings.Brightness(), vrr);
    }

    public string? SetScreen(ScreenMode mode, bool keep)
    {
        var before = ScreenSettings.Now();
        var wrong = ScreenSettings.Set(mode, keep);
        Log.Add($"Screen: {before} -> {mode}{(keep ? "" : ", not kept yet")}: {wrong ?? "done"}");
        return wrong;
    }

    public string? SetBrightness(int percent, bool allowOff = false)
    {
        var wrong = ScreenSettings.SetBrightness(percent, allowOff);
        if (wrong is not null) Log.Add($"Brightness {percent} %: {wrong}");
        return wrong;
    }

    public string? SetVrr(bool on)
    {
        if (NotAllowed is { } not) return not;
        lock (_graphicsLock)
        {
            try
            {
                var before = ScreenSettings.Vrr();
                if (!on && ScreenSettings.Values(before) is { On: true }) { PowerSettings.VrrBefore = before; Settings.Save(PowerSettings); }
                var wrong = ScreenSettings.SetVrr(on, PowerSettings.VrrBefore);
                Log.Add($"VRR {(on ? "on" : "off")}: {wrong ?? "done"}, {ScreenSettings.Values(ScreenSettings.Vrr())}");
                return wrong;
            }
            catch (Exception e) { Log.Add($"VRR: {e.Message}"); return e.Message; }
        }
    }

    public ScreenInfo? Screen()
    {
        var mode = new Native.DevMode { Size = (ushort)Marshal.SizeOf<Native.DevMode>() };
        return Native.EnumDisplaySettingsW(null, -1, ref mode) ? new((int)mode.Width, (int)mode.Height, (int)mode.Hz, (int)(Native.GetDpiForSystem() * 100 / 96)) : null;
    }

    public List<ServiceRow> Services()
    {
        // 4 is only looking at the list
        var scm = Native.OpenSCManagerW(null, null, 4);
        if (scm == 0) throw new Win32Exception();
        var buffer = nint.Zero;
        try
        {
            uint resume = 0;
            Native.EnumServicesStatusExW(scm, 0, 0x30 | 0xC0, 3, 0, 0, out var needed, out _, ref resume, null);
            // Some room for services that start in between
            var size = needed + 16384;
            buffer = Marshal.AllocHGlobal((int)size);
            resume = 0;
            if (!Native.EnumServicesStatusExW(scm, 0, 0x30 | 0xC0, 3, buffer, size, out _, out var count, ref resume, null)) throw new Win32Exception();
            var one = Marshal.SizeOf<Native.ServiceStatus>();
            var found = Enumerable.Range(0, (int)count).Select(i => Marshal.PtrToStructure<Native.ServiceStatus>(buffer + i * one))
                // Templates of per-user services are never running themselves
                .Where(s => (s.Type & 0xC0) != 0x40)
                .Select(s => new RunningService(Marshal.PtrToStringUni(s.Name)!, Marshal.PtrToStringUni(s.Display)!, s.ProcessId, s.State == 4))
                .ToList();
            var memory = found.Where(s => s.ProcessId != 0).Select(s => s.ProcessId).Distinct().ToDictionary(p => p, MemoryMB);
            var off = ServiceSwitch.Off;
            return Core.Services.Rows(found, pid => memory.GetValueOrDefault(pid), ServiceSwitch.StartType, id => off.Contains(id, StringComparer.OrdinalIgnoreCase));
        }
        finally { Marshal.FreeHGlobal(buffer); Native.CloseServiceHandle(scm); }
    }

    private static double? MemoryMB(uint pid)
    {
        var h = Native.OpenProcess(0x1000, false, pid);
        if (h == 0) return null;
        try
        {
            var size = (uint)Marshal.SizeOf<Native.ProcessMemory>();
            return Native.GetProcessMemoryInfo(h, out var m, size) ? Math.Round(m.Private / 1048576.0, 1) : null;
        }
        finally { Native.CloseHandle(h); }
    }

    private readonly Lock _graphicsLock = new();

    public GraphicsValues? ReadGraphics()
    {
        lock (_graphicsLock)
        {
            try { using var g = new IntelGraphics(); return Graphics(g, Pausing.Program); }
            catch (Exception e) { Log.Add($"Graphics settings: {e.Message}"); return null; }
        }
    }

    /// <summary>The driver can't forget a game's own settings. So a game that should be like all games gets the same values, and is on a list.</summary>
    private GraphicsValues Graphics(IntelGraphics g, (int Id, string File)? game)
    {
        var name = game is { } x && x.File.Length <= 100 ? x.File : null;
        var v = g.Read(name, name is null ? null : Games.Name(name), name is null ? 0 : DrawsWith(game!.Value.Id));
        return name is not null && SameAsAll(name) ? v with { Own = null } : v;
    }

    private bool SameAsAll(string file) => PowerSettings.GraphicsLikeAll.Contains(file, StringComparer.OrdinalIgnoreCase);

    private static DrawsWith DrawsWith(int id)
    {
        try { using var p = Process.GetProcessById(id); return GraphicsRules.Draws(p.Modules.Cast<ProcessModule>().Select(m => m.ModuleName)); }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or ArgumentException) { return 0; }
    }

    private string? ChangeGraphics(Func<IntelGraphics, GraphicsValues, string?, string?> change)
    {
        if (NotAllowed is { } not) return not;
        lock (_graphicsLock)
        {
            try
            {
                using var g = new IntelGraphics();
                var now = Graphics(g, Pausing.Program);
                return change(g, now, now.Game is null ? null : Pausing.Program?.File);
            }
            catch (Exception e) { Log.Add($"Graphics settings: {e.Message}"); return e.Message; }
        }
    }

    public string? SetGraphics(GraphicsField field, int value) => ChangeGraphics((g, now, game) =>
    {
        if (!GraphicsRules.Allowed(field, value, now)) return "the driver doesn't offer this";
        var one = now.Own is not null && field != GraphicsField.Sharpness ? game : null;
        if (field == GraphicsField.FrameGeneration && one is null) return "this is only for one game";
        var wrong = g.Set(field, value, one);
        Log.Add($"Graphics: {field} {value} for {(one is null ? "all games" : Games.Name(one))}: {wrong ?? "done"}");
        if (wrong is null && one is null && field != GraphicsField.Sharpness)
            foreach (var same in PowerSettings.GraphicsLikeAll) wrong ??= g.Set(field, value, same);
        return wrong;
    });

    public string? SetOwnGraphics(bool on) => ChangeGraphics((g, now, game) =>
    {
        if (game is null) return "there is no game";
        string? wrong = null;
        foreach (var f in GraphicsRules.ForOneGame.Where(now.Has)) wrong ??= g.Set(f, now.All[f], game);
        Log.Add($"Graphics: own settings for {Games.Name(game)} {(on ? "on" : "off")}: {wrong ?? "done"}");
        if (wrong is not null) return wrong;
        PowerSettings.GraphicsLikeAll = [.. PowerSettings.GraphicsLikeAll.Where(x => !x.Equals(game, StringComparison.OrdinalIgnoreCase)), .. on ? Array.Empty<string>() : [game]];
        Settings.Save(PowerSettings);
        return null;
    });

    // ---- Windows ----------------------------------------------------------

    private static T? Try<T>(string what, Func<T> read) { try { return read(); } catch (Exception e) { Once($"{what}: {e.Message}"); return default; } }
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> Said = new();
    /// <summary>These are read every second, so the same trouble is only written down once.</summary>
    private static void Once(string text) { if (Said.TryAdd(text, true)) Log.Add(text); }
    private static string? Change(string what, Func<string?> change)
    {
        string? wrong;
        try { wrong = change(); } catch (Exception e) { wrong = e.Message; }
        Log.Add($"{what}: {wrong ?? "done"}");
        return wrong;
    }

    public WindowsValues ReadWindows()
    {
        var (wifi, bluetooth) = Try("Radios", Radios.Read);
        var sound = Try("Sound", Sound.Read);
        var hibernate = PowerPlans.Hibernate;
        // The value without the charger, because that is when it matters
        return new(wifi, bluetooth, bluetooth == true ? BluetoothThings().Count(t => t.Connected) : 0, sound.Volume, sound.Microphone, sound.Outputs ?? [], sound.Output, Try("HDR", () => Picture.Hdr),
            hibernate is null ? null : PowerPlans.HibernateReady ? WindowsRules.Minutes(hibernate[1]) : 0, PowerPlans.HibernateReady);
    }

    public string? SetRadios(bool? wifi, bool? bluetooth) => Change($"Wi-Fi {wifi?.ToString() ?? "same"}, Bluetooth {bluetooth?.ToString() ?? "same"}", () => Radios.Set(wifi, bluetooth));
    public List<BluetoothThing> BluetoothThings() => Try("Bluetooth devices", Radios.Paired) ?? [];
    public string? SetVolume(int percent) { try { Sound.SetVolume(percent); return null; } catch (Exception e) { return e.Message; } }
    public string? SetMicrophone(bool on) => Change($"Microphone {(on ? "on" : "off")}", () => { Sound.SetMicrophone(on); return null; });
    public string? SetOutput(string id) => Change("Sound output", () => { Sound.SetOutput(id); return null; });
    public string? SetHdr(bool on) => Change($"HDR {(on ? "on" : "off")}", () => Picture.SetHdr(on));
    public string? Leave(Leaving how) => Change($"{how}", () => PowerPlans.Leave(how));
    public string? SetService(string? id, bool on) => Change($"Service {id ?? "all"} {(on ? "on" : "off")}", () => ServiceSwitch.Ask(id, on));

    public string? SetHibernate(int minutes) => Change($"Hibernate after {minutes} minutes", () =>
    {
        if (PowerPlans.Hibernate is not { } before) return "it can't be read";
        if (minutes > 0 && !PowerPlans.HibernateReady && PowerPlans.AskHibernate(true) is { } wrong) return wrong;
        if (PowerSettings.HibernateBefore is null) { PowerSettings.HibernateBefore = before; Settings.Save(PowerSettings); }
        return PowerPlans.SetHibernate([(uint)minutes * 60, (uint)minutes * 60]);
    });

    public bool? CpuBoost => NotAllowed is null && PowerPlans.Boost is { } b ? b[0] != 0 || b[1] != 0 : null;

    public string? SetCpuBoost(bool on) => Change($"CPU boost {(on ? "on" : "off")}", () =>
    {
        if (NotAllowed is { } not) return not;
        if (PowerPlans.Boost is not { } before) return "it can't be read";
        if (!on)
        {
            // Written down before anything changes
            if (before[0] != 0 || before[1] != 0) { PowerSettings.BoostBefore = before; Settings.Save(PowerSettings); }
            return PowerPlans.SetBoost([0, 0]);
        }
        // 2 is what this device has from the factory.
        if (PowerPlans.SetBoost(PowerSettings.BoostBefore is { } b && b.Any(x => x != 0) ? b : [2, 2]) is { } wrong) return wrong;
        PowerSettings.BoostBefore = null;
        Settings.Save(PowerSettings);
        return null;
    });

    public string? SetPicture(PictureLook look) => Change($"Picture {look}", () =>
    {
        if (Picture.SetLook(look, Night) is { } wrong) return wrong;
        _coloured = true;
        PowerSettings.Picture = look;
        Settings.Save(PowerSettings);
        return null;
    });

    /// <summary>If this app changed the colours, and has to put them back.</summary>
    private volatile bool _coloured;
    private bool Night => NightRules.IsOn(PowerSettings.Night, DateTime.Now);
    private SystemSettings? _system;
    public ISystem More => _system ??= new(PowerSettings, Change, () => { _coloured = true; return ShowColours(); });

    public OptiScaler Opti { get; } = new(OptiPackage.Libraries, OptiPackage.Keep, OptiPackage.Running);
    public string? OptiStep { get; private set; }
    private int _adding;

    public string? AddOptiScaler(OptiGame game, string folder, string dll, OptiUpscaler upscaler, bool nightly)
    {
        if (Interlocked.Exchange(ref _adding, 1) == 1) return "It is still busy with another game";
        try
        {
            OptiStep = "Starting…";
            // Before the long download
            if (OptiPackage.Running(game.Folder)) return "Close the game first";
            var (package, version) = OptiPackage.Get(nightly, s => OptiStep = s);
            OptiStep = "Adding it to the game…";
            Opti.Add(game, folder, dll, upscaler, package, version);
            Log.Add($"OptiScaler {version} added as {dll}.dll with {upscaler}");
            if (nightly) OptiPackage.Tidy(version);
            return null;
        }
        catch (Exception e) when (e is OptiProblem or IOException or UnauthorizedAccessException) { return e.Message; }
        finally { OptiStep = null; Interlocked.Exchange(ref _adding, 0); }
    }

    public void SetDocked(PowerChoice choice)
    {
        PowerSettings.Docked = choice;
        Settings.Save(PowerSettings);
        Log.Add($"Power mode with a TV or monitor: {choice}");
    }

    /// <summary>Windows forgets the picture with a restart. Another screen gets its own colours back.</summary>
    private void KeepPicture()
    {
        if (!_coloured && PowerSettings.Picture == PictureLook.Standard && !Night) return;
        if (ShowColours() is { } wrong) Once($"Picture: {wrong}");
    }

    /// <summary>The preset is for the built-in screen, and the night light for every screen.</summary>
    private string? ShowColours()
    {
        var (look, night) = (ScreenSettings.BuiltIn() ? PowerSettings.Picture : PictureLook.Standard, Night);
        // Another screen without the night light keeps its own colours.
        if (look == PictureLook.Standard && !night && !_coloured) return null;
        var wrong = Picture.SetLook(look, night);
        if (wrong is null) _coloured = look != PictureLook.Standard || night;
        return wrong;
    }

    public string? BackToStock()
    {
        using var me = System.Security.Principal.WindowsIdentity.GetCurrent();
        // The service must be free to go.
        _fansFree = true;
        try { return AllBack(me.User!.Value); } finally { _fansFree = false; }
    }

    private string? AllBack(string user)
    {
        PowerSettings.Fans = FanChoice.Automatic;
        _fans.Tell(null);
        List<string> admin = [];
        if (ServiceSwitch.Off.Length > 0) admin.Add("services");
        if (PowerPlans.HibernateIsOurs) admin.Add("hibernate");
        if (Wifi.LocationIsOurs) admin.Add("location");
        if (Acer is AcerState.Off or AcerState.PartlyOff) admin.Add("acer");
        if (FanService.IsInstalled) admin.Add("fans");
        if (ButtonSwitch.IsOn == true) admin.Add("button");
        if (FrameAccess.State is FrameRight.Ours or FrameRight.AfterSignIn) admin.Add("frames");
        if (Rtss.State == LimiterState.Ready) admin.Add("limiter");
        List<string> wrong = [];
        void Note(string? w) { if (w is not null) wrong.Add(w); }
        // First, so nothing has changed if the user says no.
        if (admin.Count > 0)
        {
            SetFpsLimit(0);
            if (PowerSettings.LimiterIsOurs) Rtss.CloseIfFree();
            if (Administrator.Ask(["--stock", user, .. admin], code => $"Some of it could not be put back ({code})") is { } w) return w;
        }
        if (PowerSettings.BoostBefore is not null) Note(SetCpuBoost(true));
        if (PowerSettings.HibernateBefore is { } h) { Note(PowerPlans.SetHibernate(h)); PowerSettings.HibernateBefore = null; }
        if (PowerSettings.LocationBefore is { } mine) { Wifi.SetMine(mine); PowerSettings.LocationBefore = null; }
        PowerSettings.Night = NightLight.Off;
        if (PowerSettings.Picture != PictureLook.Standard) Note(SetPicture(PictureLook.Standard));
        if (PowerSettings.VrrBefore is not null && ReadScreen().Vrr is { On: false }) Note(SetVrr(true));
        if (NotAllowed is null)
        {
            if (PowerSettings.Pad.Count > 0) Note(SetPad([], true));
            if (PowerSettings.Lights.Enabled) { PowerSettings.Lights.Enabled = false; Note(SetLights(PowerSettings.Lights)); }
            if (PowerSettings.Shortcuts) Note(SetShortcuts(false));
        }
        PowerSettings.Overlay.Level = 0;
        PowerSettings.PauseGames = false;
        StartsWithWindows = false;
        ReleasePower();
        return wrong.Count == 0 ? null : string.Join(". ", wrong);
    }

    /// <summary>The part of it that runs as administrator. One question is enough for all.</summary>
    public static int Stock(string user, string[] parts)
    {
        var wrong = 0;
        foreach (var part in parts)
            if (part switch
                {
                    "services" => ServiceSwitch.AllBack(), "hibernate" => PowerPlans.AllowHibernate(false), "location" => Wifi.SetLocation(false), "acer" => AcerSoftware.Set(true), "fans" => FanService.Set(false),
                    "button" => ButtonSwitch.Set(false), "frames" => FrameAccess.Set(false, user), "limiter" => Rtss.SetUp(false, user), _ => 99
                } is var code and not 0) wrong = code;
        return wrong;
    }

    public bool? OnlyAtlasControl => ButtonSwitch.IsOn;
    public string? SetOnlyAtlasControl(bool on) => ButtonSwitch.Ask(on);

    public string ToggleKeyboard() => TouchKeyboard.Toggle();

    public void OpenSettings(string page) => Process.Start(new ProcessStartInfo("ms-settings:" + page) { UseShellExecute = true })?.Dispose();

    public IReadOnlyList<string> Details()
    {
        var list = new List<string>();
        uint n = 0;
        var size = (uint)Marshal.SizeOf<Native.RawDeviceItem>();
        Native.GetRawInputDeviceList(null, ref n, size);
        var items = new Native.RawDeviceItem[n];
        if (n > 0 && Native.GetRawInputDeviceList(items, ref n, size) != uint.MaxValue)
            foreach (var item in items.Take((int)n))
            {
                uint length = 0;
                Native.GetRawInputDeviceInfoW(item.Device, 0x20000007, null, ref length);
                var name = new char[length];
                Native.GetRawInputDeviceInfoW(item.Device, 0x20000007, name, ref length);
                // Only maker, product and part. The rest can be a serial number.
                var m = Hardware().Match(new string(name));
                if (m.Success) list.Add($"  Device: {m.Value.ToUpperInvariant()}");
            }
        list = list.Distinct().Order().ToList();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
                if (Known().IsMatch(p.ProcessName)) list.Add($"  Program: {p.ProcessName}");
        }
        return list;
    }

    [GeneratedRegex("(VID_[0-9A-F]{4}&PID_[0-9A-F]{4}|1025[0-9A-F]{4})(&MI_[0-9A-F]{2})?(&COL[0-9A-F]{2})?", RegexOptions.IgnoreCase)]
    private static partial Regex Hardware();

    [GeneratedRegex("predator|acer|AASHH|AFZ|winhanced|wsgm|handheld|^steam$|rtss|GameBar|IntelGraphicsSoftware|PresentMon", RegexOptions.IgnoreCase)]
    private static partial Regex Known();
}
