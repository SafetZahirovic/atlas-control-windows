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
        Assert.Equal(Shortcut.None, s.Back(Pad.M1));
        Assert.Equal(Shortcut.DesktopMode, s.Back(Pad.M1 | Pad.M2));
        Assert.Equal(Shortcut.None, s.Back(Pad.M1 | Pad.M2));
        Assert.Equal(Shortcut.None, s.Back(Pad.M1 | Pad.RB));
        Assert.Equal(Shortcut.None, s.Back(Pad.None));
        Assert.Equal(Shortcut.Keyboard, s.Back(Pad.M1 | Pad.RB));
        s.Back(Pad.None);
        Assert.Equal(Shortcut.NextOverlay, s.Back(Pad.M1 | Pad.LB));
        s.Back(Pad.None);
        Assert.Equal(Shortcut.None, s.Back(Pad.M2 | Pad.X));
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
}
