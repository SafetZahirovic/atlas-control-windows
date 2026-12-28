using System.ComponentModel;
using System.Runtime.InteropServices;
using AtlasControl.Core;
using Microsoft.Win32;

namespace AtlasControl.Windows;

/// <summary>Two settings of Windows' own power plan, and sleep, restart and shut down.</summary>
internal static class PowerPlans
{
    private static readonly Guid Cpu = new("54533251-82be-4824-96c1-47b60b740d00"), Sleep = new("238c9fa8-0aad-41ed-83f4-97be242c8f20");
    private static readonly Guid Boosting = new("be337238-0d82-4146-a960-4f3749d470c7"), Hibernating = new("9d7815a6-7ee4-497e-8888-515a05f02364");
    private const string Power = @"SYSTEM\CurrentControlSet\Control\Power", Fast = @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", Notes = @"SOFTWARE\AtlasControl\Hibernate";

    public static uint[]? Boost => Read(Cpu, Boosting);
    public static string? SetBoost(uint[] to) => Write(Cpu, Boosting, to);
    private static readonly Guid Video = new("7516b95f-f776-4464-8c53-06167f40cc99"), ScreenOff = new("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e"), Sleeping = new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");
    private static readonly Guid Buttons = new("4f971e89-eebd-4455-a8de-9e59040e7347"), PowerButton = new("7648efa3-dd9c-4e3e-b566-50f929386280");
    /// <summary>Seconds until the screen goes off, and until it sleeps. 0 is never.</summary>
    public static (uint[] Screen, uint[] Sleep)? Times => Read(Video, ScreenOff) is { } screen && Read(Sleep, Sleeping) is { } sleep ? (screen, sleep) : null;
    public static string? SetTimes(bool screen, uint[] to) => screen ? Write(Video, ScreenOff, to) : Write(Sleep, Sleeping, to);
    /// <summary>What the power button does: 0 nothing, 1 sleep, 2 hibernate, 3 shut down, 4 turn off the display.</summary>
    public static uint[]? PowerButtonAction => Read(Buttons, PowerButton);
    public static string? SetPowerButtonAction(uint[] to) => Write(Buttons, PowerButton, to);
    public static uint[]? Hibernate => Read(Sleep, Hibernating);
    public static string? SetHibernate(uint[] to) => Write(Sleep, Hibernating, to);

    /// <summary>With the charger, and without it.</summary>
    private static uint[]? Read(Guid group, Guid setting)
    {
        if (PowerGetActiveScheme(0, out var plan) != 0) return null;
        try { return PowerReadACValueIndex(0, plan, group, setting, out var ac) == 0 && PowerReadDCValueIndex(0, plan, group, setting, out var dc) == 0 ? [ac, dc] : null; }
        finally { LocalFree(plan); }
    }

    private static string? Write(Guid group, Guid setting, uint[] to)
    {
        if (PowerGetActiveScheme(0, out var plan) is var error && error != 0) return new Win32Exception((int)error).Message;
        try
        {
            error = PowerWriteACValueIndex(0, plan, group, setting, to[0]);
            if (error == 0) error = PowerWriteDCValueIndex(0, plan, group, setting, to[1]);
            // Windows only looks at it again when the plan is chosen.
            if (error == 0) error = PowerSetActiveScheme(0, plan);
            if (error != 0) return new Win32Exception((int)error).Message;
        }
        finally { LocalFree(plan); }
        return Read(group, setting)?.SequenceEqual(to) == true ? null : "Windows kept the old value";
    }

    public static bool HibernateReady { get { using var key = Registry.LocalMachine.OpenSubKey(Power); return key?.GetValue("HibernateEnabled") is 1; } }
    public static bool HibernateIsOurs { get { using var key = Registry.LocalMachine.OpenSubKey(Notes); return key is not null; } }

    public static string? AskHibernate(bool on) => Administrator.Ask(["--hibernate", on ? "on" : "off"], code => $"Windows can't hibernate here ({code})");

    /// <summary>The part that runs as administrator.</summary>
    /// <remarks>Hibernation also turns on Fast Startup, and then "Shut down" isn't a real one any more. That stays off, as it was.</remarks>
    public static int AllowHibernate(bool on)
    {
        try
        {
            if (on)
            {
                if (HibernateReady) return 0;
                using (var fast = Registry.LocalMachine.OpenSubKey(Fast, true))
                using (var notes = Registry.LocalMachine.CreateSubKey(Notes))
                {
                    notes.SetValue("FastStartup", fast?.GetValue("HiberbootEnabled") as int? ?? -1);
                    notes.Flush();
                    fast?.SetValue("HiberbootEnabled", 0);
                }
                if (Administrator.Run("powercfg.exe", "/hibernate", "on") == 0 && HibernateReady) return 0;
                Undo();
                return 2;
            }
            if (!HibernateIsOurs) return 0;
            if (Administrator.Run("powercfg.exe", "/hibernate", "off") != 0) return 3;
            Undo();
            return 0;
        }
        catch (Exception) { return 1; }
    }

    private static void Undo()
    {
        using (var notes = Registry.LocalMachine.OpenSubKey(Notes))
        using (var fast = Registry.LocalMachine.OpenSubKey(Fast, true))
            if (notes?.GetValue("FastStartup") is int before) { if (before < 0) fast?.DeleteValue("HiberbootEnabled", false); else fast?.SetValue("HiberbootEnabled", before); }
        Registry.LocalMachine.DeleteSubKey(Notes, false);
        TidyNotes();
    }

    /// <summary>Takes away the place for notes when nothing is in it.</summary>
    internal static void TidyNotes()
    {
        using (var ours = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\AtlasControl")) if (ours is not { ValueCount: 0, SubKeyCount: 0 }) return;
        Registry.LocalMachine.DeleteSubKey(@"SOFTWARE\AtlasControl", false);
    }

    public static string? Leave(Leaving how)
    {
        // Without force, so a program with something unsaved can still ask.
        if (how != Leaving.Sleep) return Administrator.Run("shutdown.exe", how == Leaving.Restart ? "/r" : "/s", "/t", "0") is var code and not 0 ? $"Windows didn't allow it ({code})" : null;
        // A device that sleeps with the network on goes to sleep when its screen is turned off.
        Native.PostMessageW(0xFFFF, 0x112, 0xF170, 2);
        return null;
    }

    [DllImport("powrprof")] private static extern uint PowerGetActiveScheme(nint root, out nint plan);
    [DllImport("powrprof")] private static extern uint PowerSetActiveScheme(nint root, nint plan);
    [DllImport("powrprof")] private static extern uint PowerReadACValueIndex(nint root, nint plan, in Guid group, in Guid setting, out uint value);
    [DllImport("powrprof")] private static extern uint PowerReadDCValueIndex(nint root, nint plan, in Guid group, in Guid setting, out uint value);
    [DllImport("powrprof")] private static extern uint PowerWriteACValueIndex(nint root, nint plan, in Guid group, in Guid setting, uint value);
    [DllImport("powrprof")] private static extern uint PowerWriteDCValueIndex(nint root, nint plan, in Guid group, in Guid setting, uint value);
    [DllImport("kernel32")] private static extern nint LocalFree(nint p);
}
