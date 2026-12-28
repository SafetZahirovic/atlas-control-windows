using AtlasControl.Core;

public class CoreTests
{
    private static byte[] Hex(string s) => Convert.FromHexString(s);
    // 15 bytes: id, held back buttons, 0, then words
    private static byte[] Report(byte id, byte held, params ushort[] words)
    {
        var r = new byte[15];
        r[0] = id; r[1] = held;
        for (var i = 0; i < words.Length; i++) BitConverter.TryWriteBytes(r.AsSpan(3 + i * 2), words[i]);
        return r;
    }

    [Fact]
    public void Driver_is_found_in_downloads_and_must_be_Intels()
    {
        const string d = @"C:\Users\a\Downloads\";
        string[] files = [d + "gfx_win_101.8826.exe", d + "gfx_win_101.9261.exe", d + "gfx_win_101.9175 (1).exe", d + "gfx_win_101.9999.exe.crdownload", d + "my_gfx_win_101.9998.exe", d + "gfx_win_x.exe"];
        Assert.Equal(new("32.0.101.9261", files[1]), Drivers.Newest(files, "32.0.101.8826"));
        Assert.Equal("32.0.101.9175", Drivers.Newest([files[2]], "32.0.101.8826")!.Version);
        Assert.Null(Drivers.Newest(files, "32.0.101.9261") ?? Drivers.Newest(files, null));
        Assert.True(Drivers.Newer("32.0.101.9261", "32.0.101.8826"));
        Assert.True(Drivers.Newer("32.0.101.10001", "32.0.101.9261"));
        Assert.False(Drivers.Newer("32.0.101.8826", "32.0.101.8826") || Drivers.Newer("32.0.101.9261", null));
        Assert.True(Drivers.IsIntel("CN=Intel Corporation, O=Intel Corporation, L=Santa Clara, S=California, C=US"));
        Assert.False(Drivers.IsIntel("CN=Intel Corporation, O=Somebody, C=US") || Drivers.IsIntel("CN=x, O=Not Intel Corporation") || Drivers.IsIntel("CN=\"a, O=Intel Corporation x\", O=b"));
        Assert.Equal("Close Doom first", Drivers.NotNow("Doom", true, 100));
        Assert.NotNull(Drivers.NotNow(null, false, 20));
        Assert.Null(Drivers.NotNow(null, true, 20) ?? Drivers.NotNow(null, false, 80) ?? Drivers.NotNow(null, false, null));
    }

    [Fact]
    public void Screen_offers_sizes_that_fit_and_keeps_the_rate()
    {
        ScreenMode[] all = [new(640, 480, 120), new(1920, 1200, 60), new(1920, 1200, 120), new(1280, 1024, 60), new(1280, 800, 60), new(1280, 800, 75), new(1920, 1080, 144)];
        var s = new ScreenValues(new(1920, 1200, 120), all, true, null, null);
        Assert.Equal([(1920, 1200), (1920, 1080), (1280, 800)], ScreenRules.Sizes(s));
        Assert.Equal([60, 120], ScreenRules.Rates(s));
        Assert.Equal(new(1280, 800, 75), ScreenRules.Resized(s, 1280, 800));
        // Only faster ones there
        Assert.Equal(new(1920, 1080, 144), ScreenRules.Resized(s, 1920, 1080));
        Assert.Null(ScreenRules.Resized(s, 1, 1));
        Assert.Contains((640, 480), ScreenRules.Sizes(s with { Now = new(640, 480, 120) }));
        Assert.Empty(ScreenRules.Rates(s with { Now = null }));
    }

    [Fact]
    public void Reads_the_predator_button()
    {
        Assert.True(AtlasReports.PredatorButton(Hex("3781FF")));
        Assert.False(AtlasReports.PredatorButton(Hex("370000")));
        Assert.Null(AtlasReports.PredatorButton(Hex("371234")));
        Assert.Null(AtlasReports.PredatorButton(Hex("3881FF")));
        Assert.Null(AtlasReports.PredatorButton([]));
    }

    [Fact]
    public void Reads_the_left_button() => Assert.True(AtlasReports.IsLeftButton(Hex("9E0000050000000000000000000000")));

    [Fact]
    public void Reads_back_buttons_with_others()
    {
        Assert.Equal(Pad.M1 | Pad.X, AtlasReports.BackButtons(Report(0x9A, 2, 3)));
        Assert.Equal(Pad.M1 | Pad.M2, AtlasReports.BackButtons(Report(0x9A, 6)));
        Assert.Equal(Pad.M2 | Pad.A | Pad.Up, AtlasReports.BackButtons(Report(0x9A, 4, 1, 0x90)));
        Assert.Equal(Pad.None, AtlasReports.BackButtons(Report(0x9A, 0)));
        Assert.Null(AtlasReports.BackButtons(Report(0x9B, 2)));
        Assert.Null(AtlasReports.BackButtons(Hex("9A02")));
    }

    [Fact]
    public void Reads_sticks_with_up_as_plus()
    {
        var s = AtlasReports.Sticks(Report(0x9B, 2, 0x8000, 0, 0xFFFF, 0x8000, 0, 1023))!.Value;
        Assert.Equal(0, s.LeftX, 2);
        Assert.Equal(1, s.LeftY, 2);
        Assert.Equal(1, s.RightX, 2);
        Assert.Equal(1, s.RightTrigger, 2);
        Assert.Null(AtlasReports.Sticks(Report(0x9B, 0, 0x8000)));
    }

    [Fact]
    public void Shortcut_fires_once_until_let_go()
    {
        var s = new Shortcuts();
        Assert.Equal(0, s.Back(Pad.M1));
        Assert.Equal((int)Shortcut.DesktopMode, s.Back(Pad.M1 | Pad.M2));
        Assert.Equal(0, s.Back(Pad.M1 | Pad.M2));
        Assert.Equal(0, s.Back(Pad.M1 | Pad.RB));
        Assert.Equal(0, s.Back(Pad.None));
        Assert.Equal((int)Shortcut.Keyboard, s.Back(Pad.M1 | Pad.RB));
        s.Back(Pad.None);
        Assert.Equal((int)Shortcut.NextOverlay, s.Back(Pad.M1 | Pad.LB));
        s.Back(Pad.None);
        Assert.Equal(0, s.Back(Pad.M2 | Pad.X));
    }

    [Fact]
    public void M1_and_M2_do_what_the_user_chose()
    {
        var insert = PadKeys.Make(122, []);
        var own = new Dictionary<string, int> { ["M2"] = insert, ["M1 + X"] = PadKeys.Make(107, [116]), ["M1 + RB"] = 0 };
        var s = new Shortcuts(c => BackCombos.For(own, c));
        // Alone only counts at the end, and only when nothing else was pressed with it.
        Assert.Equal((0, 0, insert, 0), (s.Back(Pad.M2), s.Back(Pad.M2), s.Back(Pad.None), s.Back(Pad.None)));
        Assert.Equal((0, 0, 0), (s.Back(Pad.M2), s.Back(Pad.M2 | Pad.A), s.Back(Pad.M2)));
        Assert.Equal(0, s.Back(Pad.None));
        Assert.Equal(0, s.Back(Pad.M1));
        Assert.Equal("Ctrl + C", BackCombos.NameOf(s.Back(Pad.M1 | Pad.X)));
        Assert.Equal((0, 0), (s.Back(Pad.M1), s.Back(Pad.None)));
        Assert.Equal((0, 0), (s.Back(Pad.M1 | Pad.RB), s.Back(Pad.None)));
        Assert.Equal((int)Shortcut.DesktopMode, s.Back(Pad.M1 | Pad.M2));
        Assert.Equal(29, BackCombos.Names.Distinct().Count());
        // Damaged, unknown and usual ones are left out of the file. The mouse is only for the controller itself.
        Assert.Equal(["M2"], BackCombos.Clean(new() { ["M2"] = insert, ["M3"] = 1, ["M1 + A"] = 9999, ["M1 + B"] = 200, ["M1 + RB"] = 2, ["M1"] = -5 }).Keys);
        Assert.Empty(BackCombos.Clean(null));
    }

    [Fact]
    public void Fps_limit_takes_only_what_it_should()
    {
        Assert.Equal((0, 0, 20, 120, 0, 0), (FpsLimit.Clean(0), FpsLimit.Clean(19), FpsLimit.Clean(20), FpsLimit.Clean(120), FpsLimit.Clean(121), FpsLimit.Clean(-30)));
        Assert.All(FpsLimit.Quick, f => Assert.True(FpsLimit.Allowed(f)));
        Assert.All(new[] { FpsLimit.Rtss, FpsLimit.Runtime }, f =>
        {
            Assert.StartsWith("https://", f.From);
            Assert.Equal(64, f.Sha256.Length);
            Assert.False(f.Is("something else"u8));
        });
        Assert.True((FpsLimit.Rtss with { Sha256 = "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD" }).Is("abc"u8));
        Assert.True(FpsLimit.StaysOut(FpsLimit.StayOut) && FpsLimit.StaysOut("[OSD]\r\nEnableOSD=1\r\n[Hooking]\r\nEnableHooking\t= 0\r\n"));
        Assert.False(FpsLimit.StaysOut("[Hooking]\r\nEnableHooking=1\r\n") || FpsLimit.StaysOut(""));
        Assert.Equal("cs2.exe.cfg", FpsLimit.FileFor("cs2"));
        var task = FpsLimit.Task("S-1-5-21-1", @"C:\A & B\RTSS.exe", "");
        Assert.Contains(@"<Command>C:\A &amp; B\RTSS.exe</Command>", task);
        Assert.Contains("<UserId>S-1-5-21-1</UserId>", task);
        Assert.DoesNotContain("Arguments", task);
        Assert.Contains("<Arguments>/IM RTSS.exe</Arguments>", FpsLimit.Task("S-1-5-21-1", "taskkill.exe", "/IM RTSS.exe"));
        // Pausing a game is the user's choice, and so is a limit.
        Assert.False(new PowerSettings().PauseGames);
        Assert.Equal(0, new PowerSettings().FpsLimit);
        Assert.True(Games.Protected(new("x", false, false, Games.HasGuard)) && !Games.Protected(new("x", false, false, "Windows doesn't allow it")));
    }

