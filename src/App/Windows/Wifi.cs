using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using AtlasControl.Core;
using Microsoft.Win32;

namespace AtlasControl.Windows;

/// <summary>Finds Wi-Fi networks and connects to them, with Windows' own functions.</summary>
/// <remarks>A password goes straight to Windows. It is never written down here, and neither are the names of networks.</remarks>
internal static unsafe class Wifi
{
    private const string Location = @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location", Notes = @"SOFTWARE\AtlasControl\Location";
    private const uint AccessDenied = 5;
    private const int Connected = 1, Disconnected = 4;
    private static long _scanned;

    public static WifiValues Read(bool scan) => With((wlan, card) =>
    {
        if (scan && Environment.TickCount64 - _scanned > 8000)
        {
            _scanned = Environment.TickCount64;
            _ = WlanScan(wlan, card, 0, 0, 0);
        }
        var seen = Near(wlan, card);
        return seen is null ? new WifiValues(true, Saved(wlan, card)) : new WifiValues(false, WifiRules.Merge(seen));
    });

    /// <summary>Null when Windows hides them.</summary>
    private static List<WifiNetwork>? Near(nint wlan, Guid card)
    {
        var error = WlanGetAvailableNetworkList(wlan, card, 0, 0, out var list);
        if (error == AccessDenied) return null;
        Check(error);
        try
        {
            var seen = new List<WifiNetwork>();
            var count = *(int*)list;
            for (var i = 0; i < count; i++)
            {
                // WLAN_AVAILABLE_NETWORK has 628 bytes, after two numbers.
                var n = (byte*)list + 8 + 628 * i;
                var length = Math.Min(*(int*)(n + 512), 32);
                var (kind, flags) = (*(int*)(n + 612), *(int*)(n + 620));
                var profile = Marshal.PtrToStringUni((nint)n)!;
                seen.Add(new(Encoding.UTF8.GetString(n + 516, length), *(int*)(n + 604), WifiRules.LockOf(*(int*)(n + 608) != 0, kind), profile.Length > 0 ? profile : null, (flags & 1) != 0, kind));
            }
            return seen;
        }
        finally { WlanFreeMemory(list); }
    }

    private static List<WifiNetwork> Saved(nint wlan, Guid card)
    {
        if (WlanGetProfileList(wlan, card, 0, out var list) != 0) return [];
        try
        {
            // WLAN_PROFILE_INFO: 256 letters and a number
            return [.. Enumerable.Range(0, *(int*)list).Select(i => Marshal.PtrToStringUni(list + 8 + 516 * i)!).Select(name => new WifiNetwork(name, null, WifiLock.Password, name, false))];
        }
        finally { WlanFreeMemory(list); }
    }

    public static string? Connect(WifiNetwork to, string? password) => With((wlan, card) =>
    {
        var profile = to.Profile ?? to.Name;
        var added = to.Profile is null;
        if (added)
        {
            Check(WlanSetProfile(wlan, card, 0, WifiRules.Profile(to, password), 0, true, 0, out var reason), reason);
        }
        // WLAN_CONNECTION_PARAMETERS: mode 0 is a saved profile, and kind 1 an ordinary network
        string? wrong;
        fixed (char* name = profile)
        {
            var how = new Connection { Profile = name, Kind = 1 };
            var error = WlanConnect(wlan, card, &how, 0);
            wrong = error == 0 ? Wait(wlan, card, to) : new Win32Exception((int)error).Message;
        }
        // A wrong password must not stay. Without this, Windows would keep trying it.
        if (wrong is not null && added) _ = WlanDeleteProfile(wlan, card, profile, 0);
        return wrong is null ? null : password is null ? wrong : $"{wrong}. Check the password";
    });

    private static string? Wait(nint wlan, Guid card, WifiNetwork to)
    {
        var quiet = 0;
        for (var end = Environment.TickCount64 + 25000; Environment.TickCount64 < end;)
        {
            Thread.Sleep(500);
            var state = State(wlan);
            if (state == Connected && (Near(wlan, card) is not { } near || near.Any(n => n.Connected && n.Name == to.Name))) return null;
            // Between the steps of connecting it can look disconnected for a moment.
            quiet = state == Disconnected ? quiet + 1 : 0;
            if (quiet > 8) break;
        }
        return "It did not connect";
    }

    public static string? Leave() => With((wlan, card) => { Check(WlanDisconnect(wlan, card, 0)); return (string?)null; });
    public static string? Forget(string profile) => With((wlan, card) => { Check(WlanDeleteProfile(wlan, card, profile, 0)); return (string?)null; });

    // ---- Location ------------------------------------------------------------

    private static readonly string[] Mine = [Location, Location + @"\NonPackaged"];

