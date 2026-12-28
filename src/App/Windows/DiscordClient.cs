using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AtlasControl.Windows;

/// <summary>Atlas's private Discord client. Discord keeps its own credentials and voice transport.</summary>
internal sealed class DiscordClient
{
    private delegate bool Visitor(nint window, nint data);
    [System.Runtime.InteropServices.DllImport("user32")] private static extern bool EnumWindows(Visitor visit, nint data);
    [System.Runtime.InteropServices.DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [System.Runtime.InteropServices.DllImport("user32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern int GetWindowTextW(nint window, StringBuilder text, int count);
    public static DiscordClient Shared { get; } = new();
    private static string? _rootOverride;
    internal static string? DataRootOverride { get => _rootOverride; set => _rootOverride = value; }
    private static string Root => _rootOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AtlasControl", "Discord");
    private static string? InstalledFolder()
    {
        try
        {
            foreach (var folder in Directory.EnumerateDirectories(Root, "Vesktop-*").OrderByDescending(Directory.GetLastWriteTimeUtc))
                if (File.Exists(Path.Combine(folder, ".complete")) && File.Exists(Path.Combine(folder, "Vesktop.exe")))
                    return folder;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }
    private static string Folder => InstalledFolder() ?? Path.Combine(Root, "Vesktop");
    private static string Exe => Path.Combine(Folder, "Vesktop.exe");
    internal static bool IsOwnExecutable(string? path) =>
        path is not null && path.StartsWith(Root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
        Path.GetFileName(path).Equals("Vesktop.exe", StringComparison.OrdinalIgnoreCase);
    private static readonly Lazy<string> PasskeyGuard = new(() =>
    {
        using var resource = typeof(DiscordClient).Assembly.GetManifestResourceStream("AtlasControl.DiscordPasskeyGuard.js")!;
        using var reader = new StreamReader(resource);
        return reader.ReadToEnd();
    });
    private readonly SemaphoreSlim _gate = new(1);
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(8) };
    private readonly object _guardLock = new();
    private CancellationTokenSource? _guardStop;
    private Task? _guardTask;
    private int _guardPort;
    private Process? _process;
    private int _port;
    private int _sequence;
    public bool Installed => InstalledFolder() is not null;

    internal static (string Version, string Url, string Sha256)? WindowsRelease(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
            var version = tag.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tag[1..] : tag;
            if (version.Length == 0 || version.IndexOfAny(['/', '\\']) >= 0) return null;
            if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
            var wanted = $"Vesktop-{version}-win.zip";
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
                if (!string.Equals(name, wanted, StringComparison.OrdinalIgnoreCase)) continue;
                var url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                var digest = asset.TryGetProperty("digest", out var d) ? d.GetString() : null;
                if (string.IsNullOrWhiteSpace(url) || digest is null || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) return null;
                var hash = digest["sha256:".Length..].Trim().ToUpperInvariant();
                if (hash.Length != 64) return null;
                return (version, url, hash);
            }
        }
        catch (JsonException) { }
        return null;
    }

    private static async Task<(string Version, string Url, string Sha256)> LatestRelease()
    {
        try
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/Vencord/Vesktop/releases/latest");
            request.Headers.UserAgent.ParseAdd("AtlasControl");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await Http.SendAsync(request, stop.Token);
            if (!response.IsSuccessStatusCode) throw new AppProblem("The latest Discord client could not be found. Check the connection and try again.");
            var release = WindowsRelease(await response.Content.ReadAsStringAsync(stop.Token));
            if (release is null) throw new AppProblem("The latest Discord client download could not be verified. Try again.");
            return release.Value;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { throw new AppProblem("The latest Discord client could not be found. Check the connection and try again."); }
    }

    public async Task Install()
    {
        await _gate.WaitAsync();
        try
        {
            var release = await LatestRelease();
            var current = InstalledFolder();
            if (current is not null &&
                File.ReadAllText(Path.Combine(current, ".complete")).Trim() == release.Version &&
                File.Exists(Path.Combine(current, "Vesktop.exe"))) return;
            Directory.CreateDirectory(Root);
            var archive = Path.Combine(Root, "download.zip");
            await using (var source = await Http.GetStreamAsync(release.Url))
            await using (var dest = File.Create(archive)) await source.CopyToAsync(dest);
            await using (var check = File.OpenRead(archive))
                if (Convert.ToHexString(await SHA256.HashDataAsync(check)) != release.Sha256)
                    throw new AppProblem("The Discord client download could not be verified. Try again.");
            var target = Path.Combine(Root, "Vesktop-" + release.Version);
            if (Directory.Exists(target)) Directory.Delete(target, true);
            ZipFile.ExtractToDirectory(archive, target, true);
            if (!File.Exists(Path.Combine(target, "Vesktop.exe"))) throw new AppProblem("The Discord client download is incomplete.");
            File.WriteAllText(Path.Combine(target, ".complete"), release.Version);
            File.Delete(archive);
            if (current is not null && !string.Equals(current, target, StringComparison.OrdinalIgnoreCase))
            {
                lock (_guardLock)
                {
                    _guardStop?.Cancel();
                    _guardStop = null;
                    _guardTask = null;
                    _guardPort = 0;
                }
                StopVesktop();
                TryDelete(current);
                _port = 0;
            }
        }
        finally { _gate.Release(); }
    }

    private static void TryDelete(string folder)
    {
        if (!Directory.Exists(folder)) return;
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try { Directory.Delete(folder, true); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(200); }
        }
    }

    private static bool TryRunning(out Process process, out int port)
    {
        process = null!;
        port = 0;
        try
        {
            var saved = File.ReadAllLines(Path.Combine(Root, "process"));
            var existing = Process.GetProcessById(int.Parse(saved[0]));
            if (!existing.HasExited && string.Equals(existing.MainModule?.FileName, Exe, StringComparison.OrdinalIgnoreCase) &&
                existing.StartTime.ToUniversalTime().Ticks == long.Parse(saved[2]))
            {
                process = existing;
                port = int.Parse(saved[1]);
                return true;
            }
        }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException or FormatException or System.ComponentModel.Win32Exception) { }
        return false;
    }