    [Fact]
    public void Buttons_can_be_keyboard_keys()
    {
        Assert.Equal(PadKeys.All.Length, PadKeys.All.Select(k => k.Code).Distinct().Count());
        Assert.Equal(PadKeys.All.Length, PadKeys.All.Select(k => k.Name + k.Group).Distinct().Count());
        // Some from PredatorSense's file, and what a keyboard sends
        foreach (var (code, name, scan) in new[] { (122, "Insert", 0xE052), (51, "F1", 0x3B), (60, "F10", 0x44), (61, "F11", 0x57), (62, "F12", 0x58), (73, "0", 0x0B), (78, "Q", 0x10), (87, "P", 0x19), (92, "A", 0x1E), (100, "L", 0x26), (105, "Z", 0x2C), (111, "M", 0x32) })
            Assert.Equal((name, scan), PadKeys.All.Where(k => k.Code == code).Select(k => (k.Name, (int)k.Scan)).Single());
        var all = PadKeys.Make(122, [118, 104, 116]);
        Assert.Equal("Ctrl + Alt + Shift + Insert", PadKeys.Name(all));
        Assert.All(new[] { 0, -1, 9, 156, 255, 122 | 122 << 8, 122 | 116 << 8 | 116 << 16, 122 | 118 << 8 | 116 << 16 }, x => Assert.Null(PadKeys.Parts(x)));
        var before = RealPlan();
        var after = PadPlan.Edit(before, new Dictionary<PadField, int> { [PadField.M2] = 122, [PadField.X] = all });
        Assert.Equal((122, all), (PadPlan.Get(after, PadField.M2), PadPlan.Get(after, PadField.X)));
        Assert.Equal("017A00000000", Convert.ToHexString(after, 355, 1) + Convert.ToHexString(after, 358, 5));
        Assert.Equal("7476687A00", Convert.ToHexString(after, 58 + 10 * 8 + 3, 5));
        Assert.Equal(2, PadPlan.Changes(before, after).Count());
        Assert.Equal(before, PadPlan.Back(after, before, [PadField.M2, PadField.X]));
        Assert.Equal(9, PadPlan.Get(PadPlan.Edit(after, new Dictionary<PadField, int> { [PadField.X] = 9 }), PadField.X));
    }

    [Fact]
    public void View_and_Menu_must_be_held()
    {
        var s = new Shortcuts();
        var both = Pad.View | Pad.Menu;
        Assert.Equal(Shortcut.None, s.Any(both, TimeSpan.FromSeconds(5)));
        Assert.Equal(Shortcut.None, s.Any(both, TimeSpan.FromSeconds(5.9)));
        Assert.Equal(Shortcut.Panel, s.Any(both, TimeSpan.FromSeconds(6)));
        Assert.Equal(Shortcut.None, s.Any(both, TimeSpan.FromSeconds(9)));
        Assert.Equal(Shortcut.None, s.Any(both | Pad.A, TimeSpan.FromSeconds(10)));
        Assert.Equal(Shortcut.None, s.Any(both, TimeSpan.FromSeconds(10.5)));
    }

    private static PadState At(Pad b = 0, float rx = 0, float ry = 0, float ly = 0, float rt = 0) => new(b, 0, ly, rx, ry, 0, rt);

    [Fact]
    public void Desktop_mode_moves_scrolls_and_clicks()
    {
        var d = new DesktopMode();
        d.Update(At(), 0.008f);
        Assert.Equal(0, d.Update(At(rx: 0.1f), 0.008f).X);
        var up = d.Update(At(rx: 0, ry: 1), 0.02f);
        Assert.Equal(-30, up.Y);
        Assert.True(d.Update(At(ly: 1), 0.02f).Wheel > 0);
        Assert.Equal([new KeyChange(DesktopKey.LeftClick, true)], d.Update(At(rt: 0.6f), 0.008f).Keys);
        Assert.Empty(d.Update(At(rt: 0.4f), 0.008f).Keys);
        Assert.Equal([new KeyChange(DesktopKey.LeftClick, false)], d.Update(At(rt: 0.1f), 0.008f).Keys);
    }

    [Fact]
    public void Slow_movement_adds_up()
    {
        var d = new DesktopMode();
        d.Update(At(), 0.008f);
        Assert.InRange(Enumerable.Range(0, 200).Sum(_ => d.Update(At(rx: 0.3f), 0.005f).X), 40, 55);
    }

    [Fact]
    public void Desktop_mode_ignores_what_was_held_and_lets_go_at_the_end()
    {
        var d = new DesktopMode();
        Assert.Empty(d.Update(At(Pad.A), 0.008f).Keys);
        Assert.Empty(d.Update(At(), 0.008f).Keys);
        Assert.Single(d.Update(At(Pad.A), 0.008f).Keys);
        Assert.Equal([new KeyChange(DesktopKey.Enter, false)], d.Stop());
        Assert.Empty(d.Update(At(Pad.A), 0.008f).Keys);
    }

    [Fact]
    public void Services_get_risk_memory_and_sharing()
    {
        var rows = Services.Rows(
        [
            new("Spooler", "x", 10, true), new("audiosrv", "x", 20, true), new("lmhosts", "Helper", 20, true),
            new("BcastDVRUserService_4f2a1", "x", 0, false)
        ], pid => pid);
        Assert.Equal(["Spooler", "BcastDVRUserService_4f2a1", "audiosrv", "lmhosts"], rows.Select(r => r.Id));
        Assert.Equal([Risk.Low, Risk.Medium, Risk.High, Risk.NotJudged], rows.Select(r => r.Risk));
        Assert.Equal(1, rows[2].SharedWith);
        Assert.Null(rows[1].MemoryMB);
    }

    [Theory]
    [InlineData("WinDefend"), InlineData("mpssvc"), InlineData("wuauserv"), InlineData("Audiosrv"), InlineData("WLANSVC"), InlineData("SysMain"), InlineData("GamingServices")]
    public void Important_services_are_high_risk(string id) => Assert.Equal(Risk.High, Services.Notes[id].Risk);

    [Fact]
    public void Only_listed_services_with_low_or_medium_risk_get_a_switch()
    {
        Assert.All(Services.Notes.Values, n => Assert.Equal(n.Risk is Risk.Low or Risk.Medium, Services.CanSwitch(n.Id)));
        Assert.False(Services.CanSwitch("NotOnTheList") || Services.CanSwitch("BcastDVRUserService_4f2a1"));
        RunningService[] all = [new("Spooler", "x", 10, true), new("WSearch", "x", 0, false), new("MapsBroker", "x", 0, false), new("Audiosrv", "x", 20, true)];
        var rows = Services.Rows(all, _ => 1, id => id is "WSearch" or "MapsBroker" ? 4 : 2, id => id == "WSearch").ToDictionary(r => r.Id, r => r.On);
        // MapsBroker was turned off by someone else, so how it was before isn't known.
        Assert.True(rows["Spooler"] == true && rows["WSearch"] == false && rows["MapsBroker"] is null && rows["Audiosrv"] is null);
    }

    [Fact]
    public void Windows_times_devices_and_pictures()
    {
        Assert.Equal([0, 0, 120, 1], new uint[] { 0, int.MaxValue, 7200, 20 }.Select(WindowsRules.Minutes));
        Assert.Equal(["Never", "30 minutes", "1 hour", "2 hours", "1 h 30 min"], new[] { 0, 30, 60, 120, 90 }.Select(WindowsRules.Time));
        var things = WindowsRules.Merge([("AA", new("Pad", false, 80)), ("aa", new("Pad", true, null)), ("BB", new("", true, 5)), ("CC", new("Buds", false, null))]);
        Assert.Equal([new("Pad", true, 80, "AA"), new("Buds", false, null, "CC")], things);
        Assert.True(new WindowsValues(false, false, 0, 1, true, [], null, null, 0, false).Flight && !new WindowsValues(null, null, 0, 1, true, [], null, null, 0, false).Flight);
        Assert.NotEqual(new WindowsValues(true, true, 0, 1, true, [new("a", "A")], null, null, 0, false).Key(), new WindowsValues(true, true, 0, 1, true, [new("b", "A")], null, null, 0, false).Key());
        var plain = PictureLooks.Ramp(PictureLook.Standard);
        Assert.True(plain.Index().All(x => x.Item == x.Index % 256 * 257));
        Assert.All(Enum.GetValues<PictureLook>(), l => { var r = PictureLooks.Ramp(l); for (var i = 1; i < 768; i++) if (i % 256 != 0) Assert.True(r[i] >= r[i - 1]); });
    }

    [Fact]
    public void Wifi_networks_and_what_Windows_saves()
    {
        var n = WifiRules.Merge([new("Home", 40, WifiLock.Password, null, false, 7), new("Home", 80, WifiLock.Password, "Home", true, 7), new("", 90, WifiLock.Open, null, false), new("Cafe", 95, WifiLock.Open, null, false, 1)]);
        Assert.Equal([new("Home", 80, WifiLock.Password, "Home", true, 7), new("Cafe", 95, WifiLock.Open, null, false, 1)], n);
        Assert.Equal([WifiLock.Open, WifiLock.Password, WifiLock.Password, WifiLock.Work, WifiLock.Open, WifiLock.Work], new[] { 1, 7, 9, 6, 10, 4 }.Select(k => WifiRules.LockOf(true, k)));
        Assert.True(WifiRules.Fits("12345678") && WifiRules.Fits(new('a', 64)) && !WifiRules.Fits("1234567") && !WifiRules.Fits(new('x', 64)) && !WifiRules.Fits("blåbærsyltetøy"));
        // Signs that mean something in XML have to come out the same.
        var x = System.Xml.Linq.XDocument.Parse(WifiRules.Profile(new("A & <B> æ", 50, WifiLock.Password, null, false, 9), "p&<\">'word"));
        string Get(string name) => x.Descendants().First(e => e.Name.LocalName == name).Value;
        Assert.Equal(["A & <B> æ", "p&<\">'word", "WPA3SAE", "AES", "passPhrase", "true"], new[] { "name", "keyMaterial", "authentication", "encryption", "keyType", "transitionMode" }.Select(Get));
        Assert.Equal("A & <B> æ", System.Text.Encoding.UTF8.GetString(Convert.FromHexString(Get("hex"))));
        Assert.DoesNotContain("sharedKey", WifiRules.Profile(new("Open", 50, WifiLock.Open, null, false, 1), null));
        // A small change of the signal must not draw the page again.
        Assert.Equal(new WifiValues(false, [new("A", 80, WifiLock.Open, null, false)]).Key(), new WifiValues(false, [new("A", 83, WifiLock.Open, null, false)]).Key());
    }

