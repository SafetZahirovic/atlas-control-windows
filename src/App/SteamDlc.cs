using System.Net.Http;
using System.Text.Json;

namespace AtlasControl;

internal sealed record SteamDlc(uint Id, string Name);

/// <summary>Lists the DLC Steam advertises for a game, read from Steam's public store API.</summary>
internal static class SteamDlcCatalog
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly Dictionary<uint, SteamDlc[]> Cache = [];
    internal static Func<uint, Task<SteamDlc[]>>? Override { get; set; }

    public static async Task<SteamDlc[]> GetAsync(uint appId, CancellationToken token = default)
    {
        if (Override is { } preset) return await preset(appId);
        lock (Cache)
            if (Cache.TryGetValue(appId, out var saved)) return saved;
        var ids = await DlcsAsync(appId, token);
        if (ids.Length == 0) { lock (Cache) Cache[appId] = []; return []; }
        var names = await NamesAsync(ids, token);
        var list = ids.Select(id => new SteamDlc(id, names.GetValueOrDefault(id) ?? $"DLC {id}")).ToArray();
        lock (Cache) Cache[appId] = list;
        return list;
    }

    private static async Task<uint[]> DlcsAsync(uint appId, CancellationToken token)
    {
        var url = $"https://store.steampowered.com/api/appdetails?appids={appId}&filters=basic,dlc&cc=us&l=en";
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(token);
        using var doc = await JsonDocument.ParseAsync(body, cancellationToken: token);
        if (!doc.RootElement.TryGetProperty(appId.ToString(System.Globalization.CultureInfo.InvariantCulture), out var app)
            || !app.TryGetProperty("success", out var ok) || !ok.GetBoolean()
            || !app.TryGetProperty("data", out var data) || !data.TryGetProperty("dlc", out var dlc)
            || dlc.ValueKind != JsonValueKind.Array) return [];
        return dlc.EnumerateArray().Select(x => (uint)x.GetUInt64()).Where(x => x != 0).Distinct().ToArray();
    }

    private static async Task<Dictionary<uint, string>> NamesAsync(uint[] ids, CancellationToken token)
    {
        var input = "{\"ids\":[" + string.Join(",", ids.Select(id => $"{{\"appid\":{id}}}")) +
            "],\"context\":{\"language\":\"english\",\"country_code\":\"US\"},\"data_request\":{\"include_basic_info\":true}}";
        var url = "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=" + Uri.EscapeDataString(input);
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(token);
        using var doc = await JsonDocument.ParseAsync(body, cancellationToken: token);
        var names = new Dictionary<uint, string>();
        if (!doc.RootElement.TryGetProperty("response", out var root)
            || !root.TryGetProperty("store_items", out var items)
            || items.ValueKind != JsonValueKind.Array) return names;
        foreach (var item in items.EnumerateArray())
        {
            if (!item.TryGetProperty("name", out var name) || name.GetString() is not { Length: > 0 } text) continue;
            if (!item.TryGetProperty("appid", out var id) || !id.TryGetUInt32(out var app)) continue;
            names[app] = text;
        }
        return names;
    }
}
