using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.Sqlite;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Explicit, local mapping proposals only. Never edits NextPVR's database or its EPG sources.
/// Import still uses NextPVR Settings > Channels to apply the selected EPG channel.
/// </summary>
public sealed class EpgChannelMappings
{
    public sealed record NextPvrChannel(long Id, string Name, string Number);
    public sealed record XmltvChannel(string Id, string Name);
    public sealed record Association(long NextPvrId, string XmltvId);
    public sealed record Suggestion(long NextPvrId, string XmltvId);
    public sealed record Snapshot(
        bool DatabaseAvailable, bool XmltvAvailable,
        IReadOnlyList<NextPvrChannel> NextPvrChannels, IReadOnlyList<XmltvChannel> XmltvChannels,
        IReadOnlyList<Association> Mappings, IReadOnlyList<Suggestion> Suggestions,
        string? Message);

    private readonly string _dbPath;
    private readonly string _xmltvPath;
    private readonly string _mapPath;
    private readonly object _gate = new();
    private const int MaxXmltvBytes = 4 * 1024 * 1024;

    public EpgChannelMappings(string userDataDir)
    {
        _dbPath = Path.Combine(userDataDir, "npvr.db3");
        _xmltvPath = Path.Combine(userDataDir, "artwork-portal", "epg.xml");
        _mapPath = Path.Combine(userDataDir, "artwork-portal", "epg-channel-mappings.json");
    }

    public Snapshot Read()
    {
        lock (_gate)
        {
            var (channels, message) = ReadNextPvrChannels();
            var xmltv = ReadXmltvChannels();
            var stored = ReadStored();
            var valid = stored.Where(m => m != null && channels.Any(ch => ch.Id == m.NextPvrId)
                                           && xmltv.Any(ch => ch.Id == m.XmltvId))
                .GroupBy(m => m.NextPvrId).Where(g => g.Count() == 1).Select(g => g.First())
                .GroupBy(m => m.XmltvId, StringComparer.Ordinal).Where(g => g.Count() == 1).Select(g => g.First()).ToList();
            return new Snapshot(message == null, xmltv.Count != 0, channels, xmltv,
                valid, Suggest(channels, xmltv), message);
        }
    }

    /// <summary>Atomically saves a validated, explicit 1-to-1 list; cannot modify npvr.db3.</summary>
    public Snapshot Save(IReadOnlyList<Association> mappings)
    {
        lock (_gate)
        {
            if (mappings.Count > 5000) throw new HttpError(400, "Too many mappings.");
            var (channels, error) = ReadNextPvrChannels();
            if (error != null) throw new HttpError(409, "NextPVR channel inventory unavailable.");
            var xmltv = ReadXmltvChannels();
            if (xmltv.Count == 0) throw new HttpError(409, "No XMLTV channel inventory.");
            var channelIds = channels.Select(c => c.Id).ToHashSet();
            var xmltvIds = xmltv.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
            var usedNext = new HashSet<long>();
            var usedXmltv = new HashSet<string>(StringComparer.Ordinal);
            foreach (var m in mappings)
            {
                if (m is null || !channelIds.Contains(m.NextPvrId) ||
                    string.IsNullOrWhiteSpace(m.XmltvId) || !xmltvIds.Contains(m.XmltvId))
                    throw new HttpError(400, "Mapping contains an unknown channel.");
                if (!usedNext.Add(m.NextPvrId) || !usedXmltv.Add(m.XmltvId))
                    throw new HttpError(400, "Each channel can be mapped only once.");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(_mapPath)!);
            var temp = _mapPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(mappings), new UTF8Encoding(false));
                File.Move(temp, _mapPath, overwrite: true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            return Read();
        }
    }

