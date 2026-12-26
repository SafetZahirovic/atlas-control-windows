using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AtlasControl.Core;

/// <summary>What the panel can change in OptiScaler's settings of one game.</summary>
/// <param name="Sharpness">In percent, -1 is what the game does.</param>
/// <param name="Ratio">How much smaller the game draws, 0 is what the game does.</param>
/// <param name="FrameGen">0 is off, 2 to 4 times, -1 was set up in OptiScaler's own menu.</param>
/// <param name="Source">Where frame generation gets its data: one of <see cref="OptiIni.Sources"/>.</param>
/// <param name="Nvidia">If the game sees an NVIDIA graphics card.</param>
public sealed record OptiSettings(int Sharpness, double Ratio, bool Fps, int FrameGen, string Source, bool Nvidia);

/// <summary>Changes single values in an OptiScaler.ini, and leaves every other line as it is.</summary>
/// <remarks>The same as in the version for Linux, because both can look after the same game.</remarks>
public static class OptiIni
{
    public static readonly string[] Sources = ["dlssg", "fsrfg", "upscaler"];
    // The nightly builds take the FSR files as an extra upscaler of their own.
    public const string NightlyFsr = "atlas-xmx";

    // Every setting the panel changes. They mean the same in both versions, so they are taken along.
    private static readonly (string, string)[] Own =
    [
        ("Sharpness", "OverrideSharpness"), ("Sharpness", "Sharpness"), ("UpscaleRatio", "UpscaleRatioOverrideEnabled"), ("UpscaleRatio", "UpscaleRatioOverrideValue"), ("Menu", "ShowFps"), ("Spoofing", "Dxgi"),
        ("FrameGen", "Enabled"), ("FrameGen", "FGInput"), ("FrameGen", "FGOutput"), ("XeFG", "InterpolationCount"), ("OptiFG", "HUDFix"),
        ("Menu", "ShortcutKey"), ("Menu", "FGShortcutKey"), ("Menu", "FpsShortcutKey"), ("Menu", "FpsCycleShortcutKey")
    ];

    // Any byte comes back as it was.
    public static string Read(string path) => File.ReadAllText(path, Encoding.Latin1);

    public static void Write(string path, string text)
    {
        File.WriteAllText(path + ".new", text, Encoding.Latin1);
        File.Move(path + ".new", path, true);
    }

