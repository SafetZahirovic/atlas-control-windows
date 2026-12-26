using System.ComponentModel;
using System.Diagnostics;
using System.ServiceProcess;
using AtlasControl.Core;
using Microsoft.Win32;

namespace AtlasControl.Windows;

/// <summary>Turns off the parts of Acer's software that belong to PredatorSense, and turns them on again. Nothing is removed.</summary>
internal static class AcerSoftware
{
    // Care Center and the Device Enabling service are not part of PredatorSense, and drivers are never touched.
    private static readonly string[] Services = ["AASHHSvc", "AcerHandheld.Service", "AcerLightingServiceHH", "ALSSvc", "AcerServiceSvc"];
    private const string Task = @"\PredatorHandheldLauncher", Notes = @"SOFTWARE\AtlasControl\Acer", All = @"SYSTEM\CurrentControlSet\Services\";
    private static readonly string[] Programs = ["Handheld.Desktop", "Handheld.Widget", "AcerHardwareService", "AcerAgentService", "AcerLightingBackgroundApp", "AcerService", "OpenRGB"];

    private static int? StartType(string service) { using var key = Registry.LocalMachine.OpenSubKey(All + service); return key?.GetValue("Start") as int?; }
    private static bool Delayed(string service) { using var key = Registry.LocalMachine.OpenSubKey(All + service); return key?.GetValue("DelayedAutostart") is 1; }
    private static IEnumerable<string> Installed => Services.Where(s => StartType(s) is not null);

    public static AcerState State
    {
        get
        {
            using var notes = Registry.LocalMachine.OpenSubKey(Notes);
            var there = Installed.ToList();
            if (there.Count == 0) return AcerState.NotInstalled;
            if (notes is null) return AcerState.On;
            // 4 is turned off. An update can bring a part back.
            return there.All(s => StartType(s) == 4) ? AcerState.Off : AcerState.PartlyOff;
        }
    }

    /// <summary>Asks for administrator rights and does it. Returns what went wrong, or null.</summary>
    public static string? Ask(bool on)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--acer {(on ? "on" : "off")}") { UseShellExecute = true, Verb = "runas" })!;
            p.WaitForExit();
            return p.ExitCode == 0 ? null : on ? $"Some of it could not be turned on ({p.ExitCode}). Try again" : $"It did not work ({p.ExitCode}), so everything is as before";
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return "You said no to administrator rights"; }
        catch (Exception e) { return e.Message; }
    }

    /// <summary>The part that runs as administrator.</summary>
    public static int Set(bool on)
    {
        try
        {
            if (on) return TurnOn();
            Note();
            var wrong = TurnOff();
            // Half off is worse than on.
            if (wrong != 0) TurnOn();
            return wrong;
        }
        catch (Exception)
        {
            if (!on) try { TurnOn(); } catch (Exception) { }
            return 1;
        }
    }

    /// <summary>Writes down how everything was, before anything changes. What is written already stays, because that was the first time.</summary>
    private static void Note()
    {
        using var notes = Registry.LocalMachine.CreateSubKey(Notes);
        foreach (var s in Installed)
            if (notes.GetValue(s) is null && StartType(s) is { } start and not 4)
                notes.SetValue(s, new AcerNote(start, Delayed(s), IsRunning(s)).ToString());
        if (notes.GetValue(Task) is null && TaskIsOn() is { } task) notes.SetValue(Task, task ? "on" : "off");
        notes.Flush();
    }

    private static int TurnOff()
    {
        foreach (var s in Installed) if (Run("sc.exe", "config", s, "start=", "disabled") != 0) return 2;
        if (TaskIsOn() == true && Run("schtasks.exe", "/change", "/tn", Task, "/disable") != 0) return 3;
        foreach (var s in Installed)
        {
            using var service = new ServiceController(s);
            if (service.Status == ServiceControllerStatus.Stopped) continue;
            try { service.Stop(); } catch (InvalidOperationException) { }
            try { service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15)); }
            catch (System.ServiceProcess.TimeoutException) { return 4; }
        }
        // Most of them end with their service.
        Thread.Sleep(1500);
        foreach (var p in Programs.SelectMany(Process.GetProcessesByName))
            using (p) try { if (IsAcers(p.MainModule?.FileName)) p.Kill(); } catch (Exception) { }
        return 0;
    }

    private static int TurnOn()
    {
        var wrong = 0;
        using (var notes = Registry.LocalMachine.OpenSubKey(Notes))
        {
            if (notes is null) return 0;
            var before = Installed.Select(s => (Name: s, Note: AcerNote.Read(notes.GetValue(s) as string))).Where(x => x.Note is not null).ToList();
            foreach (var (name, note) in before) if (Run("sc.exe", "config", name, "start=", note!.StartWord) != 0) wrong = 5;
            if (notes.GetValue(Task) as string == "on" && TaskIsOn() == false && Run("schtasks.exe", "/change", "/tn", Task, "/enable") != 0) wrong = 6;
            // 1056 is running already
            foreach (var (name, note) in before) if (note!.Running && Run("sc.exe", "start", name) is not (0 or 1056)) wrong = 7;
        }
        if (wrong == 0) Registry.LocalMachine.DeleteSubKeyTree(Notes, false);
        return wrong;
    }

    // The same names can belong to someone else, like OpenRGB.
    private static bool IsAcers(string? path) => path is not null && (path.Contains(@"\DriverStore\FileRepository\", StringComparison.OrdinalIgnoreCase) || path.Contains("PredatorHandheld", StringComparison.OrdinalIgnoreCase) || path.Contains("PredatorSense", StringComparison.OrdinalIgnoreCase));

    private static bool IsRunning(string name)
    {
        using var service = new ServiceController(name);
        return service.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending;
    }

    /// <summary>Null when there is no such task.</summary>
    private static bool? TaskIsOn()
    {
        using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), ["/query", "/tn", Task, "/xml"]) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true })!;
        p.ErrorDataReceived += (_, _) => { };
        p.BeginErrorReadLine();
        var xml = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) return null;
        var settings = xml.IndexOf("<Settings>", StringComparison.Ordinal);
        return settings < 0 || !xml[settings..].Contains("<Enabled>false</Enabled>", StringComparison.OrdinalIgnoreCase);
    }

    private static int Run(string file, params string[] words)
    {
        using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, file), words) { CreateNoWindow = true, UseShellExecute = false })!;
        p.WaitForExit();
        return p.ExitCode;
    }
}
