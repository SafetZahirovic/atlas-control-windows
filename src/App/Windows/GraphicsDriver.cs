using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using AtlasControl.Core;
using Microsoft.Win32;

namespace AtlasControl.Windows;

/// <summary>Finds, downloads and starts Intel's own installer for the graphics driver. Nothing happens by itself.</summary>
internal sealed class GraphicsDriver(Action changed)
{
    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AtlasControl", "Driver");
    private readonly Lock _lock = new();
    private DriverValues _now = new(null, null, DriverStep.Nothing, 0, 0, null, null, false);
    private CancellationTokenSource? _stop;

    public DriverValues Values(string? before) { lock (_lock) return _now with { Now = Current(), Before = before }; }

    /// <summary>The driver in use, null when it isn't Intel's.</summary>
    public static string? Current()
    {
        using var all = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
        foreach (var name in all?.GetSubKeyNames().Where(n => n.All(char.IsAsciiDigit)) ?? [])
        {
            using var one = all!.OpenSubKey(name);
            if (one?.GetValue("ProviderName") is string who && who.StartsWith("Intel", StringComparison.OrdinalIgnoreCase) && one.GetValue("DriverVersion") is string v) return v;
        }
        return null;
    }

    private void Set(Func<DriverValues, DriverValues> change) { lock (_lock) _now = change(_now); }
    private static string FileOf(DriverOffer o) => Path.Combine(Folder, $"{o.Version}.exe");

