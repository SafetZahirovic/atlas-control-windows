using System.Buffers.Binary;
using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Xbox mode can return neutral XInput and GameInput readings while Steam has focus.
/// The built-in Xbox 360 controller also exposes a shared, read-only HID input stream.</summary>
internal sealed class BackgroundPad : IDisposable
{
    private readonly Lock _gate = new();
    private CancellationTokenSource? _stop;
    private Task? _reader;
    private PadState? _latest;
    public PadState? Latest { get { lock (_gate) return _latest; } }

    // Called on mode changes and every two seconds to retry after a disconnect.
    public void Enable(bool enabled)
    {
        if (!enabled) { Dispose(); return; }
        if (_reader is { IsCompleted: false }) return;
        _stop?.Dispose();
        _stop = new();
        var token = _stop.Token;
        _reader = Task.Run(() => Read(token));
    }

    private async Task Read(CancellationToken token)
    {
        try
        {
            var (handle, length) = Hid.Open("vid_0502&pid_f901&ig_00",
                (caps, _) => caps[0] == 5 && caps[1] == 1 && caps[2] == 15 ? 15 : 0, true, readOnly: true);
            using var stream = new FileStream(handle, FileAccess.Read, 0, true);
            var data = new byte[length];
            while (await stream.ReadAsync(data, token) == length)
            {
                var pad = Decode(data);
                lock (_gate)
                {
                    if (token.IsCancellationRequested) return;
                    _latest = pad;
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            if (!token.IsCancellationRequested) Log.Add($"Atlas gamepad: {e.Message}");
        }
        finally { lock (_gate) if (!token.IsCancellationRequested) _latest = null; }
    }

    public void Dispose()
    {
        _stop?.Cancel();
        _stop?.Dispose();
        _stop = null;
        _reader = null;
        lock (_gate) _latest = null;
    }

    // The Acer IG_00 report has four unsigned axes, one shared trigger axis,
    // ten buttons and a clockwise hat starting with 1 for up.
    internal static PadState? Decode(ReadOnlySpan<byte> data)
    {
        if (data.Length != 15 || data[0] != 0) return null;
        static float Axis(ReadOnlySpan<byte> bytes) => (BinaryPrimitives.ReadUInt16LittleEndian(bytes) - 32768) / 32768f;
        var bits = BinaryPrimitives.ReadUInt16LittleEndian(data[11..]);
        var buttons = (Pad)(((bits & 15) << 12) | ((bits & 48) << 4) | ((bits & 0x300) >> 2));
        if ((bits & 64) != 0) buttons |= Pad.View;
        if ((bits & 128) != 0) buttons |= Pad.Menu;
        buttons |= ((bits >> 10) & 15) switch
        {
            1 => Pad.Up, 2 => Pad.Up | Pad.Right, 3 => Pad.Right, 4 => Pad.Down | Pad.Right,
            5 => Pad.Down, 6 => Pad.Down | Pad.Left, 7 => Pad.Left, 8 => Pad.Up | Pad.Left, _ => Pad.None
        };
        var trigger = Axis(data[9..]);
        return new(buttons, Axis(data[1..]), -Axis(data[3..]), Axis(data[5..]), -Axis(data[7..]),
            Math.Max(0, trigger), Math.Max(0, -trigger));
    }
}
