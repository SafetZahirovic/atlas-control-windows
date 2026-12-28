using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AtlasControl.Windows;

internal sealed record SteamDrive(string Drive, string Label, string Library, bool Existing, long FreeBytes)
{
    public string Title => $"{Drive} {Label} · {Format(FreeBytes)} free";
    public string Detail => Existing ? $"Steam library · {Library}" : $"Create a Steam library · {Library}";

    internal static string Format(long bytes) => bytes >= 1L << 30
        ? $"{bytes / (double)(1L << 30):0.#} GB"
        : $"{Math.Max(1, bytes / (1L << 20))} MB";
}

internal sealed record SteamInstallOutcome(bool Success, bool Cancelled, string? Error);

/// <summary>Installs owned Steam games with QR sign-in, without opening the Steam client.</summary>
internal sealed class SteamDepotClient
{
    public static SteamDepotClient Shared { get; } = new();
    private static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AtlasControl", "DepotDownloader");
    internal static string Exe => Path.Combine(Root, "DepotDownloader.exe");
    private const string Download = "https://github.com/SteamRE/DepotDownloader/releases/download/DepotDownloader_3.4.0/DepotDownloader-windows-x64.zip";
    private const string DownloadHash = "41C9E9F0DF54B3AD02E67A11726756E5C73283BD7C2E1B04ACFA5AE4C2ED3767";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };
    internal static IReadOnlyList<SteamDrive>? DriveOverride { get; set; }
    internal static bool SkipSetup { get; set; }
    internal static string? AccountFileOverride { get; set; }
    private static string AccountFile => AccountFileOverride ?? Path.Combine(Root, "account.txt");

    internal static string? SavedAccount()
    {
        try
        {
            if (File.Exists(AccountFile) && CleanAccount(File.ReadAllText(AccountFile)) is { } saved) return saved;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return HasStoredCredentials() ? ActiveSteamAccountName() : null;
    }

    internal static void SaveAccount(string? account)
    {
        if (CleanAccount(account) is not { } name) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AccountFile)!);
            File.WriteAllText(AccountFile, name);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    internal static void ClearSavedAccount()
    {
        try { File.Delete(AccountFile); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static string? CleanAccount(string? account)
    {
        var name = account?.Trim();
        return name is { Length: > 0 } && name.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.') ? name : null;
    }

    private static bool HasStoredCredentials()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IsolatedStorage");
            return Directory.Exists(root) && Directory.EnumerateFiles(root, "account.config", SearchOption.AllDirectories).Any(f => new FileInfo(f).Length > 0);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    internal static string? ActiveSteamAccountName()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is not string steam) return null;
            var file = Path.Combine(steam, "config", "loginusers.vdf");
            if (!File.Exists(file)) return null;
            var active = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess", "ActiveUser", null) is int id && id > 0 ? (uint)id : 0;
            return AccountName(File.ReadAllText(file), active);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    internal static string? AccountName(string loginUsers, uint activeUser = 0)
    {
        var preferred = activeUser == 0 ? null : (76561197960265728UL + activeUser).ToString(System.Globalization.CultureInfo.InvariantCulture);
        string? recent = null, first = null;
        foreach (Match user in Regex.Matches(loginUsers, @"""(?<id>\d{17})""\s*\{(?<body>[^{}]*)\}"))
        {
            var name = CleanAccount(Regex.Match(user.Groups["body"].Value, @"""AccountName""\s+""([^""]+)""").Groups[1].Value);
            if (name is null) continue;
            if (preferred is not null && user.Groups["id"].Value == preferred) return name;
            if (Regex.IsMatch(user.Groups["body"].Value, @"""MostRecent""\s+""1""")) recent ??= name;
            first ??= name;
        }
        return recent ?? first;
    }

    internal static string Arguments(SteamGame game, string target, string? account, IEnumerable<uint>? depots = null)
    {
        var name = CleanAccount(account);
        var login = name is null
            ? "-qr -remember-password"
            : $"-username \"{name}\" -password __atlas_saved_session__ -remember-password";
        var chosen = depots is null ? "" : " -depot " + string.Join(" ", depots.Select(id => id.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        return $"-app {game.Id}{chosen} -dir \"{target}\" -validate {login} -os windows -osarch 64";
    }

    internal static bool IsOptionalDepot(SteamGame game, uint depotId)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            var root = OptiPackage.Libraries().FirstOrDefault();
            return !string.IsNullOrWhiteSpace(root) && SteamCatalog.IsProxiedDepot(root, game.Id, depotId);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    private static string DriveKey(string path)
    {
        var match = Regex.Match(path, @"^([A-Za-z]:)");
        if (match.Success) return match.Groups[1].Value.ToUpperInvariant() + "\\";
        var root = Path.GetPathRoot(path) ?? "";
        return root.Length == 0 ? "" : root.TrimEnd('\\', '/').ToUpperInvariant() + "/";
    }

    internal static IReadOnlyList<SteamDrive> BuildDrives(IEnumerable<string> libraries, IEnumerable<(string Root, string Label, long FreeBytes)> drives)
    {
        var byDrive = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in libraries)
        {
            var key = DriveKey(raw);
            if (key.Length > 0 && !byDrive.ContainsKey(key)) byDrive[key] = raw.TrimEnd('\\', '/');
        }
        var result = new List<SteamDrive>();
        foreach (var (root, label, free) in drives)
        {
            var key = DriveKey(root);
            if (key.Length == 0) continue;
            if (!byDrive.TryGetValue(key, out var library))
            {
                var windows = Regex.IsMatch(root, @"^[A-Za-z]:");
                var sep = windows ? "\\" : "/";
                library = (windows ? root.Replace('/', '\\') : root).TrimEnd('\\', '/') + sep + "SteamLibrary";
            }
            var drive = key.Length == 3 && key[1] == ':' ? key[..2] : key.TrimEnd('\\', '/');
            result.Add(new SteamDrive(drive, string.IsNullOrWhiteSpace(label) ? "Local disk" : label.Trim(), library, byDrive.ContainsKey(key), free));
        }
        return result.OrderBy(d => d.Drive, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static IReadOnlyList<SteamDrive> Drives()
    {
        if (DriveOverride is { } preset) return preset;
        try
        {
            var drives = new List<(string, string, long)>();
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                    drives.Add((d.RootDirectory.FullName, d.VolumeLabel, d.AvailableFreeSpace));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            return BuildDrives(OptiPackage.Libraries(), drives);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    internal static string FolderName(SteamGame game)
    {
        var name = !string.IsNullOrWhiteSpace(game.InstallDir) ? game.InstallDir : game.Name;
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Trim().TrimEnd('.');
    }

    internal static void EnsureLibrary(SteamDrive drive)
    {
        Directory.CreateDirectory(Path.Combine(drive.Library, "steamapps", "common"));
        if (drive.Existing) return;
        var steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        if (string.IsNullOrWhiteSpace(steam)) throw new AppProblem("Couldn’t find Steam on this device.");
        var file = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(file)) throw new AppProblem("Couldn’t find Steam’s library list.");
        var text = File.ReadAllText(file);
        foreach (Match match in Regex.Matches(text, @"""path""\s+""([^""]+)"""))
        {
            try
            {
                if (string.Equals(Path.GetFullPath(match.Groups[1].Value.Replace(@"\\", @"\")), Path.GetFullPath(drive.Library), StringComparison.OrdinalIgnoreCase)) return;
            }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { }
        }
        var next = 0;
        foreach (Match match in Regex.Matches(text, @"(?m)^\s*""(\d+)""\s*$"))
            if (int.TryParse(match.Groups[1].Value, out var n)) next = Math.Max(next, n + 1);
        var end = text.LastIndexOf('}');
        if (end < 0) throw new AppProblem("Steam’s library list could not be changed.");
        var escaped = drive.Library.Replace(@"\", @"\\").Replace("\"", "\\\"");
        var entry = $"\t\"{next}\"\n\t{{\n\t\t\"path\"\t\t\"{escaped}\"\n\t\t\"label\"\t\t\"\"\n\t\t\"contentid\"\t\t\"0\"\n\t\t\"totalsize\"\t\t\"0\"\n\t\t\"update_clean_bytes_tally\"\t\t\"0\"\n\t\t\"time_last_update_verified\"\t\t\"0\"\n\t\t\"apps\"\n\t\t{{\n\t\t}}\n\t}}\n";
        try { File.WriteAllText(file, text[..end] + entry + text[end..]); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new AppProblem("Steam’s library list could not be changed. Close Steam and try again."); }
    }

    public async Task EnsureInstalledAsync(Action<string> status, CancellationToken token)
    {
        if (SkipSetup || File.Exists(Exe)) return;
        Directory.CreateDirectory(Root);
        status("Downloading DepotDownloader…");
        var zip = Path.Combine(Root, "DepotDownloader.zip");
        try
        {
            using (var response = await Http.GetAsync(Download, HttpCompletionOption.ResponseHeadersRead, token))
            {
                response.EnsureSuccessStatusCode();
                await using var body = await response.Content.ReadAsStreamAsync(token);
                await using var file = File.Create(zip);
                await body.CopyToAsync(file, token);
            }
            await using (var check = File.OpenRead(zip))
                if (Convert.ToHexString(await SHA256.HashDataAsync(check, token)) != DownloadHash)
                    throw new AppProblem("The DepotDownloader download could not be verified. Try again.");
            ZipFile.ExtractToDirectory(zip, Root, true);
            File.Delete(zip);
            if (!File.Exists(Exe)) throw new AppProblem("The DepotDownloader download is incomplete.");
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            if (e is OperationCanceledException && token.IsCancellationRequested) throw;
            throw new AppProblem("DepotDownloader could not be downloaded. Check the connection and try again.");
        }
    }

    internal static void FinalizeInstall(SteamGame game, SteamDrive drive, string folder)
    {
        var target = Path.Combine(drive.Library, "steamapps", $"appmanifest_{game.Id}.acf");
        if (File.Exists(target)) return;
        var escapedFolder = folder.Replace(@"\", @"\\").Replace("\"", "\\\"");
        var escapedName = game.Name.Replace(@"\", @"\\").Replace("\"", "\\\"");
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var manifest = $$"""
            "AppState"
            {
                "appid"       "{{game.Id}}"
                "universe"    "1"
                "name"        "{{escapedName}}"
                "StateFlags"  "4"
                "installdir"  "{{escapedFolder}}"
                "LastUpdated" "{{now}}"
                "SizeOnDisk"  "0"
                "buildid"     "0"
                "UpdateResult" "0"
                "BytesToDownload" "0"
                "BytesDownloaded" "0"
                "BytesToStage" "0"
                "BytesStaged" "0"
                "TargetBuildID" "0"
                "AutoUpdateBehavior" "0"
                "AllowOtherDownloadsWhileRunning" "0"
                "ScheduledAutoUpdate" "0"
            }
            """;
        try { File.WriteAllText(target, manifest); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new AppProblem("The game was downloaded, but Steam’s app manifest could not be written."); }
    }

    internal static string Clean(string line) => Regex.Replace(line, @"\x1b\[[0-9;?]*[A-Za-z]", "").TrimEnd('\r', '\n');
}

internal sealed class DepotSession(SteamGame game, SteamDrive drive, string? savedAccount = null)
{
    private readonly string? _savedAccount = savedAccount;
    private Process? _process;
    private readonly CancellationTokenSource _stop = new();
    private bool _cancelled;
    private readonly List<string> _qrLines = [];
    private bool _inQr, _sawBlack;
    private int _quietRows;
    private string? _qrHash;
    private readonly object _gate = new();
    private readonly List<uint> _keyDepots = [];
    private uint? _blockedDepot;
    internal uint? BlockedDepot => _blockedDepot;
    internal IReadOnlyList<uint> KeyDepots => _keyDepots;
    public string Status { get; private set; } = "Starting…";
    public double? Percent { get; private set; }
    public string? Error { get; private set; }
    public string? SignedInAccount { get; private set; }
    public bool NeedsQr { get; private set; }
    public string[]? Qr { get; private set; }
    public string Target => Path.Combine(drive.Library, "steamapps", "common", SteamDepotClient.FolderName(game));
    public event Action? Changed;

    private void Set(string status)
    {
        Status = status;
        Changed?.Invoke();
    }

    private void Fail(string message)
    {
        if (Error is not null) return;
        Error = message;
        Set("Failed");
    }

    public void Cancel()
    {
        _cancelled = true;
        Set("Cancelling…");
        try { if (_process is { HasExited: false }) _process.Kill(true); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
        _stop.Cancel();
    }

    public async Task<SteamInstallOutcome> RunAsync()
    {
        if (!File.Exists(SteamDepotClient.Exe))
            return new(false, false, "DepotDownloader could not start. Check the connection and try again.");
        try { SteamDepotClient.EnsureLibrary(drive); }
        catch (AppProblem problem) { return new(false, false, problem.Message); }

        var excluded = new HashSet<uint>();
        SteamInstallOutcome outcome;
        for (var attempt = 0; ; attempt++)
        {
            IReadOnlyList<uint>? depots = excluded.Count == 0 ? null : _keyDepots.Where(id => !excluded.Contains(id)).ToArray();
            if (depots is { Count: 0 }) return new(false, false, "Steam blocked the game files. Try again.");
            if (attempt > 0 && _savedAccount is null && (SignedInAccount ?? SteamDepotClient.ActiveSteamAccountName()) is { } account)
                _retryAccount = account;
            var args = SteamDepotClient.Arguments(game, Target, _savedAccount ?? (attempt > 0 ? _retryAccount : null), depots);
            outcome = await RunProcessAsync(args);
            if (outcome.Success || outcome.Cancelled || _blockedDepot is not { } blocked
                || excluded.Contains(blocked) || _keyDepots.Count <= excluded.Count + 1
                || !SteamDepotClient.IsOptionalDepot(game, blocked)
                || attempt >= 2)
                break;
            excluded.Add(blocked);
            Error = null;
            Percent = null;
            Qr = null;
            _blockedDepot = null;
            _inQr = false;
            _qrLines.Clear();
            Set("Retrying without extra content…");
        }
        if (!outcome.Success) return outcome;
        if (!Directory.Exists(Target) || !Directory.EnumerateFileSystemEntries(Target).Any())
            return new(false, false, "DepotDownloader did not download any files. Check the game and the selected drive.");
        try
        {
            SteamDepotClient.FinalizeInstall(game, drive, SteamDepotClient.FolderName(game));
            Set("Installed");
            return new(true, false, null);
        }
        catch (AppProblem problem) { return new(false, false, problem.Message); }
    }

    private string? _retryAccount;

    private async Task<SteamInstallOutcome> RunProcessAsync(string arguments)
    {
        // DepotDownloader's ASCII QR code uses block characters. Without cp65001 a redirected Windows
        // stdout replaces them with "?", so set the console code page before it starts.
        var command = $"chcp 65001>nul & \"{SteamDepotClient.Exe}\" {arguments}";
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe")
        {
            Arguments = $"/d /s /c \"{command}\"",
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        try { _process = Process.Start(start) ?? throw new AppProblem("DepotDownloader could not start."); }
        catch (AppProblem problem) { return new(false, false, problem.Message); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { return new(false, false, "DepotDownloader could not start. Check the connection and try again."); }
        using var registration = _stop.Token.Register(() => { try { if (_process is { HasExited: false }) _process.Kill(true); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { } });
        var output = Pump(_process.StandardOutput);
        var errors = Pump(_process.StandardError);
        await Task.WhenAll(output, errors);
        try { await _process.WaitForExitAsync(); } catch (InvalidOperationException) { }
        if (_cancelled) return new(false, true, null);
        if (_cancelled || Error is not null) return new(false, false, Error ?? "DepotDownloader could not finish the install.");
        if (_process.ExitCode != 0) return new(false, false, Error ?? "DepotDownloader stopped before the install finished. Try again.");
        return new(true, false, null);
    }

    private async Task Pump(StreamReader reader)
    {
        while (await reader.ReadLineAsync() is { } raw) HandleLine(raw);
    }

    internal void HandleLine(string raw)
    {
        lock (_gate) Handle(SteamDepotClient.Clean(raw));
    }

    private void FinishQr()
    {
        _inQr = false;
        _sawBlack = false;
        _quietRows = 0;
        var rows = _qrLines.ToArray();
        _qrLines.Clear();
        var hash = string.Join("\n", rows);
        if (hash == _qrHash) return;
        _qrHash = hash;
        Qr = rows;
        Set("Scan with the Steam Mobile App");
    }

    private void Handle(string line)
    {
        if (line.Length == 0) return;
        if (!_inQr && line.Contains("Use the Steam Mobile App to sign in with this QR code", StringComparison.OrdinalIgnoreCase))
        {
            _inQr = true; _sawBlack = false; _quietRows = 0; _qrLines.Clear();
            Qr = null;
            Set("Preparing QR code…");
            return;
        }
        if (!_inQr && line.Contains("The QR code has changed", StringComparison.OrdinalIgnoreCase))
        {
            Qr = null;
            Set("Refreshing QR code…");
            return;
        }
        if (_inQr)
        {
            var qrLine = line.Length >= 20 && line.All(c => c == ' ' || c == '█');
            if (qrLine)
            {
                _qrLines.Add(line);
                if (line.Any(c => c == '█')) { _sawBlack = true; _quietRows = 0; }
                else if (_sawBlack && ++_quietRows >= 4 && _qrLines.Count >= 20) FinishQr();
                return;
            }
            if (_qrLines.Count >= 20) FinishQr();
            _inQr = false;
        }
        var text = line.Trim();
        if (text.Length == 0) return;
        var loggedIn = Regex.Match(text, @"^Logging '([^']+)' into Steam3", RegexOptions.IgnoreCase);
        if (loggedIn.Success) SignedInAccount = loggedIn.Groups[1].Value;
        if (text.StartsWith("Success!", StringComparison.OrdinalIgnoreCase))
        {
            if (Regex.Match(text, @"-username\s+(\S+)") is { Success: true } user) SignedInAccount = user.Groups[1].Value;
            Qr = null;
            Set("Signed in to Steam");
            return;
        }
        if (text.StartsWith("Processing depot", StringComparison.OrdinalIgnoreCase) || text.StartsWith("Using app branch", StringComparison.OrdinalIgnoreCase))
        {
            Qr = null;
            Set("Reading Steam library…");
            return;
        }
        if (Regex.Match(text, @"^\s*(\d+(?:\.\d+)?)%") is { Success: true } pct && double.TryParse(pct.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value))
        {
            Percent = Math.Clamp(value, 0, 100);
            Qr = null;
            Status = $"Downloading… {Percent:0}%";
            Changed?.Invoke();
            return;
        }
        if (text.Contains("Downloading depot", StringComparison.OrdinalIgnoreCase))
        {
            Qr = null; Percent ??= 0;
            Set(text.Contains("manifest", StringComparison.OrdinalIgnoreCase) ? "Reading Steam manifest…" : "Downloading…");
            return;
        }
        if (text.Contains("Validating", StringComparison.OrdinalIgnoreCase) || text.Contains("Pre-allocating", StringComparison.OrdinalIgnoreCase))
        {
            Qr = null;
            Set(text.Contains("Validating", StringComparison.OrdinalIgnoreCase) ? "Validating files…" : "Preparing files…");
            return;
        }
        if (text.StartsWith("Total downloaded:", StringComparison.OrdinalIgnoreCase))
        {
            Percent = 100; Qr = null;
            Set("Finishing…");
            return;
        }
        if (text.Contains("Success! App", StringComparison.OrdinalIgnoreCase) || text.Contains("fully installed", StringComparison.OrdinalIgnoreCase))
        {
            Percent = 100;
            Set("Finishing…");
            return;
        }
        if (Regex.IsMatch(text, @"(?i)unable to get steam3 credentials|failed to authenticate|initializesteam failed|access token was rejected|invalid ?password|invalid ?signature|unable to login to steam3:\s*(?:invalid|access|expired|revoked|denied|accountnotfound|banned)|steam guard|logon denied"))
        {
            if (_savedAccount is not null) NeedsQr = true;
            Fail(_savedAccount is not null ? "Saved Steam login expired. Scan the QR code again." : "Steam sign-in failed. Try the QR code again.");
            return;
        }
        if (Regex.IsMatch(text, @"(?i)lost connection to steam|unable to login to steam3:|disconnected from steam"))
        {
            Fail("Steam is unavailable right now. Try again.");
            return;
        }
        var key = Regex.Match(text, @"^Got depot key for (\d+) result: OK", RegexOptions.IgnoreCase);
        if (key.Success && uint.TryParse(key.Groups[1].Value, out var keyId))
        {
            if (!_keyDepots.Contains(keyId)) _keyDepots.Add(keyId);
            return;
        }
        var blocked = Regex.Match(text, @"^Encountered (?:401|403|404) for depot manifest (\d+)", RegexOptions.IgnoreCase);
        if (blocked.Success && uint.TryParse(blocked.Groups[1].Value, out var blockedId))
        {
            _blockedDepot = blockedId;
            Fail($"Steam blocked optional content ({blockedId}).");
            return;
        }

        // A per-depot "not available from this account" is a skipped DLC or extra, not a failed game.
        if (Regex.IsMatch(text, @"(?i)^app \d+ \(.*\) is not available from this account\.|does not own|no license"))
        {
            Fail("Steam said this account does not own this game.");
            return;
        }
        if (Regex.IsMatch(text, @"(?i)^error:|download failed|unable to create install directories|no valid depot key|was not completely downloaded|unable to download manifest|^failed to download|failed to allocate|encountered \d+ for depot|not listed for app|couldn't find any depots to download"))
        {
            Fail("DepotDownloader: " + text);
            return;
        }
    }
}
