using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using AtlasControl.Core;
using Microsoft.Win32;

namespace AtlasControl.Windows;

/// <param name="change">Does it, and writes down in the log what came of it.</param>
/// <param name="colours">Shows the picture again.</param>
internal sealed class SystemSettings(PowerSettings settings, Func<string, Func<string?>, string?> change, Func<string?> colours) : ISystem
{
    // The names of networks and devices stay out of the log.
    public WifiValues ReadWifi() { try { return Wifi.Read(true); } catch (Exception) { return new(false, []); } }
    public string? Connect(WifiNetwork to, string? password) => change("Wi-Fi connect", () => Wifi.Connect(to, password));
    public string? Disconnect() => change("Wi-Fi disconnect", Wifi.Leave);
    public string? Forget(string profile) => change("Wi-Fi forget", () => Wifi.Forget(profile));
    public string? AllowWifiList() => change("Location for the Wi-Fi networks", () =>
    {
        if (Wifi.AskLocation() is { } wrong) return wrong;
        if (settings.LocationBefore is null) { settings.LocationBefore = Wifi.MineNow(); Settings.Save(settings); }
        Wifi.SetMine(["Allow", "Allow"]);
        // The location service needs a moment to see it.
        for (var i = 0; i < 20; i++) { if (!Wifi.Read(true).Hidden) return null; Thread.Sleep(250); }
        return "Windows still hides them. Sign out and in again";
    });

    public List<FoundDevice> FindBluetooth() => Pairing.Found();
    public string? Pair(string id, Func<PairQuestion, string?> ask) => change("Bluetooth pair", () => Pairing.Pair(id, ask));
    public string? Unpair(string address) => change("Bluetooth remove", () => Pairing.Remove(address));

    public ScreenMore? ReadScreen() { try { return Picture.Scale is { } s ? new(s.Scales, s.Now, Picture.Hdr) : null; } catch (Exception) { return null; } }
    public string? SetScale(int percent) => change($"Size of text and apps {percent} %", () => Picture.SetScale(percent));
    public NightLight Night => settings.Night;
    public string? SetNight(NightLight night) => change($"Night light {night}", () =>
    {
        settings.Night = night;
        Settings.Save(settings);
        return colours();
    });

    public SleepTimes? ReadSleep() => PowerPlans.Times is var (screen, sleep) ? new(WindowsRules.Minutes(screen[0]), WindowsRules.Minutes(screen[1]), WindowsRules.Minutes(sleep[0]), WindowsRules.Minutes(sleep[1])) : null;
    public string? SetSleep(SleepTime which, int minutes) => change($"{which} {minutes} minutes", () =>
    {
        if (PowerPlans.Times is not var (screen, sleep)) return "it can't be read";
        var to = which <= SleepTime.ScreenBattery ? screen : sleep;
        to[(int)which % 2] = (uint)minutes * 60;
        return PowerPlans.SetTimes(which <= SleepTime.ScreenBattery, to);
    });

    private const string Look = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    // Windows is light when nothing is written down.
    public bool? Dark { get { using var key = Registry.CurrentUser.OpenSubKey(Look); return key?.GetValue("AppsUseLightTheme") is 0; } }
    public string? SetDark(bool on) => change($"Dark mode {(on ? "on" : "off")}", () =>
    {
        using (var key = Registry.CurrentUser.CreateSubKey(Look)) { key.SetValue("AppsUseLightTheme", on ? 0 : 1); key.SetValue("SystemUsesLightTheme", on ? 0 : 1); }
        SendMessageTimeoutW(0xFFFF, 0x1A, 0, "ImmersiveColorSet", 2, 300, out _);
        return null;
    });

    public string TimeZone => TimeZoneInfo.Local.Id;
    public string? SetTimeZone(string id) => change("Time zone", () =>
    {
        var code = Administrator.Run("tzutil.exe", "/s", id);
        TimeZoneInfo.ClearCachedData();
        return code == 0 && TimeZoneInfo.Local.Id == id ? null : $"Windows didn't allow it ({code})";
    });

    public List<StartupApp> ReadStartup() => Startup.Read();
    public string? SetStartup(StartupApp app, bool on) => change($"Startup app {(on ? "on" : "off")}", () => Startup.Set(app, on));

