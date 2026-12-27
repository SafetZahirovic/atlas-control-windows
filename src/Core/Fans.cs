namespace AtlasControl.Core;

/// <remarks>The same four choices as in Linux, in the order they are saved.</remarks>
public enum FanChoice { Automatic, Quiet, Balance, Own }

/// <summary>The same fan curve as Atlas Control for Linux: percent of full speed for every 10 degrees.</summary>
public static class FanCurve
{
    public static readonly int[] Temperatures = [10, 20, 30, 40, 50, 60, 70, 80, 90];
    /// <summary>At 10 percent one fan kept speeding up and down, so the lowest is 15.</summary>
    public static readonly int[] Least = [15, 15, 15, 15, 15, 15, 25, 30, 80];
    public static readonly int[] Default = [30, 30, 30, 30, 35, 45, 60, 75, 100];
    /// <summary>Until 27 December 2026 there were only four.</summary>
    private static readonly int[] Old = [50, 65, 80, 90];
    /// <summary>From here on the fans run at full speed, whatever was chosen.</summary>
    public const int Full = 95;
    public const int Hot = 90, Cool = 55;

    /// <summary>The device's own Quiet and Balance, as curves, because its Custom mode, which our watts need, has fans of its own.</summary>
    /// <remarks>Measured on the Atlas: under load Quiet stays at 3550 RPM (63 percent), also at 83 degrees, and Balance at 4450 (79 percent). Cool, both stop; the least here is 15 percent.</remarks>
    public static readonly int[] Quiet = [15, 15, 15, 15, 30, 50, 63, 64, 80];
    public static readonly int[] Balance = [15, 15, 15, 20, 40, 65, 79, 80, 90];

    /// <param name="mode">The power mode that counts now. Without one, automatic leaves the fans to the device.</param>
    public static int[]? Points(FanChoice choice, int[] own, PowerChoice mode) => choice switch
    {
        FanChoice.Quiet => Quiet,
        FanChoice.Balance => Balance,
        FanChoice.Own => Clean(own),
        _ => mode switch { PowerChoice.None => null, PowerChoice.Turbo => Balance, _ => Quiet }
    };

    /// <summary>Never below the least, and never falling.</summary>
    public static int[] Clean(int[]? points)
    {
        if (points?.Length == Old.Length) points = [.. Temperatures.Select(t => (int)Math.Round(Speed(points, t, Old)))];
        if (points?.Length != Temperatures.Length) return [.. Default];
        var before = 0;
        return [.. points.Select((p, i) => before = Math.Min(100, Math.Max(Math.Max(p, Least[i]), before)))];
    }

    public static double Speed(int[] points, double degrees) => Speed(points, degrees, Temperatures);

    private static double Speed(int[] points, double degrees, int[] temperatures)
    {
        if (degrees <= temperatures[0]) return points[0];
        for (var i = 1; i <= points.Length; i++)
        {
            var (t0, p0) = (temperatures[i - 1], points[i - 1]);
            var (t1, p1) = i < points.Length ? (temperatures[i], points[i]) : (Full, 100);
            if (degrees <= t1) return p0 + (p1 - p0) * (degrees - t0) / (t1 - t0);
        }
        return 100;
    }
}

/// <summary>Follows heat within seconds, hardly notices short peaks, and slows down gently.</summary>
/// <remarks>From 90 degrees it stops being gentle after three readings in a row, and from 95 at once. Once the processor stays at 55 or below, it slows down sooner: loud fans on a cool device only annoy.</remarks>
public sealed class FanSmooth
{
    private double? _degrees, _percent;
    private int _hot, _cool;
    private bool _brief;

    /// <summary>If the fans are faster than the temperature asks for, because they slow down gently.</summary>
    public bool Slowing { get; private set; }

