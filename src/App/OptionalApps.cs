using System.Net.Http;
using System.Text.Json;
using AtlasControl.Core;
using AtlasControl.Windows;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AtlasControl;

internal enum AppTarget { Steam, Discord }
internal sealed class AppProblem(string message) : Exception(message);
internal sealed record AppRequest(AppTarget Target, ulong Account = 0, SteamGame? Game = null, bool QrLogin = false);

/// <summary>Only visited from the two opt-in tabs. Account data is loaded on demand.</summary>
internal sealed partial class OptionalApps(PageHost host, Action back, Action<AppRequest> launch)
{
    private PowerSettings Settings => host.Machine.PowerSettings;
    private Control? _sensitive;

    // Drop the local game list when the panel is dismissed.
    public bool HasAccountPage => _sensitive?.Parent is not null;

    private void Show(Action previous, Control page)
    {
        _sensitive = page;
        page.DetachedFromVisualTree += (_, _) => { if (_sensitive == page) _sensitive = null; };
        host.Open(previous, page, null);
    }

    private PageHost InputHost => host with { Open = (previous, page, _) => Show(previous, page) };

    private Control Page(string title, string sub, Action previous, params Control[] parts)
    {
        var page = Ui.Stack([host.Head(title, sub), .. parts]);
        Show(previous, page);
        return page;
    }

    private static Button Button(string label, Action click, bool main = false)
    {
        var b = Ui.Button(label, click, main);
        b.HorizontalAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetName(b, label);
        return b;
    }

    public void Steam()
    {
        if (Settings.SteamInstallEnabled) _ = ReadSteam();
    }

