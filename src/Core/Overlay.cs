namespace AtlasControl.Core;

public enum OverlayPlace { TopLeft, TopRight, BottomLeft, BottomRight }

public sealed class OverlaySettings
{
    /// <summary>0 is off. 1 to 4 show more and more, as on SteamOS.</summary>
    public int Level { get; set; }
    /// <summary>The level that comes back after it was off.</summary>
    public int Last { get; set; } = 2;
    public OverlayPlace Place { get; set; }
    public int Size { get; set; } = 100;
    public int Background { get; set; } = 60;
    public bool OnlyInGames { get; set; } = true;
    /// <summary>How often the line of frame times moves in a second. More costs the game more.</summary>
    public int Smooth { get; set; } = 30;
    /// <summary>All of them fit evenly in a screen with 120 pictures a second.</summary>
    public static readonly int[] Rates = [15, 20, 30, 60, 120];

    /// <summary>Games with a level of their own.</summary>
    public Dictionary<string, int> Games { get; set; } = [];
    public bool HasOwn(string? game) => game is not null && Games.ContainsKey(game);
    public int LevelFor(string? game) => game is not null && Games.TryGetValue(game, out var own) ? own : Level;
    /// <summary>If anything can show at all. Else nothing has to run.</summary>
    public bool Needed => Level > 0 || Games.Values.Any(l => l > 0);
    public void SetLevel(string? game, int level)
    {
        if (HasOwn(game)) { Games[game!] = level; return; }
        Level = level;
        if (level > 0) Last = level;
    }

    public OverlaySettings Copy() { var c = (OverlaySettings)MemberwiseClone(); c.Games = new(Games); return c; }

    /// <summary>Only what makes sense, for a file that can be damaged.</summary>
    public static OverlaySettings Clean(OverlaySettings? s) => s is null ? new() : new()
    {
        Level = Math.Clamp(s.Level, 0, 4), Last = Math.Clamp(s.Last, 1, 4), Place = Enum.IsDefined(s.Place) ? s.Place : OverlayPlace.TopLeft,
        Size = Math.Clamp(s.Size, 70, 150), Background = Math.Clamp(s.Background, 0, 100), OnlyInGames = s.OnlyInGames, Smooth = Rates.Contains(s.Smooth) ? s.Smooth : 30,
        Games = (s.Games ?? []).ToDictionary(g => g.Key, g => Math.Clamp(g.Value, 0, 4))
    };
}

/// <summary>Everything the overlay can show. What isn't known, or isn't asked for at this level, is null.</summary>
public sealed record OverlayValues
{
    public bool InGame { get; init; }
    /// <summary>The name of the game in front.</summary>
    public string? Game { get; init; }
    public FrameValues? Frames { get; init; }
    public double? GpuPercent { get; init; }
    public double? GpuWatts { get; init; }
    public int? GpuMHz { get; init; }
    public double? CpuPercent { get; init; }
    public double? CpuWatts { get; init; }
    public double? CpuMHz { get; init; }
    public int? ChipHeat { get; init; }
    public double? ChipWatts { get; init; }
    public double? VideoGB { get; init; }
    public double? MemoryGB { get; init; }
    public int? BatteryPercent { get; init; }
    public double? BatteryWatts { get; init; }
    public bool Charging { get; init; }
    public TimeSpan? BatteryLeft { get; init; }
    public double[] Cores { get; init; } = [];
    public int? LeftFan { get; init; }
    public int? RightFan { get; init; }
    public double? DownMB { get; init; }
    public double? UpMB { get; init; }
    public string? Screen { get; init; }
}

public enum OverlayColor { Gpu, Cpu, Memory, Battery, Frames }

/// <summary>A name with its values. Every value has its own column, and an empty one leaves room.</summary>
public sealed record OverlayRow(string Name, OverlayColor Color, params string[] Cells);

/// <summary>Turns the values into text.</summary>
public static class OverlayText
{
    private static readonly System.Globalization.CultureInfo C = System.Globalization.CultureInfo.InvariantCulture;
    private static string N(double? v, string unit, string format = "0") => v is { } x ? x.ToString(format, C) + unit : "–";
    private static string Left(TimeSpan? t) => t is { } x ? $"{(int)x.TotalHours}:{x.Minutes:00}" : "";
    private static string Battery(OverlayValues v) => (v.Charging ? "+" : "") + N(v.BatteryWatts, " W");

    /// <summary>One line, for levels 1 and 2.</summary>
    public static List<OverlayRow> Line(OverlayValues v, int level)
    {
        var fps = new OverlayRow("FPS", OverlayColor.Frames, N(v.Frames?.Fps, ""));
        if (level <= 1) return [fps];
        var rows = new List<OverlayRow>
        {
            new("GPU", OverlayColor.Gpu, N(v.GpuPercent, " %"), N(v.GpuWatts, " W")), new("CPU", OverlayColor.Cpu, N(v.CpuPercent, " %"), N(v.CpuWatts, " W")),
            new("VRAM", OverlayColor.Memory, N(v.VideoGB, " GB", "0.0")), new("RAM", OverlayColor.Memory, N(v.MemoryGB, " GB", "0.0"))
        };
        if (v.BatteryPercent is not null) rows.Add(new("BAT", OverlayColor.Battery, [N(v.BatteryPercent, " %"), Battery(v), .. v.BatteryLeft is null ? Array.Empty<string>() : [Left(v.BatteryLeft)]]));
        rows.Add(fps);
        return rows;
    }

    /// <summary>A box, for levels 3 and 4.</summary>
    public static List<OverlayRow> Box(OverlayValues v, int level)
    {
        var all = level >= 4;
        var rows = new List<OverlayRow>
        {
            new("GPU", OverlayColor.Gpu, N(v.GpuPercent, " %"), "", N(v.GpuWatts, " W"), N(v.GpuMHz, " MHz", "#,0")),
            new("CPU", OverlayColor.Cpu, N(v.CpuPercent, " %"), "", N(v.CpuWatts, " W"), N(v.CpuMHz, " MHz", "#,0"))
        };
        if (all) for (var i = 0; i < v.Cores.Length; i += 4) rows.Add(new(i == 0 ? "Cores" : "", OverlayColor.Cpu, [.. v.Cores.Skip(i).Take(4).Select(c => N(c, " %"))]));
        rows.Add(new("Chip", OverlayColor.Cpu, "", N(v.ChipHeat, " °C"), N(v.ChipWatts, " W")));
        rows.Add(new("VRAM", OverlayColor.Memory, N(v.VideoGB, " GB", "0.0")));
        rows.Add(new("RAM", OverlayColor.Memory, N(v.MemoryGB, " GB", "0.0")));
        if (all)
        {
            rows.Add(new("Fans", OverlayColor.Gpu, N(v.LeftFan, "", "#,0"), N(v.RightFan, "", "#,0"), "RPM"));
            rows.Add(new("Net", OverlayColor.Memory, "↓ " + N(v.DownMB, "", "0.0"), "↑ " + N(v.UpMB, "", "0.0"), "MB/s"));
            if (v.Screen is not null) rows.Add(new("Screen", OverlayColor.Battery, v.Screen));
        }
        if (v.BatteryPercent is not null) rows.Add(new("Battery", OverlayColor.Battery, N(v.BatteryPercent, " %"), "", Battery(v), v.BatteryLeft is null ? "" : Left(v.BatteryLeft) + " h"));
        rows.Add(new("FPS", OverlayColor.Frames, N(v.Frames?.Fps, ""), all ? "low " + N(v.Frames?.Low, "") : "", N(v.Frames?.Milliseconds, " ms", "0.0")));
        return rows;
    }
}