    /// <summary>Watches an already running Vesktop and keeps the passkey guard installed.</summary>
    public void Watch()
    {
        if (!OperatingSystem.IsWindows() || !Installed) return;
        if (_process is { HasExited: false } && _port > 0) { EnsureGuard(); return; }
        if (TryRunning(out var existing, out var port))
        {
            (_process, _port) = (existing, port);
            EnsureGuard();
        }
    }

    private void Start()
    {
        if (!Installed) throw new AppProblem("Install Vesktop first.");
        if (_process is { HasExited: false })
        {
            EnsureGuard();
            return;
        }
        if (TryRunning(out var existing, out var runningPort))
        {
            (_process, _port) = (existing, runningPort);
            EnsureGuard();
            return;
        }
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        _port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var profile = Path.Combine(Root, "profile");
        Directory.CreateDirectory(profile);
        if (!File.Exists(Path.Combine(profile, "state.json")))
            File.WriteAllText(Path.Combine(profile, "state.json"), "{\"firstLaunch\":false}");
        if (!File.Exists(Path.Combine(profile, "settings.json")))
            File.WriteAllText(Path.Combine(profile, "settings.json"), "{\"discordBranch\":\"stable\",\"minimizeToTray\":true,\"arRPC\":false,\"enableSplashScreen\":false}");
        var start = new ProcessStartInfo(Exe) { UseShellExecute = false };
        start.ArgumentList.Add("--remote-debugging-address=127.0.0.1");
        start.ArgumentList.Add($"--remote-debugging-port={_port}");
        start.ArgumentList.Add($"--user-data-dir={Path.Combine(Root, "chromium")}");
        start.ArgumentList.Add("--disable-background-timer-throttling");
        start.ArgumentList.Add("--start-minimized");
        start.Environment["VENCORD_USER_DATA_DIR"] = Path.Combine(Root, "profile");
        start.Environment.Remove("ELECTRON_RUN_AS_NODE");
        _process = Process.Start(start) ?? throw new AppProblem("Discord could not start.");
        File.WriteAllLines(Path.Combine(Root, "process"), [_process.Id.ToString(), _port.ToString(), _process.StartTime.ToUniversalTime().Ticks.ToString()]);
        EnsureGuard();
    }

    private void EnsureGuard()
    {
        if (_port <= 0) return;
        lock (_guardLock)
        {
            if (_guardTask is { IsCompleted: false } && _guardPort == _port) return;
            _guardStop?.Cancel();
            var stop = new CancellationTokenSource();
            _guardStop = stop;
            _guardPort = _port;
            _guardTask = Task.Run(() => GuardLoop(_port, stop.Token));
        }
    }

