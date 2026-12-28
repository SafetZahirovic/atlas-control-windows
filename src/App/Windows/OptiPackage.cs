using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Gets OptiScaler from its own page on GitHub, once for each version.</summary>
internal static class OptiPackage
{
    // One fixed version, the same as in Atlas Control for Linux: the FSR models are chosen by their place in it.
    private static readonly (string Version, string From, string Sha) Normal = ("v0.9.5", "https://github.com/optiscaler/OptiScaler/releases/download/v0.9.5/Optiscaler_0.9.5-final.20261116.7z", "77e3ed76bed04e1fb32bacb5a72799ff172f3da22ed5231c0cf3e84fe6761662");
    private const string Nightlies = "optiscaler/OptiScaler-nightly";
    private const long Most = 300_000_000;

    public static string Keep => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AtlasControl", "OptiScaler");

    /// <summary>The newest nightly in what GitHub answers. Only version 10 is known here.</summary>
    internal static (string Version, string From, string Sha) Newest(string text)
    {
        using var all = JsonDocument.Parse(text);
        foreach (var r in all.RootElement.EnumerateArray().OrderByDescending(r => r.GetProperty("tag_name").GetString(), StringComparer.Ordinal))
        {
            var tag = r.GetProperty("tag_name").GetString()!;
            var files = r.GetProperty("assets").EnumerateArray().Where(a => Regex.IsMatch(a.GetProperty("name").GetString()!, @"^OptiScaler_v[\w.-]+\.7z$")).ToList();
            if (!OptiScaler.IsNightly(tag) || files.Count == 0) continue; // still being uploaded, or something else
            var name = files[0].GetProperty("name").GetString()!;
            if (files.Count > 1 || !name.StartsWith("OptiScaler_v10.")) throw new OptiProblem($"This nightly isn't known here yet ({tag})");
            var sha = Regex.Match(files[0].TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "", "^sha256:([0-9a-f]{64})$");
            var from = $"https://github.com/{Nightlies}/releases/download/{tag}/{name}";
            if (!sha.Success || files[0].GetProperty("browser_download_url").GetString() != from) throw new OptiProblem("The nightly can't be checked");
            return (tag, from, sha.Groups[1].Value);
        }
        throw new OptiProblem("No nightly was found");
    }

    /// <summary>Returns the folder with the files, and their version.</summary>
    public static (string Folder, string Version) Get(bool nightly, Action<string> step)
    {
        using var web = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        web.DefaultRequestHeaders.UserAgent.ParseAdd("AtlasControl");
        try
        {
            var release = Normal;
            if (nightly)
            {
                step("Looking for the newest nightly…");
                release = Newest(web.GetStringAsync($"https://api.github.com/repos/{Nightlies}/releases?per_page=10").GetAwaiter().GetResult());
            }
            var folder = Path.Combine(Keep, release.Version);
            if (File.Exists(Path.Combine(folder, ".complete"))) return (folder, release.Version);
            var work = Directory.CreateDirectory(Path.Combine(Keep, $"new-{Guid.NewGuid():N}")).FullName;
            try
            {
                step("Downloading OptiScaler, about 70 MB…");
                var file = Path.Combine(work, "p.7z");
                Download(web, release.From, file);
                using (var f = File.OpenRead(file)) if (Convert.ToHexStringLower(SHA256.HashData(f)) != release.Sha) throw new OptiProblem("The download is damaged. Try again");
                step("Unpacking…");
                var to = Directory.CreateDirectory(Path.Combine(work, "x")).FullName;
                Unpack(file, to);
                var dll = Directory.EnumerateFiles(to, "OptiScaler.dll", SearchOption.AllDirectories).FirstOrDefault() ?? throw new OptiProblem("OptiScaler isn't in the download");
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(dll)!, ".complete"), "");
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
                Directory.Move(Path.GetDirectoryName(dll)!, folder);
            }
            finally { try { Directory.Delete(work, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Add($"OptiScaler: {e.Message}"); } }
            return (folder, release.Version);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { Log.Add($"OptiScaler download: {e.Message}"); throw new OptiProblem("The download didn't work. Check the internet connection"); }
    }

