using System.Runtime.InteropServices;
using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Volume, microphone, and where the sound comes from.</summary>
internal static partial class Sound
{
    private const int Out = 0, In = 1, Usual = 0;
    private static Guid _none;

    public static (int? Volume, bool? Microphone, List<SoundOutput> Outputs, string? Output) Read()
    {
        var all = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        try
        {
            var outputs = new List<SoundOutput>();
            string? now = null;
            int? volume = null;
            if (all.GetDefaultAudioEndpoint(Out, Usual, out var speaker) == 0)
            {
                speaker.GetId(out now);
                var v = Level(speaker);
                if (v.GetMasterVolumeLevelScalar(out var level) == 0 && v.GetMute(out var quiet) == 0) volume = quiet ? 0 : (int)Math.Round(level * 100);
            }
            if (all.EnumAudioEndpoints(Out, 1, out var list) == 0 && list.GetCount(out var n) == 0)
                for (uint i = 0; i < n; i++)
                    if (list.Item(i, out var d) == 0 && d.GetId(out var id) == 0) outputs.Add(new(id, Name(d)));
            bool? mic = null;
            if (all.GetDefaultAudioEndpoint(In, Usual, out var microphone) == 0 && Level(microphone).GetMute(out var muted) == 0) mic = !muted;
            return (volume, mic, outputs, now);
        }
        finally { Marshal.ReleaseComObject(all); }
    }

    public static void SetVolume(int percent)
    {
        var v = Level(Default(Out));
        Check(v.SetMasterVolumeLevelScalar(Math.Clamp(percent, 0, 100) / 100f, ref _none));
        // Moving the slider also ends "mute", as in Windows.
        Check(v.SetMute(percent == 0, ref _none));
    }

    public static void SetMicrophone(bool on) => Check(Level(Default(In)).SetMute(!on, ref _none));

    /// <summary>Windows has no official way for this. Other sound programs use the same one.</summary>
    public static void SetOutput(string id)
    {
        var p = (IPolicyConfig)new PolicyConfig();
        // For everything: programs, media and calls
        for (var role = 0; role < 3; role++) Check(p.SetDefaultEndpoint(id, role));
    }

    private static IMMDevice Default(int way) { Check(((IMMDeviceEnumerator)new MMDeviceEnumerator()).GetDefaultAudioEndpoint(way, Usual, out var d)); return d; }
    private static void Check(int error) => Marshal.ThrowExceptionForHR(error);
    private static IAudioEndpointVolume Level(IMMDevice d) { var id = typeof(IAudioEndpointVolume).GUID; Check(d.Activate(ref id, 23, 0, out var v)); return (IAudioEndpointVolume)v; }

    private static string Name(IMMDevice d)
    {
        if (d.OpenPropertyStore(0, out var store) != 0) return "Unknown";
        var key = new PropertyKey { Group = new("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 };
        if (store.GetValue(ref key, out var v) != 0) return "Unknown";
        try { return v.Kind == 31 ? Marshal.PtrToStringUni(v.Value) ?? "Unknown" : "Unknown"; }
        finally { PropVariantClear(ref v); }
    }

    [StructLayout(LayoutKind.Sequential)] public struct PropertyKey { public Guid Group; public uint Id; }
    [StructLayout(LayoutKind.Sequential)] public struct PropVariant { public ushort Kind, A, B, C; public nint Value, More; }
    [DllImport("ole32")] private static extern int PropVariantClear(ref PropVariant v);

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDeviceEnumerator;
    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] private class PolicyConfig;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int way, uint states, out IMMDeviceCollection list);
        [PreserveSig] int GetDefaultAudioEndpoint(int way, int role, out IMMDevice device);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint n);
        [PreserveSig] int Item(uint i, out IMMDevice device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid kind, uint context, nint more, [MarshalAs(UnmanagedType.IUnknown)] out object made);
        [PreserveSig] int OpenPropertyStore(uint access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint n);
        [PreserveSig] int GetAt(uint i, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        void X1(); void X2(); void X3(); void X4();
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid from);
        void X5();
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        void X6(); void X7(); void X8(); void X9();
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool on, ref Guid from);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool on);
    }
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        void X1(); void X2(); void X3(); void X4(); void X5(); void X6(); void X7(); void X8(); void X9(); void X10();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}
