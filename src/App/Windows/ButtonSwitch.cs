using System.ComponentModel;
using System.Diagnostics;
using AtlasControl.Core;
using Microsoft.Win32;

namespace AtlasControl.Windows;

/// <summary>Lets the Predator button open only Atlas Control. Acer's own files and services stay as they are.</summary>
/// <remarks>Uses Windows' setting to run another program in place of the launcher ("Image File Execution Options").</remarks>
internal static class ButtonSwitch
{
    private const string Key = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\" + LauncherCall.FileName;
    private const string Helper = "AtlasControl.Launcher.exe";
    private static readonly string Programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    // Only administrators can write there, so no other program can put itself in its place.
    private static readonly string Folder = Path.Combine(Programs, "AtlasControl"), Installed = Path.Combine(Folder, Helper);
    private static string Command => $"\"{Installed}\"";

    /// <summary>Null when this device has no such launcher.</summary>
    public static bool? IsOn => File.Exists(Path.Combine(Programs, "PredatorHandheld", "Prerequisites", LauncherCall.FileName)) ? Current() == Command : null;

    private static string? Current()
    {
        using var key = Registry.LocalMachine.OpenSubKey(Key);
        return key?.GetValue("Debugger") as string;
    }

    /// <summary>Asks for administrator rights and does it. Returns what went wrong, or null.</summary>
    public static string? Ask(bool on)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--button {(on ? "on" : "off")}") { UseShellExecute = true, Verb = "runas" })!;
            p.WaitForExit();
            return IsOn == on ? null : p.ExitCode == 3 ? "Another program already uses this setting" : "It did not work";
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return "You said no to administrator rights"; }
        catch (Exception e) { return e.Message; }
    }

    /// <summary>The part that runs as administrator.</summary>
    public static int Set(bool on)
    {
        try
        {
            var now = Current();
            // Someone else's choice is not ours to change.
            if (now is not null && now != Command) return 3;
            if (on)
            {
                Directory.CreateDirectory(Folder);
                File.Copy(Path.Combine(AppContext.BaseDirectory, Helper), Installed, true);
                using var key = Registry.LocalMachine.CreateSubKey(Key);
                key.SetValue("Debugger", Command);
                return 0;
            }
            using (var key = Registry.LocalMachine.OpenSubKey(Key, true)) key?.DeleteValue("Debugger", false);
            bool empty;
            using (var key = Registry.LocalMachine.OpenSubKey(Key)) empty = key is { ValueCount: 0, SubKeyCount: 0 };
            if (empty) Registry.LocalMachine.DeleteSubKey(Key, false);
            File.Delete(Installed);
            if (Directory.Exists(Folder) && !Directory.EnumerateFileSystemEntries(Folder).Any()) Directory.Delete(Folder);
            return 0;
        }
        catch (Exception) { return 1; }
    }
}
