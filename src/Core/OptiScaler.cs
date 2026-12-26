using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AtlasControl.Core;

/// <summary>Something the user should read, in one sentence without a full stop.</summary>
public sealed class OptiProblem(string text) : Exception(text);

/// <summary>A game from Steam.</summary>
public sealed record OptiGame(string Name, string Folder);

public enum OptiUpscaler { Xess, Fsr, FsrLite }

/// <param name="Folder">Where it is inside the game, with / between.</param>
/// <param name="Linux">If files that only Linux needs are there too.</param>
public sealed record OptiInstalled(string Folder, string Version, string Dll, OptiUpscaler Upscaler, bool HasFsr, bool Linux)
{
    public bool Nightly => OptiScaler.IsNightly(Version);
}

/// <param name="Folders">Where the program of the game can be, the most likely first.</param>
/// <param name="Upscalers">What the game has itself.</param>
/// <param name="FrameGen">The frame generation the game has itself.</param>
/// <param name="Refused">Why it can't be added. Null when it can.</param>
/// <param name="Free">Names OptiScaler can use, the best first.</param>
public sealed record OptiLook(OptiGame Game, List<string> Folders, List<string> Upscalers, List<string> FrameGen, string? Refused, OptiInstalled? Installed, OptiSettings? Settings, List<string> Free, bool CanFsr);

/// <summary>Puts OptiScaler into the folder of one game, and takes it out again.</summary>
/// <remarks>The note it leaves in the game is the one of Atlas Control for Linux, so each can take out what the other put in.</remarks>
/// <param name="libraries">Folders with a steamapps folder in them.</param>
/// <param name="keep">A folder of our own, for the FSR files.</param>
/// <param name="running">If a program from this folder is open.</param>
public sealed class OptiScaler(Func<IEnumerable<string>> libraries, string keep, Func<string, bool> running)
{
    private const string Note = "atlas-optiscaler.json", Ini = "OptiScaler.ini", Backup = ".atlas-backup", Partial = ".atlas-partial";
    public static readonly string[] Dlls = ["dxgi", "winmm", "version", "dbghelp", "d3d12", "wininet", "winhttp"];

    // FSR 4.1.2 for Intel's XMX cores. They are only used when they are on this computer already, never downloaded.
    private static readonly Dictionary<string, string> FsrFiles = new()
    {
        ["amd_fidelityfx_upscaler_dx12.dll"] = "a609f609a3ef29ddff59adfbd27dc417bf68fcd865383b2529987a7eff1081ac",
        ["fsr-original.dll"] = "aad4fccccb29084a655f9a4f9f613bd22c8c03fb4a0f8840148cc6543b4ccace"
    };
    // Made for Wine. They stay if Linux put them there, and are never added here.
    private static readonly string[] WineOnly = ["cabinet.dll", "cabinet_wine.dll"];

    private const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex SkipExe = new("crash|redist|setup|unins|launcher|report|prereq|dotnet|cefprocess|subprocess|helper|benchmark_tool|directx|quicksfv|touchup|cleanup|activation|installer|minidump|stackwalk", Any),
        SkipDir = new(@"^(_?commonredist|redist|redistributables?|directx|dotnet|support|__installer|easyanticheat|battleye|licenses?|_storage_)$", Any),
        Guard = new(@"^(beservice.*|beclient.*|anticheatexpert.*|ace-.*\.sys|nprotect.*|vgc\.exe|faceit.*|ricochet.*)$", Any),
        NotNeeded = new(@"(\.(bat|sh|txt|md|reg|pdf|url)$)|^licenses?(/|$)|^!|^\.complete$", Any),
        NotGames = new(@"^(proton\b|steam linux runtime|steamworks|steamvr|steam controller)", Any),
        Nightly = new(@"^nightly-\d{8}$");
    private static readonly (string, Regex)[] Has =
    [
        ("DLSS", new(@"^(nvngx_dlss|sl\.dlss|sl\.interposer).*\.dll$", Any)), ("XeSS", new(@"^libxess(_dx11)?\.dll$", Any)), ("FSR", new(@"^(amd_fidelityfx|ffx_fsr[23]|ffx_backend).*\.dll$", Any))
    ], Generates =
    [
        ("dlssg", new(@"^(nvngx_dlssg|sl\.dlss_g)\.dll$", Any)), ("fsrfg", new(@"^(amd_fidelityfx_framegeneration.*|ffx_frameinterpolation.*|ffx_fsr3_x64.*)\.dll$", Any))
    ];

