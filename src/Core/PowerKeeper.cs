namespace AtlasControl.Core;

public enum PowerChoice { None, UltraQuiet, Quiet, Balanced, Performance, Turbo, Custom }

/// <summary>The same modes and limits as Atlas Control for Linux.</summary>
public static class PowerPlan
{
    public const int Lowest = 8, Highest = 40, HighestShort = 65;

    public static (int Steady, int Short) Watts(PowerChoice choice, bool charging, int steady, int brief) => choice switch
    {
        PowerChoice.UltraQuiet => (12, 12),
        PowerChoice.Quiet => (15, 15),
        PowerChoice.Balanced => (20, 20),
        PowerChoice.Performance => (25, 25),
        PowerChoice.Turbo => charging ? (40, 40) : (30, 30),
        PowerChoice.Custom => (steady, brief),
        _ => throw new ArgumentOutOfRangeException(nameof(choice))
    };

    public static bool Allowed(int steady, int brief) => steady is >= Lowest and <= Highest && brief >= steady && brief <= HighestShort;
}

public sealed class PowerSettings
{
    public string[] HiddenTabs { get; set; } = [];
    public bool DiscordEnabled { get; set; }
    public int? DiscordVolume { get; set; }
    public int? OtherAppsVolume { get; set; }
    public bool SteamInstallEnabled { get; set; }
    /// <summary>While a game downloads, keep the device awake at the lowest watts with the screen off.</summary>
    public bool DownloadModeEnabled { get; set; }
    /// <summary>What Windows had for sleep and the power button before download mode changed them.</summary>
    public uint[]? DownloadSleepBefore { get; set; }
    public uint[]? DownloadButtonBefore { get; set; }
    /// <summary>The screen brightness to put back if Atlas stops while the screen is darkened for download mode.</summary>
    public int? DownloadBrightnessBefore { get; set; }
    /// <summary>The lights to put back if Atlas stops while Download Mode turns them off.</summary>
    public LightSettings? DownloadLightsBefore { get; set; }
    public PowerChoice Choice { get; set; }
    /// <summary>The mode while a TV or monitor is connected. None is the same as without it.</summary>
    public PowerChoice Docked { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool IsDocked { get; set; }
    /// <summary>The mode that counts now.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public PowerChoice Active => Choice != PowerChoice.None && IsDocked && Docked != PowerChoice.None ? Docked : Choice;
    public int Steady { get; set; } = 15;
    public int Short { get; set; } = 15;
    public FanChoice Fans { get; set; }
    /// <summary>If this app keeps M1 and M2 as shortcuts.</summary>
    public bool Shortcuts { get; set; }
    /// <summary>What M1 and M2 do as shortcuts, where that isn't the usual.</summary>
    public Dictionary<string, int> ShortcutKeys { get; set; } = [];
    /// <summary>What M1 and M2 did before.</summary>
    public BackKeyMode? StockKeys { get; set; }
    public LightSettings Lights { get; set; } = new();
    /// <summary>What was changed in the controller. The rest stays as the controller has it.</summary>
    public Dictionary<PadField, int> Pad { get; set; } = [];
    public OverlaySettings Overlay { get; set; } = new();
    /// <summary>Frames per second for all games, with RTSS. 0 is no limit.</summary>
    public int FpsLimit { get; set; }
    /// <summary>If this app started RTSS, and so also closes it.</summary>
    public bool LimiterIsOurs { get; set; }
    /// <summary>If the game is paused while the panel is open. Off unless the user wants it.</summary>
    public bool PauseGames { get; set; }
    /// <summary>Games that are never paused.</summary>
    public List<string> LeftOut { get; set; } = [];
    /// <summary>Games whose own graphics settings were turned off again. They get what all games get.</summary>
    public List<string> GraphicsLikeAll { get; set; } = [];
    /// <summary>What Intel's driver had before VRR was turned off here.</summary>
    public float[]? VrrBefore { get; set; }
    /// <summary>The graphics driver before the last update from here.</summary>
    public string? DriverBefore { get; set; }
    /// <summary>What Windows had for the CPU boost before it was turned off here, with and without the charger.</summary>
    public uint[]? BoostBefore { get; set; }
    /// <summary>When Windows hibernated before it was changed here, in seconds, with and without the charger.</summary>
    public uint[]? HibernateBefore { get; set; }
    public PictureLook Picture { get; set; }
    public NightLight Night { get; set; }
    /// <summary>If this user let programs know the location before it was allowed here for the Wi-Fi networks.</summary>
    public string?[]? LocationBefore { get; set; }
    public int[] FanPoints { get; set; } = [.. FanCurve.Default];
    /// <summary>What the device had before this app changed it, to go back to.</summary>
    public PowerMode? StockMode { get; set; }
    public int? StockSteady { get; set; }
    public int? StockShort { get; set; }
}

/// <summary>The device, as far as the keeper needs it. The changes return what went wrong, or null.</summary>
public interface IPowerDevice
{
    PowerValues? Read();
    (int Steady, int Short)? OwnLimits();
    bool Charging { get; }
    /// <summary>If a TV or monitor is connected.</summary>
    bool Docked => false;
    string? SetLimits(int steady, int brief);
    string? SetMode(PowerMode mode);
}

/// <summary>Sets the chosen power mode, and keeps it after a restart, sleep, or a change of charger.</summary>
/// <remarks>When something else, such as PredatorSense, chooses another mode, it lets go.</remarks>
public sealed class PowerKeeper(IPowerDevice device, PowerSettings settings, Action save, Action<string> log)
{
    private readonly Lock _lock = new();
    private (int Steady, int Short)? _set;
    private DateTime? _last;
    private int _failed;
    private bool? _charging;
    private DateTime _plugged;
    private bool _doubt;
    private bool _downloading;
    private PowerValues? _downloadBefore;

