using System.Buffers.Binary;
using System.Diagnostics;
using AtlasControl;
using AtlasControl.Core;
using AtlasControl.Windows;

public class WatchdogTests
{
    [Fact]
    public void RecoveryWaitsForGraceThenMissingHeartbeat()
    {
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var grace = TimeSpan.FromSeconds(15);
        var stale = TimeSpan.FromSeconds(10);
        Assert.False(Watchdog.Stale(start.AddSeconds(10), start, start, grace, stale));
        Assert.False(Watchdog.Stale(start.AddSeconds(16), start.AddSeconds(14), start, grace, stale));
        Assert.True(Watchdog.Stale(start.AddSeconds(16), start.AddSeconds(2), start, grace, stale));
    }

    [Fact]
    public void RecoveryDoesNotTreatSystemSleepAsAHang()
    {
        var before = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        Assert.False(Watchdog.SystemResumed(before, before.AddMilliseconds(600)));
        Assert.False(Watchdog.SystemResumed(before, before.AddSeconds(2)));
        Assert.True(Watchdog.SystemResumed(before, before.AddSeconds(5)));
    }

}