    public int Next(int[] points, double now, double seconds)
    {
        seconds = Math.Clamp(seconds, 0, 5);
        _hot = now >= FanCurve.Hot ? _hot + 1 : 0;
        _cool = now <= FanCurve.Cool ? _cool + 1 : 0;
        var (lasting, cooled) = (_hot >= 3, _cool >= 3);
        if (_degrees is not { } d) _degrees = now;
        else if (lasting) _degrees = Math.Max(d, now);
        else _degrees = d + (now - d) * Math.Min(1, seconds / (now > d ? 4 : cooled ? 6 : 12));
        double wanted = FanCurve.Speed(points, _degrees.Value), direct = FanCurve.Speed(points, now);
        if ((lasting || now >= FanCurve.Full) && direct >= (_percent ?? 0))
        {
            _brief = !lasting && (_brief || _percent != 100);
            _percent = direct;
        }
        else if (_percent is not { } p) _percent = wanted;
        else if (wanted > p + 1) _percent = Math.Min(wanted, p + 10 * seconds);
        // After one short peak there is no heat to carry away, so it need not be loud for long.
        else if (wanted < p - 3) _percent = Math.Max(wanted, p - (_brief ? 10 : cooled ? 5 : 2) * seconds);
        else _brief = false;
        if (lasting) _brief = false;
        Slowing = _percent > direct + 5;
        return (int)Math.Round(_percent!.Value);
    }
}

/// <summary>The numbers for Acer's fan functions (WMI class AcerGamingFunction). The two fans of the Atlas are its "system" fans, 1 and 2.</summary>
public static class FanCommands
{
    public const uint SetBehavior = 14, GetBehavior = 15, SetSpeed = 16, BothFans = 6;
    public const int Automatic = 1, Full = 2, Manual = 3;
    /// <summary>Below this the fans stop and start again.</summary>
    public const int LowestPercent = 15;

    public static ulong Behavior(int behavior) => behavior is Automatic or Manual ? (ulong)behavior << 18 | (ulong)behavior << 20 | BothFans : throw new ArgumentOutOfRangeException(nameof(behavior));

    public static ulong Speed(int fan, int percent) => fan is 0 or 1 && percent is >= LowestPercent and <= 100 ? (ulong)percent << 8 | (uint)(fan + 2) : throw new ArgumentOutOfRangeException(nameof(percent));

    /// <summary>The low byte is the status, and 0 is good.</summary>
    public static bool Worked(ulong answer) => (answer & 0xFF) == 0;

    public static (int Left, int Right) Behaviors(ulong answer) => ((int)(answer >> 10) & 3, (int)(answer >> 12) & 3);
}

public enum FanProblem : byte { None, NotThisDevice, OtherProgram, NoTemperature, BothStoodStill, LeftStandsStill, RightStandsStill, Failed }

public readonly record struct FanStatus(bool Holding, FanProblem Problem, int Degrees, int Percent, bool Slowing = false);

/// <summary>What the app and the fan service say to each other, once a second.</summary>
public static class FanTalk
{
    public const string Pipe = "AtlasControl.Fans", Service = "AtlasControlFans";
    public const int RequestLength = 10, AnswerLength = 4;

    /// <remarks>1 and 2 were the older questions, with four points. An older service refuses these, and gives the fans back.</remarks>
    /// <param name="afresh">The user just chose it, so earlier trouble is forgotten.</param>
    public static byte[] Request(int[] points, bool afresh) => [(byte)(afresh ? 4 : 3), .. points.Select(p => (byte)p)];

    /// <summary>Null when it makes no sense. Whatever is asked, the speeds never go below the least.</summary>
    public static (int[] Points, bool Afresh)? Read(byte[] request) =>
        request.Length == RequestLength && request[0] is 3 or 4 && request[1..].All(p => p <= 100) ? (FanCurve.Clean([.. request[1..].Select(p => (int)p)]), request[0] == 4) : null;

    public static byte[] Answer(FanStatus s) => [(byte)((s.Holding ? 1 : 0) | (s.Slowing ? 2 : 0)), (byte)s.Problem, (byte)Math.Clamp(s.Degrees, 0, 255), (byte)Math.Clamp(s.Percent, 0, 100)];

