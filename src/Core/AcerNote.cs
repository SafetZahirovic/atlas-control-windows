namespace AtlasControl.Core;

public enum AcerState { NotInstalled, On, Off, PartlyOff }

/// <summary>How a service was before it was turned off.</summary>
public sealed record AcerNote(int Start, bool Delayed, bool Running)
{
    public override string ToString() => $"{Start} {(Delayed ? 1 : 0)} {(Running ? 1 : 0)}";

    /// <summary>The word that sc.exe has for it.</summary>
    public string StartWord => Start switch { 2 => Delayed ? "delayed-auto" : "auto", 3 => "demand", _ => "disabled" };

    public static AcerNote? Read(string? text) =>
        text?.Split(' ') is [var a, var b, var c] && int.TryParse(a, out var start) && start is (2 or 3 or 4) && b is ("0" or "1") && c is ("0" or "1") ? new(start, b == "1", c == "1") : null;
}