    [Fact]
    public void Pairing_startup_sizes_and_updates()
    {
        // Both numbers are known from Windows' own files.
        Assert.Equal(new Guid("cdb5efb3-5788-509d-9be1-71ccb8a3362a"), PairRules.TypeId("pinterface({9fc2b0bb-e446-44e2-aa61-9cab8f636af2};b1)"));
        Assert.Equal("AABBCCDDEEFF", PairRules.Address("Bluetooth#Bluetooth00:11:22:33:44:55-aa:bb:cc:dd:ee:ff"));
        Assert.Equal(["Pad"], PairRules.Shown([new("x-1", "Pad"), new("y-1", "Pad"), new("x-2", " "), new("x-3", "Bluetooth 11:22:33:44:55:66")]).Select(f => f.Name));
        Assert.True(PairRules.Wrong(0) is null && PairRules.Wrong(3) is null && PairRules.Wrong(19) is not null);

        Assert.True(StartupRules.IsOn(null) && StartupRules.IsOn(StartupRules.Note(true, DateTime.UtcNow)) && StartupRules.IsOn([6, 0]) && !StartupRules.IsOn(StartupRules.Note(false, DateTime.UtcNow)));
        Assert.Equal([12, 12], new[] { true, false }.Select(on => StartupRules.Note(on, DateTime.UtcNow).Length));
        Assert.Equal(["Microsoft Edge", "Steam", "Tool"], new[] { "MicrosoftEdgeAutoLaunch_2FF97580ECC08AB384B1E9FF2FE65839", "Steam", "Tool.lnk" }.Select(StartupRules.Name));
        Assert.Equal(["Xbox", "Some Tool"], new[] { "Microsoft.GamingApp_8wekyb3d8bbwe", "Maker.SomeTool_abc" }.Select(StartupRules.StoreName));

        // 150 % is recommended, and there is one step above it.
        var size = SizeRules.From(-2, 0, 1)!.Value;
        Assert.True(size.Scales.SequenceEqual([100, 125, 150, 175]) && size.Now == 150 && SizeRules.Step(-2, 1, 100) == -2 && SizeRules.Step(-2, 1, 175) == 1 && SizeRules.Step(-2, 1, 200) is null && SizeRules.Step(-2, 1, 111) is null);
        Assert.True(SizeRules.From(1, 0, 2) is null && SizeRules.From(-2, 0, 40) is null);

        Assert.Equal([true, true, false, false], new[] { 23, 6, 7, 19 }.Select(h => NightRules.IsOn(NightLight.Evening, new(2026, 1, 1, h, 0, 0))));
        Assert.True(NightRules.IsOn(NightLight.On, DateTime.Now) && !NightRules.IsOn(NightLight.Off, DateTime.Now));
        var (day, night) = (PictureLooks.Ramp(PictureLook.Standard), PictureLooks.Ramp(PictureLook.Standard, true));
        Assert.True(night[255] == day[255] && night[511] < day[511] && night[767] < night[511]);

        var u = UpdateRules.Read("update\tOne\r\nupdate\tTwo\r\nrestart\r\ndone\r\n");
        Assert.True(u.Titles.SequenceEqual(["One", "Two"]) && u.Restart && u.Wrong is null);
        Assert.True(UpdateRules.Read("").Wrong is not null && UpdateRules.Read("wrong\tNo\n").Wrong == "No");
    }

    [Fact]
    public void Every_note_says_what_you_lose() =>
        Assert.All(Services.Notes.Values, n => { Assert.NotEmpty(n.Note); if (n.Risk != Risk.High) Assert.NotEmpty(n.Impact); });

    [Fact]
    public void Controller_moves_to_the_nearest_control()
    {
        // 0 1
        // 2 (wide)
        // 3 4
        Box[] b = [new(0, 0, 50, 20), new(60, 0, 50, 20), new(0, 30, 110, 20), new(0, 60, 50, 20), new(60, 60, 50, 20)];
        Assert.Equal(1, Moves.Next(b, 0, Pad.Right));
        Assert.Equal(1, Moves.Next(b, 1, Pad.Right));
        Assert.Equal(2, Moves.Next(b, 1, Pad.Down));
        Assert.Equal(2, Moves.Next(b, 2, Pad.Left));
        Assert.Equal(2, Moves.Next(b, 4, Pad.Up));
        Assert.Equal(0, Moves.Next(b, 0, Pad.Up));
        Assert.Equal(0, Moves.Next(b, -1, Pad.Down));
        Assert.Equal(-1, Moves.Next([], 0, Pad.Down));
    }

    // Real answers from an Atlas 8 with BIOS 1.05
    private static byte[] Answer(string start) { var b = new byte[64]; Convert.FromHexString(start).CopyTo(b, 0); return b; }

    [Fact]
    public void Power_controller_answers_are_understood()
    {
        Assert.Equal(PowerMode.Balance, PowerAnswers.Mode(Answer("00E0010000")));
        Assert.Null(PowerAnswers.Mode(Answer("00E0010009")));
        var balance = Answer("00E00200FF00230028004100FFFF");
        Assert.Equal((35, 65), PowerAnswers.Limits(balance, PowerMode.Balance));
        Assert.Null(PowerAnswers.Limits(balance, PowerMode.Turbo));
        Assert.Equal(95, PowerAnswers.Charge(Answer("00E0030B0003015F5AFF")));
        Assert.Equal(100, PowerAnswers.Charge(Answer("00E0030B0003003232FF")));
        Assert.Equal(100, PowerAnswers.Charge(Answer("00E0030BFFFFFFFFFFFF")));
        Assert.Null(PowerAnswers.Charge(Answer("00E0030B01030105FFFF")));
        Assert.Equal(4015, PowerAnswers.Fan(Answer("00E008000002 04AF0F".Replace(" ", ""))));
        Assert.Null(PowerAnswers.Fan(Answer("00E00800000204FFFF")));
        Assert.Equal(75, PowerAnswers.Temperature(Answer("00E008000002014B00")));
        Assert.Null(PowerAnswers.Temperature(Answer("00E008000002010000")));
    }

    [Fact]
    public void Power_controller_is_only_asked_never_told()
    {
        PowerQuestion[] all = [PowerQuestion.Mode, PowerQuestion.Charge, PowerQuestion.CpuTemperature, PowerQuestion.LeftFan, PowerQuestion.RightFan, .. Enum.GetValues<PowerMode>().Select(PowerQuestion.Limits)];
        foreach (var q in all)
        {
            var m = q.Message(64);
            Assert.Equal((0, 0xA0), (m[0], m[1]));
            // 1 in this place would write
            Assert.Equal(2, m[4]);
        }
        Assert.Equal("00A0030B0203", Convert.ToHexString(PowerQuestion.Charge.Message(64), 0, 6));
        Assert.True(PowerQuestion.Mode.IsAnswer(Answer("00E0010000")));
        Assert.False(PowerQuestion.Mode.IsAnswer(Answer("00E0080000")));
    }

    [Fact]
    public void Only_known_commands_can_be_sent()
    {
        string Start(PowerCommand c) => Convert.ToHexString(c.Message(64), 0, 10);
        Assert.Equal("00A00100010000000000", Start(PowerCommand.Mode(PowerMode.Balance)));
        Assert.Equal("00A00100010100000000", Start(PowerCommand.Mode(PowerMode.Turbo)));
        Assert.Equal("00A00100010200000000", Start(PowerCommand.Mode(PowerMode.Quiet)));
        Assert.Throws<ArgumentOutOfRangeException>(() => PowerCommand.Mode(PowerMode.Custom));
        // As the Linux plugin sends it
        Assert.Equal("00A0030B010301504B00", Start(PowerCommand.Charge(80)));
        Assert.Equal("00A0030B010300643200", Start(PowerCommand.Charge(100)));
        foreach (var bad in new[] { 0, 59, 96, 99, 101, 255 }) Assert.Throws<ArgumentOutOfRangeException>(() => PowerCommand.Charge(bad));
        Assert.True(PowerCommand.IsKnownBios("V1.05"));
        Assert.False(PowerCommand.IsKnownBios("V1.06"));
    }

    [Fact]
    public void Own_watts_keep_the_fields_we_do_not_know()
    {
        var now = Answer("00E00200FF0319001E002D00FFFFFFFFFFFFFFFFFFFFFFFFFF");
        Assert.Equal("00A0020001030C001E000C00FFFFFFFFFFFFFFFFFFFFFFFFFF00", Convert.ToHexString(PowerCommand.Custom(now, 12, 12).Message(64), 0, 26));
        Assert.Equal("00A00100010300", Convert.ToHexString(PowerCommand.UseCustom.Message(64), 0, 7));
        foreach (var (a, b) in new[] { (7, 20), (41, 50), (20, 19), (20, 66) }) Assert.Throws<ArgumentOutOfRangeException>(() => PowerCommand.Custom(now, a, b));
        // The answer for another mode, or a failed one, is never sent back
        Assert.Throws<ArgumentException>(() => PowerCommand.Custom(Answer("00E00200FF0023002800410000"), 12, 12));
    }

