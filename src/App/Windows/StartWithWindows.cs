using Microsoft.Win32;

namespace AtlasControl.Windows;

/// <summary>Starts the app when the user signs in. Shows up in Windows' own list of startup apps too.</summary>
internal static class StartWithWindows
{
    private const string Key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", Name = "AtlasControl";
    private static string Command => $"\"{Environment.ProcessPath}\" --quiet";

    public static bool IsOn { get { using var key = Registry.CurrentUser.OpenSubKey(Key); return key?.GetValue(Name) as string == Command; } }

    public static void Set(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        if (on) key.SetValue(Name, Command); else key.DeleteValue(Name, false);
        Log.Add($"Start with Windows: {(on ? "on" : "off")}");
    }
}
