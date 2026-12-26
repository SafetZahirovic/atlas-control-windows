using System.ComponentModel;
using System.Diagnostics;

namespace AtlasControl.Windows;

internal static class Administrator
{
    /// <summary>Starts this app again with administrator rights and waits. Returns what went wrong, or null.</summary>
    public static string? Ask(IEnumerable<string> words, Func<int, string> why)
    {
        try
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" };
            foreach (var w in words) start.ArgumentList.Add(w);
            using var p = Process.Start(start)!;
            p.WaitForExit();
            return p.ExitCode == 0 ? null : why(p.ExitCode);
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return "You said no to administrator rights"; }
        catch (Exception e) { return e.Message; }
    }

    /// <summary>Runs a program of Windows, and returns its code.</summary>
    public static int Run(string file, params string[] words)
    {
        using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, file), words) { CreateNoWindow = true, UseShellExecute = false })!;
        p.WaitForExit();
        return p.ExitCode;
    }
}