    public static FanStatus Status(byte[] answer) => new((answer[0] & 1) != 0, (FanProblem)answer[1], answer[2], answer[3], (answer[0] & 2) != 0);
}

/// <summary>The fans, as far as the rules below need them. Everything throws when it did not work.</summary>
public interface IFanDevice
{
    (int Left, int Right) Behaviors();
    void SetBoth(int behavior);
    void SetSpeed(int percent);
    int? Temperature();
    (int? Left, int? Right) Rpm();
}

/// <summary>Holds both fans at the speed of the curve, and gives them back to the device whenever something is not right.</summary>
/// <remarks>The firmware does not step in when it gets hot, and forgets the speed unless manual is chosen again about every second.</remarks>
/// <param name="mark">Notes that the fans are held, so a new start after a crash can give them back.</param>
public sealed class FanHold(IFanDevice device, Action<bool> mark, Action<string> log)
{
    public const double Silence = 5, Retry = 30, Settled = 60;
    /// <summary>How long the fans have to stay automatic after they were left on manual. A program that really uses them says it again within a second or two.</summary>
    private const double Left = 4;
    private const int Tries = 3, StuckRpm = 400, Turning = 12, RpmEach = 56;
    private static readonly int[] Alone = [50, 50, 50, 50, 50, 70, 85, 100, 100];

    private int[]? _points;
    private double _fed, _last, _began, _sentAt, _look, _retryAt, _freed = double.NegativeInfinity;
    private bool _holding, _gaveUp, _owed;
    private int _fast, _failed, _blind, _taken, _sent, _degrees, _well;
    private int[] _slow = [0, 0];
    private int? _still;
    private FanSmooth _smooth = new();
    private FanProblem _problem;

    public FanStatus Status => new(_holding, _problem, _holding ? _degrees : 0, _holding ? _sent : 0, _holding && _smooth.Slowing);
    public bool Holding => _holding || _owed;

    public void Want(int[] points, bool afresh, double now)
    {
        (_points, _fed) = (points, now);
        if (afresh) (_freed, _gaveUp, _failed, _retryAt, _problem) = (double.NegativeInfinity, false, 0, 0, _still is { } s ? StillProblem(s) : FanProblem.None);
    }

    /// <summary>Gives the fans back now.</summary>
    public void Stop() { _points = null; Leave(); }

    /// <summary>After a crash of this program.</summary>
    public void Recover() { _owed = true; Leave(); }

    /// <summary>To call every second.</summary>
    public void Step(double now)
    {
        if (_points is null || now - _fed > Silence)
        {
            _points = null;
            Leave();
            return;
        }
        // The device was asleep, or something held everything up: begin again.
        if (_holding && now - _last > Silence) Leave();
        if (_owed) Leave();
        if (_owed || _gaveUp || now < _retryAt) return;
        try { Hold(now); }
        catch (Exception e)
        {
            log($"Fans: {e.Message}");
            if (e is Trouble t) _problem = t.Problem; else _problem = FanProblem.Failed;
            Leave();
            (_failed, _retryAt) = (_failed + 1, now + Retry);
            if (_failed >= Tries || _problem is FanProblem.BothStoodStill or FanProblem.NotThisDevice) _gaveUp = true;
        }
    }