    private static void Download(HttpClient web, string from, string to)
    {
        using var answer = web.GetAsync(from, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
        answer.EnsureSuccessStatusCode();
        if (answer.Content.Headers.ContentLength > Most) throw new OptiProblem("The download is much larger than expected");
        using var body = answer.Content.ReadAsStream();
        using var file = File.Create(to);
        var part = new byte[1 << 17];
        for (int n; (n = body.Read(part)) > 0;) { file.Write(part, 0, n); if (file.Length > Most) throw new OptiProblem("The download is much larger than expected"); }
    }

    // Windows has a program for this kind of file.
    private static void Unpack(string file, string to)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        foreach (var word in new[] { "-xf", file, "-C", to }) start.ArgumentList.Add(word);
        using var p = Process.Start(start)!;
        var wrong = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode == 0) return;
        Log.Add($"OptiScaler can't be unpacked: {wrong.Trim()}");
        throw new OptiProblem("Windows could not unpack the download");
    }

    /// <summary>Each nightly takes about 300 MB, and only the newest is used again.</summary>
    public static void Tidy(string keep)
    {
        try { foreach (var d in Directory.EnumerateDirectories(Keep)) if (OptiScaler.IsNightly(Path.GetFileName(d)) && Path.GetFileName(d) != keep) Directory.Delete(d, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Add($"OptiScaler: {e.Message}"); }
    }

    public static IEnumerable<string> Libraries()
    {
        if (!OperatingSystem.IsWindows()) return [];
        if (Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is not string steam) return [];
        steam = Path.GetFullPath(steam);
        var file = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        return [steam, .. File.Exists(file) ? Regex.Matches(File.ReadAllText(file), @"""path""\s+""([^""]+)""").Select(m => Path.GetFullPath(m.Groups[1].Value.Replace(@"\\", @"\"))) : []];
    }

    /// <summary>If a program from this folder is open.</summary>
    public static bool Running(string folder)
    {
        var start = folder.TrimEnd('\\') + @"\";
        foreach (var p in Process.GetProcesses())
            using (p) if (p.Id > 4 && GamePause.PathOf(p.Id) is { } path && path.StartsWith(start, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>Only reads: what the page would show for each game here.</summary>
    public static int LookAtAll(string report)
    {
        var tool = new OptiScaler(Libraries, Keep, Running);
        var lines = new List<string>();
        foreach (var g in tool.All())
        {
            var time = Stopwatch.StartNew();
            try { var l = tool.Look(g); lines.Add($"{g.Name} [{g.Folder}] {time.ElapsedMilliseconds} ms: has {string.Join("+", l.Upscalers)}, makes {string.Join("+", l.FrameGen)}, folders {string.Join(" ; ", l.Folders)}, refused {l.Refused ?? "no"}, FSR {l.CanFsr}, free {string.Join("+", l.Free)}, {l.Installed}, {l.Settings}"); }
            catch (Exception e) { lines.Add($"{g.Name}: FAILED {e}"); }
        }
        File.WriteAllLines(report, lines);
        return 0;
    }

    /// <summary>For the build on GitHub: a real download into a made-up game, a second time, and out again.</summary>
    public static int Try(string report, string library)
    {
        var lines = new List<string>();
        var fine = true;
        void Tell(string what, bool good) { lines.Add($"{(good ? "OK" : "FAILED")}: {what}"); fine &= good; }
        try
        {
            var game = Directory.CreateDirectory(Path.Combine(library, "steamapps", "common", "Try", "bin")).FullName;
            File.WriteAllText(Path.Combine(library, "steamapps", "appmanifest_1.acf"), "\"AppState\" { \"name\" \"Try game\" \"installdir\" \"Try\" }");
            File.WriteAllText(Path.Combine(game, "Try.exe"), "a game");
            File.WriteAllText(Path.Combine(game, "libxess.dll"), "its own");
            string All() => string.Join("|", Directory.EnumerateFiles(Path.Combine(library, "steamapps", "common"), "*", SearchOption.AllDirectories).Order().Select(f => $"{f}:{new FileInfo(f).Length}"));
            var before = All();
            var tool = new OptiScaler(() => [library], Keep, Running);
            var one = tool.All().Single();
            foreach (var nightly in new[] { false, true })
            {
                var (folder, version) = Get(nightly, lines.Add);
                tool.Add(one, "bin", "dxgi", OptiUpscaler.Xess, folder, version);
                var look = tool.Look(one);
                Tell($"{version} added, {look.Settings}", look.Installed?.Version == version && look.Settings is { Nvidia: false } s && s.FrameGen == (nightly ? 3 : 0)); // the settings go along
                tool.Save(one, look.Settings! with { FrameGen = 3, Source = "dlssg", Ratio = 1.5, Sharpness = 40, Fps = true });
                Tell($"settings: {tool.Look(one).Settings}", tool.Look(one).Settings == new OptiSettings(40, 1.5, true, 3, "dlssg", false));
                Tell("OptiScaler.dll has a version", FileVersionInfo.GetVersionInfo(Path.Combine(game, "dxgi.dll")).ProductName == "OptiScaler");
            }
            tool.Remove(one);
            Tell("everything as before", All() == before);
        }
        catch (Exception e) { Tell(e.ToString(), false); }
        lines.Add(fine ? "ALL OK" : "NOT OK");
        File.WriteAllLines(report, lines);
        return fine ? 0 : 1;
    }
}
