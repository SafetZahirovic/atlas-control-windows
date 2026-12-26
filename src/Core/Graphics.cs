namespace AtlasControl.Core;

/// <summary>What the panel can set in Intel's graphics driver.</summary>
public enum GraphicsField { FrameLimit, LowLatency, FrameSync, FrameGeneration, Endurance, Sharpness, Edges }

/// <summary>Ways a game can draw. The numbers are Intel's.</summary>
[Flags]
public enum DrawsWith { Unknown = 0, DirectX9 = 1, DirectX11 = 2, DirectX12 = 4, Vulkan = 8 }

/// <summary>What the driver has now. A field that isn't in All can't be set on this device.</summary>
/// <param name="All">For all games.</param>
/// <param name="Own">For this game only. Null when it uses the same as all games.</param>
/// <param name="Works">In which games each setting works, by the driver's own words.</param>
/// <param name="Syncs">The kinds of frame sync the driver has, as Intel's flags.</param>
public sealed record GraphicsValues(Dictionary<GraphicsField, int> All, Dictionary<GraphicsField, int>? Own, Dictionary<GraphicsField, DrawsWith> Works,
    string? Game, DrawsWith GameDraws, int Syncs, int MostSharp)
{
    /// <summary>What counts now, for the game if there is one.</summary>
    public int Now(GraphicsField f) => Own is not null && Own.TryGetValue(f, out var v) ? v : All.GetValueOrDefault(f);
    public bool Has(GraphicsField f) => All.ContainsKey(f);
}

/// <summary>Names, choices and rules for the driver's settings.</summary>
public static class GraphicsRules
{
    public static readonly int[] Limits = [0, 30, 40, 45, 60, 75, 90, 120];
    public static readonly (int Value, string Name)[] Latency = [(0, "Off"), (1, "On"), (2, "Boost")];
    public static readonly (int Value, string Name)[] Generation = [(0, "Game decides"), (1, "2x"), (2, "3x"), (3, "4x")];
    public static readonly (int Value, string Name)[] Syncs = [(1, "Game decides"), (4, "VSync"), (8, "Smooth"), (32, "Screen limit")];
    /// <summary>Intel's CMAA, which smooths edges.</summary>
    public static readonly (int Value, string Name)[] Edges = [(0, "Off"), (1, "Instead of MSAA"), (2, "Also after the game's own")];
    /// <summary>0 is off. Else 1 plus Intel's mode. 9 is Intel's automatic, which is only shown.</summary>
    public static readonly (int Value, string Name)[] Endurance = [(0, "Off"), (1, "Faster"), (2, "Balanced"), (3, "Longest")];
    public const int EnduranceAutomatic = 9;

    /// <summary>Settings that can be different for one game. Sharpness belongs to the screen.</summary>
    public static readonly GraphicsField[] ForOneGame = [GraphicsField.FrameLimit, GraphicsField.LowLatency, GraphicsField.FrameSync, GraphicsField.Endurance, GraphicsField.FrameGeneration, GraphicsField.Edges];

    /// <summary>What a setting is without anybody choosing.</summary>
    public static int Usual(GraphicsField f) => f == GraphicsField.FrameSync ? 1 : 0;

    /// <summary>Only what the panel offers is ever written.</summary>
    public static bool Allowed(GraphicsField f, int value, GraphicsValues now) => now.Has(f) && f switch
    {
        GraphicsField.FrameLimit => value is 0 or >= 30 and <= 300,
        GraphicsField.LowLatency => value is >= 0 and <= 2,
        GraphicsField.FrameSync => value is 1 or 4 or 8 or 32 && (now.Syncs & value) != 0,
        GraphicsField.FrameGeneration => value is >= 0 and <= 3,
        GraphicsField.Endurance => value is >= 0 and <= 3 or EnduranceAutomatic,
        GraphicsField.Edges => value is >= 0 and <= 2,
        GraphicsField.Sharpness => value >= 0 && value <= now.MostSharp,
        _ => false
    };

    /// <summary>A game that draws in a way this setting doesn't know. False when that isn't known.</summary>
    public static bool Misses(GraphicsField f, GraphicsValues now) =>
        now.GameDraws != 0 && now.Works.TryGetValue(f, out var w) && w != 0 && (w & now.GameDraws) == 0;

    public static string Names(DrawsWith w)
    {
        var x = new List<string>();
        if (w.HasFlag(DrawsWith.DirectX9)) x.Add("DirectX 9");
        if (w.HasFlag(DrawsWith.DirectX11)) x.Add(x.Count > 0 ? "11" : "DirectX 11");
        if (w.HasFlag(DrawsWith.DirectX12)) x.Add(x.Count > 0 ? "12" : "DirectX 12");
        if (w.HasFlag(DrawsWith.Vulkan)) x.Add("Vulkan");
        return x.Count < 2 ? string.Concat(x) : $"{string.Join(", ", x[..^1])} and {x[^1]}";
    }

    /// <summary>How a game draws, from the files it has loaded. Many games load more than one, so the newest wins.</summary>
    public static DrawsWith Draws(IEnumerable<string> files)
    {
        var f = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
        return f.Contains("d3d12core.dll") ? DrawsWith.DirectX12 : f.Contains("vulkan-1.dll") && !f.Contains("d3d11.dll") ? DrawsWith.Vulkan
            : f.Contains("d3d11.dll") ? DrawsWith.DirectX11 : f.Contains("d3d9.dll") ? DrawsWith.DirectX9 : 0;
    }
}