    private void Hold(double now)
    {
        var (left, right) = device.Behaviors();
        if (!_holding)
        {
            if (left != FanCommands.Automatic || right != FanCommands.Automatic)
            {
                // Left on manual by something that is gone, Linux for example: the device then adds the old speed to its own, and that is loud.
                if (left == FanCommands.Full || right == FanCommands.Full || now - _freed < 3 * Left) { GiveWay($"{left}/{right} before the start"); return; }
                log("Fans: they were left on manual, so back to automatic first");
                _freed = now;
                device.SetBoth(FanCommands.Automatic);
                return;
            }
            if (now - _freed < Left) return;
            if (device.Temperature() is null) throw new Trouble(FanProblem.NoTemperature);
            (_smooth, _began, _last, _look, _blind, _taken, _still, _well, _slow) = (new(), now, now, now + 10, 0, 0, null, 0, [0, 0]);
            _sentAt = double.NegativeInfinity;
            // On the disk first
            mark(true);
            _holding = true;
            log("Fans: held from now on");
        }
        else if (left != FanCommands.Manual || right != FanCommands.Manual)
        {
            // Another program wants something else, and that one wins. The device itself may do it once or twice.
            if (left == FanCommands.Full || right == FanCommands.Full || ++_taken >= 3)
            {
                _holding = false;
                mark(false);
                GiveWay($"{left}/{right}");
                return;
            }
        }

        var degrees = device.Temperature();
        if (degrees is null && ++_blind >= 3) throw new Trouble(FanProblem.NoTemperature);
        if (degrees is { } d)
        {
            _blind = 0;
            _degrees = d;
            // One fan has to carry the heat of both
            var points = _still is null ? _points! : [.. _points!.Zip(Alone, Math.Max)];
            var percent = Math.Max(FanCommands.LowestPercent, _smooth.Next(points, d, now - _last));
            if (percent != _sent) _sentAt = double.NegativeInfinity;
            _sent = percent;
        }
        _last = now;
        device.SetBoth(FanCommands.Manual);
        if (now - _sentAt >= 3) { device.SetSpeed(_sent); _sentAt = now; }

        if (now >= _look) { _look = now + 5; Watch(device.Rpm()); }
        if (now - _began <= Settled) return;
        (_failed, _taken) = (0, 0);
        _began = now;
        if (_still is null) _problem = FanProblem.None;
    }

    private void GiveWay(string found)
    {
        log($"Fans: another program chose {found}, so they are left alone");
        (_problem, _gaveUp) = (FanProblem.OtherProgram, true);
    }

    /// <summary>One fan that stands still: go on with the other one. Automatic would only slow that one down.</summary>
    private void Watch((int? Left, int? Right) rpm)
    {
        int?[] speeds = [rpm.Left, rpm.Right];
        for (var i = 0; i < 2; i++) _slow[i] = speeds[i] < StuckRpm ? _slow[i] + 1 : 0;
        // Fans much faster than asked for don't listen. Only for the report.
        _fast = !_smooth.Slowing && speeds.Any(s => s > _sent * RpmEach * 1.4 + 400) ? _fast + 1 : 0;
        if (_fast == 3) log($"Fans: asked for {_sent} % at {_degrees} °C, but they turn at {rpm.Left}/{rpm.Right}");
        var stopped = Array.FindIndex(_slow, n => n >= 3);
        if (stopped >= 0 && !speeds.Any(s => s >= StuckRpm)) throw new Trouble(FanProblem.BothStoodStill);
        if (stopped >= 0)
        {
            _well = 0;
            if (_still != stopped) log($"Fans: number {stopped + 1} stands still");
            _still = stopped;
            _problem = StillProblem(stopped);
        }
        else if (_still is { } s)
        {
            _well = speeds[s] >= StuckRpm ? _well + 1 : 0;
            if (_well < Turning) return;
            log($"Fans: number {s + 1} turns again");
            (_still, _problem) = (null, FanProblem.None);
        }
    }

    private static FanProblem StillProblem(int fan) => fan == 0 ? FanProblem.LeftStandsStill : FanProblem.RightStandsStill;

    private void Leave()
    {
        if (!_holding && !_owed) return;
        // Until it is sure, every step tries again.
        (_holding, _owed) = (false, true);
        for (var i = 0; i < 3; i++)
        {
            try
            {
                device.SetBoth(FanCommands.Automatic);
                if (device.Behaviors() is not (FanCommands.Automatic, FanCommands.Automatic)) continue;
                _owed = false;
                mark(false);
                log("Fans: automatic again");
                return;
            }
            catch (Exception e) { log($"Fans: not automatic yet, {e.Message}"); }
        }
    }

    public sealed class Trouble(FanProblem problem) : Exception(problem.ToString()) { public FanProblem Problem => problem; }
}
