using AtlasControl.Core;

namespace AtlasControl;

public sealed record LiveValues(int? BatteryPercent, double? BatteryWatts, bool Charging, double? CpuPercent, double? ChipWatts, double MemoryUsedGB, double MemoryTotalGB);

public sealed record ScreenInfo(int Width, int Height, int Hz, int ScalePercent);

public sealed record MachineInfo(string Maker, string Model, string Bios, string Windows)
{
    public bool IsAtlas8 => Model.Contains("PA08-I51", StringComparison.OrdinalIgnoreCase);
}

/// <summary>If this user may hear about frames. Had: also without this app. Ours: this app asked for it.</summary>
public enum FrameRight { No, AfterSignIn, Ours, Had }

/// <summary>Everything the panel asks of Windows. Only Choose, SetCharge, SetFans, SetShortcuts, SetLights, SetPad, SetGraphics, SetFpsLimit, SetOwnGraphics, ReleasePower and what says so below change the device.</summary>
public interface IMachine
{
    MachineInfo Info { get; }
    LiveValues Live();
    /// <summary>From the power controller of the Atlas. Null when it can't be read. Not for the window's own thread.</summary>
    PowerValues? Power();
    PowerSettings PowerSettings { get; }
    void SaveOptionalApps() { }
    /// <summary>Lowest power while a download continues with the screen off. Returns what went wrong, or null.</summary>
    string? SetDownloading(bool on) => null;
    /// <summary>Keeps the power button from sleeping and sleep timeout from firing while a download runs.</summary>
    string? SetDownloadGuard(bool on) => null;
    /// <summary>Keeps the chosen power mode from now on.</summary>
    void KeepPower();
    /// <summary>Puts the power mode back to what it was before this app.</summary>
    void ReleasePower();
    /// <summary>These change the device. They return what went wrong, or null. Not for the window's own thread.</summary>
    string? Choose(PowerChoice choice, int steady, int brief);
    string? SetCharge(int percent);
    /// <summary>If the service for own fan speeds is installed. Null when it can't be used here.</summary>
    bool? FanControl { get; }
    /// <summary>If this app came with a newer service than the installed one.</summary>
    bool FanControlIsOld { get; }
    /// <summary>Installs or removes the service. Returns what went wrong, or null.</summary>
    string? SetFanControl(bool on);
    /// <summary>What the service does now. Null when it isn't running.</summary>
    FanStatus? Fans { get; }
    void SetFans(FanChoice choice, int[] own);
    /// <summary>What M1 and M2 do. Null when the controller doesn't say. Not for the window's own thread.</summary>
    BackKeyMode? BackKeys();
    string? SetShortcuts(bool on);
    /// <summary>What M1 and M2 do as shortcuts, where that isn't the usual.</summary>
    void SetShortcutKeys(Dictionary<string, int> own);
    /// <summary>Sets the lights, or puts the rings back when own lights are off.</summary>
    string? SetLights(LightSettings lights);
    /// <summary>What the controller has now. Null when it doesn't answer. Not for the window's own thread.</summary>
    Dictionary<PadField, int>? ReadPad();
    /// <summary>Sets these in the controller. What was set before and isn't in here goes back to how it was.</summary>
    /// <param name="keep">False while trying: then it isn't saved.</param>
    string? SetPad(Dictionary<PadField, int> values, bool keep);
    void TestVibration();
    /// <summary>What the overlay shows at this level. Not for the window's own thread.</summary>
    OverlayValues ReadOverlay(int level, bool preview);
    /// <summary>Only the frames of the same game. Quick. Not for the window's own thread.</summary>
    FrameValues? ReadFrames();
    void StopOverlay();
    void SetOverlay(OverlaySettings overlay);
    FrameRight FrameRight { get; }
    /// <summary>Returns what went wrong, or null.</summary>
    string? SetFrameRight(bool on);
    /// <summary>What Intel's driver has, for all games and the one behind the panel. Null when it doesn't answer. Not for the window's own thread.</summary>
    GraphicsValues? ReadGraphics();
    /// <summary>For the game behind the panel when it has settings of its own, else for all games. Returns what went wrong, or null.</summary>
    string? SetGraphics(GraphicsField field, int value);
    /// <summary>Gives the game behind the panel settings of its own, or makes it the same as all games again.</summary>
    string? SetOwnGraphics(bool on);
    /// <summary>If RTSS is there for the FPS limit.</summary>
    LimiterState Limiter { get; }
    /// <summary>Downloads and installs what is missing and sets RTSS up, or takes the setup away. Returns what went wrong, or null.</summary>
    string? SetUpLimiter(bool on);
    /// <summary>For all games. 0 is no limit. Returns what went wrong, or null. Not for the window's own thread.</summary>
    string? SetFpsLimit(int fps);
    /// <summary>If RTSS stays out of the game behind the panel. Null without a game or RTSS.</summary>
    bool? LimiterStaysOut { get; }
    string? SetLimiterStaysOut(bool on);
    AcerState Acer { get; }
    /// <summary>Turns PredatorSense and its services on or off. Off also turns on what is needed without them.</summary>
    string? SetAcer(bool on);
    bool StartsWithWindows { get; set; }
    /// <summary>The game behind the panel, or null.</summary>
    GameBehind? Game { get; }
    void SetPauseGames(bool on);
    void SetLeftOut(string game, bool leftOut);
    /// <summary>Finds out if this window is a game. Not for the window's own thread.</summary>
    void LookAtGame(nint window);
    /// <summary>Pauses the game that was found, if the settings say so.</summary>
    void PauseGame();
    void GameGoesOn();
    /// <summary>Intel's graphics driver: the one in use, and a newer installer that was found.</summary>
    DriverValues Driver { get; }
    /// <summary>Looks for an installer in Downloads. Comes back at once, and the values change later.</summary>
    void LookForDriver();
    /// <summary>Opens Intel's installer and waits for it. Returns what went wrong, or null.</summary>
    /// <param name="noPoint">Also when Windows can't make a restore point.</param>
    string? InstallDriver(bool noPoint);
    void OpenDriverPage();
    ScreenInfo? Screen();
    /// <summary>What the screen has and offers. Not for the window's own thread, like the three below.</summary>
    ScreenValues ReadScreen();
    /// <param name="keep">False until the user has seen that the picture is there.</param>
    string? SetScreen(ScreenMode mode, bool keep);
    string? SetBrightness(int percent, bool allowOff = false);
    string? SetVrr(bool on);
    List<ServiceRow> Services();
    /// <summary>Not for the window's own thread, like all below.</summary>
    WindowsValues ReadWindows();
    /// <summary>These return what went wrong, or null. Null as a value leaves it as it is.</summary>
    string? SetRadios(bool? wifi, bool? bluetooth);
    List<BluetoothThing> BluetoothThings();
    string? SetVolume(int percent);
    string? SetMicrophone(bool on);
    string? SetOutput(string id);
    string? SetHdr(bool on);
    /// <summary>0 is never. Asks for administrator rights when Windows has hibernation turned off.</summary>
    string? SetHibernate(int minutes);
    string? Leave(Leaving how);
    /// <param name="id">Null for all that were turned off here.</param>
    string? SetService(string? id, bool on);
    /// <summary>Null when it can't be read here.</summary>
    bool? CpuBoost { get; }
    string? SetCpuBoost(bool on);
    string? SetPicture(PictureLook look);
    /// <summary>The power mode while a TV or monitor is connected. None is the same as without it.</summary>
    void SetDocked(PowerChoice choice);
    /// <summary>Undoes what this app changed.</summary>
    string? BackToStock();
    /// <summary>OptiScaler in the games from Steam. Not for the window's own thread, like the next one.</summary>
    OptiScaler Opti { get; }
    /// <summary>Downloads it if needed. Returns what went wrong, or null.</summary>
    string? AddOptiScaler(OptiGame game, string folder, string dll, OptiUpscaler upscaler, bool nightly);
    /// <summary>What is being done about that right now, null when nothing is.</summary>
    string? OptiStep { get; }
    /// <summary>Opens or closes Windows' touch keyboard. Returns what happened, for the test report.</summary>
    string ToggleKeyboard();
    void OpenSettings(string page);
    /// <summary>Wi-Fi networks, pairing, updates and more of Windows. Not for the window's own thread.</summary>
    ISystem More { get; }
    IReadOnlyList<string> Details();
    /// <summary>If the Predator button leaves PredatorSense closed. Null when that can't be set here.</summary>
    bool? OnlyAtlasControl { get; }
    /// <summary>Returns what went wrong, or null.</summary>
    string? SetOnlyAtlasControl(bool on);
}