    /// <summary>What this user had for apps, and for programs.</summary>
    public static string?[] MineNow() => [.. Mine.Select(k => { using var key = Registry.CurrentUser.OpenSubKey(k); return key?.GetValue("Value") as string; })];

    public static void SetMine(string?[] to)
    {
        for (var i = 0; i < Mine.Length && i < to.Length; i++)
        {
            using var key = Registry.CurrentUser.CreateSubKey(Mine[i]);
            if (to[i] is { } v) key.SetValue("Value", v); else key.DeleteValue("Value", false);
        }
    }

    public static bool LocationIsOurs { get { using var key = Registry.LocalMachine.OpenSubKey(Notes); return key is not null; } }
    public static string? AskLocation() { using var key = Registry.LocalMachine.OpenSubKey(Location); return key?.GetValue("Value") as string == "Allow" ? null : Administrator.Ask(["--location", "on"], code => $"Windows didn't allow it ({code})"); }

    /// <summary>The part that runs as administrator.</summary>
    public static int SetLocation(bool on)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(Location, true);
            if (key is null) return 2;
            if (on)
            {
                using (var notes = Registry.LocalMachine.CreateSubKey(Notes)) if (notes.GetValue("Before") is null) notes.SetValue("Before", key.GetValue("Value") as string ?? "");
                key.SetValue("Value", "Allow");
                return 0;
            }
            using (var notes = Registry.LocalMachine.OpenSubKey(Notes))
            {
                if (notes is null) return 0;
                if (notes.GetValue("Before") is string { Length: > 0 } before) key.SetValue("Value", before); else key.DeleteValue("Value", false);
            }
            Registry.LocalMachine.DeleteSubKey(Notes, false);
            PowerPlans.TidyNotes();
            return 0;
        }
        catch (Exception) { return 1; }
    }

    // ---- Windows -------------------------------------------------------------

    private static T With<T>(Func<nint, Guid, T> what)
    {
        Check(WlanOpenHandle(2, 0, out _, out var wlan));
        try { return what(wlan, Card(wlan).Id); }
        finally { _ = WlanCloseHandle(wlan, 0); }
    }

    /// <summary>The first one. This device has only one.</summary>
    private static (Guid Id, int State) Card(nint wlan)
    {
        Check(WlanEnumInterfaces(wlan, 0, out var list));
        try
        {
            if (*(int*)list == 0) throw new InvalidOperationException("Windows finds no Wi-Fi here");
            return (*(Guid*)(list + 8), *(int*)(list + 8 + 16 + 512));
        }
        finally { WlanFreeMemory(list); }
    }

    private static int State(nint wlan) => Card(wlan).State;

    private static void Check(uint error, uint reason = 0)
    {
        if (error == 0) return;
        if (reason != 0)
        {
            var text = new char[512];
            if (WlanReasonCodeToString(reason, (uint)text.Length, text, 0) == 0) throw new InvalidOperationException(new string(text).TrimEnd('\0'));
        }
        throw new Win32Exception((int)error);
    }

    private struct Connection { public int Mode; public char* Profile; public nint Ssid, Near; public int Kind; public uint Flags; }

    [DllImport("wlanapi")] private static extern uint WlanOpenHandle(uint version, nint none, out uint agreed, out nint wlan);
    [DllImport("wlanapi")] private static extern uint WlanCloseHandle(nint wlan, nint none);
    [DllImport("wlanapi")] private static extern uint WlanEnumInterfaces(nint wlan, nint none, out nint list);
    [DllImport("wlanapi")] private static extern uint WlanScan(nint wlan, in Guid card, nint ssid, nint more, nint none);
    [DllImport("wlanapi")] private static extern uint WlanGetAvailableNetworkList(nint wlan, in Guid card, uint flags, nint none, out nint list);
    [DllImport("wlanapi")] private static extern uint WlanGetProfileList(nint wlan, in Guid card, nint none, out nint list);
    [DllImport("wlanapi", CharSet = CharSet.Unicode)] private static extern uint WlanSetProfile(nint wlan, in Guid card, uint flags, string xml, nint security, bool overwrite, nint none, out uint reason);
    [DllImport("wlanapi", CharSet = CharSet.Unicode)] private static extern uint WlanDeleteProfile(nint wlan, in Guid card, string name, nint none);
    [DllImport("wlanapi")] private static extern uint WlanConnect(nint wlan, in Guid card, Connection* how, nint none);
    [DllImport("wlanapi")] private static extern uint WlanDisconnect(nint wlan, in Guid card, nint none);
    [DllImport("wlanapi", CharSet = CharSet.Unicode)] private static extern uint WlanReasonCodeToString(uint reason, uint size, [Out] char[] text, nint none);
    [DllImport("wlanapi")] private static extern void WlanFreeMemory(nint memory);
}
