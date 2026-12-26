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
        var first = true;
        _keys = new Timer(_ =>
        {
            var now = DateTime.UtcNow;
            var woke = now - last > TimeSpan.FromSeconds(30);
            last = now;
            // Until it worked once, because the controller can come later than the app.
            if (PowerSettings.Shortcuts && (first || woke)) first = Windows.BackKeys.Set(BackKeyMode.Shortcuts) is not null;
            // Twice, because the controller can still be starting. Not forever, if it never works.
            if (woke) { (_lightTurns, _lightTries) = (2, 0); (_padTurns, _padTries) = (2, 0); }
            if (_padTurns > 0 && PowerSettings.Pad.Count > 0 && _padTries++ < 12) lock (_padLock) if (PadSetup.Set(PowerSettings.Pad, []) is null) { _padSet = PowerSettings.Pad; _padTurns--; }
            if (_lightTurns > 0 && PowerSettings.Lights.Enabled && _lightTries++ < 12 && Windows.Lights.Set(PowerSettings.Lights) is null) _lightTurns--;
            KeepLimit();
            _keys?.Change(5000, Timeout.Infinite);
        }, null, 0, Timeout.Infinite);
        _blowing = new Timer(_ =>
        {
            try { _fans.Tell(FanCurve.Points(PowerSettings.Fans, PowerSettings.FanPoints)); } catch (Exception e) { Log.Add($"Fans: {e.Message}"); }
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
        _overlay ??= new(Power, Screen);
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
        return Windows.Lights.Set(PowerSettings.Lights);
    }

    public AcerState Acer => Info.IsAtlas8 ? AcerSoftware.State : AcerState.NotInstalled;

    public string? SetAcer(bool on)
    {
        if (NotAllowed is { } not) return not;
        var (choice, steady, brief) = (PowerSettings.Choice, PowerSettings.Steady, PowerSettings.Short);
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

    public string? SetFanControl(bool on)
    {
        if (NotAllowed is { } not) return not;
        // The service must be free to go
        var before = PowerSettings.Fans;
        PowerSettings.Fans = FanChoice.Automatic;
        _fans.Tell(null);
        var wrong = FanService.Ask(on);
        if (on || wrong is not null) PowerSettings.Fans = before;
        Settings.Save(PowerSettings);
        return wrong;
    }

    public void SetFans(FanChoice choice, int[] own)
    {
        (PowerSettings.Fans, PowerSettings.FanPoints) = (choice, FanCurve.Clean(own));
        Settings.Save(PowerSettings);
        _fans.Afresh();
        Log.Add($"Fans chosen: {choice} {string.Join("/", FanCurve.Points(choice, own) ?? [])}");
    }

    public void ReleasePower()
    {
        _overlay?.Dispose();
        _keeping?.Dispose();
        _keeping = null;
        _keys?.Dispose();
        _keys = null;
        _blowing?.Dispose();
        _blowing = null;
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

    private GraphicsDriver? _driver;
    private GraphicsDriver IntelDriver => _driver ??= new(() => DriverReady?.Invoke());
    public event Action? DriverReady;
    public DriverValues Driver => IntelDriver.Values(PowerSettings.DriverBefore);
    public void LookForDriver() { if (Info.IsAtlas8) _ = IntelDriver.Look(); }
    public void LoadDriver() { if (Info.IsAtlas8) _ = IntelDriver.Load(); }
    public void StopDriver() => IntelDriver.Stop();
    public void OpenDriverPage() => Process.Start(new ProcessStartInfo(Drivers.Page.AbsoluteUri) { UseShellExecute = true })?.Dispose();

    public string? InstallDriver(bool noPoint)
    {
        var live = Live();
        if (Drivers.NotNow(Rtss.GameRuns() is { } game ? Games.Name(Path.GetFileName(game)) : null, live.Charging == true, live.BatteryPercent) is { } wait) return wait;
        var before = GraphicsDriver.Current();
        var wrong = IntelDriver.Install(noPoint);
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

    public string? SetBrightness(int percent)
    {
        var wrong = ScreenSettings.SetBrightness(percent);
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
            return Core.Services.Rows(found, pid => memory.GetValueOrDefault(pid));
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
