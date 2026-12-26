using AtlasControl.Core;

namespace AtlasControl;

public sealed record LiveValues(int? BatteryPercent, double? BatteryWatts, bool Charging, double? CpuPercent, double MemoryUsedGB, double MemoryTotalGB);

public sealed record ScreenInfo(int Width, int Height, int Hz, int ScalePercent);

public sealed record MachineInfo(string Maker, string Model, string Bios, string Windows)
{
    public bool IsAtlas8 => Model.Contains("PA08-I51", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Everything the panel asks of Windows. Only SetMode and SetCharge change the device.</summary>
public interface IMachine
{
    MachineInfo Info { get; }
    LiveValues Live();
    /// <summary>From the power controller of the Atlas. Null when it can't be read. Not for the window's own thread.</summary>
    PowerValues? Power();
    /// <summary>These change the device. They return what went wrong, or null. Not for the window's own thread.</summary>
    string? SetMode(PowerMode mode);
    string? SetCharge(int percent);
    ScreenInfo? Screen();
    List<ServiceRow> Services();
    /// <summary>Opens or closes Windows' touch keyboard. Returns what happened, for the test report.</summary>
    string ToggleKeyboard();
    void OpenSettings(string page);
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
    public LiveValues Live() => new(76, 24.1, false, 31, 11.4, 24);
    private PowerValues _values = new(PowerMode.Balance, 35, 65, 95, 3120, 3080, 61);
    public PowerValues Power() => _values;
    public string? SetMode(PowerMode mode) { _values = _values with { Mode = mode }; return null; }
    public string? SetCharge(int percent) { _values = _values with { ChargeLimit = percent }; return null; }
    public ScreenInfo Screen() => new(1920, 1200, 120, 150);
    public string ToggleKeyboard() => "Example only";
    public void OpenSettings(string page) { }
    public IReadOnlyList<string> Details() => ["Example"];
    public bool? OnlyAtlasControl { get; private set; } = false;
    public string? SetOnlyAtlasControl(bool on) { OnlyAtlasControl = on; return null; }
    public List<ServiceRow> Services() => Core.Services.Rows(
        Core.Services.Notes.Values.Select((n, i) => new RunningService(n.Id, n.Name, i % 4 == 3 ? 0 : (uint)(100 + i / 2), i % 4 != 3))
            .Append(new RunningService("SomeService", "Some other service", 900, true)).ToList(), pid => pid % 37 + 2.5);
}
