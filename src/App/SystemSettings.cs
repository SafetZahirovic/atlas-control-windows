using AtlasControl.Core;

namespace AtlasControl;

/// <summary>More of Windows' own settings. What changes something returns what went wrong, or null.</summary>
public interface ISystem
{
    WifiValues ReadWifi();
    string? Connect(WifiNetwork to, string? password);
    string? Disconnect();
    string? Forget(string profile);
    /// <summary>Turns location on, because Windows hides the networks without it. Asks for administrator rights.</summary>
    string? AllowWifiList();

    /// <summary>What is near. Looking goes on for as long as this is called.</summary>
    List<FoundDevice> FindBluetooth();
    /// <param name="ask">Null is no, and empty is yes. Called on another thread.</param>
    string? Pair(string id, Func<PairQuestion, string?> ask);
    string? Unpair(string address);

    ScreenMore? ReadScreen();
    string? SetScale(int percent);
    NightLight Night { get; }
    string? SetNight(NightLight night);

    SleepTimes? ReadSleep();
    string? SetSleep(SleepTime which, int minutes);
    bool? Dark { get; }
    string? SetDark(bool on);
    string TimeZone { get; }
    string? SetTimeZone(string id);

    List<StartupApp> ReadStartup();
    string? SetStartup(StartupApp app, bool on);

    UpdateValues Updates { get; }
    /// <summary>Comes back at once. The values change later.</summary>
    void LookForUpdates();
    /// <summary>Asks for administrator rights, and takes as long as Windows needs.</summary>
    string? InstallUpdates();
}

/// <summary>Made-up values.</summary>
public sealed class ExampleSystem : ISystem
{
    public List<string> Asked { get; } = [];
    private string? Did(string what) { Asked.Add(what); return null; }

    public bool Hidden { get; set; }
    private List<WifiNetwork> _wifi = [new("Example home", 88, WifiLock.Password, "Example home", true, 7), new("Example phone", 60, WifiLock.Password, "Example phone", false, 9), new("Neighbour", 41, WifiLock.Password, null, false, 7), new("Example café", 30, WifiLock.Open, null, false, 1), new("Office", 22, WifiLock.Work, null, false, 6)];
    public WifiValues ReadWifi() => new(Hidden, Hidden ? [.. _wifi.Where(n => n.Profile is not null).Select(n => n with { Signal = null, Connected = false })] : [.. _wifi]);
    public string? Connect(WifiNetwork to, string? password)
    {
        Did($"Connect {to.Name} {password}");
        if (password == "wrong password") return "It did not connect. Check the password";
        _wifi = WifiRules.Merge(_wifi.Select(n => n with { Connected = n.Name == to.Name, Profile = n.Name == to.Name ? n.Name : n.Profile }));
        return null;
    }
    public string? Disconnect() { _wifi = [.. _wifi.Select(n => n with { Connected = false })]; return Did("Disconnect"); }
    public string? Forget(string profile) { _wifi = [.. _wifi.Select(n => n.Profile == profile ? n with { Connected = false, Profile = null } : n)]; return Did($"Forget {profile}"); }
    public string? AllowWifiList() { Hidden = false; return Did("Allow"); }

    public List<FoundDevice> FindBluetooth() => [new("1-aa", "Example headphones"), new("1-bb", "Example keyboard")];
    public string? Pair(string id, Func<PairQuestion, string?> ask)
    {
        var answer = id == "1-aa" ? "" : ask(new(PairAsk.Same, "481 516"));
        return answer is null ? "You said no" : Did($"Pair {id}");
    }
    public string? Unpair(string address) => Did($"Unpair {address}");

    private ScreenMore _screen = new([100, 125, 150, 175, 200], 150, null);
    public ScreenMore? ReadScreen() => _screen;
    public string? SetScale(int percent) { _screen = _screen with { Scale = percent }; return Did($"Scale {percent}"); }
    public NightLight Night { get; private set; }
    public string? SetNight(NightLight night) { Night = night; return Did($"Night {night}"); }

    private readonly int[] _sleep = [10, 5, 30, 15];
    public SleepTimes? ReadSleep() => new(_sleep[0], _sleep[1], _sleep[2], _sleep[3]);
    public string? SetSleep(SleepTime which, int minutes) { _sleep[(int)which] = minutes; return Did($"{which} {minutes}"); }
    public bool? Dark { get; private set; } = false;
    public string? SetDark(bool on) { Dark = on; return Did($"Dark {on}"); }
    public string TimeZone { get; private set; } = TimeZoneInfo.Local.Id;
    public string? SetTimeZone(string id) { TimeZone = id; return Did($"Zone {id}"); }

    private List<StartupApp> _startup = [new(StartupPlace.User, "Steam", "Steam", true), new(StartupPlace.Store, "Microsoft.GamingApp", "Xbox", false), new(StartupPlace.All, "Example", "Example updater", true)];
    public List<StartupApp> ReadStartup() => [.. _startup];
    public string? SetStartup(StartupApp app, bool on) { _startup = [.. _startup.Select(a => a.Id == app.Id ? a with { On = on } : a)]; return Did($"Startup {app.Id} {on}"); }

    public UpdateValues Updates { get; set; } = new(UpdateStep.Nothing, [], false, null, null);
    public void LookForUpdates() { Did("Look"); Updates = new(UpdateStep.Looked, ["Example update for Windows 11", "Example update for .NET"], false, null, null); }
    public string? InstallUpdates() { Updates = new(UpdateStep.Looked, [], true, null, null); return Did("Install"); }
}
