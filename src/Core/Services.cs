using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace AtlasControl.Core;

[JsonConverter(typeof(JsonStringEnumConverter<Risk>))]
public enum Risk { Low, Medium, High, NotJudged }

/// <summary>What we say about a service. The same marks as in SERVICES.md.</summary>
public sealed record ServiceNote(string Id, string Name, Risk Risk, string Impact, string Note);

public sealed record RunningService(string Id, string Name, uint ProcessId, bool Running);

public sealed record ServiceRow(string Id, string Name, Risk Risk, string Impact, string Note, bool Running, double? MemoryMB, int SharedWith);

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(List<ServiceNote>))]
internal sealed partial class ServiceJson : JsonSerializerContext;

public static partial class Services
{
    public static readonly IReadOnlyDictionary<string, ServiceNote> Notes = Load();

    public static List<ServiceRow> Rows(IReadOnlyCollection<RunningService> found, Func<uint, double?> memoryMB)
    {
        var perProcess = found.Where(s => s.ProcessId != 0).GroupBy(s => s.ProcessId).ToDictionary(g => g.Key, g => g.Count());
        return found.Select(s =>
            {
                var known = Notes.GetValueOrDefault(s.Id) ?? Notes.GetValueOrDefault(PerUser().Replace(s.Id, ""));
                var running = s.Running && s.ProcessId != 0;
                return new ServiceRow(s.Id, known?.Name ?? s.Name, known?.Risk ?? Risk.NotJudged, known?.Impact ?? "",
                    known?.Note ?? "We have not looked at this one. Leave it as it is", s.Running,
                    running ? memoryMB(s.ProcessId) : null, running ? perProcess[s.ProcessId] - 1 : 0);
            })
            .OrderBy(r => r.Risk).ThenByDescending(r => r.MemoryMB ?? -1).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static Dictionary<string, ServiceNote> Load()
    {
        using var stream = typeof(Services).Assembly.GetManifestResourceStream("services.json")!;
        return JsonSerializer.Deserialize(stream, ServiceJson.Default.ListServiceNote)!.ToDictionary(n => n.Id, StringComparer.OrdinalIgnoreCase);
    }

    // Services that belong to one user end in a random code, like CDPUserSvc_4f2a1
    [GeneratedRegex("_[0-9a-f]+$", RegexOptions.IgnoreCase)]
    private static partial Regex PerUser();
}
