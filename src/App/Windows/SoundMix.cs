using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AtlasControl.Windows;

internal sealed record SoundMix(int Discord, int Others, int DiscordSessions, int OtherSessions);

internal static partial class Sound
{
    private static readonly Lock MixGate = new();
    private static readonly Dictionary<string, int> AppliedMix = [];

    internal static bool IsDiscordAudio(string? executable) => DiscordClient.IsOwnExecutable(executable);

    private static bool DiscordSession(uint pid)
    {
        if (pid == 0) return false;
        try { using var process = Process.GetProcessById((int)pid); return IsDiscordAudio(process.MainModule?.FileName); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    // Apply once per session and chosen level. New games inherit the chosen mix,
    // while subsequent adjustments in the Windows mixer are left alone.
    public static SoundMix Mix(int? discord = null, int? others = null, bool apply = false)
    {
        lock (MixGate)
        {
            var seen = new HashSet<string>();
            var levels = new[] { new List<int>(), new List<int>() };
            var all = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            try
            {
                Check(all.EnumAudioEndpoints(Out, 1, out var devices));
                try
                {
                    Check(devices.GetCount(out var count));
                    for (uint i = 0; i < count; i++)
                    {
                        Check(devices.Item(i, out var device));
                        try
                        {
                            var id = typeof(IAudioSessionManager2).GUID;
                            Check(device.Activate(ref id, 23, 0, out var manager));
                            try
                            {
                                Check(((IAudioSessionManager2)manager).GetSessionEnumerator(out var sessions));
                                try
                                {
                                    Check(sessions.GetCount(out var n));
                                    for (var j = 0; j < n; j++)
                                    {
                                        Check(sessions.GetSession(j, out var session));
                                        try
                                        {
                                            var control = (IAudioSessionControl2)session;
                                            if (control.GetState(out var state) < 0 || state == 2 || control.GetProcessId(out var pid) < 0) continue;
                                            Check(control.GetSessionInstanceIdentifier(out var key));
                                            var group = DiscordSession(pid) ? 0 : 1;
                                            var volume = (ISimpleAudioVolume)session;
                                            var target = group == 0 ? discord : others;
                                            seen.Add(key);
                                            if (apply && target is { } requested)
                                            {
                                                requested = Math.Clamp(requested, 0, 100);
                                                if (!AppliedMix.TryGetValue(key, out var previous) || previous != requested)
                                                {
                                                    Check(volume.SetMasterVolume(requested / 100f, ref _none));
                                                    AppliedMix[key] = requested;
                                                }
                                            }
                                            if (volume.GetMasterVolume(out var value) >= 0)
                                                levels[group].Add((int)Math.Round(value * 100));
                                        }
                                        catch (COMException) { /* A game can close while its session is read. */ }
                                        finally { Marshal.ReleaseComObject(session); }
                                    }
                                }
                                finally { Marshal.ReleaseComObject(sessions); }
                            }
                            finally { Marshal.ReleaseComObject(manager); }
                        }
                        catch (COMException) { /* An output can disconnect during enumeration. */ }
                        finally { Marshal.ReleaseComObject(device); }
                    }
                }
                finally { Marshal.ReleaseComObject(devices); }
            }
            finally { Marshal.ReleaseComObject(all); }
            if (apply)
                foreach (var key in AppliedMix.Keys.Where(k => !seen.Contains(k)).ToArray()) AppliedMix.Remove(key);
            return new(levels[0].DefaultIfEmpty(discord ?? 100).Max(), levels[1].DefaultIfEmpty(others ?? 100).Max(), levels[0].Count, levels[1].Count);
        }
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        void GetAudioSessionControl(); void GetSimpleAudioVolume();
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        void GetDisplayName(); void SetDisplayName(); void GetIconPath(); void SetIconPath();
        void GetGroupingParam(); void SetGroupingParam(); void RegisterAudioSessionNotification(); void UnregisterAudioSessionNotification();
        void GetSessionIdentifier();
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string identifier);
        [PreserveSig] int GetProcessId(out uint pid);
    }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float volume, ref Guid context);
        [PreserveSig] int GetMasterVolume(out float volume);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