    public static bool IsNightly(string version) => Nightly.IsMatch(version);

    // The place of each model in the list of the FSR file, as Linux read it from a running game
    private static string? Place(OptiUpscaler u) => u switch { OptiUpscaler.Fsr => "6", OptiUpscaler.FsrLite => "9", _ => null };
    private static string Word(OptiUpscaler u) => u switch { OptiUpscaler.Fsr => "fsr", OptiUpscaler.FsrLite => "fsr-lite", _ => "xess" };

    // ---- Looking ---------------------------------------------------------------

    public List<OptiGame> All()
    {
        var games = new List<OptiGame>();
        foreach (var library in libraries().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var apps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (var file in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
                try
                {
                    var values = Regex.Matches(File.ReadAllText(file), @"""(name|installdir)""\s+""([^""]*)""").GroupBy(m => m.Groups[1].Value).ToDictionary(g => g.Key, g => g.First().Groups[2].Value);
                    if (!values.TryGetValue("name", out var name) || !values.TryGetValue("installdir", out var dir) || dir.Length == 0 || NotGames.IsMatch(name)) continue;
                    var folder = Path.Combine(apps, "common", dir);
                    if (Directory.Exists(folder)) games.Add(new(name, Path.GetFullPath(folder)));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        // The same game can be on two drives.
        var twice = games.GroupBy(g => g.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        return [.. games.Select(g => twice.Contains(g.Name) ? g with { Name = $"{g.Name} ({Path.GetPathRoot(g.Folder)?.TrimEnd('\\', '/')})" } : g).OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The game that is open now, null when none is.</summary>
    public OptiGame? Open(IEnumerable<OptiGame> games) => games.FirstOrDefault(g => running(g.Folder));

    private static string Rel(string from, string path) => Path.GetRelativePath(from, path).Replace('\\', '/');

    // A look must not see a game that is only half done.
    private readonly Lock _lock = new();

    public OptiLook Look(OptiGame game) { lock (_lock) return LookNow(game); }

    private OptiLook LookNow(OptiGame game)
    {
        var (folders, has, makes) = (new Dictionary<string, long>(), new HashSet<string>(), new HashSet<string>());
        var ours = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<string>();
        OptiInstalled? installed = null;
        string? refused = null;
        var other = false;
        void Walk(DirectoryInfo dir, int depth)
        {
            FileSystemInfo[] all;
            try { all = dir.GetFileSystemInfos(); }
            catch (UnauthorizedAccessException) { refused ??= "Not all of its folders can be checked for anti-cheat"; return; }
            foreach (var f in all)
            {
                if (Guard.IsMatch(f.Name) || Games.IsGuard(f.Name)) refused = "Anti-cheat was found in this game, and it can ban your account";
                if (f.Name == ".clawdeck-optiscaler") other = true;
            }
            var names = all.OfType<FileInfo>().ToList();
            if (names.Any(f => f.Name == Note))
            {
                var note = ReadNote(dir.FullName);
                installed = Installed(note, Rel(game.Folder, dir.FullName));
                foreach (var f in Files(note)) if (!f.Backup) ours.Add(Path.GetFullPath(Path.Combine(dir.FullName, f.Path)));
            }
            else if (names.Any(f => f.Name.Equals(Ini, StringComparison.OrdinalIgnoreCase) || f.Name.Equals("OptiScaler.dll", StringComparison.OrdinalIgnoreCase))) other = true;
            foreach (var f in names)
            {
                files.Add(f.FullName);
                if (!f.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                if (Games.IsOnline(f.Name)) refused ??= "This is an online game, and changed files can get you banned";
                if (SkipExe.IsMatch(f.Name)) continue;
                var score = f.Length + ((Regex.IsMatch(f.Name, @"-(win64|wingdk)-shipping\.exe$", Any) || all.Any(d => d is DirectoryInfo && d.Name.Equals(f.Name[..^4] + "_Data", StringComparison.OrdinalIgnoreCase))) ? 1_000_000_000_000 : 0);
                var at = Rel(game.Folder, dir.FullName);
                folders[at] = Math.Max(score, folders.GetValueOrDefault(at));
            }
            if (depth >= 7) return;
            foreach (var d in all.OfType<DirectoryInfo>()) if (!SkipDir.IsMatch(d.Name) && !d.Attributes.HasFlag(FileAttributes.ReparsePoint)) Walk(d, depth + 1);
        }
        Walk(new(game.Folder), 0);
        foreach (var file in files.Where(f => !ours.Contains(f)))
        {
            // An original that was moved aside is the game's own too.
            var name = Path.GetFileName(file);
            if (name.EndsWith(Backup)) name = name[..^Backup.Length];
            foreach (var (what, pattern) in Has) if (pattern.IsMatch(name)) has.Add(what);
            foreach (var (what, pattern) in Generates) if (pattern.IsMatch(name)) makes.Add(what);
        }
        if (other && installed is null) refused ??= "OptiScaler is in this game already, but not from Atlas Control. Take it out first";
        var ranked = folders.OrderByDescending(f => f.Value).Select(f => f.Key).Take(6).ToList();
        if (ranked.Count == 0 && installed is null) refused ??= "The program of this game was not found";
        var where = Path.Combine(game.Folder, installed?.Folder ?? ranked.FirstOrDefault() ?? ".");
        List<string> free = [.. Dlls.Where(d => installed?.Dll == d || !File.Exists(Path.Combine(where, d + ".dll")))];
        var generates = OptiIni.Sources.Where(makes.Contains).ToList();
        OptiSettings? settings = null;
        if (installed is not null && File.Exists(Path.Combine(where, Ini))) settings = OptiIni.Settings(OptiIni.Read(Path.Combine(where, Ini)), generates);
        return new(game, ranked, [.. Has.Select(h => h.Item1).Where(has.Contains)], generates, refused, installed, settings, free, installed?.HasFsr == true || FsrFrom() is not null);
    }

    // ---- The note in the game --------------------------------------------------

    private static JsonObject ReadNote(string folder)
    {
        try { return (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(folder, Note)))!; }
        catch (Exception e) when (e is JsonException or InvalidCastException or NullReferenceException or IOException) { throw new OptiProblem("The note about OptiScaler in this game can't be read"); }
    }

    private static void WriteNote(string folder, JsonObject note)
    {
        var path = Path.Combine(folder, Note);
        File.WriteAllText(path + ".new", note.ToJsonString(new() { WriteIndented = true }));
        File.Move(path + ".new", path, true);
    }

    private static IEnumerable<(string Path, bool Backup, string Sha)> Files(JsonObject note) => note["files"]!.AsArray().Select(f => ((string)f!["path"]!, (bool)f["backup"]!, (string)f["sha256"]!));

    private static OptiInstalled Installed(JsonObject note, string folder)
    {
        var files = Files(note).Select(f => f.Path).ToList();
        return new(folder, (string)note["version"]!, (string)note["dll"]!, (string?)note["upscaler"] switch { "fsr" => OptiUpscaler.Fsr, "fsr-lite" => OptiUpscaler.FsrLite, _ => OptiUpscaler.Xess },
            files.Any(f => f.EndsWith("fsr-original.dll")), files.Any(WineOnly.Contains) || note["live"] is JsonValue);
    }

    // ---- FSR files -------------------------------------------------------------

    private string? _fsr;
    private bool _fsrLooked;

    /// <summary>A folder that has both files. They are only compared when they are used.</summary>
    private string? FsrFrom()
    {
        bool There(string p) => FsrFiles.Keys.All(f => File.Exists(Path.Combine(p, f)));
        // Looking through all games takes a moment, so only once.
        if (_fsrLooked && (_fsr is null || There(_fsr))) return _fsr;
        _fsrLooked = true;
        IEnumerable<string> Places()
        {
            yield return Path.Combine(keep, "fsr");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "fsr4-xmx");
            foreach (var g in All())
            {
                IEnumerable<string> notes = [];
                try { notes = Directory.EnumerateFiles(g.Folder, Note, new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 5, IgnoreInaccessible = true }).ToList(); } catch (IOException) { }
                foreach (var n in notes)
                {
                    var at = Path.GetDirectoryName(n)!;
                    yield return at;
                    yield return Path.Combine(at, "OptiScaler", "custom", OptiIni.NightlyFsr, "ffx");
                }
            }
        }
        return _fsr = Places().FirstOrDefault(There);
    }

    /// <summary>Copies them to a place of our own, because the game they come from can be the one that changes.</summary>
    private string KeepFsr()
    {
        var ours = Path.Combine(keep, "fsr");
        var from = FsrFrom() ?? throw new OptiProblem("The files for FSR 4.1.2 are not on this computer");
        Directory.CreateDirectory(ours);
        foreach (var (name, sha) in FsrFiles)
        {
            var source = Path.Combine(from, name);
            if (Sha(source) != sha)
            {
                if (from == ours) Directory.Delete(ours, true);
                throw new OptiProblem("The files for FSR 4.1.2 are another version than the one known here");
            }
            if (from == ours) continue;
            File.Copy(source, Path.Combine(ours, name + ".part"), true);
            File.Move(Path.Combine(ours, name + ".part"), Path.Combine(ours, name), true);
        }
        return _fsr = ours;
    }

    private static string Sha(string path) { using var f = File.OpenRead(path); return Convert.ToHexStringLower(SHA256.HashData(f)); }

    // ---- Changing --------------------------------------------------------------

    private void NotRunning(OptiGame game) { if (running(game.Folder)) throw new OptiProblem("Close the game first"); }

    private static string Inside(string folder, string path)
    {
        var (whole, full) = (Path.GetFullPath(folder), Path.GetFullPath(Path.Combine(folder, path)));
        return full.StartsWith(whole.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? full : throw new OptiProblem("The note about OptiScaler names a file outside the game");
    }

    /// <summary>Adds it, or gets the files again when it is there already.</summary>
    /// <param name="folder">One of <see cref="OptiLook.Folders"/>.</param>
    /// <param name="package">A folder with the unpacked files.</param>
    public void Add(OptiGame game, string folder, string dll, OptiUpscaler upscaler, string package, string version)
    {
        using var _ = _lock.EnterScope();
        NotRunning(game);
        var look = Look(game);
        if (look.Refused is { } why) throw new OptiProblem(why);
        if (!look.Folders.Contains(folder) || !Dlls.Contains(dll)) throw new OptiProblem("That folder isn't in the game any more");
        var (to, nightly) = (Path.GetFullPath(Path.Combine(game.Folder, folder)), IsNightly(version));

        var sources = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(package, "*", SearchOption.AllDirectories))
            if (Rel(package, file) is var rel && !NotNeeded.IsMatch(rel)) sources[rel == "OptiScaler.dll" ? dll + ".dll" : rel] = file;
        if (!sources.ContainsKey(dll + ".dll") || !sources.ContainsKey(Ini)) throw new OptiProblem("The OptiScaler download isn't complete");
        var fresh = OptiIni.Read(Path.Combine(package, Ini));
        if (nightly) OptiIni.CheckNightly(fresh, sources.Keys);
        if (upscaler != OptiUpscaler.Xess || look.Installed?.HasFsr == true)
        {
            var from = KeepFsr();
            foreach (var name in FsrFiles.Keys) sources[nightly ? $"OptiScaler/custom/{OptiIni.NightlyFsr}/ffx/{name}" : name] = Path.Combine(from, name);
        }

        var ini = fresh;
        JsonNode? live = null, patcher = null;
        var before = look.Installed is { } was ? Path.GetFullPath(Path.Combine(game.Folder, was.Folder)) : null;
        // A file of the game itself, before anything is changed
        if (File.Exists(Path.Combine(to, dll + ".dll")) && !(before == to && look.Installed!.Dll == dll)) throw new OptiProblem($"The game has a {dll}.dll of its own. Choose another name under Setup");
        if (before is not null)
        {
            var note = ReadNote(before);
            var same = look.Installed!.Version == version;
            if (File.Exists(Path.Combine(before, Ini)))
            {
                var old = OptiIni.Read(Path.Combine(before, Ini));
                ini = same ? old : OptiIni.TakeAlong(fresh, old, nightly && look.Installed.Nightly);
            }
            // What only Linux uses stays, so the game goes on working there.
            (live, patcher) = same && before == to ? (note["live"]?.DeepClone(), note["patcher"]?.DeepClone()) : (null, null);
            foreach (var f in Files(note).ToList())
            {
                if (sources.ContainsKey(f.Path) || !(WineOnly.Contains(f.Path) || live is JsonValue && f.Path.StartsWith((string)live! + "/"))) continue;
                var path = Inside(before, f.Path);
                if (File.Exists(path) && Sha(path) == f.Sha) sources[f.Path] = File.ReadAllBytes(path);
            }
        }
        ini = OptiIni.Upscaler(ini, Place(upscaler), nightly);
        if (OptiIni.Get(ini, "Spoofing", "Dxgi").Equals("auto", StringComparison.OrdinalIgnoreCase)) ini = OptiIni.Set(ini, "Spoofing", "Dxgi", "false");

        if (before is not null) TakeOut(before);
        var list = new JsonArray();
        var ours = new JsonObject { ["version"] = version, ["dll"] = dll, ["upscaler"] = Word(upscaler), ["files"] = list };
        if (live is not null) ours["live"] = live;
        if (patcher is not null) ours["patcher"] = patcher;
        WriteNote(to, ours);
        var part = Path.Combine(to, Partial);
        try
        {
            foreach (var (rel, source) in sources)
            {
                var target = Inside(to, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                // Complete under another name first, so a failed copy never looks like a game update.
                if (rel == Ini) File.WriteAllText(part, ini, System.Text.Encoding.Latin1);
                else if (source is byte[] bytes) File.WriteAllBytes(part, bytes);
                else File.Copy((string)source, part, true);
                var backup = File.Exists(target);
                if (backup && File.Exists(target + Backup)) throw new OptiProblem($"An old copy of {rel} is in the way");
                // The note first: if the power goes now, what it says can still be undone.
                list.Add(new JsonObject { ["path"] = rel, ["backup"] = backup, ["sha256"] = Sha(part) });
                WriteNote(to, ours);
                if (backup) File.Move(target, target + Backup);
                File.Move(part, target);
            }
        }
        catch
        {
            File.Delete(part);
            TakeOut(to);
            throw;
        }
    }

    public void Remove(OptiGame game)
    {
        using var _ = _lock.EnterScope();
        NotRunning(game);
        if (Look(game).Installed is not { } i) throw new OptiProblem("OptiScaler isn't in this game");
        TakeOut(Path.GetFullPath(Path.Combine(game.Folder, i.Folder)));
    }

    private static void TakeOut(string folder)
    {
        var note = ReadNote(folder);
        var all = Files(note).Reverse().ToList();
        // Everything is looked at before anything is taken out.
        foreach (var f in all) Inside(folder, f.Path);
        if ((string?)note["live"] is { } live) foreach (var name in new[] { "command", "command.part", "reply", "reply.part" }) if (Directory.Exists(Inside(folder, live))) File.Delete(Inside(folder, $"{live}/{name}"));
        foreach (var (path, backup, sha) in all)
        {
            var target = Inside(folder, path);
            var original = target + Backup;
            if (File.Exists(target))
            {
                // The original wasn't moved aside yet, so this is still the game's own.
                if (backup && !File.Exists(original)) continue;
                // A game update put its own file here: that one stays.
                if (path != Ini && Sha(target) != sha) { if (backup) File.Delete(original); continue; }
                File.SetAttributes(target, FileAttributes.Normal);
                File.Delete(target);
            }
            if (backup && File.Exists(original)) File.Move(original, target);
            for (var up = Path.GetDirectoryName(path); !string.IsNullOrEmpty(up); up = Path.GetDirectoryName(up))
            {
                var dir = Inside(folder, up);
                if (!Directory.Exists(dir) || Directory.EnumerateFileSystemEntries(dir).Any()) break;
                Directory.Delete(dir);
            }
        }
        foreach (var log in new[] { "OptiScaler.log", "fakenvapi.log" }) File.Delete(Path.Combine(folder, log));
        File.Delete(Path.Combine(folder, Note));
    }

    /// <summary>Chooses another upscaler when all it needs is in the game already. Returns false when files are missing.</summary>
    public bool Choose(OptiGame game, OptiUpscaler upscaler)
    {
        using var _ = _lock.EnterScope();
        var now = Look(game).Installed ?? throw new OptiProblem("OptiScaler isn't in this game");
        if (upscaler != OptiUpscaler.Xess && !now.HasFsr) return false;
        var folder = Path.GetFullPath(Path.Combine(game.Folder, now.Folder));
        var ini = OptiIni.Upscaler(OptiIni.Read(Path.Combine(folder, Ini)), Place(upscaler), now.Nightly);
        OptiIni.Write(Path.Combine(folder, Ini), ini);
        var note = ReadNote(folder);
        note["upscaler"] = Word(upscaler);
        WriteNote(folder, note);
        return true;
    }

    public void Save(OptiGame game, OptiSettings to)
    {
        using var _ = _lock.EnterScope();
        var look = Look(game);
        if (look.Installed is not { } i || look.Settings is not { } before) throw new OptiProblem("OptiScaler isn't in this game");
        var path = Path.Combine(game.Folder, i.Folder, Ini);
        OptiIni.Write(path, OptiIni.Change(OptiIni.Read(path), before, to));
    }
}
