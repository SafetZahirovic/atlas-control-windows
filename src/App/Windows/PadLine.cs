using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>A short talk with the controller about its settings. One at a time, and closed again right away.</summary>
internal sealed class PadLine : IDisposable
{
    internal static readonly Lock Turn = new();
    private readonly FileStream _line;

    public PadLine()
    {
        Turn.Enter();
        try { _line = Connect(); }
        catch { Turn.Exit(); throw; }
    }

    internal static FileStream Connect() => new(Hid.Open("vid_0502&pid_f901", (caps, version) => BackKeyTalk.IsKnown(caps, version) ? BackKeyTalk.Length : 0, true).Device, FileAccess.ReadWrite, 0, true);

    public void Send(byte[] message) => _line.Write(message);

    /// <summary>Asks once and waits up to a second. Null when no answer fits, because answers to other programs come by here too.</summary>
    public T? Ask<T>(byte[] question, Func<byte[], T?> read) where T : class
    {
        _line.Write(question);
        using var wait = new CancellationTokenSource(1000);
        var answer = new byte[BackKeyTalk.Length];
        try
        {
            while (true)
            {
                var got = _line.ReadAsync(answer, wait.Token).AsTask().GetAwaiter().GetResult();
                if (read(answer[..got]) is { } found) return found;
            }
        }
        catch (OperationCanceledException) { return null; }
    }

    public void Dispose()
    {
        try { _line.Dispose(); } finally { Turn.Exit(); }
    }
}