    private static string SetAll(string text, string key, string value)
    {
        var line = new Regex($@"^({key}[ \t]*=)[^\r\n]*", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        if (!line.IsMatch(text)) throw new OptiProblem($"This OptiScaler has no setting {key}, so it isn't supported");
        return line.Replace(text, m => m.Groups[1].Value + value);
    }

    private static (int Start, int End) Section(string text, string section)
    {
        var m = Regex.Match(text, $@"^\[{Regex.Escape(section)}\][ \t]*\r?$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        if (!m.Success) throw new OptiProblem($"This OptiScaler has no settings for {section}, so it isn't supported");
        var from = m.Index + m.Length;
        var next = Regex.Match(text[from..], @"^\[", RegexOptions.Multiline);
        return (from, next.Success ? from + next.Index : text.Length);
    }

    public static string Get(string text, string section, string key)
    {
        var (from, to) = Section(text, section);
        var m = Regex.Match(text[from..to], $@"^{key}[ \t]*=[ \t]*([^\r\n;]*)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value.Trim() : "auto";
    }

    public static string Set(string text, string section, string key, string value)
    {
        var (from, to) = Section(text, section);
        return text[..from] + SetAll(text[from..to], key, value) + text[to..];
    }

    public static List<(string Section, string Key, string Value)> All(string text)
    {
        var all = new List<(string, string, string)>();
        string? section = null;
        foreach (var line in text.Split('\n'))
        {
            if (Regex.Match(line, @"^\[([^\]]+)\]\s*$") is { Success: true } s) section = s.Groups[1].Value;
            else if (section is not null && Regex.Match(line, @"^(\w+)[ \t]*=[ \t]*([^;\r]*)") is { Success: true } v) all.Add((section, v.Groups[1].Value, v.Groups[2].Value.Trim()));
        }
        return all;
    }

    private static string Low(string section, string key) => $"{section}/{key}".ToLowerInvariant();

    /// <summary>What somebody chose, put into the settings of another version.</summary>
    /// <param name="everything">Else only what the panel changes.</param>
    public static string TakeAlong(string fresh, string old, bool everything)
    {
        var known = All(fresh).Select(v => Low(v.Section, v.Key)).ToHashSet();
        var own = Own.Select(o => Low(o.Item1, o.Item2)).ToHashSet();
        foreach (var (section, key, value) in All(old))
            if (value.Length > 0 && !IsAuto(value) && known.Contains(Low(section, key)) && (everything || own.Contains(Low(section, key)))) fresh = Set(fresh, section, key, value);
        return fresh;
    }

    /// <summary>These builds change almost daily. One that isn't known must not get into a game.</summary>
    public static void CheckNightly(string text, IEnumerable<string> files)
    {
        var known = All(text).Select(v => Low(v.Section, v.Key)).ToHashSet();
        var needed = Own.Concat([("Upscalers", "Dx12Upscaler"), ("Upscalers", "Dx11Upscaler"), ("Upscalers", "VulkanUpscaler"), ("FSR", "UpscalerIndex")]);
        var have = files.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var gone = needed.Where(n => !known.Contains(Low(n.Item1, n.Item2))).Select(n => n.Item2)
            .Concat(new[] { "libxess", "libxess_dx11", "libxess_fg", "libxell" }.Select(f => $"OptiScaler/{f}.dll").Where(f => !have.Contains(f))).FirstOrDefault();
        if (gone is not null) throw new OptiProblem($"This nightly isn't known here yet ({gone} is missing). Nothing was changed");
    }

    /// <param name="fsr">The place of the FSR model in its file, null for XeSS.</param>
    public static string Upscaler(string text, string? fsr, bool nightly)
    {
        if (fsr is null)
        {
            // Intel's driver for Windows lets XeSS use the XMX cores in all of them.
            foreach (var key in new[] { "Dx12Upscaler", "Dx11Upscaler", "VulkanUpscaler" }) text = SetAll(text, key, "xess");
            return SetAll(text, "UpscalerIndex", "auto");
        }
        if (!nightly) return SetAll(SetAll(text, "Dx12Upscaler", "fsr31"), "UpscalerIndex", fsr);
        text = SetAll(SetAll(text, "Dx12Upscaler", NightlyFsr), "UpscalerIndex", "auto");
        if (All(text).All(v => v.Section != NightlyFsr))
        {
            var end = text.Contains("\r\n") ? "\r\n" : "\n";
            text = $"{text.TrimEnd()}{end}{end}[{NightlyFsr}]{end}UpscalerIndex=auto{end}";
        }
        return Set(text, NightlyFsr, "UpscalerIndex", fsr);
    }

    private static bool IsAuto(string value) => value.Equals("auto", StringComparison.OrdinalIgnoreCase);
    private static bool IsTrue(string value) => value.Equals("true", StringComparison.OrdinalIgnoreCase);
    private static double Number(string value, double other) => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : other;

    /// <param name="found">The frame generation the game has itself.</param>
    public static OptiSettings Settings(string text, IReadOnlyList<string> found)
    {
        var (from, to, on) = (Get(text, "FrameGen", "FGInput").ToLowerInvariant(), Get(text, "FrameGen", "FGOutput").ToLowerInvariant(), IsTrue(Get(text, "FrameGen", "Enabled")));
        var times = to == "xefg" && Sources.Contains(from) && on ? (int)Math.Clamp(Number(Get(text, "XeFG", "InterpolationCount"), 1) + 1, 2, 4)
            : !on && from is "auto" or "nofg" && to is "auto" or "nofg" ? 0 : -1;
        return new(IsTrue(Get(text, "Sharpness", "OverrideSharpness")) ? (int)Math.Round(Number(Get(text, "Sharpness", "Sharpness"), 0.3) * 100) : -1,
            IsTrue(Get(text, "UpscaleRatio", "UpscaleRatioOverrideEnabled")) ? Number(Get(text, "UpscaleRatio", "UpscaleRatioOverrideValue"), 1.3) : 0,
            IsTrue(Get(text, "Menu", "ShowFps")), times, Sources.Contains(from) ? from : found.FirstOrDefault() ?? "upscaler",
            !Get(text, "Spoofing", "Dxgi").Equals("false", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Only writes what is different, so choices from OptiScaler's own menu stay.</summary>
    public static string Change(string text, OptiSettings before, OptiSettings to)
    {
        if (to.Sharpness is < -1 or > 100 || to.Ratio != 0 && to.Ratio is not (>= 1 and <= 3) || to.FrameGen is not (-1 or 0 or 2 or 3 or 4) || !Sources.Contains(to.Source)) throw new OptiProblem("That value isn't possible");
        string Two(double n) => n.ToString("0.00", CultureInfo.InvariantCulture);
        if (to.Sharpness != before.Sharpness)
        {
            text = Set(text, "Sharpness", "OverrideSharpness", to.Sharpness >= 0 ? "true" : "auto");
            text = Set(text, "Sharpness", "Sharpness", to.Sharpness >= 0 ? Two(to.Sharpness / 100.0) : "auto");
        }
        if (to.Ratio != before.Ratio)
        {
            text = Set(text, "UpscaleRatio", "UpscaleRatioOverrideEnabled", to.Ratio > 0 ? "true" : "auto");
            text = Set(text, "UpscaleRatio", "UpscaleRatioOverrideValue", to.Ratio > 0 ? Two(to.Ratio) : "auto");
        }
        if (to.Fps != before.Fps) text = Set(text, "Menu", "ShowFps", to.Fps ? "true" : "auto");
        if (to.Nvidia != before.Nvidia) text = Set(text, "Spoofing", "Dxgi", to.Nvidia ? "true" : "false");
        if (to.FrameGen == -1 || (to.FrameGen, to.Source) == (before.FrameGen, before.Source)) return text;
        var on = to.FrameGen > 0;
        text = Set(text, "FrameGen", "Enabled", on ? "true" : "auto");
        text = Set(text, "FrameGen", "FGInput", on ? to.Source : "auto");
        text = Set(text, "FrameGen", "FGOutput", on ? "xefg" : "auto");
        text = Set(text, "XeFG", "InterpolationCount", on ? $"{to.FrameGen - 1}" : "auto");
        // Without it the text and menus of the game flicker.
        return Set(text, "OptiFG", "HUDFix", on && to.Source == "upscaler" ? "true" : "auto");
    }
}
