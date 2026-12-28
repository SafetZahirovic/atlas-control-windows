using System.Diagnostics;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AtlasControl.Windows;

internal sealed record SteamDrive(string Drive, string Label, string Library, bool Existing, long FreeBytes, int Index = -1)
{
    public string Title => $"{Drive} {Label} · {Format(FreeBytes)} free";
    public string Detail => Existing ? $"Steam library · {Library}" : $"Create a Steam library · {Library}";

    internal static string Format(long bytes) => bytes >= 1L << 30
        ? $"{bytes / (double)(1L << 30):0.#} GB"
        : $"{Math.Max(1, bytes / (1L << 20))} MB";
}

internal enum SteamClientState { NotInstalled, NotRunning, Starting, SignInRequired, Online, Error }

internal sealed record SteamClientDownload(
    uint AppId, string Name, double? Percent, long BytesDownloaded, long BytesTotal,
    double SpeedBytesPerSecond, int EtaSeconds, bool Paused, bool Active, bool Queued, bool Completed, string? Error)
{
    public string StatusText
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Error)) return Error!;
            var parts = new List<string> { Paused ? "Paused in Steam" : Active ? "Downloading in Steam" : "Queued in Steam" };
            if (!Paused && SpeedBytesPerSecond >= 1024) parts.Add(AtlasControl.SystemGlance.FormatRate(SpeedBytesPerSecond));
            if (!Paused && EtaSeconds > 0) parts.Add(Eta(EtaSeconds));
            return string.Join(" · ", parts);
        }
    }

    private static string Eta(int seconds) => seconds >= 3600
        ? $"{seconds / 3600} h {seconds % 3600 / 60} min left"
        : seconds >= 60 ? $"{seconds / 60} min left" : $"{Math.Max(1, seconds)} s left";
}

internal sealed record SteamClientSnapshot(
    SteamClientState State, string? Account, IReadOnlyList<SteamDrive> Folders,
    IReadOnlyList<SteamClientDownload> Downloads, string? Message)
{
    internal static SteamClientSnapshot Off(SteamClientState state, string? message = null) =>
        new(state, null, [], [], message);
}

internal sealed record SteamFolderJson(int Index, string? Path, string? Label, string? Drive, long Free, bool IsDefault);
internal sealed record SteamOverviewJson(string? Client, string? State, int Flags, int AppId, double Speed, double Percent, int Eta, bool Paused);
internal sealed record SteamItemJson(string? Client, int AppId, bool Active, bool Paused, bool Completed, int Queue, int Result, string? Error, double Percent, long Bytes, long Total, long Target);
internal sealed record SteamQueryJson(List<SteamFolderJson>? Folders, List<SteamOverviewJson>? Overviews, List<SteamItemJson>? Items, Dictionary<string, string>? Names, string? Error);

