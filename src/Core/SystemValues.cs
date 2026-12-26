using System.Security;
using System.Security.Cryptography;
using System.Text;

namespace AtlasControl.Core;

// ---- Wi-Fi ---------------------------------------------------------------

public enum WifiLock { Open, Password, Work }

/// <summary>A Wi-Fi network that is near, or that is saved.</summary>
/// <param name="Signal">0 to 100, or null when Windows doesn't say if it is near.</param>
/// <param name="Profile">The name Windows saved it under, or null.</param>
/// <param name="Kind">Windows' number for how it is protected.</param>
public sealed record WifiNetwork(string Name, int? Signal, WifiLock Lock, string? Profile, bool Connected, int Kind = 0);

/// <param name="Hidden">Windows hides the networks, because location is off.</param>
public sealed record WifiValues(bool Hidden, IReadOnlyList<WifiNetwork> Networks)
{
    public string Key() => $"{Hidden} {string.Join("|", Networks.Select(n => n with { Signal = n.Signal is { } s ? WifiRules.Bars(s) : null }))}";
}

public static class WifiRules
{
    private const int Wpa2 = 7, Wpa3 = 9, Owe = 10, Open = 1;

    public static WifiLock LockOf(bool secured, int kind) => !secured || kind is Open or Owe ? WifiLock.Open : kind is Wpa2 or Wpa3 ? WifiLock.Password : WifiLock.Work;

    public static int Bars(int signal) => signal >= 75 ? 4 : signal >= 50 ? 3 : signal >= 25 ? 2 : 1;
    public static string Strength(int signal) => Bars(signal) switch { 4 => "Strong", 3 => "Good", 2 => "Weak", _ => "Very weak" };

    /// <summary>Windows lists a saved network twice, with and without what was saved.</summary>
    public static List<WifiNetwork> Merge(IEnumerable<WifiNetwork> seen) => seen
        .Where(n => n.Name.Length > 0).GroupBy(n => n.Name, StringComparer.Ordinal)
        .Select(g => g.OrderByDescending(n => n.Connected).ThenByDescending(n => n.Profile is not null).First() with { Signal = g.Max(n => n.Signal) })
        .OrderByDescending(n => n.Connected).ThenByDescending(n => n.Profile is not null).ThenByDescending(n => n.Signal is { } s ? Bars(s) : 0).ThenBy(n => n.Name, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Wi-Fi allows 8 to 63 plain characters, or 64 that are a key.</summary>
    public static bool Fits(string password) => password.Length is >= 8 and <= 63 && password.All(c => c is >= ' ' and <= '~') || password.Length == 64 && password.All(Uri.IsHexDigit);

    /// <summary>What Windows saves for a network.</summary>
    public static string Profile(WifiNetwork n, string? password)
    {
        var name = SecurityElement.Escape(n.Name);
        var (how, code) = n.Kind switch { Wpa3 => ("WPA3SAE", "AES"), Wpa2 => ("WPA2PSK", "AES"), Owe => ("OWE", "AES"), _ => ("open", "none") };
        var mixed = n.Kind == Wpa3 ? "<transitionMode xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v4\">true</transitionMode>" : "";
        var key = password is null ? "" : $"<sharedKey><keyType>{(password.Length == 64 ? "networkKey" : "passPhrase")}</keyType><protected>false</protected><keyMaterial>{SecurityElement.Escape(password)}</keyMaterial></sharedKey>";
        return $"<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\"><name>{name}</name><SSIDConfig><SSID><hex>{Convert.ToHexString(Encoding.UTF8.GetBytes(n.Name))}</hex><name>{name}</name></SSID></SSIDConfig><connectionType>ESS</connectionType><connectionMode>auto</connectionMode><MSM><security><authEncryption><authentication>{how}</authentication><encryption>{code}</encryption><useOneX>false</useOneX>{mixed}</authEncryption>{key}</security></MSM></WLANProfile>";
    }
}

// ---- Bluetooth -----------------------------------------------------------

/// <summary>A device that is near and not paired.</summary>
public sealed record FoundDevice(string Id, string Name);

public enum PairAsk { Same, Type, Show }
/// <summary>What Windows wants to know while it pairs.</summary>
public sealed record PairQuestion(PairAsk Ask, string Pin);

public static class PairRules
{
    /// <summary>Things without a name are beacons, tags and the neighbour's television.</summary>
    public static List<FoundDevice> Shown(IEnumerable<FoundDevice> found) => found
        .Where(f => f.Name.Trim().Length > 0 && !f.Name.StartsWith("Bluetooth ", StringComparison.OrdinalIgnoreCase))
        .GroupBy(f => Address(f.Id)).Select(g => g.First()).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>"Bluetooth#Bluetooth00:11:22:33:44:55-aa:bb:cc:dd:ee:ff" is the device AABBCCDDEEFF.</summary>
    public static string Address(string id) => id[(id.LastIndexOf('-') + 1)..].Replace(":", "").ToUpperInvariant();

    public static string? Wrong(int status) => status switch
    {
        0 or 3 => null,
        1 => "It isn't ready. Put it in pairing mode",
        4 or 8 => "The device said no",
        5 => "The device has too many connections already",
        7 or 14 => "It took too long. Put it in pairing mode and try again",
        9 => "The code was wrong",
        15 => "Windows is still busy with it",
        17 => "You said no",
        _ => $"Windows couldn't pair it ({status}). Put it in pairing mode and try again"
    };

