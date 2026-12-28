using System.Text;
using ValveKeyValue;

namespace AtlasControl;

/// <summary>Read only the active user's Steam app records and matching game metadata.
/// Layouts documented at https://github.com/xPaw/SteamAppInfo#appinfovdf.</summary>
internal static class SteamCatalog
{
    private static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    private static KVObject? Field(KVObject? parent, string field) =>
        parent is not null && parent.TryGetValue(field, out var value) ? value : null;

    private static uint Number(KVObject obj, string key) => uint.TryParse(Field(obj, key)?.ToString(), out var n) ? n : 0;

    internal static Dictionary<uint, (uint Minutes, uint Last)> History(string path)
    {
        using var stream = Open(path);
        var root = KVSerializer.Create(KVSerializationFormat.KeyValues1Text).Deserialize(stream).Root;
        var apps = Field(Field(Field(Field(root, "Software"), "Valve"), "Steam"), "apps")
            ?? throw new InvalidDataException("Steam profile has no apps section.");
        var history = new Dictionary<uint, (uint, uint)>();
        foreach (var (key, value) in apps)
            if (uint.TryParse(key, out var id) && id != 0)
                history[id] = (Number(value, "Playtime"), Number(value, "LastPlayed"));
        return history;
    }

    internal static HashSet<uint> Packages(string path)
    {
        var ids = new HashSet<uint>();
        if (!File.Exists(path)) return ids;
        using var reader = new BinaryReader(Open(path));
        var magic = reader.ReadUInt32();
        if (magic is not (0x06565528 or 0x06565527)) return ids;
        reader.BaseStream.Position = 8;
        var binary = KVSerializer.Create(KVSerializationFormat.KeyValues1Binary);
        while (reader.ReadUInt32() is var package && package != uint.MaxValue)
        {
            reader.BaseStream.Position += magic == 0x06565528 ? 32 : 24;
            var data = binary.Deserialize(reader.BaseStream).Root;
            if (package == 0 || Field(data, "appids") is not { } apps) continue;
            foreach (var (_, value) in apps)
                if (uint.TryParse(value.ToString(), out var id)) ids.Add(id);
        }
        return ids;
    }

