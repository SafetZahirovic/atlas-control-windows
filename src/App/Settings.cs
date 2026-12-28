using System.Text.Json;
using AtlasControl.Core;

namespace AtlasControl;

internal static class Settings
{
    private static readonly string File = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AtlasControl", "settings.json");
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static PowerSettings Load()
    {
        try
        {
            var s = JsonSerializer.Deserialize<PowerSettings>(System.IO.File.ReadAllText(File)) ?? new();
            s.FanPoints = FanCurve.Clean(s.FanPoints);
            s.HiddenTabs ??= [];
            if (s.HiddenTabs.Contains("Windows"))
                s.HiddenTabs = [.. s.HiddenTabs.Select(t => t == "Windows" ? "System" : t).Distinct()];
            if (s.DiscordVolume is { } discordVolume) s.DiscordVolume = Math.Clamp(discordVolume, 0, 100);
            if (s.OtherAppsVolume is { } otherVolume) s.OtherAppsVolume = Math.Clamp(otherVolume, 0, 100);
            s.LeftOut ??= [];
            s.GraphicsLikeAll ??= [];
            s.Lights = LightSettings.Clean(s.Lights);
            s.Pad = PadPlan.Clean(s.Pad);
            s.ShortcutKeys = BackCombos.Clean(s.ShortcutKeys);
            s.Overlay = OverlaySettings.Clean(s.Overlay);
            s.FpsLimit = Core.FpsLimit.Clean(s.FpsLimit);
            if (!Enum.IsDefined(s.Docked)) s.Docked = PowerChoice.None;
            if (!Enum.IsDefined(s.Picture)) s.Picture = PictureLook.Standard;
            if (!Enum.IsDefined(s.Night)) s.Night = NightLight.Off;
            if (s.BoostBefore is { Length: not 2 }) s.BoostBefore = null;
            if (s.HibernateBefore is { Length: not 2 }) s.HibernateBefore = null;
            if (!Enum.IsDefined(s.Fans)) s.Fans = FanChoice.Automatic;
            // A damaged file must never set something odd.
            return PowerPlan.Allowed(s.Steady, s.Short) && Enum.IsDefined(s.Choice) ? s : new() { HiddenTabs = s.HiddenTabs, DiscordEnabled = s.DiscordEnabled, DiscordVolume = s.DiscordVolume, OtherAppsVolume = s.OtherAppsVolume, SteamInstallEnabled = s.SteamInstallEnabled, DownloadModeEnabled = s.DownloadModeEnabled, DownloadSleepBefore = s.DownloadSleepBefore, DownloadButtonBefore = s.DownloadButtonBefore, DownloadBrightnessBefore = s.DownloadBrightnessBefore, DownloadLightsBefore = s.DownloadLightsBefore, StockMode = s.StockMode, StockSteady = s.StockSteady, StockShort = s.StockShort, Fans = s.Fans, FanPoints = s.FanPoints, Shortcuts = s.Shortcuts, ShortcutKeys = s.ShortcutKeys, StockKeys = s.StockKeys, PauseGames = s.PauseGames, FpsLimit = s.FpsLimit, LimiterIsOurs = s.LimiterIsOurs, LeftOut = s.LeftOut, GraphicsLikeAll = s.GraphicsLikeAll, Lights = s.Lights, Pad = s.Pad, Overlay = s.Overlay, VrrBefore = s.VrrBefore, BoostBefore = s.BoostBefore, HibernateBefore = s.HibernateBefore, Picture = s.Picture, Docked = s.Docked };
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public static void Save(PowerSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File)!);
            System.IO.File.WriteAllText(File + ".new", JsonSerializer.Serialize(settings, Options));
            System.IO.File.Move(File + ".new", File, true);
        }
        catch (Exception e) { Log.Add($"Settings not saved: {e.Message}"); }
    }
}