    private async Task ReadSteam()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var busy = Ui.Stack(host.Head("Steam", "Reading local Steam files…"));
        var left = false;
        void Cancel(object? sender, VisualTreeAttachmentEventArgs args) { left = true; stop.Cancel(); }
        busy.DetachedFromVisualTree += Cancel;
        Show(back, busy);
        try
        {
            var choices = await Task.Run(() => SteamInstall.Read(stop.Token), stop.Token);
            if (!left && Settings.SteamInstallEnabled) Pick(choices);
        }
        catch (Exception ex)
        {
            if (left) return;
            var message = ex is AppProblem problem ? problem.Message :
                "Open Steam and let your library finish syncing. Then try again.";
            Page("Steam", "Local library unavailable", back,
                Ui.CardOf(new Border { Padding = new(0, 12), Child = Ui.Stack(Ui.Text("Steam isn’t ready", 16, bold: true), Ui.Text(message, 13, Ui.Dim)) }),
                Button("Try again", Steam, true));
        }
        finally { busy.DetachedFromVisualTree -= Cancel; }
    }

    private static Control StatRow(string label, string value)
    {
        var left = Ui.Text(label);
        left.VerticalAlignment = VerticalAlignment.Center;
        var right = Ui.Text(value, 13, Ui.Dim);
        right.VerticalAlignment = VerticalAlignment.Center;
        right.HorizontalAlignment = HorizontalAlignment.Right;
        var grid = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 12, MinHeight = 46, Children = { left, right } };
        Grid.SetColumn(right, 1);
        return grid;
    }

    private static Button DriveRow(SteamDrive drive, bool selected, Action click)
    {
        var radio = new Border
        {
            Width = 18, Height = 18, CornerRadius = new(9), BorderBrush = selected ? Ui.Accent : Ui.Dim, BorderThickness = new(1.6),
            VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent,
            Child = selected ? new Border { Width = 8, Height = 8, CornerRadius = new(4), Background = Ui.Accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } : null
        };
        var text = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { Ui.Text(drive.Title), Ui.Text(drive.Detail, 13, Ui.Dim) }
        };
        var grid = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 12, MinHeight = 58, Children = { radio, text } };
        Grid.SetColumn(text, 1);
        var button = new Button
        {
            Content = grid, Tag = Ui.Nav, Padding = new(14, 0), Margin = new(-14, 0), Background = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, CornerRadius = new(8)
        };
        button.Click += (_, _) => click();
        AutomationProperties.SetName(button, $"{drive.Title}, {drive.Detail}");
        return button;
    }

    private static Button SteamGameRow(SteamGame game, string detail, Action click)
    {
        var text = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { Ui.Text(game.Name), Ui.Text(detail, 13, Ui.Dim) }
        };
        var status = Ui.Text(game.Status, 13, game.State switch { SteamState.Installed => Ui.Accent, SteamState.Pending => Ui.Warn, _ => Ui.Dim });
        status.VerticalAlignment = VerticalAlignment.Center;
        var arrow = Ui.Icon("Go", 18);
        arrow.VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid { ColumnDefinitions = new("Auto,*,Auto,Auto"), ColumnSpacing = 10, MinHeight = 60, Children = { Ui.Monogram(game.Name, 34) } };
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        Grid.SetColumn(status, 2);
        grid.Children.Add(status);
        Grid.SetColumn(arrow, 3);
        grid.Children.Add(arrow);
        var button = new Button
        {
            Content = grid, Tag = Ui.Nav, Padding = new(14, 0), Margin = new(-14, 0), Background = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, CornerRadius = new(8)
        };
        button.Click += (_, _) => click();
        AutomationProperties.SetName(button, game.Name);
        return button;
    }

    private enum SteamDownloadState { Running, Succeeded, Failed, Cancelled }

    private sealed class SteamDownload(SteamGame game, SteamDrive drive)
    {
        public SteamGame Game { get; } = game;
        public SteamDrive Drive { get; } = drive;
        public DepotSession? Session { get; private set; }
        public CancellationTokenSource Stop { get; } = new();
        public SteamDownloadState State { get; set; } = SteamDownloadState.Running;
        public string Phase { get; set; } = "Preparing…";
        public string? Error { get; set; }
        public double? Percent => Session?.Percent;
        public string DisplayStatus
        {
            get
            {
                if (Error is not null) return Error;
                if (Session?.Qr is not null) return "Scan the QR code with the Steam Mobile App";
                if (Percent is { } percent) return $"Downloading… {percent:0}%";
                if (Session?.Status is { } status && status is not ("Starting…" or "Failed")) return status;
                return Phase;
            }
        }
        public event Action? Changed;
        public void Notify() => Changed?.Invoke();
        public void Attach(DepotSession session)
        {
            Session = session;
            session.Changed += OnSessionChanged;
        }
        public void Detach()
        {
            if (Session is { } session) session.Changed -= OnSessionChanged;
        }
        private void OnSessionChanged() => Notify();
        public void Cancel()
        {
            Stop.Cancel();
            Session?.Cancel();
        }
    }

    private readonly Dictionary<uint, SteamDownload> _downloads = [];
    private Control? _steamMainPage;
    private Action? _steamHome;
    private InstallChoices? _steamChoices;

    internal DepotSession StartTestDownload(SteamGame game, SteamDrive drive, string? account = null)
    {
        var download = new SteamDownload(game, drive);
        var session = new DepotSession(game, drive, account);
        download.Attach(session);
        _downloads[game.Id] = download;
        return session;
    }

    private void MarkInstalled(SteamDownload download)
    {
        if (_steamChoices is not { } choices) return;
        var games = choices.Games.Select(g => g.Id == download.Game.Id
            ? g with { State = SteamState.Installed, Library = download.Drive.Library } : g).ToArray();
        _steamChoices = new InstallChoices(choices.Account, games);
    }

    private void StartDownload(SteamGame game, SteamDrive drive, Action library, Action? previous = null)
    {
        if (_downloads.TryGetValue(game.Id, out var running))
        {
            ShowDownload(running, library, previous);
            return;
        }
        var download = new SteamDownload(game, drive);
        _downloads[game.Id] = download;
        ShowDownload(download, library, previous);
        _ = RunDownloadAsync(download);
    }

    private async Task RunDownloadAsync(SteamDownload download)
    {
        var forceQr = false;
        try
        {
            await SteamDepotClient.Shared.EnsureInstalledAsync(text => { download.Phase = text; download.Notify(); }, download.Stop.Token);
            download.Stop.Token.ThrowIfCancellationRequested();
            while (true)
            {
                var saved = forceQr ? null : SteamDepotClient.SavedAccount();
                var session = new DepotSession(download.Game, download.Drive, saved);
                download.Detach();
                download.Attach(session);
                download.Error = null;
                download.State = SteamDownloadState.Running;
                download.Phase = saved is null ? "Connecting to Steam…" : $"Signing in as {saved}…";
                download.Notify();
                var outcome = await session.RunAsync();
                if (outcome.Success)
                {
                    if ((session.SignedInAccount ?? saved ?? SteamDepotClient.ActiveSteamAccountName()) is { } account)
                        SteamDepotClient.SaveAccount(account);
                    download.State = SteamDownloadState.Succeeded;
                    download.Phase = "Installed";
                    MarkInstalled(download);
                    break;
                }
                if (outcome.Cancelled || download.Stop.IsCancellationRequested)
                {
                    download.State = SteamDownloadState.Cancelled;
                    break;
                }
                if (session.NeedsQr && saved is not null)
                {
                    SteamDepotClient.ClearSavedAccount();
                    forceQr = true;
                    continue;
                }
                download.State = SteamDownloadState.Failed;
                download.Error = outcome.Error ?? "DepotDownloader stopped before the install finished.";
                break;
            }
        }
        catch (OperationCanceledException) { download.State = SteamDownloadState.Cancelled; }
        catch (Exception e)
        {
            download.State = SteamDownloadState.Failed;
            download.Error = e is AppProblem problem ? problem.Message : "DepotDownloader could not start. Check the connection and try again.";
        }
        finally
        {
            download.Detach();
            _downloads.Remove(download.Game.Id);
            download.Notify();
            Dispatcher.UIThread.Post(() => _steamHome?.Invoke());
        }
    }

    private void ShowDownload(SteamDownload download, Action library, Action? previous = null)
    {
        var qr = new QrCodeView { Width = 320, Height = 320, HorizontalAlignment = HorizontalAlignment.Center, IsVisible = false };
        var scan = Ui.Note("Scan the QR code with the Steam Mobile App, then confirm on your phone.");
        scan.IsVisible = false;
        var status = Ui.Text(download.DisplayStatus, 15, bold: true);
        var bar = new ProgressBar { Minimum = 0, Maximum = 100, Height = 8, IsIndeterminate = true, Foreground = Ui.Accent, Background = Ui.Line, IsVisible = false };
        AutomationProperties.SetName(bar, "Progress");
        var detail = Ui.Note(download.Error ?? $"Installing {download.Game.Name} to {download.Drive.Library}");
        var cancel = Button("Cancel", download.Cancel);
        var shownPage = Page("Steam", $"Installing {download.Game.Name}…", library,
            Ui.CardOf(new Border { Padding = new(0, 12), Child = Ui.Stack(qr, scan, status, bar, detail, cancel) }));
        var attached = true;
        var finished = false;
        void Update()
        {
            if (!attached || finished) return;
            if (download.State == SteamDownloadState.Succeeded)
            {
                finished = true;
                Page("Steam", $"{download.Game.Name} is installed", Steam,
                    Ui.CardOf(new Border { Padding = new(0, 12), Child = Ui.Stack(Ui.Text(download.Game.Name, 16, bold: true), Ui.Text("Installed to " + download.Drive.Library, 13, Ui.Dim)) }),
                    Button("Back to library", Steam, true));
                return;
            }
            if (download.State == SteamDownloadState.Cancelled)
            {
                finished = true;
                (previous ?? library)();
                return;
            }
            if (download.State == SteamDownloadState.Failed)
            {
                finished = true;
                var backPage = previous ?? library;
                Page("Steam", "Couldn’t install", backPage,
                    Ui.CardOf(new Border { Padding = new(0, 12), Child = Ui.Stack(Ui.Text(download.Game.Name, 16, bold: true), Ui.Text(download.Error ?? "DepotDownloader stopped before the install finished.", 13, Ui.Dim)) }),
                    Button("Try again", () => StartDownload(download.Game, download.Drive, library, previous), true),
                    Button("Back", backPage));
                return;
            }
            status.Text = download.DisplayStatus;
            detail.Text = download.Error ?? $"Installing {download.Game.Name} to {download.Drive.Library}";
            if (download.Session?.Qr is { } rows)
            {
                qr.SetRows(rows);
                qr.IsVisible = scan.IsVisible = true;
                bar.IsVisible = false;
            }
            else
            {
                if (qr.IsVisible) qr.IsVisible = scan.IsVisible = false;
                bar.IsVisible = true;
                if (download.Percent is { } percent)
                {
                    bar.IsIndeterminate = false;
                    bar.Value = Math.Clamp(percent, 0, 100);
                }
                else bar.IsIndeterminate = true;
            }
        }
        void OnChanged() => Dispatcher.UIThread.Post(Update);
        download.Changed += OnChanged;
        shownPage.DetachedFromVisualTree += (_, _) => { attached = false; download.Changed -= OnChanged; };
        Update();
    }

    private Button DownloadRow(SteamDownload download, Action library)
    {
        var status = Ui.Text("", 13, Ui.Dim);
        var percent = Ui.Text("", 13, Ui.Accent);
        percent.VerticalAlignment = VerticalAlignment.Center;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Text(download.Game.Name), status } };
        var header = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 10, Children = { Ui.Monogram(download.Game.Name, 34) } };
        Grid.SetColumn(text, 1);
        header.Children.Add(text);
        Grid.SetColumn(percent, 2);
        header.Children.Add(percent);
        var bar = new ProgressBar { Minimum = 0, Maximum = 100, Height = 6, Foreground = Ui.Accent, Background = Ui.Line };
        var content = new StackPanel { Spacing = 8, Margin = new(0, 11), Children = { header, bar } };
        var button = new Button
        {
            Content = content, Tag = Ui.Nav, Padding = new(14, 0), Margin = new(-14, 0), Background = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, CornerRadius = new(8)
        };
        AutomationProperties.SetName(button, download.Game.Name);
        button.Click += (_, _) => ShowDownload(download, library);
        var attached = true;
        void Update()
        {
            status.Text = download.DisplayStatus;
            if (download.Session?.Qr is not null)
            {
                bar.IsVisible = false;
                percent.Text = "QR";
            }
            else if (download.Percent is { } value)
            {
                bar.IsVisible = true;
                bar.IsIndeterminate = false;
                bar.Value = Math.Clamp(value, 0, 100);
                percent.Text = $"{value:0}%";
            }
            else
            {
                bar.IsVisible = true;
                bar.IsIndeterminate = true;
                percent.Text = "";
            }
        }
        void OnChanged() => Dispatcher.UIThread.Post(() => { if (attached) Update(); });
        download.Changed += OnChanged;
        button.DetachedFromVisualTree += (_, _) => { attached = false; download.Changed -= OnChanged; };
        Update();
        return button;
    }

    internal void Pick(InstallChoices choices, string query = "", int offset = 0,
        SteamFilter filter = SteamFilter.All, SteamSort sort = SteamSort.LastPlayed, int installedOffset = 0)
    {
        const int size = 10;
        _steamChoices = choices;
        var currentQuery = query;
        var total = choices.Games.Length;
        var installed = choices.Games.Count(g => g.State == SteamState.Installed);
        var pending = choices.Games.Count(g => g.State == SteamState.Pending);
        var current = () => _steamChoices ?? choices;
        void Again() => Pick(current(), currentQuery, offset, filter, sort, installedOffset);
        void Sort(int value) => Pick(current(), currentQuery, 0, filter, (SteamSort)value);
        string[] filters = ["All", "Installed", "Not installed"];
        string[] sorts = ["Last played", "Newest", "Oldest", "Most played", "Least played", "Name"];
        var filterDrop = new Drop("Filter", filters.Select((name, i) => (i, name)).ToArray(),
            (int)filter, filters[(int)filter], value => Pick(current(), currentQuery, 0, (SteamFilter)value, sort));
        var sortDrop = new Drop("Sort", sorts.Select((name, i) => (i, name)).ToArray(),
            (int)sort, sorts[(int)sort], Sort, "Newest and oldest use Steam release dates.");
        var searchButton = new Button
        {
            Content = Ui.Icon("Search", 20), Width = 40, Height = 40, Background = Brushes.Transparent,
            Tag = Ui.Nav, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            CornerRadius = new(8)
        };
        AutomationProperties.SetName(searchButton, "Search games");
        var content = new List<Control>
        {
            Ui.CardOf(Ui.Row("Filter", null, filterDrop), Ui.Row("Sort", null, sortDrop))
        };
        var body = new StackPanel { Spacing = 8 };

        string Detail(SteamGame game) => sort switch
        {
            SteamSort.LastPlayed => game.LastPlayed == 0 ? (game.Minutes == 0 ? "Never played" : "Last played unknown")
                : $"Played {SteamGame.Date(game.LastPlayed)}" + (game.Minutes > 0 ? $" · {game.Time}" : ""),
            SteamSort.Newest or SteamSort.Oldest => game.Release == 0 ? "Release date unavailable" : $"Released {SteamGame.Date(game.Release)}",
            _ => game.Time + " played"
        };
        void Details(SteamGame game, int selectedDrive = 0)
        {
            var heroText = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    Ui.Text(game.Name, 17, bold: true),
                    Ui.Text(game.Status, 13, game.State switch { SteamState.Installed => Ui.Accent, SteamState.Pending => Ui.Warn, _ => Ui.Dim })
                }
            };
            var hero = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 12, Margin = new(0, 12), Children = { Ui.Monogram(game.Name, 44), heroText } };
            Grid.SetColumn(heroText, 1);
            var dlcPanel = new StackPanel { Spacing = 8 };
            dlcPanel.Children.Add(Ui.Head("DLC"));
            dlcPanel.Children.Add(Ui.Note("Checking DLC…"));
            var rows = new List<Control>
            {
                Ui.CardOf(hero),
                Ui.CardOf(
                    StatRow("Play time", game.Time),
                    StatRow("Last played", game.LastPlayed == 0 ? "Never" : SteamGame.Date(game.LastPlayed)),
                    StatRow("Released", game.Release == 0 ? "Unknown" : SteamGame.Date(game.Release))),
                dlcPanel
            };
            if (game.CanInstall)
            {
                var drives = SteamDepotClient.Drives();
                if (drives.Count == 0) rows.Add(Ui.Note("No drives were found to install to."));
                else
                {
                    selectedDrive = Math.Clamp(selectedDrive, 0, drives.Count - 1);
                    rows.Add(Ui.Head("Install to"));
                    var driveRows = new List<Control>();
                    for (var i = 0; i < drives.Count; i++)
                    {
                        var index = i;
                        driveRows.Add(DriveRow(drives[i], i == selectedDrive, () => Details(game, index)));
                    }
                    rows.Add(Ui.CardOf(driveRows));
                    rows.Add(Button("Install", () =>
                    {
                        if (Settings.SteamInstallEnabled)
                            StartDownload(game, drives[selectedDrive],
                                () => Pick(current(), currentQuery, offset, filter, sort, installedOffset),
                                () => Details(game, selectedDrive));
                    }, true));
                    rows.Add(Ui.Note("Scan a QR code once with the Steam Mobile App. Atlas remembers the login on this device. No Steam password is needed and the Steam client stays closed."));
                }
            }
            else if (game.State == SteamState.Pending) rows.Add(Ui.Note("Steam is downloading this game."));
            else if (game.State == SteamState.Installed)
            {
                var library = () => Pick(new InstallChoices(choices.Account, (_steamChoices ?? choices).Games.Where(g => g.Id != game.Id).ToArray()),
                    currentQuery, offset, filter, sort, installedOffset);
                rows.Add(Button("Uninstall", () => ConfirmUninstall(game, () => Details(game, selectedDrive), library)));
                rows.Add(Ui.Note("Removes the game files and Steam’s install record from this PC. Saves and screenshots stay in Steam."));
            }
            var page = Page(game.Name, $"Steam app {game.Id}", Again, [.. rows]);
            _ = LoadDlcAsync(game, dlcPanel, page);
        }

        void RenderBody()
        {
            body.Children.Clear();
            var choicesNow = current();
            var installedGames = choicesNow.Select(currentQuery, SteamFilter.Installed, sort);
            var notInstalled = choicesNow.Select(currentQuery, SteamFilter.NotInstalled, sort);
            var pendingGames = notInstalled.Where(g => g.State == SteamState.Pending).ToArray();
            var missingGames = notInstalled.Where(g => g.State == SteamState.Missing && !_downloads.ContainsKey(g.Id)).ToArray();
            var activeDownloads = _downloads.Values
                .Where(d => currentQuery.Length == 0 || d.Game.Name.Contains(currentQuery, StringComparison.OrdinalIgnoreCase))
                .OrderBy(d => d.Game.Name, StringComparer.OrdinalIgnoreCase).ToArray();
            if (installedGames.Length == 0) installedOffset = 0;
            else if (installedOffset >= installedGames.Length) installedOffset = ((installedGames.Length - 1) / size) * size;
            if (missingGames.Length == 0) offset = 0;
            else if (offset >= missingGames.Length) offset = ((missingGames.Length - 1) / size) * size;
            var showDownloads = filter != SteamFilter.Installed;
            var showInstalled = filter != SteamFilter.NotInstalled;
            var showMissing = filter != SteamFilter.Installed;
            var any = false;
            if (showDownloads && (activeDownloads.Length > 0 || pendingGames.Length > 0))
            {
                any = true;
                var rows = new List<Control>();
                foreach (var download in activeDownloads) rows.Add(DownloadRow(download, Again));
                foreach (var game in pendingGames) rows.Add(SteamGameRow(game, "Steam is downloading this game", () => Details(game)));
                body.Children.Add(Ui.Head($"Downloading · {rows.Count}"));
                body.Children.Add(Ui.CardOf(rows));
            }
            if (showInstalled && installedGames.Length > 0)
            {
                any = true;
                body.Children.Add(Ui.Head($"Installed · {installedGames.Length}"));
                var page = installedGames.Skip(installedOffset).Take(size).ToArray();
                body.Children.Add(Ui.CardOf(page.Select(g => SteamGameRow(g, Detail(g), () => Details(g)))));
                var pager = new UniformGrid { Rows = 1, ColumnSpacing = 6 };
                if (installedOffset > 0) pager.Children.Add(Button("Previous installed", () => Pick(current(), currentQuery, offset, filter, sort, installedOffset - size)));
                if (installedOffset + size < installedGames.Length) pager.Children.Add(Button("Next installed", () => Pick(current(), currentQuery, offset, filter, sort, installedOffset + size)));
                if (pager.Children.Count > 0) body.Children.Add(pager);
            }
            if (showMissing && missingGames.Length > 0)
            {
                any = true;
                body.Children.Add(Ui.Head($"To download · {missingGames.Length}"));
                var page = missingGames.Skip(offset).Take(size).ToArray();
                body.Children.Add(Ui.CardOf(page.Select(g => SteamGameRow(g, Detail(g), () => Details(g)))));
                var pager = new UniformGrid { Rows = 1, ColumnSpacing = 6 };
                if (offset > 0) pager.Children.Add(Button("Previous to download", () => Pick(current(), currentQuery, offset - size, filter, sort, installedOffset)));
                if (offset + size < missingGames.Length) pager.Children.Add(Button("Next to download", () => Pick(current(), currentQuery, offset + size, filter, sort, installedOffset)));
                if (pager.Children.Count > 0) body.Children.Add(pager);
            }
            if (!any)
            {
                var empty = new StackPanel
                {
                    Spacing = 4, Margin = new(0, 20),
                    Children =
                    {
                        new TextBlock { Text = "No games found", FontSize = 16, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center },
                        new TextBlock { Text = "Try another name or clear the filter.", FontSize = 13, Foreground = Ui.Dim, HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap }
                    }
                };
                body.Children.Add(Ui.CardOf(empty));
            }
        }
        void OpenSearch()
        {
            if (host.ShowModal is null) return;
            var queryBox = new TextBox
            {
                PlaceholderText = "Search games", FontSize = 15, MinHeight = 40,
                VerticalContentAlignment = VerticalAlignment.Center, Tag = Ui.Nav, ContextMenu = null
            };
            AutomationProperties.SetName(queryBox, "Search games");
            var results = new StackPanel { Spacing = 2 };
            var countText = Ui.Note("");
            void RenderResults()
            {
                results.Children.Clear();
                var text = queryBox.Text?.Trim() ?? "";
                if (text.Length == 0)
                {
                    countText.Text = "Type a game name.";
                    results.Children.Add(Ui.Note("Search by name to filter your Steam games."));
                    return;
                }
                var matches = current().Select(text, SteamFilter.All, sort);
                countText.Text = matches.Length == 0 ? "No games found." : $"{matches.Length} game{(matches.Length == 1 ? "" : "s")}";
                if (matches.Length == 0) return;
                var shownMatches = matches.Take(40).ToArray();
                foreach (var g in shownMatches) results.Children.Add(SteamGameRow(g, Detail(g), () => Details(g)));
                if (matches.Length > shownMatches.Length)
                    results.Children.Add(Ui.Note($"Showing first {shownMatches.Length} of {matches.Length}. Type more to narrow it down."));
            }
            queryBox.TextChanged += (_, _) => RenderResults();
            RenderResults();
            var close = new Button
            {
                Content = Ui.Icon("Close", 18), Width = 36, Height = 36, Background = Brushes.Transparent,
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                CornerRadius = new(8)
            };
            AutomationProperties.SetName(close, "Close search");
            close.Click += (_, _) => host.CloseModal?.Invoke();
            var head = new Grid { ColumnDefinitions = new("*,Auto"), Children = { Ui.Text("Search games", 17, bold: true), close } };
            Grid.SetColumn(close, 1);
            var list = new ScrollViewer { Content = results, MaxHeight = 360, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            var modal = Ui.Stack(head, queryBox, countText, list);
            host.ShowModal(modal, searchButton);
            queryBox.Focus(NavigationMethod.Directional);
            if (OperatingSystem.IsWindows()) host.Machine.ToggleKeyboard();
        }
        searchButton.Click += (_, _) => OpenSearch();

        RenderBody();
        content.Add(body);
        content.Add(Ui.CardOf(LinkRow(RowIcon("Refresh"), "Refresh library", null, Steam, chevron: false)));
        content.Add(Ui.Note("From Steam’s local cache. Old or shared games can appear. Steam checks access again when you install."));
        var sub = $"{total} game{(total == 1 ? "" : "s")} · {installed} installed" + (pending > 0 ? $" · {pending} pending" : "");
        var header = host.HeadWith is { } headWith ? headWith("Steam", sub, searchButton) : host.Head("Steam", sub);
        var shown = Ui.Stack([header, .. content]);
        Show(back, shown);
        _steamMainPage = shown;
        _steamHome = Again;
        shown.DetachedFromVisualTree += (_, _) => { if (_steamMainPage == shown) { _steamMainPage = null; _steamHome = null; } };
    }

    private async Task LoadDlcAsync(SteamGame game, StackPanel panel, Control page)
    {
        SteamDlc[]? list = null;
        try { list = await SteamDlcCatalog.GetAsync(game.Id); }
        catch (Exception) { }
        Dispatcher.UIThread.Post(() =>
        {
            if (page.Parent is null) return;
            panel.Children.Clear();
            panel.Children.Add(Ui.Head(list is null ? "DLC" : $"DLC · {list.Length}"));
            if (list is null) panel.Children.Add(Ui.Note("DLC list unavailable right now."));
            else if (list.Length == 0) panel.Children.Add(Ui.Note("No DLC listed for this game."));
            else panel.Children.Add(Ui.CardOf(list.Select(d => (Control)Ui.Row(d.Name, null))));
        });
    }

    private void ConfirmUninstall(SteamGame game, Action previous, Action library)
    {
        Page(game.Name, "Uninstall game?", previous,
            Ui.Note($"This removes {game.Name} from this PC and deletes its game files. Saves and screenshots stay in Steam."),
            Button("Uninstall game", () => _ = UninstallGame(game, previous, library), true),
            Button("Cancel", previous));
    }

    private async Task UninstallGame(SteamGame game, Action previous, Action library)
    {
        var busy = Ui.Stack(host.Head("Steam", $"Uninstalling {game.Name}…"), Ui.Note("Atlas is removing the game files from this PC."));
        var left = false;
        busy.DetachedFromVisualTree += (_, _) => left = true;
        Show(() => { }, busy);
        try
        {
            await Task.Run(() => SteamInstall.Uninstall(game));
            if (left) return;
            Page("Steam", $"{game.Name} was uninstalled", library,
                Ui.CardOf(new Border { Padding = new(0, 12), Child = Ui.Stack(Ui.Text(game.Name, 16, bold: true), Ui.Text("Removed from this PC", 13, Ui.Dim)) }),
                Button("Back to library", library, true));
        }
        catch (Exception e)
        {
            if (left) return;
            var message = e is AppProblem problem ? problem.Message : "Close the game and Steam, then try again.";
            Page("Steam", "Couldn’t uninstall", previous,
                Ui.CardOf(new Border { Padding = new(0, 12), Child = Ui.Stack(Ui.Text(game.Name, 16, bold: true), Ui.Text(message, 13, Ui.Dim)) }),
                Button("Try again", () => _ = UninstallGame(game, previous, library), true),
                Button("Back", previous));
        }
    }

    private readonly AtlasControl.Windows.DiscordClient _discord = AtlasControl.Windows.DiscordClient.Shared;
    private bool _discordInstallApproved;

    internal void ApproveDiscordInstall() => _discordInstallApproved = true;
    internal void ResetDiscordInstallApproval() => _discordInstallApproved = false;

    public void Discord()
    {
        if (!Settings.DiscordEnabled) return;
        if (!_discord.Installed)
        {
            Page("Discord", "Servers, voice and messages inside Atlas", back,
                Ui.Note("Discord runs on Vesktop, a separate desktop client (about 150 MB). Atlas installs it in its own folder. Calls keep running when the panel closes."),
                Button("Install Vesktop", () => { if (_discordInstallApproved) InstallDiscord(); else AskDiscordInstall(); }, true));
            return;
        }
        RunDiscord(() => _discord.Call("status"), DiscordHome);
    }

    private void AskDiscordInstall()
    {
        Page("Discord", "Install Vesktop?", Discord,
            Ui.Note("Vesktop is a separate Discord client (about 150 MB). Atlas downloads it from the official release, checks it, and installs it in its own folder. Turning Discord off in Tabs removes it again."),
            Button("Install Vesktop", () =>
            {
                _discordInstallApproved = true;
                InstallDiscord();
            }, true),
            Button("Cancel", Discord));
    }

    internal void InstallDiscord() =>
        RunDiscord(async () => { await _discord.Install(); return await _discord.Call("status"); }, DiscordHome, "Installing Vesktop…");

    private async void RunDiscord(Func<Task<System.Text.Json.JsonElement>> work, Action<System.Text.Json.JsonElement> done, string doing = "Connecting…")
    {
        var busy = Ui.Stack(host.Head("Discord", doing));
        var left = false;
        busy.DetachedFromVisualTree += (_, _) => left = true;
        Show(back, busy);
        try
        {
            var result = await work();
            if (!left && Settings.DiscordEnabled) done(result);
        }
        catch (Exception ex)
        {
            if (!left || Settings.DiscordEnabled && _sensitive == busy)
                Page("Discord", "Couldn’t complete the request", back,
                    Ui.Note(ex is AppProblem ? ex.Message : "Check your connection and try again. Discord may still be starting."),
                    Button("Refresh", Discord), Button("Scan Discord QR code", () => launch(new(AppTarget.Discord, QrLogin: true))));
        }
    }

    private static Control SignInHero()
    {
        var badge = new Border
        {
            Width = 56, Height = 56, CornerRadius = new(14),
            Background = Brush.Parse("#1F5FD0C5"), BorderBrush = Brush.Parse("#385FD0C5"), BorderThickness = new Thickness(1),
            Child = new ContentControl
            {
                Content = Ui.Icon("Discord", 30), Foreground = Ui.Accent,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center
            }
        };
        var title = Ui.Text("Sign in with your phone", 16, bold: true);
        title.VerticalAlignment = VerticalAlignment.Center;
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Children = { badge, title } };
        var inner = new StackPanel
        {
            Spacing = 12,
            Children = { head, Ui.Text("Atlas uses its own Discord client. Calls keep running when this panel closes.", 13, Ui.Dim) }
        };
        return Ui.CardOf(new Border { Padding = new(0, 12), Child = inner });
    }

    private static Control SignInStep(int number, string title, string sub)
    {
        var badge = new Border
        {
            Width = 22, Height = 22, CornerRadius = new(11), BorderBrush = Brush.Parse("#40FFFFFF"), BorderThickness = new(1),
            VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 1, 0, 0),
            Child = new TextBlock
            {
                Text = number.ToString(), FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        };
        var text = new StackPanel { Children = { Ui.Text(title), Ui.Text(sub, 13, Ui.Dim) } };
        var row = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 10, Children = { badge, text } };
        Grid.SetColumn(text, 1);
        return row;
    }

    private static Control SignInSteps()
    {
        var steps = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                SignInStep(1, "Open the Discord window", "Atlas opens its private Discord app for you."),
                SignInStep(2, "Scan the QR code with your phone", "Use the Discord mobile app."),
                SignInStep(3, "Approve the login", "The window closes and Atlas comes back here.")
            }
        };
        return Ui.CardOf(new Border { Padding = new(0, 12), Child = steps });
    }

    internal void DiscordHome(System.Text.Json.JsonElement state)
    {
        if (!state.TryGetProperty("signedIn", out var signedIn) || !signedIn.GetBoolean())
        {
            Page("Discord", "Sign in once", back,
                SignInHero(),
                SignInSteps(),
                Button("Scan Discord QR code", () => launch(new(AppTarget.Discord, QrLogin: true)), true),
                Button("Close Discord window", () => RunDiscord(async () =>
                {
                    await _discord.Call("close");
                    if (OperatingSystem.IsWindows()) Toast.Show("Discord window closed", "Scan Discord QR code to open it again");
                    return await _discord.Call("status");
                }, DiscordHome)),
                Button("I’m signed in · Refresh", Discord),
                Ui.Note("If the Discord window gets stuck, select Scan Discord QR code again to reload a fresh sign-in page."));
            return;
        }
        var account = state.GetProperty("name").GetString()!;
        var inCall = state.TryGetProperty("voice", out var voice) && voice.ValueKind == System.Text.Json.JsonValueKind.Object;
        var guilds = state.GetProperty("guilds").EnumerateArray().ToArray();
        var rows = new List<Control>
        {
            CallCard(state),
            Ui.CardOf(LinkRow(RowIcon("Message"), "Direct messages", "Private chats with friends", () =>
                RunDiscord(() => _discord.Call("dms"), result =>
                    DiscordConversations("Direct messages", result.GetProperty("channels"), Discord))))
        };
        rows.Add(Ui.Head($"Servers ({guilds.Length})"));
        if (guilds.Length > 0)
        {
            var serverStack = new StackPanel();
            Button? toggle = null;
            void RebuildServers()
            {
                serverStack.Children.Clear();
                void Add(Control row)
                {
                    if (serverStack.Children.Count > 0)
                        serverStack.Children.Add(new Border { Height = 1, Background = Ui.Line });
                    serverStack.Children.Add(row);
                }
                foreach (var guild in _serversExpanded ? guilds : guilds.Take(3))
                {
                    var id = guild.GetProperty("id").GetString()!;
                    var name = guild.GetProperty("name").GetString()!;
                    Add(LinkRow(Ui.Monogram(name, 28), name, null, () => Guild(id, name)));
                }
                if (guilds.Length > 3)
                {
                    toggle = LinkRow(null, _serversExpanded ? "Show fewer servers" : $"Show all servers ({guilds.Length})", null, () =>
                    {
                        _serversExpanded = !_serversExpanded;
                        RebuildServers();
                        toggle?.Focus();
                    }, chevronIcon: _serversExpanded ? "Up" : "Down");
                    Add(toggle);
                }
            }
            RebuildServers();
            rows.Add(new Border
            {
                Background = Ui.Card, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 0), Child = serverStack
            });
        }
        else rows.Add(Ui.Note("No servers yet. Join one in the Discord window."));
        rows.Add(Ui.CardOf(
            LinkRow(RowIcon("Volume"), "Audio balance", null, AudioBalance),
            LinkRow(RowIcon("Settings"), "Account and audio settings", null, () => launch(new(AppTarget.Discord)))));
        rows.Add(Ui.CardOf(
            LinkRow(RowIcon("Refresh"), "Refresh", null, Discord, chevron: false),
            LinkRow(RowIcon("Logout"), "Log out", null, () =>
                Page("Discord", "Log out of Discord?", Discord,
                    Ui.Note("This ends any current call. You can sign in again with the QR code."),
                    IconButton("Log out", "Logout", () => RunDiscord(() => _discord.Call("logout"), DiscordHome)),
                    Button("Cancel", Discord)), chevron: false)));
        Page("Discord", $"{account} · {(inCall ? "In a call" : "Signed in")}", back, [.. rows]);
    }

    private void DiscordAction(string action, object? args = null) =>
        RunDiscord(() => _discord.Call(action, args), _ => Discord());

    private void Guild(string id, string name) =>
        RunDiscord(() => _discord.Call("channels", new { id }), result => DiscordConversations(name, result.GetProperty("channels"), Discord, separate: true));

    internal void DiscordConversations(string title, System.Text.Json.JsonElement channels, Action previous, bool separate = false)
    {
        var rows = new List<Control> { CallCard(compact: true) };
        var voices = new List<Control>();
        var texts = new List<Control>();
        var all = channels.EnumerateArray().ToArray();
        var voiceCount = 0;
        void Reload() => DiscordConversations(title, channels, previous, separate);
        foreach (var channel in all)
        {
            var id = channel.GetProperty("id").GetString()!;
            var name = channel.GetProperty("name").GetString()!;
            var isVoice = channel.TryGetProperty("voice", out var voice) && voice.GetBoolean();
            if (isVoice)
            {
                voiceCount++;
                voices.Add(LinkRow(ChannelTile("Headphones", accent: true), name, null, () =>
                    Page(name, "Join voice channel", Reload,
                        Ui.Note("Joining switches you from any current call."),
                        Button("Join voice", () => DiscordAction("join", new { id }), true))));
            }
            else
            {
                var leading = separate ? ChannelTile("Hash") : Ui.Monogram(name, 28);
                texts.Add(LinkRow(leading, name, null, () => Conversation(id, name, Reload)));
            }
        }
        if (separate || voiceCount > 0)
        {
            rows.Add(Section("Voice channels", voices, _voiceExpanded, on => _voiceExpanded = on));
            rows.Add(Section("Text channels", texts, _textExpanded, on => _textExpanded = on));
        }
        else if (texts.Count > 0) rows.Add(Ui.CardOf(texts));
        else rows.Add(Ui.Note("No conversations available."));
        var textCount = all.Length - voiceCount;
        var subtitle = separate
            ? $"{voiceCount} voice · {textCount} text channel{(textCount == 1 ? "" : "s")}"
            : textCount == 1 ? "1 conversation" : $"{textCount} conversations";
        Page(title, subtitle, previous, [.. rows]);
    }

    private void Conversation(string id, string name, Action previous) =>
        RunDiscord(() => _discord.Call("messages", new { id }), result =>
        {
            void Reload() => Conversation(id, name, previous);
            var rows = result.GetProperty("messages").EnumerateArray().Select(message =>
                Ui.Note(message.GetProperty("name").GetString() + "\n" + message.GetProperty("text").GetString())).ToList<Control>();
            rows.Insert(0, CallCard(compact: true));
            rows.Add(Button("Write a message", () => new KeysPage(InputHost, name, "Message", "Review",
                text => !string.IsNullOrWhiteSpace(text), false, text =>
                    Page(name, "Send this message?", Reload, Ui.Note(text),
                        Button("Send", () => RunDiscord(() => _discord.Call("send", new { id, text }), _ => Reload()), true),
                        Button("Cancel", Reload)), plainText: true).Open(Reload)));
            rows.Add(Button("Refresh", Reload));
            Page(name, "Latest messages", previous, [.. rows]);
        });
}