    private sealed class FakeDevice : IPowerDevice
    {
        public PowerMode Mode = PowerMode.Balance;
        public (int, int) Own = (25, 45);
        public bool Charging { get; set; }
        public bool Docked { get; set; }
        public bool Broken;
        public int Changes;
        public PowerValues? Read() => Broken ? null : new(Mode, Mode == PowerMode.Custom ? Own.Item1 : 35, Mode == PowerMode.Custom ? Own.Item2 : 65, 95, 3000, 3000, 60);
        public (int Steady, int Short)? OwnLimits() => Broken ? null : Own;
        public string? SetLimits(int steady, int brief) { Changes++; if (Broken) return "broken"; (Own, Mode) = ((steady, brief), PowerMode.Custom); return null; }
        public string? SetMode(PowerMode mode) { Changes++; Mode = mode; return null; }
    }

    private sealed class GameFolder : IDisposable
    {
        public readonly string At = Directory.CreateTempSubdirectory("atlas-opti").FullName;
        public bool Open;
        public readonly OptiScaler Tool;
        public string Bin => Path.Combine(At, "steamapps/common/G/bin");
        public OptiGame Game => Tool.All().Single();
        public GameFolder(params string[] files)
        {
            Tool = new(() => [At], Path.Combine(At, "keep"), _ => Open);
            Put("steamapps/appmanifest_1.acf", "\"name\" \"A game\"\n\"installdir\" \"G\"");
            foreach (var f in files.Append("G.exe")) Put($"steamapps/common/G/bin/{f}", "game " + f);
            foreach (var v in new[] { "one", "two" })
            {
                Put($"{v}/OptiScaler.dll", "opti " + v); Put($"{v}/libxess.dll", "xess " + v); Put($"{v}/D3D12_Optiscaler/D3D12Core.dll", "core"); Put($"{v}/setup_windows.bat", "no"); Put($"{v}/Licenses/a.txt", "no");
                Put($"{v}/OptiScaler.ini", IniText);
            }
        }
        public void Put(string path, string text) { path = Path.Combine(At, path); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, text); }
        public string Read(string name) => File.ReadAllText(Path.Combine(Bin, name));
        public string Whole() => string.Join("\n", Directory.EnumerateFileSystemEntries(Path.Combine(At, "steamapps"), "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(f => f + "=" + (File.Exists(f) ? File.ReadAllText(f) : "")));
        public void Add(string package = "one", string version = "v0.9.5", string dll = "dxgi", OptiUpscaler u = OptiUpscaler.Xess) => Tool.Add(Game, "bin", dll, u, Path.Combine(At, package), version);
        public void Dispose() => Directory.Delete(At, true);
    }

    private const string IniText = "; Dxgi=no\r\n[FrameGen]\r\nEnabled=auto\r\nFGInput=auto\r\nFGOutput=auto\r\n[XeFG]\r\nInterpolationCount=auto\r\nOther = auto ; words\r\n[OptiFG]\r\nHUDFix=auto\r\n[Upscalers]\r\nDx11Upscaler=auto\r\nDx12Upscaler=auto\r\nVulkanUpscaler=auto\r\n[FSR]\r\nUpscalerIndex=auto\r\n[Sharpness]\r\nOverrideSharpness=auto\r\nSharpness=auto\r\n[UpscaleRatio]\r\nUpscaleRatioOverrideEnabled=auto\r\nUpscaleRatioOverrideValue=auto\r\n[Menu]\r\nShowFps=auto\r\nShortcutKey=auto\r\n[Spoofing]\r\nDxgi=auto\r\n";

    [Fact]
    public void OptiScaler_goes_in_and_out_without_a_trace()
    {
        using var g = new GameFolder("libxess.dll", "nvngx_dlss.dll");
        var before = g.Whole();
        g.Add();
        Assert.Equal(("opti one", "xess one", "game libxess.dll"), (g.Read("dxgi.dll"), g.Read("libxess.dll"), g.Read("libxess.dll.atlas-backup")));
        Assert.False(File.Exists(Path.Combine(g.Bin, "setup_windows.bat")) || Directory.Exists(Path.Combine(g.Bin, "Licenses")));
        var look = g.Tool.Look(g.Game);
        Assert.Equal(["DLSS", "XeSS"], look.Upscalers);
        Assert.Equal(new OptiSettings(-1, 0, false, 0, "upscaler", false), look.Settings);
        g.Tool.Save(g.Game, look.Settings! with { FrameGen = 4, Sharpness = 25 });
        Assert.Contains("InterpolationCount=3\r\nOther = auto ; words\r\n[OptiFG]\r\nHUDFix=true", g.Read("OptiScaler.ini"));
        Assert.StartsWith("; Dxgi=no\r\n", g.Read("OptiScaler.ini"));
        // Again, with another name: the settings stay, and the originals too.
        g.Add(dll: "winmm");
        Assert.True(!File.Exists(Path.Combine(g.Bin, "dxgi.dll")) && g.Tool.Look(g.Game).Settings is { FrameGen: 4, Sharpness: 25 });
        Assert.Equal("game libxess.dll", g.Read("libxess.dll.atlas-backup"));
        g.Tool.Remove(g.Game);
        Assert.Equal(before, g.Whole());
    }

    [Fact]
    public void OptiScaler_finds_the_folder_of_the_game()
    {
        // Unity: a small program next to a folder with its name, and larger tools further down
        using var g = new GameFolder("G_Data/Plugins/tool.exe", "G_Data/StreamingAssets/moon-minidump-stackwalk.exe");
        g.Put("steamapps/common/G/bin/G_Data/Plugins/tool.exe", new('x', 5000));
        Assert.Equal(["bin", "bin/G_Data/Plugins"], g.Tool.Look(g.Game).Folders);
    }

    [Fact]
    public void OptiScaler_leaves_the_files_of_a_game_update()
    {
        using var g = new GameFolder("libxess.dll", "nvngx_dlss.dll");
        g.Add();
        File.WriteAllText(Path.Combine(g.Bin, "libxess.dll"), "from an update");
        g.Tool.Remove(g.Game);
        Assert.Equal("from an update", g.Read("libxess.dll"));
        Assert.Equal(["G.exe", "libxess.dll", "nvngx_dlss.dll"], Directory.EnumerateFileSystemEntries(g.Bin).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("EasyAntiCheat_x64.dll", "Anti-cheat")]
    [InlineData("AntiCheatInstaller.exe", "Anti-cheat")]
    [InlineData("PathOfExileSteam.exe", "online game")]
    [InlineData("OptiScaler.ini", "not from Atlas Control")]
    [InlineData("dxgi.dll", "of its own")]
    public void OptiScaler_stays_out_of_some_games(string file, string why)
    {
        using var g = new GameFolder(file);
        var before = g.Whole();
        Assert.Contains(why, Assert.Throws<OptiProblem>(() => g.Add()).Message);
        Assert.Equal(before, g.Whole());
    }

    [Fact]
    public void OptiScaler_goes_out_again_when_adding_fails()
    {
        using var g = new GameFolder("libxess.dll", "nvngx_dlss.dll");
        g.Open = true;
        Assert.Contains("Close the game", Assert.Throws<OptiProblem>(() => g.Add()).Message);
        g.Open = false;
        // An old copy is in the way of the last file.
        g.Put("steamapps/common/G/bin/libxess.dll.atlas-backup", "old");
        var before = g.Whole();
        Assert.Contains("in the way", Assert.Throws<OptiProblem>(() => g.Add()).Message);
        Assert.Equal(before, g.Whole());
    }

    [Fact]
    public void OptiScaler_keeps_what_Linux_needs()
    {
        using var g = new GameFolder("nvngx_dlss.dll");
        g.Add();
        string Sha(string text) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
        g.Put("steamapps/common/G/bin/cabinet.dll", "wine"); g.Put("steamapps/common/G/bin/atlas-live/atlas-live.asi", "live");
        var note = System.Text.Json.Nodes.JsonNode.Parse(g.Read("atlas-optiscaler.json"))!.AsObject();
        note["live"] = "atlas-live";
        foreach (var (path, text) in new[] { ("cabinet.dll", "wine"), ("atlas-live/atlas-live.asi", "live") })
            note["files"]!.AsArray().Add(new System.Text.Json.Nodes.JsonObject { ["path"] = path, ["backup"] = false, ["sha256"] = Sha(text) });
        g.Put("steamapps/common/G/bin/atlas-optiscaler.json", note.ToJsonString());
        g.Add();
        Assert.Equal(("wine", "live"), (g.Read("cabinet.dll"), g.Read("atlas-live/atlas-live.asi")));
        Assert.True(g.Tool.Look(g.Game).Installed!.Linux);
        g.Tool.Remove(g.Game);
        Assert.Equal(["G.exe", "nvngx_dlss.dll"], Directory.EnumerateFileSystemEntries(g.Bin).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal));
        // A note that points somewhere else is refused, and nothing is removed.
        g.Add();
        note = System.Text.Json.Nodes.JsonNode.Parse(g.Read("atlas-optiscaler.json"))!.AsObject();
        note["files"]!.AsArray().Add(new System.Text.Json.Nodes.JsonObject { ["path"] = "../../../appmanifest_1.acf", ["backup"] = false, ["sha256"] = "" });
        g.Put("steamapps/common/G/bin/atlas-optiscaler.json", note.ToJsonString());
        var before = g.Whole();
        Assert.Contains("outside", Assert.Throws<OptiProblem>(() => g.Tool.Remove(g.Game)).Message);
        Assert.Equal(before, g.Whole());
    }

    [Fact]
    public void OptiScaler_settings_go_along_to_another_version()
    {
        var old = OptiIni.Set(OptiIni.Set(IniText, "XeFG", "InterpolationCount", "2"), "XeFG", "Other", "7");
        Assert.Equal(("2", "auto"), (OptiIni.Get(OptiIni.TakeAlong(IniText, old, false), "XeFG", "InterpolationCount"), OptiIni.Get(OptiIni.TakeAlong(IniText, old, false), "XeFG", "Other")));
        Assert.Equal("7", OptiIni.Get(OptiIni.TakeAlong(IniText, old, true), "XeFG", "Other"));
        var fsr = OptiIni.Upscaler(IniText, "9", true);
        Assert.Equal((OptiIni.NightlyFsr, "9"), (OptiIni.Get(fsr, "Upscalers", "Dx12Upscaler"), OptiIni.Get(fsr, OptiIni.NightlyFsr, "UpscalerIndex")));
        Assert.Equal("fsr31", OptiIni.Get(OptiIni.Upscaler(IniText, "9", false), "Upscalers", "Dx12Upscaler"));
        Assert.Contains("isn't known here yet", Assert.Throws<OptiProblem>(() => OptiIni.CheckNightly(IniText, [])).Message);
        // What was set up in its own menu isn't touched by another change.
        var own = OptiIni.Set(OptiIni.Set(IniText, "FrameGen", "Enabled", "true"), "FrameGen", "FGOutput", "fsrfg");
        var now = OptiIni.Settings(own, []);
        Assert.Equal(-1, now.FrameGen);
        Assert.Equal("fsrfg", OptiIni.Get(OptiIni.Change(own, now, now with { Fps = true }), "FrameGen", "FGOutput"));
    }

    [Fact]
    public void Newest_nightly_is_checked()
    {
        string One(string tag, string name, string sha = "sha256:") => $$"""{"tag_name":"{{tag}}","assets":[{"name":"{{name}}","digest":"{{sha}}{{new string('a', 64)}}","browser_download_url":"https://github.com/optiscaler/OptiScaler-nightly/releases/download/{{tag}}/{{name}}"}]}""";
        Assert.Equal("nightly-20261226", AtlasControl.Windows.OptiPackage.Newest($"[{One("nightly-20261225", "OptiScaler_v10.0.0-a.7z")},{One("nightly-20261226", "OptiScaler_v10.0.1-a.7z")},{One("test", "x")}]").Version);
        Assert.Throws<OptiProblem>(() => AtlasControl.Windows.OptiPackage.Newest($"[{One("nightly-20261226", "OptiScaler_v11.0.1-a.7z")}]"));
        Assert.Throws<OptiProblem>(() => AtlasControl.Windows.OptiPackage.Newest($"[{One("nightly-20261226", "OptiScaler_v10.0.1-a.7z", "md5:")}]"));
    }

    [Fact]
    public void Ambilight_finds_the_same_colours_as_on_Linux()
    {
        // In the middle of each part of the grid, as Linux does
        var all = Ambient.Colours((column, row) => { var (x, y) = (2 * column + 1, 2 * row + 1); return new((byte)((y * 11 + x) % 256), (byte)((x * x + y) % 256), (byte)((x * 7 + y * 3) % 256)); });
        double[] linux = [78.551, 77.122, 149.23, 127.594, 136.718, 14.718, 66.324, 77.475, 69.852, 74.959, 101.301, 126.455, 52.28, 123.199, 79.427, 82.814, 62.093, 165.724, 103.779, 53.519, 39.375, 66.653, 43.633, 125.664];
        for (var i = 0; i < 24; i++) Assert.Equal(linux[i], all[i], 0.01);
        // Red at the top left of the screen is only in the left ring.
        all = Ambient.Colours((column, row) => column < 8 && row < 10 ? new(255, 0, 0) : default);
        Assert.Equal([18], Enumerable.Range(0, 24).Where(i => all[i] > 0));
        Assert.True(all[18] > 254);
        var now = new double[24];
        for (var i = 0; i < 12; i++) Ambient.Follow(now, all);
        Assert.True(now[18] > 253 && !Ambient.Differs([10], [11]) && Ambient.Differs([10], [12]) && Ambient.Differs(null, [1]));
        // A screen that is built in on its side: its top left is at the bottom left of the picture.
        Assert.Equal((0.1, 0.8), (Ambient.Place(0.2, 0.1, 2).X, Math.Round(Ambient.Place(0.2, 0.1, 2).Y, 6)));
        // Choosing it changes no colour, only how many steps there are and the brightness.
        var before = MadeUpLights();
        var o = RingLights.Start(before)!.Value;
        var after = RingLights.Edit(before, new() { Effect = LightEffect.Screen, Brightness = 33 });
        Assert.Equal((1, 33), (after[o], after[o + 3]));
        Assert.Equal(before[(o + 4)..], after[(o + 4)..]);
    }

    [Fact]
    public void Power_mode_can_be_different_at_a_TV()
    {
        var (device, settings, now) = (new FakeDevice(), new PowerSettings(), DateTime.UtcNow);
        var keeper = new PowerKeeper(device, settings, () => { }, _ => { });
        void Later() { for (var i = 0; i < 4; i++) keeper.Check(now += TimeSpan.FromSeconds(3)); }
        // Without a mode of its own, a TV changes nothing.
        device.Docked = true; Later();
        Assert.Equal(PowerMode.Balance, device.Mode);
        device.Docked = false; Later();
        Assert.Null(keeper.Choose(PowerChoice.Quiet, 15, 15));
        settings.Docked = PowerChoice.Performance; Later();
        Assert.Equal((15, 15), device.Own);
        device.Docked = true; Later();
        Assert.True(device.Own == (25, 25) && settings.Active == PowerChoice.Performance);
        // Another choice at the TV is for the TV.
        Assert.Null(keeper.Choose(PowerChoice.Balanced, 15, 15)); Later();
        Assert.True(device.Own == (20, 20) && settings.Choice == PowerChoice.Quiet);
        device.Docked = false; Later();
        Assert.Equal((15, 15), device.Own);
        // PredatorSense chose something, so both let go.
        device.Mode = PowerMode.Balance; Later(); device.Docked = true; Later();
        Assert.True(device.Mode == PowerMode.Balance && settings.Active == PowerChoice.None);
    }

    [Fact]
    public void Power_keeper_keeps_the_mode_and_lets_go()
    {
        var (device, settings, saves, now) = (new FakeDevice(), new PowerSettings(), 0, new DateTime(2026, 1, 1));
        var keeper = new PowerKeeper(device, settings, () => saves++, _ => { });
        void Check(int seconds = 3) => keeper.Check(now = now.AddSeconds(seconds));

        Check();
        Assert.Equal(0, device.Changes);
        Assert.Null(keeper.Choose(PowerChoice.Turbo, 15, 15));
        Assert.Equal((PowerMode.Custom, (30, 30)), (device.Mode, device.Own));
        Assert.Equal((PowerMode.Balance, 25, 45), (settings.StockMode, settings.StockSteady, settings.StockShort));
        Check(); Check();
        Assert.Equal(1, device.Changes);
        // The charger gives Turbo more
        device.Charging = true;
        Check();
        Assert.Equal((40, 40), device.Own);
        // After sleep the device may have forgotten it
        device.Mode = PowerMode.Balance;
        Check(3600);
        Assert.Equal(PowerMode.Custom, device.Mode);
        // The device changes its mode by itself when the charger goes, also if Windows says so a moment later
        Assert.Null(keeper.Choose(PowerChoice.Balanced, 15, 15));
        Check();
        device.Mode = PowerMode.Quiet;
        Check();
        device.Charging = false;
        Check();
        Assert.Equal((PowerMode.Custom, (20, 20)), (device.Mode, device.Own));
        Check(20);
        // PredatorSense chooses: leave it
        var changes = device.Changes;
        device.Mode = PowerMode.Quiet;
        Check(); Check();
        Assert.Equal((PowerChoice.None, changes, PowerMode.Quiet), (settings.Choice, device.Changes, device.Mode));
        // After a restart of the app the saved mode comes back
        settings.Choice = PowerChoice.Quiet;
        new PowerKeeper(device, settings, () => { }, _ => { }).Check(now);
        Assert.Equal((15, 15), device.Own);
        Assert.Null(keeper.Release());
        Assert.Equal((PowerMode.Balance, (25, 45), PowerChoice.None), (device.Mode, device.Own, settings.Choice));
        Assert.Null(settings.StockMode);
    }

    [Fact]
    public void Power_keeper_uses_lowest_power_while_downloading()
    {
        var (device, settings, now) = (new FakeDevice(), new PowerSettings(), new DateTime(2026, 1, 1));
        var keeper = new PowerKeeper(device, settings, () => { }, _ => { });
        Assert.Null(keeper.Choose(PowerChoice.Quiet, 15, 15));
        Assert.Null(keeper.SetDownloading(true));
        Assert.Equal((PowerMode.Custom, (8, 8)), (device.Mode, device.Own));
        keeper.Check(now = now.AddSeconds(10));
        Assert.Equal((8, 8), device.Own);
        Assert.Null(keeper.Choose(PowerChoice.Balanced, 15, 15));
        Assert.Equal((8, 8), device.Own);
        Assert.Null(keeper.SetDownloading(false));
        Assert.Equal((20, 20), device.Own);
        Assert.Equal(PowerChoice.Balanced, settings.Choice);

        var stock = new PowerSettings();
        var other = new FakeDevice { Mode = PowerMode.Balance };
        var keeper2 = new PowerKeeper(other, stock, () => { }, _ => { });
        Assert.Null(keeper2.SetDownloading(true));
        Assert.Equal((8, 8), other.Own);
        Assert.Null(keeper2.SetDownloading(false));
        Assert.Equal(PowerMode.Balance, other.Mode);
        Assert.Equal(PowerChoice.None, stock.Choice);
    }

    [Fact]
    public void Power_keeper_gives_up_when_the_device_refuses()
    {
        var (device, settings) = (new FakeDevice { Broken = true }, new PowerSettings());
        var keeper = new PowerKeeper(device, settings, () => { }, _ => { });
        Assert.NotNull(keeper.Choose(PowerChoice.Quiet, 15, 15));
        Assert.Equal((0, PowerChoice.None), (device.Changes, settings.Choice));
        Assert.NotNull(keeper.Choose(PowerChoice.Custom, 5, 5));
    }

    [Theory]
    [InlineData(PowerChoice.UltraQuiet, 12, 12)]
    [InlineData(PowerChoice.Quiet, 15, 15)]
    [InlineData(PowerChoice.Balanced, 20, 20)]
    [InlineData(PowerChoice.Performance, 25, 25)]
    [InlineData(PowerChoice.Turbo, 30, 40)]
    public void The_modes_are_those_of_the_Linux_version(PowerChoice choice, int battery, int charging)
    {
        Assert.Equal((battery, battery), PowerPlan.Watts(choice, false, 8, 8));
        Assert.Equal((charging, charging), PowerPlan.Watts(choice, true, 8, 8));
    }

    [Fact]
    public void Fan_numbers()
    {
        Assert.Equal(0x3C0006ul, FanCommands.Behavior(FanCommands.Manual));
        Assert.Equal(0x140006ul, FanCommands.Behavior(FanCommands.Automatic));
        Assert.Equal((0x3202ul, 0x3203ul), (FanCommands.Speed(0, 50), FanCommands.Speed(1, 50)));
        // Read from a real Atlas 8
        Assert.Equal((1, 1), FanCommands.Behaviors(BitConverter.ToUInt64([0, 0x14, 0, 0, 0, 0, 0, 0])));
        Assert.False(FanCommands.Worked(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => FanCommands.Speed(0, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => FanCommands.Speed(2, 50));
    }

    [Fact]
    public void Fan_curve_is_never_too_low()
    {
        Assert.Equal(FanCurve.Least, FanCurve.Clean(new int[9]));
        Assert.Equal([60, 60, 60, 60, 60, 60, 60, 60, 80], FanCurve.Clean([60, 10, 10, 10, 10, 10, 10, 10, 10]));
        Assert.Equal(FanCurve.Default, FanCurve.Clean([1, 2]));
        // The older curve with four points is carried over, the same way as in Linux.
        Assert.Equal([35, 35, 35, 35, 35, 45, 58, 75, 100], FanCurve.Clean([35, 50, 75, 100]));
        foreach (var p in new[] { FanCurve.Quiet, FanCurve.Balance, FanCurve.Default, FanCurve.Least })
        {
            Assert.Equal(100, FanCurve.Speed(p, 95));
            for (var t = 5; t < 110; t++) Assert.True(FanCurve.Speed(p, t + 1) >= FanCurve.Speed(p, t));
        }
        // Automatic: quiet, except in Turbo. Without a power mode the device decides.
        Assert.Equal([FanCurve.Quiet, FanCurve.Quiet, FanCurve.Balance, null], new[] { PowerChoice.Quiet, PowerChoice.Custom, PowerChoice.Turbo, PowerChoice.None }.Select(m => FanCurve.Points(FanChoice.Automatic, [], m)));
        Assert.Equal(25, FanCurve.Speed([15, 15, 15, 15, 20, 30, 50, 80, 100], 55));
        // From another program: nonsense is refused, and too low is raised
        Assert.Null(FanTalk.Read([3, 200, 0, 0, 0, 0, 0, 0, 0, 0]));
        Assert.Null(FanTalk.Read([1, 50, 50, 50, 50, 50, 50, 50, 50, 90]));
        Assert.Null(FanTalk.Read([1, 35, 50, 75, 100]));
        var asked = FanTalk.Read(FanTalk.Request(FanCurve.Default, true))!.Value;
        Assert.Equal(FanCurve.Default, asked.Points);
        Assert.True(asked.Afresh);
        foreach (var x in new[] { true, false }) { var y = new FanStatus(true, FanProblem.None, 61, 70, x); Assert.Equal(y, FanTalk.Status(FanTalk.Answer(y))); }
        var s = new FanStatus(true, FanProblem.LeftStandsStill, 61, 70);
        Assert.Equal(s, FanTalk.Status(FanTalk.Answer(s)));
    }

    private sealed class FakeFans : IFanDevice
    {
        public (int, int) Now = (1, 1);
        public int? Degrees = 60;
        public (int?, int?) Speeds = (3000, 3000);
        public int Percent, Writes;
        public bool Deaf;
        public (int Left, int Right) Behaviors() => Now;
        public void SetBoth(int behavior) { Writes++; if (Deaf) throw new IOException("deaf"); Now = (behavior, behavior); }
        public void SetSpeed(int percent) { Writes++; Percent = percent; }
        public int? Temperature() => Degrees;
        public (int? Left, int? Right) Rpm() => Speeds;
    }

    private sealed class FanRun
    {
        public readonly FakeFans Fans = new();
        public readonly FanHold Hold;
        public bool Marked;
        public double Now;
        public int[] Points = [35, 35, 35, 35, 35, 45, 58, 75, 100];
        public FanRun() => Hold = new(Fans, m => Marked = m, _ => { });
        public void Go(int seconds, bool talking = true, bool afresh = false)
        {
            for (var i = 0; i < seconds; i++) { Now++; if (talking) Hold.Want(Points, afresh && i == 0, Now); Hold.Step(Now); }
        }
    }

    [Fact]
    public void Fans_follow_the_curve_and_go_back()
    {
        var r = new FanRun();
        r.Go(30);
        Assert.Equal(((3, 3), 45, true), (r.Fans.Now, r.Fans.Percent, r.Marked));
        r.Fans.Degrees = 80;
        r.Go(40);
        Assert.InRange(r.Fans.Percent, 73, 75);
        // Too hot: full speed at once
        r.Fans.Degrees = 96;
        r.Go(1);
        Assert.Equal(100, r.Fans.Percent);
        r.Hold.Stop();
        Assert.Equal(((1, 1), false, false), (r.Fans.Now, r.Marked, r.Hold.Holding));
        var writes = r.Fans.Writes;
        r.Hold.Stop();
        r.Go(20, false);
        Assert.Equal(writes, r.Fans.Writes);
    }

    [Fact]
    public void Fans_get_quiet_sooner_on_a_cool_device()
    {
        int Seconds(double cold) { var f = new FanSmooth(); for (var i = 0; i < 60; i++) f.Next(FanCurve.Default, 88, 1); var n = 0; while (f.Next(FanCurve.Default, cold, 1) > FanCurve.Speed(FanCurve.Default, cold) + 4) n++; return n; }
        // The same numbers as the Linux tool gives
        Assert.Equal((12, 30), (Seconds(45), Seconds(60)));
        var s = new FanSmooth();
        for (var i = 0; i < 60; i++) s.Next(FanCurve.Default, 88, 1);
        Assert.False(s.Slowing);
        s.Next(FanCurve.Default, 45, 1);
        Assert.True(s.Slowing);
    }

    [Fact]
    public void Fans_go_back_when_the_app_is_silent()
    {
        var r = new FanRun();
        r.Go(10);
        r.Go(5, false);
        Assert.Equal((3, 3), r.Fans.Now);
        r.Go(1, false);
        Assert.Equal((1, 1), r.Fans.Now);
        r.Go(2);
        Assert.Equal((3, 3), r.Fans.Now);
    }

    [Fact]
    public void Fans_go_back_without_a_temperature()
    {
        var r = new FanRun();
        r.Go(10);
        r.Fans.Degrees = null;
        r.Go(3);
        Assert.Equal(((1, 1), FanProblem.NoTemperature), (r.Fans.Now, r.Hold.Status.Problem));
        // Tries again later, and stops after three times
        r.Go(200);
        var writes = r.Fans.Writes;
        r.Fans.Degrees = 60;
        r.Go(100);
        Assert.Equal((writes, (1, 1)), (r.Fans.Writes, r.Fans.Now));
        r.Go(2, afresh: true);
        Assert.Equal(((3, 3), FanProblem.None), (r.Fans.Now, r.Hold.Status.Problem));
    }

    [Fact]
    public void Fans_leave_another_program_alone()
    {
        var r = new FanRun();
        // Left on manual by something that is gone: back to automatic first, and then ours
        r.Fans.Now = (3, 3);
        r.Go(1);
        Assert.Equal(((1, 1), false), (r.Fans.Now, r.Hold.Holding));
        r.Go(6);
        Assert.Equal(((3, 3), true, FanProblem.None), (r.Fans.Now, r.Hold.Holding, r.Hold.Status.Problem));
        // Another program that says manual again uses them, and keeps them.
        r = new();
        r.Fans.Now = (3, 3);
        r.Go(2);
        r.Fans.Now = (3, 3);
        var before = r.Fans.Writes;
        r.Go(100);
        Assert.Equal((before, FanProblem.OtherProgram), (r.Fans.Writes, r.Hold.Status.Problem));
        // Full speed is never a leftover
        r = new();
        r.Fans.Now = (2, 2);
        r.Go(100);
        Assert.Equal((0, FanProblem.OtherProgram), (r.Fans.Writes, r.Hold.Status.Problem));
        r = new();
        r.Go(10);
        r.Fans.Now = (2, 2);
        var writes = r.Fans.Writes;
        r.Go(50);
        Assert.Equal((writes, (2, 2), FanProblem.OtherProgram, false), (r.Fans.Writes, r.Fans.Now, r.Hold.Status.Problem, r.Marked));
        // Once automatic can be the device itself
        r = new();
        r.Go(10);
        r.Fans.Now = (1, 1);
        r.Go(1);
        Assert.Equal((3, 3), r.Fans.Now);
    }

    [Fact]
    public void Fans_that_stand_still()
    {
        var r = new FanRun();
        r.Fans.Speeds = (0, 3000);
        r.Go(30);
        Assert.Equal((FanProblem.LeftStandsStill, (3, 3)), (r.Hold.Status.Problem, r.Fans.Now));
        Assert.True(r.Fans.Percent >= 60);
        r.Fans.Speeds = (3000, 3000);
        r.Go(70);
        Assert.Equal(FanProblem.None, r.Hold.Status.Problem);
        r.Fans.Speeds = (0, 0);
        r.Go(200);
        Assert.Equal((FanProblem.BothStoodStill, (1, 1)), (r.Hold.Status.Problem, r.Fans.Now));
    }

    [Fact]
    public void Fans_are_given_back_until_it_works()
    {
        var r = new FanRun();
        r.Go(10);
        r.Fans.Deaf = true;
        r.Hold.Stop();
        Assert.True(r.Hold.Holding && r.Marked);
        r.Go(3, false);
        Assert.True(r.Hold.Holding);
        r.Fans.Deaf = false;
        r.Go(1, false);
        Assert.Equal((false, false, (1, 1)), (r.Hold.Holding, r.Marked, r.Fans.Now));
        // Left behind by a crash
        r.Fans.Now = (3, 3);
        r.Hold.Recover();
        Assert.Equal((1, 1), r.Fans.Now);
    }

    [Fact]
    public void Fans_begin_again_after_sleep()
    {
        var r = new FanRun();
        r.Go(10);
        r.Fans.Degrees = 30;
        r.Now += 3600;
        r.Go(1);
        Assert.Equal((3, 3), r.Fans.Now);
        Assert.Equal(35, r.Fans.Percent);
    }

    [Fact]
    public void Back_key_messages()
    {
        Assert.Equal("0F00003C26000000", Convert.ToHexString(BackKeyTalk.Question(), 0, 8));
        Assert.Equal("0F00003C24010100", Convert.ToHexString(BackKeyTalk.Choose(BackKeyMode.Shortcuts), 0, 8));
        Assert.Equal((64, 64), (BackKeyTalk.Question().Length, BackKeyTalk.Choose(BackKeyMode.Buttons).Length));
        Assert.Throws<ArgumentOutOfRangeException>(() => BackKeyTalk.Choose((BackKeyMode)3));
        Assert.Equal(((byte)1, BackKeyMode.Shortcuts), BackKeyTalk.Read(Convert.FromHexString("1000003C27010100")));
        Assert.Null(BackKeyTalk.Read(Convert.FromHexString("1000003C05010100")));
        Assert.Null(BackKeyTalk.Read(Convert.FromHexString("1000003C27010900")));
        Assert.True(BackKeyTalk.IsKnown([1, 0xFFA0, 64, 64, 0], 0x0105));
        Assert.False(BackKeyTalk.IsKnown([1, 0xFFA0, 64, 64, 0], 0x0200));
    }

    [Theory]
    [InlineData(2, false, true, "auto")]
    [InlineData(2, true, true, "delayed-auto")]
    [InlineData(3, false, false, "demand")]
    [InlineData(4, false, false, "disabled")]
    public void Notes_about_a_service_come_back_the_same(int start, bool delayed, bool running, string word)
    {
        var note = new AcerNote(start, delayed, running);
        Assert.Equal(note, AcerNote.Read(note.ToString()));
        Assert.Equal(word, note.StartWord);
    }

    [Fact]
    public void Damaged_notes_are_not_used()
    {
        foreach (var bad in new[] { null, "", "2", "9 0 1", "2 0 x", "0 0 1", "2 0 1 1" }) Assert.Null(AcerNote.Read(bad));
    }

    [Theory]
    [InlineData(@"E:\SteamLibrary\steamapps\common\Some Game\bin\x64\Game.exe", false, true)]
    [InlineData(@"C:\XboxGames\Some Game\Content\Game.exe", false, true)]
    [InlineData(@"C:\Games\Game.exe", true, true)]
    [InlineData(@"C:\Games\Game.exe", false, false)]
    [InlineData(@"C:\Windows\explorer.exe", true, false)]
    [InlineData(@"C:\Program Files (x86)\Steam\steamwebhelper.exe", true, false)]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\Chrome.exe", true, false)]
    [InlineData(@"D:\steamapps\common\x\chiaki.exe", true, false)]
    [InlineData(@"C:\Program Files\WindowsApps\Microsoft.WindowsTerminal_1.23\WindowsTerminal.exe", true, false)]
    public void Only_games_are_paused(string path, bool fills, bool game) => Assert.Equal(game, Games.IsGame(path, @"C:\Windows", () => fills));

    [Fact]
    public void Anti_cheat_is_looked_for_in_the_whole_game()
    {
        Assert.Equal(@"E:\S\steamapps\common\Some Game", Games.Folder(@"E:\S\steamapps\common\Some Game\bin\x64\Game.exe"));
        Assert.Equal(@"C:\Games", Games.Folder(@"C:\Games\Game.exe"));
        Assert.True(Games.IsGuard("EasyAntiCheat_EOS_Setup.exe") && Games.IsGuard("BEClient_x64.dll") && Games.IsGuard("start_protected_game.exe"));
        Assert.False(Games.IsGuard("steam_api64.dll") || Games.IsGuard("Game.exe"));
        Assert.True(Games.IsOnline(@"D:\steamapps\common\x\CS2.exe"));
    }

    private static byte[] MadeUpLights()
    {
        var s = Enumerable.Range(0, RingLights.Length).Select(i => (byte)(i * 7 + 3)).ToArray();
        s[0] = 2;
        (s[441], s[442], s[443], s[444]) = (3, 9, 5, 50);
        return s;
    }

    // The numbers come from the code of the Linux plugin, where the effects were tried on the device.
    [Theory]
    [InlineData(LightEffect.Solid, "01F5DB01E7CEDC26")]
    [InlineData(LightEffect.Breathing, "0385085B7960A994")]
    [InlineData(LightEffect.Flash, "1625520F6DD25B72")]
    [InlineData(LightEffect.Cycle, "7335A0D6449AEC1F")]
    [InlineData(LightEffect.Wave, "DFC9D913F7492516")]
    [InlineData(LightEffect.Rainbow, "E5789DE6E8F45337")]
    [InlineData(LightEffect.Two, "B610ADD884AD4AB4")]
    [InlineData(LightEffect.Chase, "C16191E2B0B225B9")]
    [InlineData(LightEffect.Heartbeat, "0F04C659E03E3B3B")]
    [InlineData(LightEffect.Fire, "BBDC635A4350D36D")]
    [InlineData(LightEffect.Off, "9AFF2F4B9DE27B7C")]
    public void Lights_are_the_same_as_on_Linux(LightEffect effect, string hash)
    {
        var before = MadeUpLights();
        var after = RingLights.Edit(before, new() { Effect = effect, EachRing = true, Left = "#12a4ff", Right = "#c03050", Second = "#ff00aa", Speed = 13, Brightness = 70 });
        Assert.Equal(hash, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(after))[..16]);
        // The writes lead to the same, and stay inside the lights.
        var copy = (byte[])before.Clone();
        foreach (var m in RingLights.Changes(before, after))
        {
            Assert.Equal((64, 0x0F, 0x3C, 0x21, 1), (m.Length, m[0], m[3], m[4], m[5]));
            m.AsSpan(9, m[8]).CopyTo(copy.AsSpan((m[6] << 8 | m[7]) - RingLights.Offset));
        }
        Assert.Equal(after, copy);
        Assert.Empty(RingLights.Changes(after, after));
    }

    [Fact]
    public void Lights_messages()
    {
        Assert.Equal("0F00003C0400024A37", Convert.ToHexString(RingLights.Ask(0, 55), 0, 9));
        Assert.Throws<ArgumentOutOfRangeException>(() => RingLights.Ask(850, 55));
        Assert.Throws<ArgumentOutOfRangeException>(() => RingLights.Write(-1, [1]));
        var r = new byte[64];
        Convert.FromHexString("1000003C0501024A02AABB").CopyTo(r, 0);
        Assert.Equal([0xAA, 0xBB], RingLights.Answer(r, 0, 2)!);
        Assert.Null(RingLights.Answer(r, 1, 2));
        var odd = MadeUpLights();
        odd[442] = 8;
        Assert.Throws<InvalidDataException>(() => RingLights.Edit(odd, new()));
        var s = new LightSettings { Logo = "#0000ff", LogoBrightness = 50, Speed = 10 };
        Assert.Equal("A4800232050000" + "00FF0100", Convert.ToHexString(LogoLight.Set(s, 0)));
        s.Effect = LightEffect.Rainbow;
        Assert.Equal(2, LogoLight.Set(s, 0x0B)[2]);
        Assert.Equal((5, 1), (LogoLight.Set(s, 0x10)[2], LogoLight.Set(s, 0x10)[5]));
        s.Effect = LightEffect.Off;
        Assert.Equal((1, 0), (LogoLight.Set(s, 0)[2], LogoLight.Set(s, 0)[3]));
        Assert.True(LogoLight.IsListed(Convert.FromHexString("A101800000000000000000")));
        Assert.Equal(0x3Bu, LogoLight.Modes(Convert.FromHexString("A3800105013B0000000000")));
    }

    [Fact]
    public void Damaged_light_settings_are_repaired()
    {
        var s = LightSettings.Clean(new() { Left = "red", Second = null!, Effect = (LightEffect)99, Brightness = 900, Speed = -3 });
        Assert.Equal(("#00aaff", "#00aaff", "#ff00aa", LightEffect.Solid, 100, 0), (s.Left, s.Right, s.Second, s.Effect, s.Brightness, s.Speed));
        foreach (var c in new[] { "#ff0000", "#00ff00", "#0000ff", "#ff00aa", "#ffffff" }) { var (h, v) = Rgb.Read(c)!.Value.Place(); Assert.Equal(c, Rgb.Of(h, v).ToString()); }
    }

    // Read from an Atlas 8, except the parts that aren't used here
    private static byte[] RealPlan()
    {
        var p = new byte[PadPlan.Length];
        Convert.FromHexString("0101").CopyTo(p, 34);
        for (var i = 0; i < 12; i++) Convert.FromHexString($"010400{i + 1:X2}00000000").CopyTo(p, 58 + i * 8);
        foreach (var at in new[] { 186, 355 }) Convert.FromHexString("010400FF00000000").CopyTo(p, at);
        Convert.FromHexString("0106000064130000000000000000000106000064140000000000000000000101050000000000000164000000000001010500000000000001640000000000").CopyTo(p, 524);
        return p;
    }

    [Fact]
    public void The_plan_of_the_controller_is_understood()
    {
        var p = RealPlan();
        Assert.True(PadPlan.IsKnown(p));
        foreach (var f in Enum.GetValues<PadField>().Where(f => f <= PadField.Y)) Assert.Equal(PadPlan.Name(f), PadPlan.NameOf(PadPlan.Get(p, f)));
        Assert.Equal(["Nothing", "Nothing"], new[] { PadField.M1, PadField.M2 }.Select(f => PadPlan.NameOf(PadPlan.Get(p, f))));
        Assert.Equal([1, 1, 5, 100, 5, 100, 0, 100, 0, 100], Enum.GetValues<PadField>().Where(f => f > PadField.M2).Select(f => PadPlan.Get(p, f)));
        p[58] = 9;
        p[186] = 9;
        p[554] = 9;
        Assert.False(PadPlan.IsKnown(p));
        Assert.Throws<InvalidDataException>(() => PadPlan.Edit(p, []));
    }

    [Fact]
    public void Unusual_controller_values_are_still_understood()
    {
        var p = RealPlan();
        p[34] = 255;
        p[58 + 1] = 20;
        p[554 + 1] = 7;
        p[524 + 30] = 9;
        Assert.Null(PadPlan.Problem(p));
        Assert.True(PadPlan.IsKnown(p));
        Assert.Equal(100, PadPlan.Get(p, PadField.VibrationLeft));
        var after = PadPlan.Edit(p, new Dictionary<PadField, int> { [PadField.LeftStickDead] = 12 });
        Assert.Equal(12, PadPlan.Get(after, PadField.LeftStickDead));
        Assert.Contains("sections are not where expected", PadPlan.Problem(new byte[PadPlan.Length]));
        Assert.Contains("instead of", PadPlan.Problem(new byte[10]));
    }

    [Fact]
    public void Only_the_chosen_parts_of_the_plan_change()
    {
        var before = RealPlan();
        var after = PadPlan.Edit(before, new Dictionary<PadField, int> { [PadField.A] = 10, [PadField.M1] = 9, [PadField.LeftStickDead] = 12, [PadField.VibrationLeft] = 50 });
        Assert.Equal([34, 58 + 64 + 3, 189, 556], Enumerable.Range(0, before.Length).Where(i => before[i] != after[i]));
        var writes = PadPlan.Changes(before, after).ToList();
        Assert.Equal(["0F00003C2101002202" + "3201", "0F00003C2101007A08" + "0104000A00000000", "0F00003C210100BA09" + "010400090000000000", "0F00003C2101022A10" + "01010C00000000000001640000000000"], writes.Select(w => Convert.ToHexString(w, 0, 9 + w[8])));
        Assert.All(writes, w => Assert.Equal(64, w.Length));
        Assert.Empty(PadPlan.Changes(before, PadPlan.Back(after, before, Enum.GetValues<PadField>())));
        Assert.Equal(9, PadPlan.Get(PadPlan.Back(after, before, [PadField.A]), PadField.M1));
    }

    [Fact]
    public void Mappings_replace_a_macro_and_clear_old_mapping_flags()
    {
        var p = RealPlan();
        // A leftover M1 macro, plus factory turbo speed and the macro flag set.
        Convert.FromHexString("02040C110000000001000000000000000000000000000000").CopyTo(p, 186);
        var after = PadPlan.Edit(p, new Dictionary<PadField, int> { [PadField.M1] = 10 });
        Assert.Equal("0104000A0000000000", Convert.ToHexString(after, 186, 9));
        Assert.Equal(10, PadPlan.Get(after, PadField.M1));
        var back = PadPlan.Back(after, p, [PadField.M1]);
        Assert.Equal(Convert.ToHexString(p, 186, 9), Convert.ToHexString(back, 186, 9));
        Assert.Equal(PadPlan.Length, p.Length);
        Assert.Contains(PadPlan.Changes(p, after), w => w[4] == 0x21 && ((w[6] << 8) | w[7]) == 186 && w[8] == 9);
    }

    [Fact]
    public void Odd_controller_settings_are_refused()
    {
        foreach (var (f, v) in new[] { (PadField.A, 0), (PadField.A, 17), (PadField.LeftStickDead, 41), (PadField.LeftStickFull, 20), (PadField.VibrationLeft, 0), (PadField.VibrationLeft, 101), ((PadField)99, 1) })
        {
            Assert.False(PadPlan.Allowed(f, v), $"{f} {v}");
            Assert.Empty(PadPlan.Clean(new() { [f] = v }));
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => PadPlan.Edit(RealPlan(), new Dictionary<PadField, int> { [PadField.B] = 199 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => PadPlan.Ask(560, 55));
        Assert.Empty(PadPlan.Clean(null));
        var json = System.Text.Json.JsonSerializer.Serialize(new PowerSettings { Pad = new() { [PadField.A] = 10 } });
        Assert.Equal(10, System.Text.Json.JsonSerializer.Deserialize<PowerSettings>(json)!.Pad[PadField.A]);
    }

    [Fact]
    public void Frames_are_counted_for_each_program()
    {
        const long second = 10_000_000;
        var log = new FrameLog();
        // 60 a second, and the kernel hears each of them too
        for (var i = 0; i < 300; i++) { log.Add(7, FrameSource.Dxgi, i * second / 60); log.Add(7, FrameSource.Kernel, i * second / 60 + 90); log.Add(8, FrameSource.Kernel, i * second / 30); }
        var v = log.Of(7, 5 * second, second)!;
        Assert.Equal(60, v.Fps, 0.01);
        Assert.Equal(60, v.Low, 0.01);
        Assert.Equal(1000 / 60.0, v.Milliseconds, 0.001);
        Assert.All(v.At.Zip(v.At.Skip(1)), x => Assert.Equal(second / 60.0, x.Second - x.First, 1.0));
        Assert.Equal(30, log.Of(8, 10 * second, second)!.Fps, 0.01);
        Assert.Null(log.Of(9, 5 * second, second));
        // Nothing new for two seconds, such as a paused game
        Assert.Null(log.Of(7, 8 * second, second));
    }

    [Fact]
    public void One_slow_frame_shows_as_low()
    {
        const long ms = 10_000;
        var log = new FrameLog();
        long t = 0;
        for (var i = 0; i < 100; i++) log.Add(1, FrameSource.Dxgi, t += i == 50 ? 50 * ms : 10 * ms);
        // Two that came in the wrong order
        log.Add(1, FrameSource.Dxgi, t + 20 * ms);
        log.Add(1, FrameSource.Dxgi, t + 10 * ms);
        var v = log.Of(1, t + 20 * ms, 1000 * ms)!;
        Assert.Equal(20, v.Low, 0.01);
        Assert.All(v.At.Zip(v.At.Skip(1)), x => Assert.True((x.Second - x.First) / ms is 10 or 50));
        // Many programs over time don't fill the memory, and slow programs work too.
        for (uint i = 100; i < 1000; i++) log.Add(i, FrameSource.Dxgi, t + i);
        log.Add(1, FrameSource.Dxgi, t + 1000 * ms);
        log.Add(1, FrameSource.Dxgi, t + 2900 * ms);
        Assert.Equal(1000 / 1900.0, log.Of(1, t + 2900 * ms, 1000 * ms)!.Fps, 0.01);
    }

    [Fact]
    public void Unknown_overlay_values_are_shown_as_a_dash()
    {
        Assert.Equal("–", OverlayText.Line(new(), 1).Single().Cells.Single());
        Assert.DoesNotContain(OverlayText.Line(new(), 2), r => r.Name == "BAT");
        Assert.Equal(["82 %", "", "14 W", "2,050 MHz"], OverlayText.Box(new() { GpuPercent = 82, GpuWatts = 14, GpuMHz = 2050 }, 3)[0].Cells);
        Assert.Equal(["76 %", "+24 W"], OverlayText.Line(new() { BatteryPercent = 76, BatteryWatts = 24, Charging = true }, 2).Single(r => r.Name == "BAT").Cells);
        var s = OverlaySettings.Clean(new() { Level = 9, Last = 0, Size = 5000, Background = -1, Place = (OverlayPlace)8, Smooth = 1000 });
        Assert.Equal((30, 30, 20), (s.Smooth, new OverlaySettings().Smooth, OverlaySettings.Clean(new() { Smooth = 20 }).Smooth));
        Assert.Equal((4, 1, 150, 0, OverlayPlace.TopLeft), (s.Level, s.Last, s.Size, s.Background, s.Place));
    }

    [Fact]
    public void Graphics_only_allows_what_the_driver_offers()
    {
        var all = Enum.GetValues<GraphicsField>().ToDictionary(f => f, GraphicsRules.Usual);
        var v = new GraphicsValues(all, new() { [GraphicsField.FrameLimit] = 40 }, new() { [GraphicsField.FrameLimit] = (DrawsWith)3 }, "Game", DrawsWith.DirectX12, 0x2D, 5);
        Assert.Equal((40, 1), (v.Now(GraphicsField.FrameLimit), v.Now(GraphicsField.FrameSync)));
        Assert.True(GraphicsRules.Misses(GraphicsField.FrameLimit, v) && !GraphicsRules.Misses(GraphicsField.LowLatency, v) && !GraphicsRules.Misses(GraphicsField.FrameLimit, v with { GameDraws = 0 }));
        foreach (var (f, good, bad) in new (GraphicsField, int[], int[])[]
        {
            (GraphicsField.FrameLimit, GraphicsRules.Limits, [-1, 10, 29, 301]), (GraphicsField.LowLatency, [0, 1, 2], [-1, 3]), (GraphicsField.FrameSync, [1, 4, 8, 32], [0, 2, 5, 16, 64]),
            (GraphicsField.FrameGeneration, [0, 3], [-1, 4]), (GraphicsField.Endurance, [0, 3, 9], [-1, 4]), (GraphicsField.Sharpness, [0, 5], [-1, 6])
        })
        {
            Assert.All(good, x => Assert.True(GraphicsRules.Allowed(f, x, v), $"{f} {x}"));
            Assert.All(bad, x => Assert.False(GraphicsRules.Allowed(f, x, v), $"{f} {x}"));
        }
        all.Remove(GraphicsField.LowLatency);
        Assert.False(GraphicsRules.Allowed(GraphicsField.LowLatency, 1, v));
        Assert.Equal(["", "DirectX 11", "DirectX 11 and 12", "DirectX 9, 11, 12 and Vulkan"], new[] { 0, 2, 6, 15 }.Select(x => GraphicsRules.Names((DrawsWith)x)));
        Assert.Equal((DrawsWith.DirectX12, DrawsWith.DirectX11, DrawsWith.Vulkan, DrawsWith.Unknown),
            (GraphicsRules.Draws(["d3d11.dll", "D3D12Core.dll"]), GraphicsRules.Draws(["D3D11.dll", "vulkan-1.dll"]), GraphicsRules.Draws(["vulkan-1.dll"]), GraphicsRules.Draws(["user32.dll"])));
    }
}
