namespace AtlasControl.Core;

public enum Leaving { Sleep, Restart, ShutDown }

/// <summary>What the Windows tab shows. Null is something this device doesn't have, or that can't be read.</summary>
/// <param name="Hibernate">Minutes of sleep before it hibernates. 0 is never.</param>
/// <param name="HibernateReady">If Windows has hibernation turned on.</param>
/// <param name="InUse">Bluetooth devices that are connected now.</param>
public sealed record WindowsValues(bool? Wifi, bool? Bluetooth, int InUse, int? Volume, bool? Microphone, IReadOnlyList<SoundOutput> Outputs, string? Output, bool? Hdr, int? Hibernate, bool HibernateReady)
{
    public bool Flight => (Wifi ?? Bluetooth) is not null && Wifi != true && Bluetooth != true;
    /// <summary>To see if anything changed. A list is never the same as another list.</summary>
    public string Key() => $"{this with { Outputs = [] }} {string.Join("|", Outputs)}";
}

public sealed record SoundOutput(string Id, string Name);

/// <summary>A device that is paired with Bluetooth.</summary>
/// <param name="Address">Its number, like AABBCCDDEEFF.</param>
public sealed record BluetoothThing(string Name, bool Connected, int? Battery, string Address = "");

public static class WindowsRules
{
    public static readonly int[] HibernateAfter = [0, 30, 60, 120, 240, 480];
    /// <summary>Windows counts seconds, and has a very large number for never as well.</summary>
    public static int Minutes(uint seconds) => seconds is 0 or >= int.MaxValue ? 0 : (int)Math.Max(1, seconds / 60);
    public static string Time(int minutes) => minutes switch { 0 => "Never", < 60 => $"{minutes} minutes", 60 => "1 hour", _ when minutes % 60 == 0 => $"{minutes / 60} hours", _ => $"{minutes / 60} h {minutes % 60} min" };

    /// <summary>The same device can be there twice, once for each kind of Bluetooth.</summary>
    public static List<BluetoothThing> Merge(IEnumerable<(string Id, BluetoothThing Thing)> found) => found
        .Where(f => f.Thing.Name.Length > 0).GroupBy(f => f.Id, StringComparer.OrdinalIgnoreCase)
        .Select(g => new BluetoothThing(g.First().Thing.Name, g.Any(f => f.Thing.Connected), g.Select(f => f.Thing.Battery).FirstOrDefault(b => b is not null), g.Key))
        .OrderByDescending(t => t.Connected).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();
}

public enum PictureLook { Standard, Warm, Cool, DarkParts }

/// <summary>How bright each step of red, green and blue is, for the graphics card.</summary>
public static class PictureLooks
{
    public static readonly (int Value, string Name)[] Names = [(0, "Standard"), (1, "Warm"), (2, "Cool"), (3, "Brighter shadows")];

    /// <param name="night">With much less blue.</param>
    public static ushort[] Ramp(PictureLook look, bool night = false)
    {
        var (red, green, blue, gamma) = look switch
        {
            PictureLook.Warm => (1.0, 0.93, 0.80, 1.0),
            PictureLook.Cool => (0.88, 0.95, 1.0, 1.0),
            PictureLook.DarkParts => (1.0, 1.0, 1.0, 0.82),
            _ => (1.0, 1.0, 1.0, 1.0)
        };
        if (night) (green, blue) = (green * 0.84, blue * 0.62);
        var to = new ushort[768];
        foreach (var (part, most) in new[] { red, green, blue }.Index())
            for (var i = 0; i < 256; i++) to[part * 256 + i] = (ushort)Math.Round(65535 * most * Math.Pow(i / 255.0, gamma));
        return to;
    }
}