    private volatile UpdateValues _updates = new(UpdateStep.Nothing, [], false, null, null);
    private int _busy;
    public UpdateValues Updates => _updates.Step == UpdateStep.Installing ? _updates with { Doing = Windows.Updates.Doing ?? _updates.Doing } : _updates;

    public void LookForUpdates()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        _updates = _updates with { Step = UpdateStep.Looking, Wrong = null };
        Task.Run(() => { Look2(); _busy = 0; });
    }

    private void Look2() => change("Look for updates", () => { _updates = Windows.Updates.Ask(); return _updates.Wrong; });

    public string? InstallUpdates()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return "It is still busy";
        var before = _updates;
        _updates = before with { Step = UpdateStep.Installing, Doing = "Starting…", Wrong = null };
        var wrong = change("Install updates", Windows.Updates.Install);
        if (wrong is null) Look2(); else _updates = before with { Wrong = wrong };
        _busy = 0;
        return wrong;
    }

    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint SendMessageTimeoutW(nint window, uint message, nint w, string l, uint flags, uint wait, out nint result);
}

/// <summary>What starts when the user signs in. Off is written down the same way as Task Manager does it, and nothing is removed.</summary>
internal static class Startup
{
    private const string Run = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", Run32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", Notes = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
    private const string Store = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

    private static string NoteOf(StartupPlace place) => Notes + place switch { StartupPlace.All32 => "Run32", StartupPlace.UserFolder or StartupPlace.AllFolder => "StartupFolder", _ => "Run" };

    public static List<StartupApp> Read()
    {
        var all = new List<StartupApp>();
        void Keys(RegistryKey root, string at, StartupPlace place) { using var key = root.OpenSubKey(at); foreach (var id in key?.GetValueNames() ?? []) if (id.Length > 0 && id != "AtlasControl") Add(root, place, id); }
        void Files(Environment.SpecialFolder folder, RegistryKey root, StartupPlace place)
        {
            var at = Environment.GetFolderPath(folder);
            if (Directory.Exists(at)) foreach (var f in Directory.GetFiles(at)) if (!f.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)) Add(root, place, Path.GetFileName(f));
        }
        void Add(RegistryKey root, StartupPlace place, string id) { using var note = root.OpenSubKey(NoteOf(place)); all.Add(new(place, id, StartupRules.Name(id), StartupRules.IsOn(note?.GetValue(id) as byte[]))); }
        Keys(Registry.CurrentUser, Run, StartupPlace.User);
        Keys(Registry.LocalMachine, Run, StartupPlace.All);
        Keys(Registry.LocalMachine, Run32, StartupPlace.All32);
        Files(Environment.SpecialFolder.Startup, Registry.CurrentUser, StartupPlace.UserFolder);
        Files(Environment.SpecialFolder.CommonStartup, Registry.LocalMachine, StartupPlace.AllFolder);
        using (var store = Registry.CurrentUser.OpenSubKey(Store))
            foreach (var package in store?.GetSubKeyNames() ?? [])
            {
                using var p = store!.OpenSubKey(package);
                // 0 and 1 are off, 2 is on, and 3 and 4 are decided by someone else.
                foreach (var task in p?.GetSubKeyNames() ?? []) { using var t = p!.OpenSubKey(task); if (t?.GetValue("State") is int and >= 0 and <= 2 and var state) all.Add(new(StartupPlace.Store, $@"{package}\{task}", StartupRules.StoreName(package), state == 2)); }
            }
        return [.. all.OrderByDescending(a => a.On).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)];
    }

    public static string? Set(StartupApp app, bool on)
    {
        if (app.Place == StartupPlace.Store)
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"{Store}\{app.Id}", true);
            if (key is null) return "Windows doesn't know it any more";
            key.SetValue("State", on ? 2 : 1);
            if (!on) key.SetValue("LastDisabledTime", (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        }
        else if (app.NeedsAdministrator) { if (Administrator.Ask(["--startup", on ? "on" : "off", $"{app.Place}", app.Id], code => $"Windows didn't allow it ({code})") is { } wrong) return wrong; }
        else using (var key = Registry.CurrentUser.CreateSubKey(NoteOf(app.Place))) key.SetValue(app.Id, StartupRules.Note(on, DateTime.UtcNow), RegistryValueKind.Binary);
        return Read().FirstOrDefault(a => a.Place == app.Place && a.Id == app.Id)?.On == on ? null : "Windows kept the old setting";
    }

    /// <summary>The part that runs as administrator. Only for something that is in the list.</summary>
    public static int SetForAll(string place, string id, bool on)
    {
        try
        {
            if (!Enum.TryParse<StartupPlace>(place, out var at) || Read().FirstOrDefault(a => a.Place == at && a.Id == id) is not { NeedsAdministrator: true }) return 2;
            using var key = Registry.LocalMachine.CreateSubKey(NoteOf(at));
            key.SetValue(id, StartupRules.Note(on, DateTime.UtcNow), RegistryValueKind.Binary);
            return 0;
        }
        catch (Exception) { return 1; }
    }
}

