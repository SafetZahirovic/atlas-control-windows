using System.Text;
using System.Text.Json;
using AtlasControl;
using AtlasControl.Core;
using AtlasControl.Windows;

public class OptionalAppTests
{
    [Fact]
    public void OldSettingsHaveNoOptionalApps()
    {
        var s = JsonSerializer.Deserialize<PowerSettings>("{}")!;
        Assert.False(s.DiscordEnabled);
        Assert.False(s.SteamInstallEnabled);

    }

    [Fact]
    public void SteamFolderBuildsDriveTargets()
    {
        var drives = SteamFolders.BuildDrives([@"C:\Program Files (x86)\Steam", @"E:\SteamLibrary"], [
            (@"C:\", "Local disk", 117L << 30),
            (@"D:\", "", 143L << 30),
            (@"E:\", "Games", 48L << 30)
        ]);
        Assert.Equal(3, drives.Count);
        Assert.Equal(("C:", @"C:\Program Files (x86)\Steam", true, 0), (drives[0].Drive, drives[0].Library, drives[0].Existing, drives[0].Index));
        Assert.Equal(("D:", @"D:\SteamLibrary", false, "Local disk", -1), (drives[1].Drive, drives[1].Library, drives[1].Existing, drives[1].Label, drives[1].Index));
        Assert.Equal(("E:", @"E:\SteamLibrary", true, 1), (drives[2].Drive, drives[2].Library, drives[2].Existing, drives[2].Index));
        Assert.Contains("143 GB free", drives[1].Title);
    }

    [Fact]
    public void SteamClientParsesAccountFoldersAndDownloads()
    {
        var users = """
            "users"
            {
                "76561198050125271"
                {
                    "AccountName" "safet_zahirovic"
                    "MostRecent" "0"
                }
                "76561198000000000"
                {
                    "AccountName" "second"
                    "MostRecent" "1"
                }
            }
            """;
        Assert.Equal("safet_zahirovic", SteamClient.AccountName(users, 89859543));
        Assert.Equal("second", SteamClient.AccountName(users));

        var folders = SteamFolders.FromFolders([
            new(0, @"C:\Program Files (x86)\Steam", "", "C:\\", 117L << 30, true),
            new(1, @"E:\SteamLibrary", "games", "E:\\", 48L << 30, false)
        ]);
        Assert.Equal(2, folders.Count);
        Assert.Equal(("C:", "Local disk", true, 0), (folders[0].Drive, folders[0].Label, folders[0].Existing, folders[0].Index));
        Assert.Equal(("E:", "games", true, 1), (folders[1].Drive, folders[1].Label, folders[1].Existing, folders[1].Index));

        var query = new SteamQueryJson(
            [new(1, @"E:\SteamLibrary", "games", "E:\\", 48L << 30, false)],
            [new("0", "Downloading", 0, 400, 12.4 * 1024 * 1024, 42, 180, false)],
            [
                new("0", 400, true, false, false, 0, 0, "", 42, 420, 1000, 0),
                new("0", 620, false, true, false, 1, 0, "", 10, 100, 1000, 0),
                new("0", 70, false, false, false, 0, 12, "Disk full", 0, 0, 0, 0)
            ],
            new Dictionary<string, string> { ["400"] = "Portal", ["620"] = "Portal 2", ["70"] = "Half-Life" },
            null);
        var mapped = SteamClient.MapDownloads(query, folders);
        Assert.Equal(["Portal", "Portal 2", "Half-Life"], mapped.Select(x => x.Name));
        Assert.True(mapped[0].Active);
        Assert.Equal(42, mapped[0].Percent);
        Assert.Equal(12.4 * 1024 * 1024, mapped[0].SpeedBytesPerSecond, 3);
        Assert.Contains("Downloading in Steam", mapped[0].StatusText);
        Assert.Contains("MB/s", mapped[0].StatusText);
        Assert.True(mapped[1].Paused);
        Assert.Contains("Paused in Steam", mapped[1].StatusText);
        Assert.Equal("Disk full", mapped[2].Error);

        Assert.Equal(SteamClientState.NotInstalled, SteamClient.Interpret(false, false, 0, null, null).State);
        Assert.Equal(SteamClientState.NotRunning, SteamClient.Interpret(true, false, 0, null, null).State);
        Assert.Equal(SteamClientState.SignInRequired, SteamClient.Interpret(true, true, 0, null, null).State);
        Assert.Equal(SteamClientState.Starting, SteamClient.Interpret(true, true, 89859543, "safet_zahirovic", null).State);
        var online = SteamClient.Interpret(true, true, 89859543, "safet_zahirovic", query);
        Assert.Equal(SteamClientState.Online, online.State);
        Assert.Equal("safet_zahirovic", online.Account);
        Assert.Equal(3, online.Downloads.Count);
        Assert.Equal("app_install 400 1", SteamClient.InstallCommand(400, 1));
    }

    [Fact]
    public void SteamUninstallRemovesGameFilesManifestAndCaches()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var apps = Directory.CreateDirectory(Path.Combine(root.FullName, "steamapps"));
            var common = Directory.CreateDirectory(Path.Combine(apps.FullName, "common"));
            var portal2 = Directory.CreateDirectory(Path.Combine(common.FullName, "Portal 2"));
            File.WriteAllText(Path.Combine(portal2.FullName, "portal2.exe"), "x");
            Directory.CreateDirectory(Path.Combine(portal2.FullName, ".DepotDownloader"));
            var portal = Directory.CreateDirectory(Path.Combine(common.FullName, "Portal"));
            File.WriteAllText(Path.Combine(portal.FullName, "portal.exe"), "x");
            File.WriteAllText(Path.Combine(apps.FullName, "appmanifest_620.acf"),
                "\"AppState\" { \"appid\" \"620\" \"StateFlags\" \"4\" \"installdir\" \"Portal 2\" }");
            File.WriteAllText(Path.Combine(apps.FullName, "appmanifest_400.acf"),
                "\"AppState\" { \"appid\" \"400\" \"StateFlags\" \"4\" \"installdir\" \"Portal\" }");
            string[] caches = ["downloading/620", "temp/620", "shadercache/620", "workshop/content/620"];
            foreach (var cache in caches) Directory.CreateDirectory(Path.Combine(apps.FullName, cache.Replace('/', Path.DirectorySeparatorChar)));
            File.WriteAllText(Path.Combine(root.FullName, "keep.txt"), "x");

            SteamInstall.UninstallIn([root.FullName], new SteamGame(620, "Portal 2", SteamState.Installed, Library: root.FullName));

            Assert.False(Directory.Exists(portal2.FullName));
            Assert.False(File.Exists(Path.Combine(apps.FullName, "appmanifest_620.acf")));
            foreach (var cache in caches) Assert.False(Directory.Exists(Path.Combine(apps.FullName, cache.Replace('/', Path.DirectorySeparatorChar))));
            Assert.True(File.Exists(Path.Combine(portal.FullName, "portal.exe")));
            Assert.True(File.Exists(Path.Combine(apps.FullName, "appmanifest_400.acf")));
            Assert.True(File.Exists(Path.Combine(root.FullName, "keep.txt")));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void SteamUninstallRefusesTraversalAndPendingGames()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var apps = Directory.CreateDirectory(Path.Combine(root.FullName, "steamapps"));
            Directory.CreateDirectory(Path.Combine(apps.FullName, "common"));
            var outside = Directory.CreateDirectory(Path.Combine(apps.FullName, "outside"));
            File.WriteAllText(Path.Combine(outside.FullName, "keep.exe"), "x");
            var manifest = Path.Combine(apps.FullName, "appmanifest_620.acf");
            File.WriteAllText(manifest, "\"AppState\" { \"appid\" \"620\" \"StateFlags\" \"4\" \"installdir\" \"../outside\" }");
            var game = new SteamGame(620, "Portal 2", SteamState.Installed);
            Assert.Throws<AppProblem>(() => SteamInstall.UninstallIn([root.FullName], game));
            Assert.True(File.Exists(Path.Combine(outside.FullName, "keep.exe")));
            Assert.True(File.Exists(manifest));

            Directory.CreateDirectory(Path.Combine(apps.FullName, "common", "Portal 2"));
            File.WriteAllText(manifest, "\"AppState\" { \"appid\" \"620\" \"StateFlags\" \"1026\" \"installdir\" \"Portal 2\" }");
            Assert.Throws<AppProblem>(() => SteamInstall.UninstallIn([root.FullName], game));
            Assert.True(Directory.Exists(Path.Combine(apps.FullName, "common", "Portal 2")));
            Assert.True(File.Exists(manifest));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void SteamLiveDownloadsFeedDownloadMode()
    {
        try
        {
            SteamWatch.SetTestDownloads([new SteamClientDownload(409710, "BioShock Remastered", 42, 420, 1000, 12.4 * 1024 * 1024, 180, false, true, false, false, null)]);
            var item = Assert.Single(DownloadMonitor.Snapshot(), x => x.SteamAppId == 409710);
            Assert.Equal("BioShock Remastered", item.Name);
            Assert.Equal(42, item.Percent);
            Assert.Equal("Steam", item.Source);
            Assert.Contains("Downloading in Steam", item.Detail);
        }
        finally { SteamWatch.SetTestDownloads(null); }
    }

    [Fact]
    public void SteamDownloadDetectorFindsActiveDownloads()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var apps = Directory.CreateDirectory(Path.Combine(root.FullName, "steamapps"));
            Directory.CreateDirectory(Path.Combine(apps.FullName, "downloading", "620"));
            File.WriteAllText(Path.Combine(apps.FullName, "appmanifest_620.acf"), """
                "AppState" { "appid" "620" "name" "Portal 2" "BytesToDownload" "1000" "BytesDownloaded" "400" }
                """);
            Directory.CreateDirectory(Path.Combine(apps.FullName, "downloading", "400"));
            File.WriteAllText(Path.Combine(apps.FullName, "appmanifest_400.acf"), """
                "AppState" { "appid" "400" "name" "Portal" "StateFlags" "1026" "BytesToDownload" "2000" "BytesDownloaded" "1000" }
                """);
            File.WriteAllText(Path.Combine(apps.FullName, "appmanifest_70.acf"), """
                "AppState" { "appid" "70" "name" "Half-Life" "BytesToDownload" "0" "BytesDownloaded" "0" }
                """);
            var found = DownloadMonitor.Steam([root.FullName]);
            Assert.Equal(2, found.Count);
            Assert.Equal(40, Assert.Single(found, x => x.Name == "Portal 2").Percent!.Value, 3);
            Assert.Equal(50, Assert.Single(found, x => x.Name == "Portal").Percent!.Value, 3);
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void OtherLaunchersAreRecognizedByActivity()
    {
        Assert.Equal("Epic Games", PlatformDownloads.Launcher("EpicGamesLauncher"));
        Assert.Equal("EA app", PlatformDownloads.Launcher("EADesktop"));
        Assert.Equal("Battle.net", PlatformDownloads.Launcher("Battle.net"));
        Assert.Equal("Ubisoft Connect", PlatformDownloads.Launcher("UbisoftConnect"));
        Assert.Equal("GOG Galaxy", PlatformDownloads.Launcher("GalaxyClient"));
        Assert.Null(PlatformDownloads.Launcher("notepad"));
        Assert.True(PlatformDownloads.Busy(2_000_000, TimeSpan.FromSeconds(2)));
        Assert.False(PlatformDownloads.Busy(1000, TimeSpan.FromSeconds(2)));
        Assert.False(PlatformDownloads.Busy(2_000_000, TimeSpan.FromMilliseconds(100)));
    }

    [Fact]
    public void SteamIncludesInstalledAndPendingGamesAcrossDrives()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var drives = new[] { root.FullName, root.CreateSubdirectory("second").FullName };
            for (var i = 0; i < 2; i++)
            {
                var apps = Directory.CreateDirectory(Path.Combine(drives[i], "steamapps"));
                File.WriteAllText(Path.Combine(apps.FullName, $"appmanifest_{i + 1}.acf"), i == 0 ? "\"StateFlags\" \"4\"" : "\"StateFlags\" \"1024\"");
            }
            var config = root.CreateSubdirectory("userdata/123/config");
            File.WriteAllText(Path.Combine(config.FullName, "localconfig.vdf"), """
                "UserLocalConfigStore" { "Software" { "Valve" { "Steam" { "apps" {
                    "1" { "Playtime" "120" "LastPlayed" "1000" }
                    "2" { } "33" { } "55" { }
                } } } } }
                """);
            var cache = root.CreateSubdirectory("appcache");
            using (var packages = new BinaryWriter(File.Create(Path.Combine(cache.FullName, "packageinfo.vdf"))))
            {
                packages.Write(0x06565528);
                packages.Write(1);
                packages.Write(123);
                packages.Write(new byte[32]);
                packages.Write("\0package\0\0appids\0\x02"u8);
                packages.Write("0\0"u8);
                packages.Write(44);
                packages.Write(new byte[] { 8, 8, 8 });
                packages.Write(uint.MaxValue);
            }
            using (var file = new BinaryWriter(File.Create(Path.Combine(cache.FullName, "appinfo.vdf"))))
            {
                file.Write(0x07564428);
                file.Write(1);
                foreach (var (id, name) in new[] { (1,"Installed"), (2,"Downloading"), (33,"Z"), (44,"A"), (55,"DLC"), (66,"Not in profile") })
                {
                    var extra = id == 1 ? "\b\0config\0\u0001installdir\0Custom Folder\0" : "";
                    var data = Encoding.UTF8.GetBytes("\0appinfo\0\0common\0\u0001name\0" + name + "\0\u0001type\0" +
                        (id == 55 ? "DLC" : "Game") + "\0\u0001steam_release_date\0" + "2000\0" + extra + "\b\b\b");
                    file.Write(id);
                    file.Write(60 + data.Length);
                    file.Write(new byte[60]);
                    file.Write(data);
                }
                file.Write(0);
            }
            var games = SteamCatalog.Read(root.FullName, 123, drives, default).OrderBy(g => g.Name).ToArray();
            Assert.Equal(120u, games[2].Minutes);
            Assert.Equal(1000, games[2].LastPlayed);
            Assert.Equal(2000, games[2].Release);
            Assert.Equal(["A","Downloading","Installed","Z"], games.Select(g => g.Name));
            Assert.Equal(SteamState.Pending, games[1].State);
            Assert.Equal(SteamState.Installed, games[2].State);
            Assert.Equal("Custom Folder", games[2].InstallDir);
            Assert.Throws<InvalidOperationException>(() => games[1].InstallUri);
            Assert.Throws<InvalidOperationException>(() => games[2].InstallUri);
            Assert.Equal("steam://install/44", games[0].InstallUri);
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void SteamSortsUseHistoryAndReleaseDataWithMissingDatesLast()
    {
        var library = new InstallChoices(1, [
            new(1, "Alpha", SteamState.Missing, 10, 100, 2000),
            new(2, "Beta", SteamState.Installed, 5, 500, 1000),
            new(3, "Gamma")]);
        uint[] Ids(SteamSort order) => library.Select("", SteamFilter.All, order).Select(g => g.Id).ToArray();
        Assert.Equal([2u,1u,3u], Ids(SteamSort.LastPlayed));
        Assert.Equal([1u,2u,3u], Ids(SteamSort.Newest));
        Assert.Equal([2u,1u,3u], Ids(SteamSort.Oldest));
        Assert.Equal([1u,2u,3u], Ids(SteamSort.MostPlayed));
        Assert.Equal([3u,2u,1u], Ids(SteamSort.LeastPlayed));
        Assert.Equal("Beta", Assert.Single(library.Select("", SteamFilter.Installed, SteamSort.Name)).Name);
        Assert.Equal("Alpha", Assert.Single(library.Select("AL", SteamFilter.NotInstalled, SteamSort.Name)).Name);
    }

    [Fact]
    public void AppControlsEndWhenReturningToAGame()
    {
        var steam = new AppAssist(AppTarget.Steam);
        Assert.False(steam.Visit("game"));
        Assert.True(steam.Visit("Steam"));
        Assert.True(steam.Visit("steamwebhelper"));
        Assert.False(steam.Visit("game"));
        Assert.False(steam.Visit("steamwebhelper"));
        var chat = new AppAssist(AppTarget.Discord, 123);
        Assert.False(chat.Visit("Vesktop", 789));
        Assert.True(chat.Visit("Vesktop", 123));
        Assert.False(chat.Visit("TextInputHost"));
        Assert.True(chat.Visit("Vesktop", 123));
        Assert.False(chat.Visit("Vesktop", 789));
        Assert.True(chat.Finished);
    }

    [Fact]
    public void DiscordBumpersNavigateWithinThePage()
    {
        var desktop = new DesktopMode();
        desktop.Update(default, .01f, true);
        var input = new PadState(Pad.RB | Pad.Y, 0, 0, 0, 0, 0, 0);
        var step = desktop.Update(input, .01f, true);
        Assert.Contains(new KeyChange(DesktopKey.NextControl, true), step.Keys);
        Assert.Contains(new KeyChange(DesktopKey.Space, true), step.Keys);
        desktop.Update(default, .01f);
        Assert.Contains(new KeyChange(DesktopKey.NextTab, true), desktop.Update(input, .01f).Keys);
    }

    [Fact]
    public void SteamShardUsesVariableSummaryLengths()
    {
        using var file = new MemoryStream();
        using var w = new BinaryWriter(file);
        w.Write(0x0756442A);
        w.Write(1);
        w.Write(0);
        w.Write(256);
        w.Write(2);
        w.Write(16 + 63 + 16 + 70);
        w.Write(1);
        w.Write(5);
        w.Write(42);
        w.Write(0L);
        foreach (var size in new[] { 63, 70 })
        {
            w.Write(size);
            w.Write(size == 63 ? 0 : 21);
            w.Write(21);
            w.Write(size);
            w.Write(new byte[size]);
        }
        w.Write("name\0"u8);
        w.Write(new byte[41]);
        w.Write((byte)87);
        file.Position = 0;
        using var reader = new BinaryReader(file);
        var seen = new List<uint>();
        SteamCatalog.Entries(reader, id => id == 70, (id, options) =>
        {
            seen.Add(id);
            Assert.Equal(87, reader.ReadByte());
            Assert.Equal("name", options.StringTable![0]);
        });
        Assert.Equal([70u], seen);
    }
}