    /// <summary>Windows makes the number of such a type from its name.</summary>
    public static Guid TypeId(string name)
    {
        var hash = SHA1.HashData([.. new Guid("11f47ad5-7b73-42c0-abae-878b1e16adee").ToByteArray(true), .. Encoding.UTF8.GetBytes(name)])[..16];
        hash[6] = (byte)(hash[6] & 0x0F | 0x50);
        hash[8] = (byte)(hash[8] & 0x3F | 0x80);
        return new(hash, true);
    }
}

// ---- Screen, sleep, startup ----------------------------------------------

public enum NightLight { Off, On, Evening }

/// <param name="Scales">What Windows offers for the size of text and apps, in percent.</param>
public sealed record ScreenMore(IReadOnlyList<int> Scales, int Scale, bool? Hdr);

public static class SizeRules
{
    private static readonly int[] All = [100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500];

    /// <summary>Windows counts in steps from the size it recommends.</summary>
    public static (int[] Scales, int Now)? From(int least, int now, int most)
    {
        var usual = -least;
        return least > 0 || now < least || now > most || usual + most >= All.Length ? null : (All[..(usual + most + 1)], All[usual + now]);
    }

    public static int? Step(int least, int most, int percent) => Array.IndexOf(All, percent) + least is var step && Array.IndexOf(All, percent) >= 0 && step <= most ? step : null;
}

public static class NightRules
{
    public const int From = 20, To = 7;
    public static bool IsOn(NightLight night, DateTime now) => night == NightLight.On || night == NightLight.Evening && (now.Hour >= From || now.Hour < To);
}

/// <summary>Minutes, and 0 is never. First with the charger, then without.</summary>
public sealed record SleepTimes(int ScreenCharger, int ScreenBattery, int SleepCharger, int SleepBattery);
public enum SleepTime { ScreenCharger, ScreenBattery, SleepCharger, SleepBattery }

public enum StartupPlace { User, UserFolder, All, All32, AllFolder, Store }
/// <param name="Id">What Windows calls it.</param>
public sealed record StartupApp(StartupPlace Place, string Id, string Name, bool On)
{
    public bool NeedsAdministrator => Place is StartupPlace.All or StartupPlace.All32 or StartupPlace.AllFolder;
}

public static class StartupRules
{
    /// <summary>An even first number is on. Nothing written down is on too.</summary>
    public static bool IsOn(byte[]? note) => note is not { Length: > 0 } || note[0] % 2 == 0;
    public static byte[] Note(bool on, DateTime now) => on ? [2, .. new byte[11]] : [3, 0, 0, 0, .. BitConverter.GetBytes(now.ToFileTimeUtc())];
    /// <summary>"Microsoft.GamingApp_8wekyb3d8bbwe" has no better name that is quick to read.</summary>
    public static string StoreName(string package)
    {
        var name = package.Split('_')[0];
        name = name[(name.IndexOf('.') + 1)..];
        return name switch { "GamingApp" => "Xbox", "XboxGamingOverlay" => "Game Bar", _ => System.Text.RegularExpressions.Regex.Replace(name.Replace('.', ' '), "(?<=[a-z])(?=[A-Z])", " ") };
    }
    /// <summary>"MicrosoftEdgeAutoLaunch_2FF97580ECC0…" without the part nobody can read.</summary>
    public static string Name(string id) => System.Text.RegularExpressions.Regex.Replace(id, "_[0-9A-Fa-f]{16,}$", "") is "MicrosoftEdgeAutoLaunch" ? "Microsoft Edge" : System.Text.RegularExpressions.Regex.Replace(id, "_[0-9A-Fa-f]{16,}$|\\.lnk$", "");
}

// ---- Windows Update ------------------------------------------------------

public enum UpdateStep { Nothing, Looking, Looked, Installing }

/// <param name="Doing">What is going on right now.</param>
public sealed record UpdateValues(UpdateStep Step, IReadOnlyList<string> Titles, bool Restart, string? Doing, string? Wrong)
{
    public string Key() => $"{this with { Titles = [] }} {string.Join("|", Titles)}";
}

public static class UpdateRules
{
    /// <summary>The answer of the part that asks Windows Update, line by line.</summary>
    public static UpdateValues Read(string answer)
    {
        List<string> titles = [];
        var (restart, done, wrong) = (false, false, (string?)null);
        foreach (var line in answer.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('\t', 2);
            switch (parts[0])
            {
                case "update" when parts.Length == 2: titles.Add(parts[1]); break;
                case "restart": restart = true; break;
                case "wrong" when parts.Length == 2: wrong = parts[1]; break;
                case "done": done = true; break;
            }
        }
        return new(UpdateStep.Looked, titles, restart, null, wrong ?? (done ? null : "Windows Update didn't answer"));
    }

    public static string Why(uint code) => code switch
    {
        0x8024402C or 0x80072EE7 or 0x80072EFD or 0x8024401C => "There is no internet connection",
        0x80240016 or 0x8024000E => "Windows is installing something else. Try again later",
        0x80070422 => "The Windows Update service is turned off",
        0x80070643 => "An installer of Windows failed",
        _ => $"Windows Update says 0x{code:X8}"
    };
}