/// <summary>Talks to the signed-in Steam client on this device through its loopback interface and headless console.</summary>
internal static class SteamClient
{
    private const int DebugPort = 8080;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(2) };
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    private static ClientWebSocket? _socket;
    private static int _messageId;

    /// <summary>For tests: lets a test drive the Start screen without a Windows Steam install.</summary>
    internal static bool? RunningOverride { get; set; }
    internal static bool? InstalledOverride { get; set; }

    internal static IReadOnlyList<SteamDrive>? LastFolders { get; private set; }

    internal static string? SteamRoot
    {
        get
        {
            if (!OperatingSystem.IsWindows()) return null;
            try
            {
                if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is not string raw || string.IsNullOrWhiteSpace(raw)) return null;
                var path = Path.GetFullPath(raw.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar));
                return Directory.Exists(path) ? path : null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException) { return null; }
        }
    }

    internal static string? SteamExe => SteamRoot is { } root ? Path.Combine(root, "steam.exe") : null;

    internal static bool Installed => InstalledOverride ?? (SteamExe is { } exe && File.Exists(exe));

    internal static bool IsRunning
    {
        get
        {
            if (RunningOverride is { } preset) return preset;
            if (!OperatingSystem.IsWindows()) return false;
            try
            {
                if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess", "pid", null) is int pid && pid > 0)
                {
                    try
                    {
                        using var one = Process.GetProcessById(pid);
                        if (!one.HasExited && string.Equals(one.ProcessName, "steam", StringComparison.OrdinalIgnoreCase)) return true;
                    }
                    catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
                }
                return Process.GetProcessesByName("steam").Length > 0;
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { return false; }
        }
    }

    internal static uint ActiveUser()
    {
        if (!OperatingSystem.IsWindows()) return 0;
        try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess", "ActiveUser", null) is int id && id > 0 ? unchecked((uint)id) : 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return 0; }
    }

    internal static string? ActiveAccountName()
    {
        if (!OperatingSystem.IsWindows() || SteamRoot is not { } root) return null;
        try
        {
            var file = Path.Combine(root, "config", "loginusers.vdf");
            return File.Exists(file) ? AccountName(File.ReadAllText(file), ActiveUser()) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    internal static string? AccountName(string loginUsers, uint activeUser = 0)
    {
        var preferred = activeUser == 0 ? null : (76561197960265728UL + activeUser).ToString(System.Globalization.CultureInfo.InvariantCulture);
        string? recent = null, first = null;
        foreach (Match user in Regex.Matches(loginUsers, @"""(?<id>\d{17})""\s*\{(?<body>[^{}]*)\}"))
        {
            var raw = Regex.Match(user.Groups["body"].Value, @"""AccountName""\s+""([^""]+)""").Groups[1].Value.Trim();
            var name = raw.Length > 0 && raw.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.') ? raw : null;
            if (name is null) continue;
            if (preferred is not null && user.Groups["id"].Value == preferred) return name;
            if (Regex.IsMatch(user.Groups["body"].Value, @"""MostRecent""\s+""1""")) recent ??= name;
            first ??= name;
        }
        return recent ?? first;
    }

    internal static void StartSteam()
    {
        if (!OperatingSystem.IsWindows()) throw new AppProblem("Steam can only be started on Windows.");
        if (!Installed || SteamExe is not { } exe || SteamRoot is not { } root) throw new AppProblem("Steam isn't installed on this device.");
        if (IsRunning) return;
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(exe, "-silent") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = root });
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            throw new AppProblem("Steam couldn't be started. Check that Steam is installed.");
        }
    }

    internal static void ShowSteam()
    {
        if (SteamExe is not { } exe || SteamRoot is not { } root) return;
        try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = root })?.Dispose(); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    internal static async Task<SteamClientSnapshot> InspectAsync(CancellationToken token = default)
    {
        if (!Installed) return SteamClientSnapshot.Off(SteamClientState.NotInstalled, "Steam isn't installed on this device.");
        if (!IsRunning) return SteamClientSnapshot.Off(SteamClientState.NotRunning);
        var user = ActiveUser();
        var account = ActiveAccountName();
        if (user == 0)
        {
            // A running client that still needs a sign-in is not an error; the loading screen waits for it.
            return SteamClientSnapshot.Off(SteamClientState.SignInRequired);
        }
        var query = await QueryAsync(token);
        if (query is null) return SteamClientSnapshot.Off(SteamClientState.Starting);
        if (!string.IsNullOrWhiteSpace(query.Error)) return SteamClientSnapshot.Off(SteamClientState.Error, "Steam couldn't be read: " + query.Error);
        var folders = SteamFolders.FromFolders(query.Folders ?? []);
        if (folders.Count == 0) return SteamClientSnapshot.Off(SteamClientState.Starting);
        var downloads = MapDownloads(query, folders);
        LastFolders = folders;
        return new(SteamClientState.Online, account, folders, downloads, null);
    }

    internal static SteamClientSnapshot Interpret(bool installed, bool running, uint activeUser, string? account, SteamQueryJson? query)
    {
        if (!installed) return SteamClientSnapshot.Off(SteamClientState.NotInstalled, "Steam isn't installed on this device.");
        if (!running) return SteamClientSnapshot.Off(SteamClientState.NotRunning);
        if (activeUser == 0) return SteamClientSnapshot.Off(SteamClientState.SignInRequired);
        if (query is null) return SteamClientSnapshot.Off(SteamClientState.Starting);
        if (!string.IsNullOrWhiteSpace(query.Error)) return SteamClientSnapshot.Off(SteamClientState.Error, "Steam couldn't be read: " + query.Error);
        var folders = SteamFolders.FromFolders(query.Folders ?? []);
        if (folders.Count == 0) return SteamClientSnapshot.Off(SteamClientState.Starting);
        return new(SteamClientState.Online, account, folders, MapDownloads(query, folders), null);
    }

    internal static List<SteamClientDownload> MapDownloads(SteamQueryJson query, IReadOnlyList<SteamDrive> folders)
    {
        var names = query.Names ?? [];
        var list = new List<SteamClientDownload>();
        foreach (var item in query.Items ?? [])
        {
            if (item.AppId <= 0) continue;
            var client = item.Client ?? "0";
            var overview = query.Overviews?.FirstOrDefault(x => (x.Client ?? "0") == client && x.AppId == item.AppId);
            var percent = item.Percent;
            if (overview is not null && overview.Percent > 0) percent = Math.Max(percent, overview.Percent);
            if (percent <= 0 && item.Total > 0) percent = item.Bytes * 100.0 / item.Total;
            percent = Math.Clamp(percent, 0, 100);
            double? shownPercent = percent > 0 || item.Bytes > 0 || item.Total > 0 ? percent : null;
            var speed = item.Active && overview is not null ? Math.Max(0, overview.Speed) : 0;
            var eta = item.Active && overview is not null && overview.Eta > 0 ? overview.Eta : -1;
            var paused = item.Paused || (item.Active && overview?.Paused == true);
            var queued = !item.Active && !paused;
            var error = string.IsNullOrWhiteSpace(item.Error) ? null : item.Error.Trim();
            if (item.Result != 0 && error is null) error = $"Steam error {item.Result}";
            var name = names.TryGetValue(item.AppId.ToString(System.Globalization.CultureInfo.InvariantCulture), out var found) && !string.IsNullOrWhiteSpace(found)
                ? found : $"Steam app {item.AppId}";
            list.Add(new SteamClientDownload((uint)item.AppId, name, shownPercent, item.Bytes, item.Total,
                speed, eta, paused, item.Active && !paused, queued, item.Completed, error));
        }
        return list.OrderByDescending(x => x.Active).ThenByDescending(x => x.Paused).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    internal static async Task InstallAsync(uint appId, SteamDrive drive, CancellationToken token = default)
    {
        if (appId == 0) throw new AppProblem("This game doesn't have a Steam app id.");
        var snapshot = await InspectAsync(token);
        if (snapshot.State != SteamClientState.Online) throw new AppProblem(snapshot.State == SteamClientState.NotRunning ? "Steam isn't running." : "Steam isn't signed in.");
        var folder = snapshot.Folders.FirstOrDefault(f => drive.Index >= 0
            ? f.Index == drive.Index
            : string.Equals(NormalizePath(f.Library), NormalizePath(drive.Library), StringComparison.OrdinalIgnoreCase));
        if (folder is null && !drive.Existing)
        {
            Log.Add($"Steam: adding library {drive.Library}");
            await RunClientCommandAsync($"library_folder_add \"{drive.Library}\"", token);
            for (var i = 0; i < 12; i++)
            {
                await Task.Delay(250, token);
                snapshot = await InspectAsync(token);
                folder = snapshot.Folders.FirstOrDefault(f => string.Equals(NormalizePath(f.Library), NormalizePath(drive.Library), StringComparison.OrdinalIgnoreCase));
                if (folder is not null) break;
            }
        }
        if (folder is null) throw new AppProblem("Steam couldn't find that library folder. Add it in Steam and try again.");
        var command = InstallCommand(appId, folder.Index);
        Log.Add($"Steam client: {command}");
        await RunClientCommandAsync(command, token);
        for (var i = 0; i < 40; i++)
        {
            await Task.Delay(250, token);
            snapshot = await InspectAsync(token);
            if (snapshot.Downloads.Any(d => d.AppId == appId)) return;
            if (SteamInstall.IsInstalled(appId) || SteamInstall.HasManifest(appId)) return;
            if (InstallError(appId) is { } error) throw new AppProblem(error);
        }
        if (InstallError(appId) is { } last) throw new AppProblem(last);
        throw new AppProblem("Steam didn't start the download. Try again or check Steam.");
    }

    internal static string InstallCommand(uint appId, int folderIndex) => $"app_install {appId} {folderIndex}";

    internal static async Task CancelAsync(uint appId, CancellationToken token = default)
    {
        var js = $"(function(){{try{{SteamClient.Downloads.RemoveFromDownloadList({appId});return 'ok';}}catch(e){{return 'err '+String(e);}}}})()";
        var result = await EvaluateAsync(js, token);
        if (result is null) throw new AppProblem("Steam isn't connected.");
        if (result.StartsWith("err", StringComparison.Ordinal)) throw new AppProblem("Steam couldn't cancel this download.");
        for (var i = 0; i < 16; i++)
        {
            await Task.Delay(250, token);
            var snapshot = await InspectAsync(token);
            if (snapshot.Downloads.All(d => d.AppId != appId)) return;
        }
        throw new AppProblem("Steam is still downloading this game. Cancel it in Steam's Downloads page.");
    }

    internal static async Task UninstallAsync(SteamGame game, CancellationToken token = default)
    {
        if (!IsRunning)
        {
            SteamInstall.Uninstall(game);
            return;
        }
        var command = $"app_uninstall {game.Id}";
        Log.Add($"Steam client: {command}");
        await RunClientCommandAsync(command, token);
        for (var i = 0; i < 60; i++)
        {
            await Task.Delay(500, token);
            if (!SteamInstall.HasManifest(game.Id)) return;
        }
        throw new AppProblem("Steam didn't remove this game. Try again from Steam.");
    }

    internal static string? InstallError(uint appId)
    {
        if (SteamRoot is not { } root) return null;
        var text = TailLog(Path.Combine(root, "logs", "content_log.txt"));
        if (text.Length == 0) return null;
        Match? last = null;
        foreach (Match m in Regex.Matches(text, $@"Failed installing AppID\s+{appId}\b[^\r\n]*"))
            last = m;
        if (last is null) return null;
        var line = last.Value.Trim();
        var detail = Regex.Match(line, @"\(([^)]*)\)").Groups[1].Value.Trim();
        if (detail.Length == 0) detail = line;
        if (detail.Contains("Missing configuration", StringComparison.OrdinalIgnoreCase))
            return "Steam couldn't install this game (missing configuration).";
        if (detail.Contains("license", StringComparison.OrdinalIgnoreCase) || detail.Contains("not available", StringComparison.OrdinalIgnoreCase))
            return "Your Steam account can't install this game.";
        return "Steam couldn't install this game: " + detail;
    }

    private static string TailLog(string path)
    {
        try
        {
            if (!File.Exists(path)) return "";
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var start = Math.Max(0, file.Length - 131072);
            file.Seek(start, SeekOrigin.Begin);
            using var reader = new StreamReader(file, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }

    private static async Task RunClientCommandAsync(string command, CancellationToken token)
    {
        var quoted = JsonSerializer.Serialize(command);
        var js = $"(async()=>{{try{{await SteamClient.Console.ExecCommand({quoted});return 'ok';}}catch(e){{return 'err '+String(e);}}}})()";
        var result = await EvaluateAsync(js, token);
        if (result is null) throw new AppProblem("Steam isn't connected. Open the Steam tab and try again.");
        if (result.StartsWith("err", StringComparison.Ordinal))
            throw new AppProblem("Steam couldn't run the command. Try again in Steam.");
    }

    private static string NormalizePath(string path)
    {
        try { return Path.GetFullPath(path.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar)).TrimEnd(Path.DirectorySeparatorChar); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return path.TrimEnd('\\', '/'); }
    }

    private static async Task<SteamQueryJson?> QueryAsync(CancellationToken token)
    {
        const string js = """
            (async()=>{try{
             const folders=(await SteamClient.InstallFolder.GetInstallFolders()).filter(f=>f.bIsMounted!==false).map(f=>({Index:f.nFolderIndex|0,Path:f.strFolderPath,Label:f.strUserLabel||"",Drive:(f.strDriveName||"").replace(/[\\\/]+$/,""),Free:Number(f.nFreeSpace)||0,IsDefault:!!f.bIsDefaultFolder}));
             const overviews=[];
             const om=downloadsStore&&downloadsStore.m_DownloadOverview;
             if(om&&om.forEach){om.forEach((v,k)=>{overviews.push({Client:String(k),State:String(v.update_state||""),Flags:v.update_state_flags|0,AppId:v.update_appid|0,Speed:Number(v.update_network_bytes_per_second)||0,Percent:Number(v.overall_percent_complete)||0,Eta:Number(v.overall_estimated_time_remaining_sec)||-1,Paused:!!v.paused});});}
             const items=[]; const im=downloadsStore&&downloadsStore.m_DownloadItems; const now=Math.floor(Date.now()/1000);
             if(im&&im.forEach){im.forEach((list,k)=>{for(const it of (list||[])){
               const infos=it.update_type_info||[]; const pending=infos.some(u=>u&&u.has_update&&!u.completed);
               const active=!!it.active, paused=!!it.paused, queue=Number(it.queue_index);
               const deferred=Number(it.deferred_time)||0; const later=!active&&!paused&&queue<0&&deferred>now;
               if(!(active||paused||queue>=0||(pending&&!later))) continue;
               let best=0,bytes=0,total=0;
               for(const u of infos){if(!u)continue; const pct=Number(u.overall_percent_complete)||0; if(pct>best)best=pct; if(u.has_update||u.completed||pending){for(const p of (u.progress||[])){const b=Number(p.bytes_in_progress)||0,t=Number(p.bytes_total)||0; if(t>0){bytes+=b;total+=t;}}}}
               items.push({Client:String(k),AppId:it.appid|0,Active:active,Paused:paused,Completed:!!it.completed,Queue:queue,Result:Number(it.update_result)||0,Error:String(it.update_error||""),Percent:best,Bytes:bytes,Total:total,Target:Number(it.target_buildid)||0});
             }});}
             const ids=new Set(items.map(x=>x.AppId)); const names={}; const apps=(window.appStore&&appStore.allApps)||[];
             for(const a of apps){if(ids.has(a.appid)) names[String(a.appid)]=a.display_name||a.name||"";}
             return JSON.stringify({Folders:folders,Overviews:overviews,Items:items,Names:names});
            }catch(e){return JSON.stringify({Error:String(e)});}})()
            """;
        var value = await EvaluateAsync(js, token);
        if (value is null) return null;
        try { return JsonSerializer.Deserialize<SteamQueryJson>(value, JsonOptions); }
        catch (JsonException) { return null; }
    }

    private static async Task<string?> EvaluateAsync(string expression, CancellationToken token)
    {
        await Gate.WaitAsync(token);
        try
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    if (_socket is not { State: WebSocketState.Open })
                    {
                        CloseSocket();
                        if (await OpenSocketAsync(token) is not { } socket) return null;
                        _socket = socket;
                    }
                    var id = ++_messageId;
                    var payload = JsonSerializer.Serialize(new
                    {
                        id,
                        method = "Runtime.evaluate",
                        @params = new { expression, returnByValue = true, awaitPromise = true }
                    });
                    var bytes = Encoding.UTF8.GetBytes(payload);
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(TimeSpan.FromSeconds(4));
                    await _socket.SendAsync(bytes, WebSocketMessageType.Text, true, timeout.Token);
                    var buffer = new byte[65536];
                    while (true)
                    {
                        using var message = new MemoryStream();
                        WebSocketReceiveResult result;
                        do
                        {
                            result = await _socket.ReceiveAsync(buffer, timeout.Token);
                            if (result.MessageType == WebSocketMessageType.Close) throw new WebSocketException("Steam closed the connection.");
                            message.Write(buffer, 0, result.Count);
                            if (message.Length > 4 * 1024 * 1024) throw new IOException("Steam answer too large.");
                        } while (!result.EndOfMessage);
                        using var doc = JsonDocument.Parse(message.ToArray());
                        if (!doc.RootElement.TryGetProperty("id", out var gotId) || gotId.GetInt32() != id) continue;
                        if (!doc.RootElement.TryGetProperty("result", out var root)) continue;
                        if (root.TryGetProperty("exceptionDetails", out _)) return null;
                        if (root.TryGetProperty("result", out var value) && value.TryGetProperty("value", out var text) && text.ValueKind == JsonValueKind.String)
                            return text.GetString();
                        return null;
                    }
                }
                catch (Exception e) when (e is WebSocketException or IOException or OperationCanceledException or ObjectDisposedException or InvalidOperationException or System.ComponentModel.Win32Exception or JsonException)
                {
                    CloseSocket();
                    if (attempt == 1 || token.IsCancellationRequested) return null;
                }
            }
            return null;
        }
        finally { Gate.Release(); }
    }

    private static async Task<ClientWebSocket?> OpenSocketAsync(CancellationToken token)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            var response = await Http.GetStringAsync($"http://127.0.0.1:{DebugPort}/json/list", timeout.Token);
            using var list = JsonDocument.Parse(response);
            if (list.RootElement.ValueKind != JsonValueKind.Array) return null;
            foreach (var target in list.RootElement.EnumerateArray())
            {
                if (!target.TryGetProperty("title", out var title) || title.GetString() != "SharedJSContext") continue;
                if (!target.TryGetProperty("webSocketDebuggerUrl", out var url) || url.GetString() is not { } wsUrl) continue;
                var socket = new ClientWebSocket();
                socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
                await socket.ConnectAsync(new Uri(wsUrl), timeout.Token);
                return socket;
            }
            return null;
        }
        catch (Exception e) when (e is HttpRequestException or WebSocketException or IOException or OperationCanceledException or JsonException or UriFormatException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    private static void CloseSocket()
    {
        if (_socket is not { } socket) return;
        _socket = null;
        try { socket.Dispose(); } catch (Exception) { }
    }
}

/// <summary>Polls Steam client download state while a Steam page is open.</summary>
internal static class SteamWatch
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static SteamClientSnapshot? _last;
    internal static IReadOnlyList<SteamClientDownload>? TestOverride { get; set; }
    private static readonly Lock BackgroundGate = new();
    private static CancellationTokenSource? _background;

    internal static SteamClientSnapshot? Last => _last;
    internal static IReadOnlyList<SteamClientDownload> Downloads => TestOverride ?? _last?.Downloads ?? [];
    internal static event Action? Changed;

    /// <summary>Polls Steam while Download Mode needs to notice downloads even when the panel is closed.</summary>
    internal static void StartBackground()
    {
        lock (BackgroundGate)
        {
            if (_background is not null) return;
            var stop = new CancellationTokenSource();
            _background = stop;
            _ = Task.Run(async () =>
            {
                try
                {
                    while (!stop.Token.IsCancellationRequested)
                    {
                        await PollAsync();
                        await Task.Delay(1000, stop.Token);
                    }
                }
                catch (OperationCanceledException) when (stop.Token.IsCancellationRequested) { }
                finally
                {
                    lock (BackgroundGate) if (ReferenceEquals(_background, stop)) _background = null;
                }
            });
        }
    }

    internal static void StopBackground()
    {
        lock (BackgroundGate)
        {
            _background?.Cancel();
            _background?.Dispose();
            _background = null;
        }
    }

    internal static void Set(SteamClientSnapshot snapshot)
    {
        _last = snapshot;
        Changed?.Invoke();
    }

    internal static void SetTestDownloads(IReadOnlyList<SteamClientDownload>? downloads)
    {
        TestOverride = downloads;
        Changed?.Invoke();
    }

    internal static async Task PollAsync()
    {
        if (TestOverride is not null) return;
        if (!await Gate.WaitAsync(0)) return;
        try
        {
            var snapshot = await SteamClient.InspectAsync();
            Set(snapshot);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        finally { Gate.Release(); }
    }
}

/// <summary>Steam's real library folders, with a fallback for tests and unusual installs.</summary>
internal static class SteamFolders
{
    internal static IReadOnlyList<SteamDrive>? Override { get; set; }

    internal static IReadOnlyList<SteamDrive> Drives()
    {
        if (Override is { } preset) return preset;
        if (SteamClient.LastFolders is { Count: > 0 } live) return live;
        try
        {
            var drives = new List<(string Root, string Label, long Free)>();
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (!drive.IsReady || drive.DriveType != DriveType.Fixed) continue;
                    drives.Add((drive.RootDirectory.FullName, drive.VolumeLabel, drive.AvailableFreeSpace));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            return BuildDrives(OptiPackage.Libraries(), drives);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    internal static IReadOnlyList<SteamDrive> FromFolders(IEnumerable<SteamFolderJson> folders)
    {
        var result = new List<SteamDrive>();
        foreach (var folder in folders)
        {
            if (string.IsNullOrWhiteSpace(folder.Path)) continue;
            var path = folder.Path.TrimEnd('\\', '/');
            var root = string.IsNullOrWhiteSpace(folder.Drive) ? Path.GetPathRoot(path) ?? path : folder.Drive!;
            var drive = root.TrimEnd('\\', '/');
            if (drive.Length == 0) continue;
            var label = string.IsNullOrWhiteSpace(folder.Label) ? "Local disk" : folder.Label!.Trim();
            result.Add(new SteamDrive(drive, label, path, true, folder.Free, folder.Index));
        }
        return result.OrderBy(d => d.Drive, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static IReadOnlyList<SteamDrive> BuildDrives(IEnumerable<string> libraries, IEnumerable<(string Root, string Label, long FreeBytes)> drives)
    {
        var libraryList = libraries.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.TrimEnd('\\', '/')).ToArray();
        var byDrive = new Dictionary<string, (string Library, int Index)>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < libraryList.Length; i++)
        {
            var key = DriveKey(libraryList[i]);
            if (key.Length > 0 && !byDrive.ContainsKey(key)) byDrive[key] = (libraryList[i], i);
        }
        var result = new List<SteamDrive>();
        foreach (var (root, label, free) in drives)
        {
            var key = DriveKey(root);
            if (key.Length == 0) continue;
            var exists = byDrive.TryGetValue(key, out var found);
            var library = exists ? found.Library : Regex.IsMatch(root, @"^[A-Za-z]:")
                ? root.Replace('/', '\\').TrimEnd('\\') + "\\SteamLibrary"
                : Path.Combine(root.TrimEnd('\\', '/'), "SteamLibrary");
            var drive = key.Length == 3 && key[1] == ':' ? key[..2] : key.TrimEnd('\\', '/');
            result.Add(new SteamDrive(drive, string.IsNullOrWhiteSpace(label) ? "Local disk" : label.Trim(), library, exists, free, exists ? found.Index : -1));
        }
        return result.OrderBy(d => d.Drive, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static string DriveKey(string path)
    {
        var match = Regex.Match(path, @"^([A-Za-z]:)");
        if (match.Success) return match.Groups[1].Value.ToUpperInvariant() + "\\";
        var root = Path.GetPathRoot(path) ?? "";
        return root.Length == 0 ? "" : root.TrimEnd('\\', '/').ToUpperInvariant() + "/";
    }
}