/// <summary>Windows Update. Another start of this app asks it, so the memory it takes is free again afterwards.</summary>
internal static class Updates
{
    private const string Notes = @"SOFTWARE\AtlasControl\Updates";
    // No drivers, because Intel's has its own page, and no previews
    private const string Which = "IsInstalled=0 and IsHidden=0 and Type='Software' and BrowseOnly=0";

    /// <summary>What the part with administrator rights is doing.</summary>
    public static string? Doing { get { using var key = Registry.LocalMachine.OpenSubKey(Notes); return key?.GetValue("Doing") as string; } }

    public static UpdateValues Ask()
    {
        using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["--updates", "look"]) { RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8, UseShellExecute = false, CreateNoWindow = true })!;
        var answer = p.StandardOutput.ReadToEndAsync();
        if (!p.WaitForExit(300000)) { p.Kill(); return UpdateRules.Read("wrong\tWindows Update didn't answer"); }
        return UpdateRules.Read(answer.Result);
    }

    public static string? Install()
    {
        var code = 0;
        var wrong = Administrator.Ask(["--updates", "install"], c => { code = c; return UpdateRules.Why(unchecked((uint)c)); });
        return code == 3 ? null : wrong;
    }

    /// <summary>The part that runs on its own. 0 is done, and 3 is done when Windows restarts.</summary>
    public static int Run(bool install)
    {
        using var say = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        try
        {
            dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session", true)!)!;
            session.ClientApplicationID = "Atlas Control";
            dynamic found = session.CreateUpdateSearcher().Search(Which).Updates;
            dynamic system = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.SystemInfo", true)!)!;
            if (!install)
            {
                for (var i = 0; i < (int)found.Count; i++) say.WriteLine($"update\t{((string)found.Item(i).Title).ReplaceLineEndings(" ")}");
                if ((bool)system.RebootRequired) say.WriteLine("restart");
                say.WriteLine("done");
                return 0;
            }
            using var notes = Registry.LocalMachine.CreateSubKey(Notes, true, RegistryOptions.Volatile);
            var wrong = 0;
            for (int i = 0, count = found.Count; i < count; i++)
            {
                dynamic update = found.Item(i);
                if (!(bool)update.EulaAccepted) update.AcceptEula();
                dynamic one = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl", true)!)!;
                one.Add(update);
                void Doing(string what) => notes.SetValue("Doing", $"{what} {i + 1} of {count}: {update.Title}");
                Doing("Downloading");
                dynamic get = session.CreateUpdateDownloader();
                get.Updates = one;
                dynamic got = get.Download();
                // 2 is good, and 3 is good with a remark.
                if ((int)got.ResultCode is not (2 or 3)) { wrong = (int)got.HResult; continue; }
                Doing("Installing");
                dynamic put = session.CreateUpdateInstaller();
                put.Updates = one;
                dynamic done = put.Install();
                if ((int)done.ResultCode is not (2 or 3)) wrong = (int)done.GetUpdateResult(0).HResult;
            }
            return wrong != 0 ? wrong : (bool)system.RebootRequired ? 3 : 0;
        }
        catch (Exception e)
        {
            if (!install) say.WriteLine($"wrong\t{UpdateRules.Why(unchecked((uint)e.HResult))}");
            return e.HResult;
        }
        finally
        {
            if (install) try { Registry.LocalMachine.DeleteSubKey(Notes, false); PowerPlans.TidyNotes(); } catch (Exception) { }
        }
    }
}
