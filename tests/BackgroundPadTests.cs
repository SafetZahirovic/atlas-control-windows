using AtlasControl.Core;
using AtlasControl.Windows;

public class BackgroundPadTests
{
    private static PadState Read(string hex) => BackgroundPad.Decode(Convert.FromHexString(hex))!.Value;

    [Fact]
    public void AcerReportsMoveAndStopThePointer()
    {
        var desktop = new DesktopMode();
        var neutral = Read("000080FF7F0080FF7F008000000000");
        desktop.Update(neutral, .01f);
        var left = desktop.Update(Read("000080FF7F0001FF79008000000000"), .03f);
        Assert.True(left.X < 0 && left.Y < 0);
        var rest = desktop.Update(neutral, .01f);
        Assert.Equal((0, 0, 0), (rest.X, rest.Y, rest.Wheel));
        var click = desktop.Update(Read("000080FF7F0080FF7F800000000000"), .01f);
        Assert.Contains(new KeyChange(DesktopKey.LeftClick, true), click.Keys);
        Assert.Contains(new KeyChange(DesktopKey.LeftClick, false), desktop.Update(neutral, .01f).Keys);
    }

    [Fact]
    public void AcerReportsMapButtonsAndScroll()
    {
        Assert.Equal(Pad.A, Read("000080FF7F0080FF7F008001000000").Buttons);
        Assert.Equal(Pad.Up, Read("000080FF7F0080FF7F008000040000").Buttons);
        Assert.True(Read("0000FBFF630080FF7F008000000000").LeftY > .15f);
        Assert.Null(BackgroundPad.Decode(new byte[14]));
    }
}