    private static HttpClient Web() => new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };

    public async Task Look()
    {
        lock (_lock) { if (_now.Step is not (DriverStep.Nothing or DriverStep.Ready)) return; _now = _now with { Step = DriverStep.Looking, Problem = null }; }
        try
        {
            var offer = await Find();
            // Also when Intel's installer finished after a restart
            if (offer is not null && !Drivers.Newer(offer.Version, Current()) && Directory.Exists(Folder)) Directory.Delete(Folder, true);
            Set(n => n with { Newest = offer, Step = offer is not null && File.Exists(FileOf(offer)) ? DriverStep.Ready : DriverStep.Nothing, Problem = offer is null ? "Intel's page looks different now" : null });
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            Log.Add($"Driver page: {e.Message}");
            Set(n => n with { Step = DriverStep.Nothing, Problem = "Intel's page can't be reached" });
        }
    }

    internal static async Task<DriverOffer?> Find()
    {
        using var web = Web();
        using var time = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var offer = Drivers.Read(await web.GetStringAsync(Drivers.Page, time.Token));
        Log.Add($"Newest Intel driver: {offer?.Version ?? "not found"}, here {Current()}");
        return offer;
    }

    /// <summary>How large the file is, asked with its first bytes only. Null when Intel says no.</summary>
    internal static async Task<long?> Size(DriverOffer offer)
    {
        using var web = Web();
        using var time = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var ask = new HttpRequestMessage(HttpMethod.Get, offer.From) { Headers = { Range = new RangeHeaderValue(0, 1) } };
        using var answer = await web.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, time.Token);
        return answer.IsSuccessStatusCode ? answer.Content.Headers.ContentRange?.Length ?? answer.Content.Headers.ContentLength : null;
    }

    public async Task Load()
    {
        DriverOffer offer;
        CancellationToken stop;
        lock (_lock)
        {
            if (_now is not { Step: DriverStep.Nothing, Newest: { } o }) return;
            (offer, _stop) = (o, new());
            stop = _stop.Token;
            _now = _now with { Step = DriverStep.Loading, Percent = 0, Bytes = 0, Problem = null, NoPoint = false };
        }
        var part = FileOf(offer) + ".part";
        string? wrong = null;
        try
        {
            // An older download is of no use any more.
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
            Directory.CreateDirectory(Folder);
            using var web = Web();
            using var answer = await web.GetAsync(offer.From, HttpCompletionOption.ResponseHeadersRead, stop);
            answer.EnsureSuccessStatusCode();
            var size = answer.Content.Headers.ContentLength ?? 0;
            Set(n => n with { Bytes = size });
            // The installer unpacks itself, which needs room too.
            if (new DriveInfo(Path.GetPathRoot(Folder)!).AvailableFreeSpace < Math.Max(size, 1L << 30) * 4) wrong = "There isn't enough free space";
            else
            {
                long done = 0;
                await using (var from = await answer.Content.ReadAsStreamAsync(stop))
                await using (var to = File.Create(part))
                {
                    var block = new byte[1 << 18];
                    for (int got; (got = await from.ReadAsync(block, stop).AsTask().WaitAsync(TimeSpan.FromMinutes(1), stop)) > 0;)
                    {
                        await to.WriteAsync(block.AsMemory(0, got), stop);
                        done += got;
                        if (size > 0) Set(n => n with { Percent = (int)(done * 100 / size) });
                    }
                }
                if (size > 0 && done != size) wrong = "The download was cut off";
                else if (await Task.Run(() => NotIntel(part), stop) is { } bad) wrong = bad;
                else File.Move(part, FileOf(offer), true);
            }
        }
        catch (OperationCanceledException) { wrong = ""; }
        catch (Exception e) when (e is HttpRequestException or IOException or TimeoutException or UnauthorizedAccessException) { Log.Add($"Driver download: {e.Message}"); wrong = "The download stopped"; }
        if (wrong is not null) try { File.Delete(part); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Log.Add($"Driver {offer.Version} downloaded: {(wrong is "" ? "stopped by the user" : wrong ?? "done, signed by Intel")}");
        Set(n => n with { Step = wrong is null ? DriverStep.Ready : DriverStep.Nothing, Problem = wrong is "" ? null : wrong });
        if (wrong is null) changed();
    }

    public void Stop() { lock (_lock) _stop?.Cancel(); }

    /// <summary>Asks for administrator rights, and waits until Intel's installer is closed. Returns what went wrong, or null.</summary>
    /// <param name="noPoint">Also without a restore point.</param>
    public string? Install(bool noPoint)
    {
        DriverOffer offer;
        lock (_lock)
        {
            if (_now is not { Step: DriverStep.Ready, Newest: { } o }) return "Nothing is downloaded";
            offer = o;
            _now = _now with { Step = DriverStep.Installing, Problem = null, NoPoint = false };
        }
        var code = -1;
        string? wrong;
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--driver {(noPoint ? "now" : "point")} \"{FileOf(offer)}\"") { UseShellExecute = true, Verb = "runas" })!;
            p.WaitForExit();
            code = p.ExitCode;
            wrong = code switch { 0 => null, 2 => "The file isn't signed by Intel", 3 => "Windows could not make a restore point", 4 => "Intel's installer didn't start", _ => $"It did not work ({code})" };
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { wrong = "You said no to administrator rights"; }
        catch (Exception e) { wrong = e.Message; }
        var now = Current();
        // Intel's installer can also be closed without installing. Only the version in use tells.
        var there = now == offer.Version;
        if (wrong is null && !there) wrong = $"The driver is still {now}. It can need a restart";
        Log.Add($"Driver {offer.Version} installed: {wrong ?? "done"}");
        if (there || code == 2) try { Directory.Delete(Folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Set(n => n with { Step = File.Exists(FileOf(offer)) ? DriverStep.Ready : DriverStep.Nothing, Problem = wrong, NoPoint = code == 3 });
        return wrong;
    }

    // ---- As administrator -----------------------------------------------------

    /// <summary>Checks the file again, makes a restore point and opens Intel's installer.</summary>
    public static int Run(bool noPoint, string file)
    {
        try
        {
            // While this is open, nobody can put another file in its place.
            using var hold = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (NotIntel(file) is not null) return 2;
            if (!noPoint && !RestorePoint()) return 3;
            try
            {
                using var p = Process.Start(new ProcessStartInfo(file) { UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory });
                p!.WaitForExit();
                return 0;
            }
            catch (Win32Exception) { return 4; }
        }
        catch (Exception) { return 1; }
    }

    private static bool RestorePoint()
    {
        // 100 begins a change, 10 is a driver
        var info = new RestoreInfo { Event = 100, Kind = 10, Text = "Before the Intel graphics driver" };
        return SRSetRestorePointW(ref info, out var answer) && answer.Status == 0;
    }

    /// <summary>What is wrong with the signature, or null when Windows trusts it and it is Intel's.</summary>
    internal static unsafe string? NotIntel(string file)
    {
        var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        fixed (char* path = file)
        {
            var what = new TrustFile { Size = (uint)sizeof(TrustFile), Path = path };
            // No window, ask if certificates were called back, a file, and remember the answer until it is closed
            var data = new TrustData { Size = (uint)sizeof(TrustData), Ui = 2, Revoked = 1, Kind = 1, File = &what, State = 1, Flags = 0x80 };
            var answer = WinVerifyTrust(-1, &action, &data);
            data.State = 2;
            WinVerifyTrust(-1, &action, &data);
            if (answer != 0) return $"Windows doesn't trust the file (0x{answer:X8})";
        }
#pragma warning disable SYSLIB0057 // The only way in .NET to read who signed a program
        using var signer = new X509Certificate2(X509Certificate.CreateFromSignedFile(file));
#pragma warning restore SYSLIB0057
        return Drivers.IsIntel(signer.Subject) ? null : "The file isn't signed by Intel";
    }

    [StructLayout(LayoutKind.Sequential)] private unsafe struct TrustFile { public uint Size; public char* Path; public nint Handle; public nint Known; }
    [StructLayout(LayoutKind.Sequential)] private unsafe struct TrustData { public uint Size; public nint Policy, Sip; public uint Ui, Revoked, Kind; public TrustFile* File; public uint State; public nint Data, Url; public uint Flags, Context; public nint Signature; }
    [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Unicode)] private struct RestoreInfo { public int Event, Kind; public long Number; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Text; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct RestoreAnswer { public uint Status; public long Number; }
    [DllImport("wintrust")] private static extern unsafe int WinVerifyTrust(nint window, Guid* action, TrustData* data);
    [DllImport("srclient", CharSet = CharSet.Unicode)] private static extern bool SRSetRestorePointW(ref RestoreInfo info, out RestoreAnswer answer);

    // ---- A try without installing ----------------------------------------------

    /// <summary>Reads Intel's page and checks signatures, but downloads and installs nothing. Started by hand, with --driver-try and a file.</summary>
    /// <param name="signed">Programs from Intel that must be accepted.</param>
    public static int Try(string file, string[] signed)
    {
        var lines = new List<string>();
        var bad = 0;
        void Must(bool ok, string what) { lines.Add($"{(ok ? "OK" : "FAILED")}: {what}"); if (!ok) bad++; }
        try
        {
            var offer = Find().GetAwaiter().GetResult();
            Must(offer is not null, $"Intel's page: {offer?.Version} at {offer?.From}. Here: {Current() ?? "no Intel driver"}");
            if (offer is not null) { var size = Size(offer).GetAwaiter().GetResult(); Must(size > 100_000_000, $"Intel gives the file, {size / 1_000_000} MB"); }
            var mine = NotIntel(Environment.ProcessPath!);
            Must(mine is not null, $"a program without a signature: {mine}");
            var edge = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe");
            if (File.Exists(edge)) { var other = NotIntel(edge); Must(other == "The file isn't signed by Intel", $"a program from Microsoft: {other}"); }
            foreach (var s in signed) { var w = NotIntel(s); Must(w is null, $"{Path.GetFileName(s)} from Intel: {w ?? "accepted"}"); }
        }
        catch (Exception e) { Must(false, e.ToString()); }
        lines.Add(bad == 0 ? "ALL OK" : $"{bad} FAILED");
        File.WriteAllLines(file, lines);
        return bad == 0 ? 0 : 1;
    }
}
