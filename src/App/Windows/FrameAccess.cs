using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using AtlasControl.Core;
using Microsoft.Win32;

namespace AtlasControl.Windows;

/// <summary>Lets this user hear about frames, by joining Windows' own group for it. Intel's software often did that already.</summary>
internal static class FrameAccess
{
    private const string Group = "S-1-5-32-559", Notes = @"SOFTWARE\AtlasControl", Note = "FramesFor";

    public static FrameRight State
    {
        get
        {
            using var me = WindowsIdentity.GetCurrent();
            using var key = Registry.LocalMachine.OpenSubKey(Notes);
            var ours = key?.GetValue(Note) as string == me.User!.Value;
            var has = new WindowsPrincipal(me).IsInRole(new SecurityIdentifier(Group)) || new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator);
            return has ? ours ? FrameRight.Ours : FrameRight.Had : ours ? FrameRight.AfterSignIn : FrameRight.No;
        }
    }

    /// <summary>Asks for administrator rights and does it. Returns what went wrong, or null.</summary>
    public static string? Ask(bool on)
    {
        try
        {
            using var me = WindowsIdentity.GetCurrent();
            // Another account can be the one that answers.
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--frames {(on ? "on" : "off")} {me.User!.Value}") { UseShellExecute = true, Verb = "runas" })!;
            p.WaitForExit();
            return p.ExitCode == 0 ? null : "It did not work";
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return "You said no to administrator rights"; }
        catch (Exception e) { return e.Message; }
    }

    /// <summary>The part that runs as administrator.</summary>
    public static int Set(bool on, string user)
    {
        try
        {
            var sid = new SecurityIdentifier(user);
            // The group has another name in other languages.
            var name = ((NTAccount)new SecurityIdentifier(Group).Translate(typeof(NTAccount))).Value.Split('\\')[^1];
            var bytes = new byte[sid.BinaryLength];
            sid.GetBinaryForm(bytes, 0);
            var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            {
                var member = pin.AddrOfPinnedObject();
                using var key = Registry.LocalMachine.CreateSubKey(Notes);
                if (on)
                {
                    var e = NetLocalGroupAddMembers(null, name, 0, ref member, 1);
                    // Someone else added it before, so it isn't ours to take away.
                    if (e == 1378) return 0;
                    if (e != 0) return 1;
                    key.SetValue(Note, user);
                    return 0;
                }
                if (key.GetValue(Note) as string != user) return 1;
                if (NetLocalGroupDelMembers(null, name, 0, ref member, 1) is not (0 or 1377)) return 1;
                key.DeleteValue(Note, false);
                return 0;
            }
            finally { pin.Free(); }
        }
        catch (Exception) { return 1; }
    }

    [DllImport("netapi32", CharSet = CharSet.Unicode)] private static extern uint NetLocalGroupAddMembers(string? computer, string group, uint level, ref nint members, uint count);
    [DllImport("netapi32", CharSet = CharSet.Unicode)] private static extern uint NetLocalGroupDelMembers(string? computer, string group, uint level, ref nint members, uint count);
}