/// <summary>Made-up values, for tests and for looking at the panel on another computer.</summary>
public sealed class ExampleMachine : IMachine
{
    public MachineInfo Info => new("Example", "Example PA08-I51", "1.00", "Example");
    public LiveValues Live() => new(76, 24.1, false, 31, 14.6, 11.4, 24);
    private PowerValues _values = new(PowerMode.Balance, 35, 65, 95, 3120, 3080, 61);
    public PowerValues Power() => _values;
    public PowerSettings PowerSettings { get; } = new();
    public void KeepPower() { }
    public void ReleasePower() { }
    public bool Downloading { get; private set; }
    public string? SetDownloading(bool on) { Downloading = on; return null; }
    public string? Choose(PowerChoice choice, int steady, int brief)
    {
        (PowerSettings.Choice, PowerSettings.Steady, PowerSettings.Short) = (choice, steady, brief);
        var watts = PowerPlan.Watts(choice, false, steady, brief);
        _values = _values with { Mode = PowerMode.Custom, SteadyWatts = watts.Steady, ShortWatts = watts.Short };
        return null;
    }
    public string? SetCharge(int percent) { _values = _values with { ChargeLimit = percent }; return null; }
    public bool? FanControl { get; set; } = false;
    public bool FanControlIsOld => false;
    public string? SetFanControl(bool on) { FanControl = on; return null; }
    public FanStatus? Fans { get; set; }
    public void SetFans(FanChoice choice, int[] own)
    {
        (PowerSettings.Fans, PowerSettings.FanPoints) = (choice, own);
        Fans = FanCurve.Points(choice, own, PowerSettings.Active) is { } p ? new(true, FanProblem.None, 61, (int)FanCurve.Speed(p, 61)) : null;
    }
    private BackKeyMode _keys;
    public BackKeyMode? BackKeys() => _keys;
    public void SetShortcutKeys(Dictionary<string, int> own) => PowerSettings.ShortcutKeys = BackCombos.Clean(own);
    public string? SetShortcuts(bool on) { _keys = on ? BackKeyMode.Shortcuts : BackKeyMode.Buttons; return null; }
    public string? SetLights(LightSettings lights) { PowerSettings.Lights = lights; return null; }
    private static readonly Dictionary<PadField, int> Factory = Enum.GetValues<PadField>().ToDictionary(f => f, f => f switch
    {
        PadField.M1 => 17, PadField.M2 => 18, <= PadField.Y => (int)f + 1, PadField.VibrationLeft or PadField.VibrationRight => 50,
        PadField.LeftStickDead or PadField.RightStickDead => 5, PadField.LeftTriggerStart or PadField.RightTriggerStart => 0, _ => 100
    });
    private Dictionary<PadField, int> _pad = new(Factory);
    public Dictionary<PadField, int> ReadPad() => new(_pad);
    public string? SetPad(Dictionary<PadField, int> values, bool keep)
    {
        _pad = new(Factory);
        foreach (var (f, v) in values) _pad[f] = v;
        if (keep) PowerSettings.Pad = values;
        return null;
    }
    public void TestVibration() { }
    public static OverlayValues Overlay => new()
    {
        InGame = true, Frames = new(60, 52, 16.7, Shown()), GpuPercent = 82, GpuWatts = 14, GpuMHz = 2050, CpuPercent = 31, CpuWatts = 6, CpuMHz = 3400,
        ChipHeat = 61, ChipWatts = 24, VideoGB = 5.1, MemoryGB = 11.4, BatteryPercent = 76, BatteryWatts = 24, BatteryLeft = new(2, 41, 0), Cores = [44, 38, 29, 21, 18, 35, 12, 9, 4, 7, 3, 2, 1, 100],
        LeftFan = 2860, RightFan = 2840, DownMB = 1.2, UpMB = 0.1, Screen = "1920 x 1200, 120 Hz"
    };
    // 60 a second until now, with a slow one now and then
    private static long[] Shown()
    {
        var at = new long[240];
        double t = 0;
        for (var i = 0; i < at.Length; i++) at[i] = (long)((t += i % 37 == 20 ? 0.027 : 0.0167 + (i * 7 % 5 - 2) * 0.0006) * System.Diagnostics.Stopwatch.Frequency);
        var move = System.Diagnostics.Stopwatch.GetTimestamp() - at[^1];
        return [.. at.Select(x => x + move)];
    }
    public OverlayValues ReadOverlay(int level, bool preview) => Overlay;
    public FrameValues? ReadFrames() => Overlay.Frames;
    public void StopOverlay() { }
    public void SetOverlay(OverlaySettings overlay) => PowerSettings.Overlay = overlay;
    public FrameRight FrameRight { get; set; } = FrameRight.Had;
    public Dictionary<GraphicsField, int> Graphics { get; } = Enum.GetValues<GraphicsField>().ToDictionary(f => f, GraphicsRules.Usual);
    private Dictionary<GraphicsField, int>? _ownGraphics;
    public DrawsWith GameDraws { get; set; } = DrawsWith.DirectX11;
    public GraphicsValues? ReadGraphics() => new(new(Graphics), _ownGraphics is null || Game is null ? null : new(_ownGraphics), new()
    {
        [GraphicsField.FrameLimit] = (DrawsWith)3, [GraphicsField.LowLatency] = (DrawsWith)3, [GraphicsField.FrameSync] = (DrawsWith)6, [GraphicsField.Endurance] = (DrawsWith)6
    }, Game?.Name, Game is null ? 0 : GameDraws, 0x2D, 5);
    public string? SetGraphics(GraphicsField field, int value) { (Game is null || field == GraphicsField.Sharpness ? Graphics : _ownGraphics ?? Graphics)[field] = value; return null; }
    public string? SetOwnGraphics(bool on) { _ownGraphics = on ? new(Graphics) : null; return null; }
    public string? SetFrameRight(bool on) { FrameRight = on ? FrameRight.AfterSignIn : FrameRight.No; return null; }
    public LimiterState Limiter { get; set; }
    public string? SetUpLimiter(bool on) { Limiter = on ? LimiterState.Ready : LimiterState.NotSetUp; return null; }
    public string? SetFpsLimit(int fps) { PowerSettings.FpsLimit = fps; if (fps > 0) Graphics[GraphicsField.FrameLimit] = 0; return null; }
    private bool _staysOut;
    public bool? LimiterStaysOut => Game is not null && Limiter == LimiterState.Ready ? _staysOut : null;
    public string? SetLimiterStaysOut(bool on) { _staysOut = on; return null; }
    public AcerState Acer { get; set; } = AcerState.On;
    public string? SetAcer(bool on) { Acer = on ? AcerState.On : AcerState.Off; return null; }
    public bool StartsWithWindows { get; set; }
    public GameBehind? Game { get; set; }
    public void SetPauseGames(bool on) { PowerSettings.PauseGames = on; if (Game is { } g) Game = g with { Paused = on && !g.LeftOut && g.Never is null }; }
    public void SetLeftOut(string game, bool leftOut) => Game = Game! with { LeftOut = leftOut, Paused = !leftOut };
    public void LookAtGame(nint window) { }
    public void PauseGame() { }
    public void GameGoesOn() { }
    public DriverValues Driver { get; set; } = new("32.0.101.8826", null, DriverStep.Nothing, null, null, false);
    public void LookForDriver() { }
    public string? InstallDriver(bool noPoint) => null;
    public void OpenDriverPage() { }
    public ScreenInfo Screen() => new(_screen.Now!.Width, _screen.Now.Height, _screen.Now.Hz, 150);
    private static readonly int[] Rates = [120, 100, 75, 60, 48];
    private ScreenValues _screen = new(new(1920, 1200, 120), [.. new[] { (1920, 1200), (640, 480), (1280, 720), (1280, 800), (1280, 1024), (1366, 768), (1600, 900), (1680, 1050), (1920, 1080) }.SelectMany(z => Rates.Select(r => new ScreenMode(z.Item1, z.Item2, r)))], true, 70, new(true, 48, 120));
    public bool OtherScreen { set => _screen = _screen with { BuiltIn = !value, Brightness = value ? null : 70 }; }
    public ScreenValues ReadScreen() => _screen;
    public string? SetScreen(ScreenMode mode, bool keep) { _screen = _screen with { Now = mode }; return null; }
    public string? SetBrightness(int percent, bool allowOff = false) { _screen = _screen with { Brightness = percent }; return null; }
    public string? SetVrr(bool on) { _screen = _screen with { Vrr = new(on, on ? 48 : 120, 120) }; return null; }
    public string ToggleKeyboard() => "Example only";
    public void OpenSettings(string page) { }
    public ISystem More { get; } = new ExampleSystem();
    public IReadOnlyList<string> Details() => ["Example"];
    public bool? OnlyAtlasControl { get; private set; } = false;
    public string? SetOnlyAtlasControl(bool on) { OnlyAtlasControl = on; return null; }
    private WindowsValues _windows = new(true, true, 1, 45, true, [new("a", "Speakers (Example audio)"), new("b", "Headphones (Example)")], "a", false, 0, false);
    public WindowsValues Windows { set => _windows = value; }
    public WindowsValues ReadWindows() => _windows;
    public string? SetRadios(bool? wifi, bool? bluetooth) { _windows = _windows with { Wifi = wifi ?? _windows.Wifi, Bluetooth = bluetooth ?? _windows.Bluetooth, InUse = bluetooth == false ? 0 : _windows.InUse }; return null; }
    public List<BluetoothThing> BluetoothThings() => [new("Wireless controller", _windows.InUse > 0, 80, "AA"), new("Headphones", false, 65, "CC"), new("Keyboard", false, null, "DD")];
    public string? SetVolume(int percent) { _windows = _windows with { Volume = percent }; return null; }
    public string? SetMicrophone(bool on) { _windows = _windows with { Microphone = on }; return null; }
    public string? SetOutput(string id) { _windows = _windows with { Output = id }; return null; }
    public string? SetHdr(bool on) { _windows = _windows with { Hdr = on }; return null; }
    public string? SetHibernate(int minutes) { _windows = _windows with { Hibernate = minutes, HibernateReady = true }; return null; }
    public string? Leave(Leaving how) => null;
    private readonly HashSet<string> _off = [];
    public string? SetService(string? id, bool on) { if (id is null) _off.Clear(); else if (on) _off.Remove(id); else _off.Add(id); return null; }
    public bool? CpuBoost { get; private set; } = true;
    public string? SetCpuBoost(bool on) { CpuBoost = on; return null; }
    public string? SetPicture(PictureLook look) { PowerSettings.Picture = look; return null; }
    public string? BackToStock() => null;
    private string? _example;
    // Real files in a folder that is thrown away
    private string Example()
    {
        if (_example is not null) return _example;
        var at = Directory.CreateTempSubdirectory("atlas-example").FullName;
        void File_(string path, string text) { path = Path.Combine(at, path); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, text); }
        foreach (var (id, name, files) in new[] { (1, "Example game", new[] { "bin/x64/Example.exe", "bin/x64/nvngx_dlss.dll", "bin/x64/nvngx_dlssg.dll" }), (2, "Another game", ["Another.exe", "libxess.dll"]), (3, "Online game", ["Online.exe", "EasyAntiCheat/a.dll"]) })
        {
            File_($"steamapps/appmanifest_{id}.acf", $"\"name\" \"{name}\"\n\"installdir\" \"G{id}\"");
            foreach (var f in files) File_($"steamapps/common/G{id}/{f}", f);
        }
        File_("package/OptiScaler.dll", "opti");
        File_("package/OptiScaler.ini", "[FrameGen]\nEnabled=auto\nFGInput=auto\nFGOutput=auto\n[XeFG]\nInterpolationCount=auto\n[OptiFG]\nHUDFix=auto\n[Upscalers]\nDx11Upscaler=auto\nDx12Upscaler=auto\nVulkanUpscaler=auto\n[FSR]\nUpscalerIndex=auto\n[Sharpness]\nOverrideSharpness=auto\nSharpness=auto\n[UpscaleRatio]\nUpscaleRatioOverrideEnabled=auto\nUpscaleRatioOverrideValue=auto\n[Menu]\nShowFps=auto\n[Spoofing]\nDxgi=auto\n");
        return _example = at;
    }
    private OptiScaler? _opti;
    public OptiScaler Opti => _opti ??= new(() => [Example()], Path.Combine(Example(), "keep"), _ => false);
    public string? OptiStep { get; set; }
    public string? AddOptiScaler(OptiGame game, string folder, string dll, OptiUpscaler upscaler, bool nightly)
    {
        try { Opti.Add(game, folder, dll, upscaler, Path.Combine(Example(), "package"), "v0.9.5"); return null; }
        catch (OptiProblem e) { return e.Message; }
    }
    public void SetDocked(PowerChoice choice) => PowerSettings.Docked = choice;
    public List<ServiceRow> Services() => Core.Services.Rows(
        Core.Services.Notes.Values.Select((n, i) => new RunningService(n.Id, n.Name, i % 4 == 3 ? 0 : (uint)(100 + i / 2), i % 4 != 3))
            .Append(new RunningService("SomeService", "Some other service", 900, true)).ToList(), pid => pid % 37 + 2.5, id => _off.Contains(id) ? 4 : 2, _off.Contains);
}