    private List<Association> ReadStored()
    {
        if (!File.Exists(_mapPath)) return new();
        try
        {
            var info = new FileInfo(_mapPath);
            if (info.Length > 256 * 1024) return new();
            return JsonSerializer.Deserialize<List<Association>>(File.ReadAllText(_mapPath)) ?? new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    private (List<NextPvrChannel>, string?) ReadNextPvrChannels()
    {
        if (!File.Exists(_dbPath)) return (new(), "NextPVR database not found.");
        try
        {
            // Mode=ReadOnly prevents accidental writes to the native NextPVR database.
            var builder = new SqliteConnectionStringBuilder { DataSource = _dbPath, Mode = SqliteOpenMode.ReadOnly };
            using var db = new SqliteConnection(builder.ToString());
            db.Open();
            using var pragma = db.CreateCommand();
            pragma.CommandText = "PRAGMA table_info(\"CHANNEL\")";
            var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var reader = pragma.ExecuteReader())
                while (reader.Read()) columns.Add(reader.GetString(1));
            var id = Find(columns, "oid", "channel_oid");
            var name = Find(columns, "name", "channel_name");
            var number = Find(columns, "channel_number", "number", "major");
            if (id == null || name == null)
                return (new(), "Unsupported NextPVR CHANNEL schema; no mappings were modified.");
            // Only validated identifiers from the actual database schema are interpolated.
            using var cmd = db.CreateCommand();
            cmd.CommandText = $"SELECT \"{id}\", \"{name}\", {(number == null ? "''" : "\"" + number + "\"")} FROM \"CHANNEL\" LIMIT 10001";
            var result = new List<NextPvrChannel>();
            using var rows = cmd.ExecuteReader();
            while (rows.Read())
            {
                if (result.Count >= 10000) return (new(), "Too many NextPVR channels.");
                if (rows.IsDBNull(0) || rows.IsDBNull(1)) continue;
                var chName = Convert.ToString(rows.GetValue(1), CultureInfo.InvariantCulture) ?? "";
                if (chName.Length == 0) continue;
                result.Add(new NextPvrChannel(Convert.ToInt64(rows.GetValue(0), CultureInfo.InvariantCulture),
                    chName, rows.IsDBNull(2) ? "" : Convert.ToString(rows.GetValue(2), CultureInfo.InvariantCulture) ?? ""));
            }
            return (result.OrderBy(c => c.Number, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList(), null);
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or InvalidCastException or FormatException)
        {
            return (new(), "Unable to read the NextPVR channel inventory.");
        }
    }

    private static string? Find(HashSet<string> columns, params string[] candidates)
        => candidates.FirstOrDefault(columns.Contains);

    private List<XmltvChannel> ReadXmltvChannels()
    {
        if (!File.Exists(_xmltvPath)) return new();
        try
        {
            if (new FileInfo(_xmltvPath).Length > MaxXmltvBytes) return new();
            using var file = File.OpenRead(_xmltvPath);
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxXmltvBytes };
            using var reader = XmlReader.Create(file, settings);
            var doc = XDocument.Load(reader);
            if (doc.Root?.Name.LocalName != "tv") return new();
            var channels = new List<XmltvChannel>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var element in doc.Root.Elements("channel"))
            {
                if (channels.Count >= 5000) return new();
                var id = (string?)element.Attribute("id") ?? "";
                var name = element.Elements("display-name").Select(e => e.Value.Trim()).FirstOrDefault(s => s.Length > 0) ?? id;
                if (id.Length is 0 or > 128 || name.Length > 200 || !ids.Add(id)) return new();
                channels.Add(new XmltvChannel(id, name));
            }
            return channels;
        }
        catch (Exception e) when (e is XmlException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return new();
        }
    }

    /// <summary>Suggest unique exact normalized names only; never apply automatically.</summary>
    public static List<Suggestion> Suggest(IReadOnlyList<NextPvrChannel> channels, IReadOnlyList<XmltvChannel> xmltv)
    {
        var left = channels.GroupBy(c => Normalize(c.Name)).ToDictionary(g => g.Key, g => g.ToList());
        var right = xmltv.GroupBy(c => Normalize(c.Name)).ToDictionary(g => g.Key, g => g.ToList());
        return left.Where(g => g.Key.Length > 0 && g.Value.Count == 1 && right.TryGetValue(g.Key, out var matches) && matches.Count == 1)
            .Select(g => new Suggestion(g.Value[0].Id, right[g.Key][0].Id)).OrderBy(s => s.NextPvrId).ToList();
    }

    private static string Normalize(string value)
    {
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var chars = decomposed.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .Select(c => char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : ' ');
        return string.Join(" ", new string(chars.ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
