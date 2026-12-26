using System.ServiceProcess;
using AtlasControl.Core;
using Microsoft.Win32;

namespace AtlasControl.Windows;

/// <summary>Turns services from our list off and on again. How each one was is written down first.</summary>
internal static class ServiceSwitch
{
    private const string Notes = @"SOFTWARE\AtlasControl\Services", All = @"SYSTEM\CurrentControlSet\Services\";
    private const int NotOnTheList = 20, Needed = 21, NotChanged = 22, NoNote = 23;

    public static int? StartType(string id) { using var key = Registry.LocalMachine.OpenSubKey(All + id); return key?.GetValue("Start") as int?; }
    private static bool Delayed(string id) { using var key = Registry.LocalMachine.OpenSubKey(All + id); return key?.GetValue("DelayedAutostart") is 1; }
    public static string[] Off { get { using var notes = Registry.LocalMachine.OpenSubKey(Notes); return notes?.GetValueNames() ?? []; } }

    /// <param name="id">Null for all that were turned off here.</param>
    public static string? Ask(string? id, bool on) => Administrator.Ask(id is null ? ["--services-back"] : ["--service", on ? "on" : "off", id], code => code switch
    {
        NotOnTheList => "This service is not on the list",
        Needed => "Another service needs it",
        _ => $"Windows didn't allow it ({code})"
    });

    /// <summary>The part that runs as administrator. It checks everything again, because anyone can start it.</summary>
    public static int Set(string id, bool on)
    {
        try
        {
            if (!Services.CanSwitch(id) || StartType(id) is not { } start) return NotOnTheList;
            return on ? TurnOn(id) : TurnOff(id, start);
        }
        catch (Exception) { return 1; }
    }

    public static int AllBack()
    {
        var wrong = 0;
        foreach (var id in Off) if (Set(id, true) is var code and not 0) wrong = code;
        return wrong;
    }

    private static int TurnOff(string id, int start)
    {
        if (start == Services.Disabled) return 0;
        using var service = new ServiceController(id);
        // Something important can need it on this computer, whatever our list says.
        if (service.DependentServices.Any(d => StartType(d.ServiceName) is not Services.Disabled && !Services.CanSwitch(d.ServiceName))) return Needed;
        var running = service.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending;
        using (var notes = Registry.LocalMachine.CreateSubKey(Notes)) { notes.SetValue(id, new AcerNote(start, Delayed(id), running).ToString()); notes.Flush(); }
        if (Administrator.Run("sc.exe", "config", id, "start=", "disabled") != 0) { Forget(id); return NotChanged; }
        // Some don't stop until the next restart. That is fine.
        if (running && service.DependentServices.All(d => d.Status == ServiceControllerStatus.Stopped))
            try { service.Stop(); service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(8)); }
            catch (Exception e) when (e is InvalidOperationException or System.ServiceProcess.TimeoutException) { }
        return 0;
    }

    private static int TurnOn(string id)
    {
        AcerNote? note;
        using (var notes = Registry.LocalMachine.OpenSubKey(Notes)) note = AcerNote.Read(notes?.GetValue(id) as string);
        if (note is null) return NoNote;
        // If a Windows update turned it on already, that stays.
        if (StartType(id) == Services.Disabled && Administrator.Run("sc.exe", "config", id, "start=", note.StartWord) != 0) return NotChanged;
        // Without this it would only start with the next restart. It is on also when this doesn't work.
        if (note.Running) Administrator.Run("sc.exe", "start", id);
        Forget(id);
        return 0;
    }

    private static void Forget(string id)
    {
        using (var notes = Registry.LocalMachine.OpenSubKey(Notes, true)) { notes?.DeleteValue(id, false); if (notes is null or { ValueCount: > 0 }) return; }
        Registry.LocalMachine.DeleteSubKey(Notes, false);
        using (var ours = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\AtlasControl")) if (ours is not { ValueCount: 0, SubKeyCount: 0 }) return;
        Registry.LocalMachine.DeleteSubKey(@"SOFTWARE\AtlasControl", false);
    }
}