    public static SteamGame[] Read(string root, uint account, string[] libraries, CancellationToken token)
    {
        var path = Path.Combine(root, "userdata", account.ToString(), "config", "localconfig.vdf");
        var history = History(path);
        var games = new Dictionary<uint, SteamGame>();
        var packages = Packages(Path.Combine(root, "appcache", "packageinfo.vdf"));
        var cache = Path.Combine(root, "appcache");
        var shards = Path.Combine(cache, "appinfo");
        var files = Directory.Exists(shards) ? Directory.GetFiles(shards, "appinfo_*.vdf") : [];
        if (files.Length == 0) files = [Path.Combine(cache, "appinfo.vdf")];
        var binary = KVSerializer.Create(KVSerializationFormat.KeyValues1Binary);
        foreach (var file in files)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                using var reader = new BinaryReader(Open(file));
                Entries(reader, id => history.ContainsKey(id) || packages.Contains(id), (id, options) =>
                {
                    token.ThrowIfCancellationRequested();
                    var data = binary.Deserialize(reader.BaseStream, options).Root;
                    var common = Field(data, "common");
                    if (common is null || !string.Equals(Field(common, "type")?.ToString(), "game", StringComparison.OrdinalIgnoreCase)) return;
                    var title = Field(common, "name")?.ToString();
                    if (string.IsNullOrWhiteSpace(title)) return;
                    var (minutes, last) = history.GetValueOrDefault(id);
                    var config = Field(data, "config");
                    var folder = Field(config, "installdir")?.ToString();
                    if (string.IsNullOrWhiteSpace(folder)) folder = Field(common, "installdir")?.ToString();
                    games[id] = new(id, title, SteamState.Missing, minutes, last, Number(common, "steam_release_date"), folder);
                });
            }
            catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or OverflowException)
            {
                // A shard being replaced by Steam must not prevent reading the other shards.
            }
        }
        foreach (var library in libraries)
        {
            var folder = Path.Combine(library, "steamapps");
            if (!Directory.Exists(folder)) continue;
            foreach (var file in Directory.EnumerateFiles(folder, "appmanifest_*.acf"))
            {
                token.ThrowIfCancellationRequested();
                if (!uint.TryParse(Path.GetFileNameWithoutExtension(file).AsSpan("appmanifest_".Length), out var id)
                    || !games.TryGetValue(id, out var game) || game.State == SteamState.Installed) continue;
                games[id] = game with { State = SteamInstall.State(file), Library = library };
            }
        }
        if (history.Count > 0 && games.Count == 0) throw new InvalidDataException("Steam game metadata unavailable.");
        return games.Values.ToArray();
    }

    public static bool IsProxiedDepot(string root, uint appId, uint depotId, CancellationToken token = default)
    {
        var cache = Path.Combine(root, "appcache");
        var shards = Path.Combine(cache, "appinfo");
        var files = Directory.Exists(shards) ? Directory.GetFiles(shards, "appinfo_*.vdf") : [];
        if (files.Length == 0) files = [Path.Combine(cache, "appinfo.vdf")];
        var binary = KVSerializer.Create(KVSerializationFormat.KeyValues1Binary);
        foreach (var file in files)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                using var reader = new BinaryReader(Open(file));
                bool? found = null;
                Entries(reader, id => id == appId, (_, options) =>
                {
                    var data = binary.Deserialize(reader.BaseStream, options).Root;
                    var depots = Field(data, "depots");
                    if (depots is null) { found = false; return; }
                    foreach (var (name, value) in depots)
                    {
                        if (uint.TryParse(name, out var id) && id == depotId)
                        {
                            found = Field(value, "depotfromapp") is not null;
                            return;
                        }
                    }
                    found = false;
                });
                if (found is not null) return found.Value;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or OverflowException)
            {
                // A shard being replaced by Steam must not stop the search.
            }
        }
        return false;
    }

    private static StringTable Table(BinaryReader reader, uint count)
    {
        if (count > 1_000_000) throw new InvalidDataException();
        var table = new StringTable((int)count);
        var bytes = new List<byte>();
        for (var i = 0; i < count; i++)
        {
            bytes.Clear();
            while (reader.ReadByte() is var b && b != 0)
            {
                if (bytes.Count >= 65536) throw new InvalidDataException();
                bytes.Add(b);
            }
            table.Add(Encoding.UTF8.GetString(bytes.ToArray()));
        }
        return table;
    }

    internal static void Entries(BinaryReader r, Func<uint, bool> wanted, Action<uint, KVSerializerOptions> read)
    {
        var stream = r.BaseStream;
        var version = r.ReadUInt32();
        var options = new KVSerializerOptions();
        if (version == 0x0756442A)
        {
            stream.Position = 16;
            var count = r.ReadUInt32();
            var table = 44L + r.ReadUInt32();
            var strings = r.ReadUInt32();
            var data = table + r.ReadUInt32();
            if (data > stream.Length || count > (table - 44) / 16) throw new InvalidDataException();
            stream.Position = table;
            options.StringTable = Table(r, strings);
            stream.Position = 44;
            for (var i = 0; i < count; i++)
            {
                var id = r.ReadUInt32();
                var start = data + r.ReadUInt32();
                var size = r.ReadUInt32();
                var summary = r.ReadUInt32();
                var next = stream.Position + summary;
                if (next > table || start + size > stream.Length) throw new InvalidDataException();
                if (wanted(id) && size > 20)
                {
                    stream.Position = start + 20;
                    read(id, options);
                }
                stream.Position = next;
            }
        }
        else if (version is 0x07564429 or 0x07564428)
        {
            stream.Position = 8;
            if (version == 0x07564429)
            {
                stream.Position = r.ReadInt64();
                options.StringTable = Table(r, r.ReadUInt32());
                stream.Position = 16;
            }
            while (r.ReadUInt32() is var id && id != 0)
            {
                var size = r.ReadUInt32();
                var next = stream.Position + size;
                if (next > stream.Length) throw new InvalidDataException();
                if (wanted(id) && size > 60)
                {
                    stream.Position += 60;
                    read(id, options);
                }
                stream.Position = next;
            }
        }
        else throw new InvalidDataException("Unknown Steam appinfo version.");
    }
}