    public string? Choose(PowerChoice choice, int steady, int brief)
    {
        lock (_lock)
        {
            if (!PowerPlan.Allowed(steady, brief)) return "These watts are not allowed";
            if (_downloading)
            {
                (settings.Choice, settings.Steady, settings.Short) = (choice, steady, brief);
                save();
                return null;
            }
            if (settings.StockMode is null)
            {
                if (device.Read()?.Mode is not { } mode || device.OwnLimits() is not { } own) return "The power controller can't be read";
                (settings.StockMode, settings.StockSteady, settings.StockShort) = (mode, own.Steady, own.Short);
                // Written down before anything changes
                save();
            }
            if (Set(PowerPlan.Watts(choice, device.Charging, steady, brief)) is { } wrong) return wrong;
            // A mode chosen at the TV stays there, if the TV has its own.
            if (settings.Active != settings.Choice) settings.Docked = choice; else settings.Choice = choice;
            (settings.Steady, settings.Short) = (steady, brief);
            save();
            log($"Power mode chosen: {choice}");
            return null;
        }
    }

    private string? Set((int Steady, int Short) watts)
    {
        var wrong = device.SetLimits(watts.Steady, watts.Short);
        _set = wrong is null ? watts : null;
        _doubt = false;
        _failed = wrong is null ? 0 : _failed + 1;
        return wrong;
    }

    /// <summary>The lowest watts while a game downloads with the screen off. Puts the chosen mode back afterwards.</summary>
    public string? SetDownloading(bool on)
    {
        lock (_lock)
        {
            if (_downloading == on) return null;
            if (on)
            {
                var before = device.Read();
                if (before is null) return "The power controller can't be read";
                var wrong = Set((PowerPlan.Lowest, PowerPlan.Lowest));
                if (wrong is not null) return wrong;
                _downloadBefore = before;
                _downloading = true;
                log($"Download mode: {PowerPlan.Lowest} W");
                return null;
            }
            _downloading = false;
            var saved = _downloadBefore;
            _downloadBefore = null;
            if (settings.Choice != PowerChoice.None)
            {
                var gone = Set(PowerPlan.Watts(settings.Active, device.Charging, settings.Steady, settings.Short));
                log($"Download mode ended: {settings.Active} {gone ?? "done"}");
                return gone;
            }
            if (saved is { Mode: { } mode, SteadyWatts: { } steady, ShortWatts: { } brief })
            {
                var wrong = device.SetLimits(steady, brief);
                if (wrong is null && mode != PowerMode.Custom) wrong = device.SetMode(mode);
                _set = null;
                log($"Download mode ended: put the device back to {mode} {steady}/{brief}");
                return wrong;
            }
            log("Download mode ended");
            return null;
        }
    }

    /// <summary>To call every few seconds.</summary>
    public void Check(DateTime now)
    {
        lock (_lock)
        {
            var woke = _last is { } last && now - last > TimeSpan.FromSeconds(30);
            _last = now;
            if (_downloading) return;
            var charging = device.Charging;
            settings.IsDocked = device.Docked;
            if (_charging is { } before && before != charging) _plugged = now;
            _charging = charging;
            if (settings.Choice == PowerChoice.None) return;
            if (woke) (_set, _failed) = (null, 0);
            if (_failed >= 5) return;
            var wanted = PowerPlan.Watts(settings.Active, charging, settings.Steady, settings.Short);
            if (device.Read() is not { Mode: not null } values) return;
            var there = values.Mode == PowerMode.Custom && values.SteadyWatts == wanted.Steady && values.ShortWatts == wanted.Short;
            if (there) { (_set, _doubt) = (wanted, false); return; }
            // Ours was in place, and the plan is the same: someone else chose something.
            // Unless the charger was just plugged in or out: then the device may have done it by itself.
            if (_set == wanted && now - _plugged > TimeSpan.FromSeconds(10))
            {
                // Windows may tell about the charger a moment later, so look twice.
                if (!_doubt) { _doubt = true; return; }
                _doubt = false;
                log($"Something else set the power mode to {values.Mode}, {values.SteadyWatts} W. Leaving it.");
                settings.Choice = PowerChoice.None;
                _set = null;
                save();
                return;
            }
            log($"Power mode {settings.Active} set again: {Set(wanted) ?? "done"}");
        }
    }

    /// <summary>Puts back what the device had before.</summary>
    public string? Release()
    {
        lock (_lock)
        {
            if (settings.StockMode is not { } mode) return null;
            var ours = settings.Choice != PowerChoice.None;
            string? wrong = null;
            if (settings.StockSteady is { } steady && settings.StockShort is { } brief && PowerPlan.Allowed(steady, brief)) wrong = device.SetLimits(steady, brief);
            // If something else chose a mode since, that one stays.
            if (ours && mode != PowerMode.Custom) wrong ??= device.SetMode(mode);
            log($"Power mode put back to {mode}: {wrong ?? "done"}");
            if (wrong is not null) return wrong;
            (settings.Choice, settings.StockMode, settings.StockSteady, settings.StockShort, _set) = (PowerChoice.None, null, null, null, null);
            save();
            return null;
        }
    }
}