    private static async Task GuardLoop(int port, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            ClientWebSocket? socket = null;
            try
            {
                var url = await GuardTarget(port, stop);
                if (url is null) break;
                socket = new ClientWebSocket();
                await socket.ConnectAsync(new Uri(url), stop);
                await InstallPasskeyGuard(socket, stop);
                var buffer = new byte[4096];
                while (!stop.IsCancellationRequested && socket.State == WebSocketState.Open)
                {
                    var reply = await socket.ReceiveAsync(buffer, stop);
                    if (reply.MessageType == WebSocketMessageType.Close) break;
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception) { }
            finally { socket?.Dispose(); }
            try { await Task.Delay(1500, stop); }
            catch (OperationCanceledException) { break; }
        }
    }

    private static async Task<string?> GuardTarget(int port, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                timeout.CancelAfter(TimeSpan.FromSeconds(2));
                using var doc = JsonDocument.Parse(await Http.GetStringAsync($"http://127.0.0.1:{port}/json/list", timeout.Token));
                string? fallback = null;
                foreach (var page in doc.RootElement.EnumerateArray())
                {
                    if (page.GetProperty("type").GetString() != "page" ||
                        !page.TryGetProperty("webSocketDebuggerUrl", out var socket) || !IsLocalSocket(socket.GetString(), port)) continue;
                    if (page.TryGetProperty("url", out var url) && Uri.TryCreate(url.GetString(), UriKind.Absolute, out var uri) &&
                        uri.Scheme == "https" && uri.Host == "discord.com")
                        return socket.GetString();
                    fallback ??= socket.GetString();
                }
                if (fallback is not null) return fallback;
            }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested) { }
            catch (HttpRequestException) { }
            catch (JsonException) { }
            try { await Task.Delay(1000, stop); }
            catch (OperationCanceledException) { break; }
        }
        return null;
    }

    private static async Task InstallPasskeyGuard(ClientWebSocket socket, CancellationToken stop)
    {
        var id = 0;
        async Task<JsonElement?> Command(string method, object args)
        {
            var request = JsonSerializer.SerializeToUtf8Bytes(new { id = ++id, method, @params = args });
            await socket.SendAsync(request, WebSocketMessageType.Text, true, stop);
            var buffer = new byte[16384];
            while (true)
            {
                using var data = new MemoryStream();
                WebSocketReceiveResult reply;
                do
                {
                    reply = await socket.ReceiveAsync(buffer, stop);
                    if (reply.MessageType == WebSocketMessageType.Close) return null;
                    data.Write(buffer, 0, reply.Count);
                } while (!reply.EndOfMessage);
                using var doc = JsonDocument.Parse(data.ToArray());
                if (!doc.RootElement.TryGetProperty("id", out var number) || number.GetInt32() != id) continue;
                return doc.RootElement.TryGetProperty("result", out var result) ? result.Clone() : null;
            }
        }
        await Command("Page.enable", new { });
        await Command("Page.addScriptToEvaluateOnNewDocument", new { source = PasskeyGuard.Value });
        var answer = await Command("Runtime.evaluate", new
        {
            expression = "JSON.stringify({ guard: !!window.__atlasPasskeyGuard, path: location.pathname })",
            returnByValue = true
        });
        string? state = null;
        if (answer is { } value && value.TryGetProperty("result", out var outcome) && outcome.TryGetProperty("value", out var text))
            state = text.GetString();
        if (state is null) return;
        using var parsed = JsonDocument.Parse(state);
        if (parsed.RootElement.GetProperty("guard").GetBoolean()) return;
        await Command("Runtime.evaluate", new { expression = PasskeyGuard.Value, returnByValue = true });
        if ((parsed.RootElement.GetProperty("path").GetString() ?? "").StartsWith("/login", StringComparison.Ordinal))
            await Command("Page.reload", new { });
    }

    public async Task Uninstall()
    {
        await _gate.WaitAsync();
        try
        {
            lock (_guardLock)
            {
                _guardStop?.Cancel();
                _guardStop = null;
                _guardTask = null;
                _guardPort = 0;
            }
            StopVesktop();
            if (Directory.Exists(Root))
            {
                for (var attempt = 0; ; attempt++)
                {
                    try { Directory.Delete(Root, true); break; }
                    catch (Exception e) when ((e is IOException or UnauthorizedAccessException) && attempt < 19)
                    {
                        await Task.Delay(250);
                    }
                }
            }
            if (Directory.Exists(Root)) throw new AppProblem("Vesktop could not be removed. Close it and try again.");
            _process = null;
            _port = 0;
        }
        finally { _gate.Release(); }
    }

    private void StopVesktop()
    {
        var killed = new HashSet<int>();
        foreach (var process in Process.GetProcessesByName("Vesktop"))
        {
            try
            {
                var path = process.MainModule?.FileName;
                if (!IsOwnExecutable(path)) { process.Dispose(); continue; }
                killed.Add(process.Id);
                process.Kill(true);
                process.WaitForExit(5000);
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
            finally { process.Dispose(); }
        }
        if (_process is { HasExited: false } && killed.Add(_process.Id))
        {
            try
            {
                _process.Kill(true);
                _process.WaitForExit(5000);
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        _process?.Dispose();
        _process = null;
    }

    internal static bool IsLocalSocket(string? url, int port) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "ws" &&
        uri.Host == "127.0.0.1" && uri.Port == port;

    private async Task<Uri> Target(CancellationToken token)
    {
        for (var i = 0; i < 60; i++)
        {
            try
            {
                using var doc = JsonDocument.Parse(await Http.GetStringAsync($"http://127.0.0.1:{_port}/json/list", token));
                foreach (var page in doc.RootElement.EnumerateArray())
                    if (page.GetProperty("type").GetString() == "page" &&
                        Uri.TryCreate(page.GetProperty("url").GetString(), UriKind.Absolute, out var uri) &&
                        uri.Scheme == "https" && uri.Host == "discord.com" &&
                        page.TryGetProperty("webSocketDebuggerUrl", out var socket) && IsLocalSocket(socket.GetString(), _port))
                        return new Uri(socket.GetString()!);
            }
            catch (HttpRequestException) { }
            await Task.Delay(500, token);
        }
        throw new AppProblem("Discord is still starting. Try Refresh in a moment.");
    }

    public async Task<JsonElement> Call(string operation, object? args = null)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        await _gate.WaitAsync(stop.Token);
        try
        {
            Start();
            using var socket = new ClientWebSocket();
            await socket.ConnectAsync(await Target(stop.Token), stop.Token);
            using var resource = typeof(DiscordClient).Assembly.GetManifestResourceStream("AtlasControl.DiscordBridge.js")!;
            using var reader = new StreamReader(resource);
            var script = await reader.ReadToEndAsync(stop.Token);
            var expression = script + "\n atlasDiscord(" + JsonSerializer.Serialize(operation) + "," + JsonSerializer.Serialize(args) + ")";
            var id = ++_sequence;
            var request = JsonSerializer.SerializeToUtf8Bytes(new { id, method = "Runtime.evaluate", @params = new { expression, awaitPromise = true, returnByValue = true } });
            await socket.SendAsync(request, WebSocketMessageType.Text, true, stop.Token);
            var buffer = new byte[16384];
            while (true)
            {
                using var data = new MemoryStream();
                WebSocketReceiveResult reply;
                do
                {
                    reply = await socket.ReceiveAsync(buffer, stop.Token);
                    if (reply.MessageType == WebSocketMessageType.Close) throw new AppProblem("Discord disconnected. Refresh to reconnect.");
                    data.Write(buffer, 0, reply.Count);
                    if (data.Length > 4 * 1024 * 1024) throw new AppProblem("Discord returned too much data.");
                } while (!reply.EndOfMessage);
                using var result = JsonDocument.Parse(data.ToArray());
                if (!result.RootElement.TryGetProperty("id", out var number) || number.GetInt32() != id) continue;
                if (!result.RootElement.TryGetProperty("result", out var outer) || outer.TryGetProperty("exceptionDetails", out _))
                    throw new AppProblem("Discord is loading or its interface changed. Refresh or open the login window.");
                var value = outer.GetProperty("result").GetProperty("value").Clone();
                if (value.TryGetProperty("error", out var error)) throw new AppProblem(error.GetString()!);
                return value;
            }
        }
        finally { _gate.Release(); }
    }

    public async Task<nint> Login(bool qr = false)
    {
        await _gate.WaitAsync();
        try { Start(); } finally { _gate.Release(); }
        // Vesktop starts hidden in the tray. Only its own focus command reliably shows it.
        // A QR sign-in always reloads a fresh login page, so a stuck page can be started again.
        if (qr) await Call("startLogin");
        else await Call("show");
        for (var i = 0; i < 30; i++)
        {
            nint found = 0;
            EnumWindows((window, _) =>
            {
                GetWindowThreadProcessId(window, out var pid);
                if (pid != _process!.Id) return true;
                var title = new StringBuilder(512);
                GetWindowTextW(window, title, title.Capacity);
                if (!title.ToString().Contains("Discord", StringComparison.OrdinalIgnoreCase)) return true;
                found = window;
                return false;
            }, 0);
            if (found != 0) return found;
            await Task.Delay(200);
        }
        throw new AppProblem("Discord is starting. Try signing in again in a moment.");
    }
}
