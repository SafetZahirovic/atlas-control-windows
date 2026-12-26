namespace AtlasControl.Core;

/// <summary>If RTSS can be used. NotSetUp: it is there, but this app may not use it yet, or it can't start.</summary>
public enum LimiterState { NotInstalled, NotSetUp, Ready }

/// <summary>A file from its maker's own place, only used when it is exactly this one.</summary>
public sealed record OfficialFile(string Name, string From, string Sha256)
{
    public bool Is(ReadOnlySpan<byte> file) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file)) == Sha256;
}

/// <summary>The FPS limit with RivaTuner Statistics Server (RTSS), by Alexey "Unwinder" Nicolaychuk.</summary>
/// <remarks>RTSS may not be passed on by others, so it isn't in this app's download. The setup gets it from Guru3D's own server.</remarks>
public static class FpsLimit
{
    public const int Lowest = 20, Highest = 120;
    public static readonly int[] Quick = [0, 30, 40, 45, 48, 60, 72, 90];

    /// <summary>How often the games are told again, every 5 seconds.</summary>
    public const int TellAgain = 6;

    public static bool Allowed(int fps) => fps is 0 or (>= Lowest and <= Highest);
    public static int Clean(int fps) => Allowed(fps) ? fps : 0;

    // Addresses and fingerprints from Microsoft's list of programs (winget-pkgs): Guru3D.RTSS 7.3.7 and Microsoft.VCRedist.2015+.x86 14.52.37029.0
    public static readonly OfficialFile Rtss = new("RTSSSetup737.exe", "https://ftp.nluug.nl/pub/games/PC/guru3d/afterburner/%5BGuru3D%5D-RTSSSetup737Build28314.zip", "9B084A8CB3E53EC1A673894D0B66E22B16C9FD8785636B020B2D422F3F2A820E");
    public static readonly OfficialFile Runtime = new("VC_redist.x86.exe", "https://download.visualstudio.microsoft.com/download/pr/78d061c5-9ef3-42ab-98ed-3309d1095dc4/7B0117E6E20E9E349029C000A8A2715A52CF37C15B6BB697B2908E8BC7066CDF/VC_redist.x86.exe", "7B0117E6E20E9E349029C000A8A2715A52CF37C15B6BB697B2908E8BC7066CDF");

    /// <summary>RTSS reads this file for one program, and then stays out of it.</summary>
    public const string StayOut = "[Hooking]\r\nEnableHooking=0\r\n";
    public static string FileFor(string game) => $"{game}.exe.cfg";
    public static bool StaysOut(string file) => file.Split('\n').Any(l => l.Split('=') is [var name, var value] && name.Trim() == "EnableHooking" && value.Trim() == "0");

    /// <summary>A task for Windows, that this user can start later without a question.</summary>
    /// <param name="user">The user's number (SID).</param>
    public static string Task(string user, string program, string words) => new System.Xml.Linq.XDocument(new System.Xml.Linq.XElement(Name("Task"), new System.Xml.Linq.XAttribute("version", "1.2"),
        new System.Xml.Linq.XElement(Name("Principals"), new System.Xml.Linq.XElement(Name("Principal"), new System.Xml.Linq.XAttribute("id", "Author"), E("UserId", user), E("LogonType", "InteractiveToken"), E("RunLevel", "HighestAvailable"))),
        new System.Xml.Linq.XElement(Name("Settings"), E("DisallowStartIfOnBatteries", "false"), E("StopIfGoingOnBatteries", "false"), E("ExecutionTimeLimit", "PT0S"), E("Priority", "5")),
        new System.Xml.Linq.XElement(Name("Actions"), new System.Xml.Linq.XAttribute("Context", "Author"), new System.Xml.Linq.XElement(Name("Exec"), new[] { E("Command", program), words.Length > 0 ? E("Arguments", words) : null })))).ToString();

    private static System.Xml.Linq.XName Name(string n) => System.Xml.Linq.XName.Get(n, "http://schemas.microsoft.com/windows/2004/02/mit/task");
    private static System.Xml.Linq.XElement E(string n, string v) => new(Name(n), v);
}
