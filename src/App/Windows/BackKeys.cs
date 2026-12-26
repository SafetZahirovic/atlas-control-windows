using AtlasControl.Core;

namespace AtlasControl.Windows;

/// <summary>Lets M1 and M2 send shortcuts, so PredatorSense isn't needed for that. Needs no administrator rights.</summary>
internal static class BackKeys
{
    private static readonly Lock Turn = new();

    /// <summary>Null when the controller doesn't say.</summary>
    public static BackKeyMode? Read()
    {
        try { return Talk(null)?.Keys; }
        catch (Exception e) { Log.Add($"M1 and M2: {e.Message}"); return null; }
    }

    /// <summary>Returns what went wrong, or null.</summary>
    public static string? Set(BackKeyMode mode)
    {
        try
        {
            if (Talk(null) is not { } before) return Failed("the controller doesn't answer");
            if (before.Keys == mode) return null;
            if (before.Controller != BackKeyTalk.XInput) return Failed($"the controller is in another mode ({before.Controller})");
            var after = Talk(mode);
            if (after?.Keys != mode) return Failed($"the controller says {after?.Keys.ToString() ?? "nothing"}");
            Log.Add($"M1 and M2: {before.Keys} -> {mode}");
            return null;
        }
        catch (Exception e) { return Failed(e.Message); }
        static string Failed(string why) { Log.Add($"M1 and M2 NOT changed: {why}"); return why; }
    }

    private static (byte Controller, BackKeyMode Keys)? Talk(BackKeyMode? wanted)
    {
        lock (Turn)
        {
            var (device, _) = Hid.Open("vid_0502&pid_f901", (caps, version) => BackKeyTalk.IsKnown(caps, version) ? BackKeyTalk.Length : 0, true);
            using var line = new FileStream(device, FileAccess.ReadWrite, 0, true);
            if (wanted is { } w)
            {
                // Sent once. Asking afterwards decides if it worked.
                line.Write(BackKeyTalk.Choose(w));
                Thread.Sleep(100);
            }
            line.Write(BackKeyTalk.Question());
            using var wait = new CancellationTokenSource(1000);
            var answer = new byte[BackKeyTalk.Length];
            try
            {
                // Answers to other programs come by here too.
                while (true)
                {
                    var got = line.ReadAsync(answer, wait.Token).AsTask().GetAwaiter().GetResult();
                    if (BackKeyTalk.Read(answer.AsSpan(0, got)) is { } found) return found;
                }
            }
            catch (OperationCanceledException) { return null; }
        }
    }
}
