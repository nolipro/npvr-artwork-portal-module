using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.Sqlite;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Automatically associates active NextPVR channels that have no EPG mapping yet
/// with a matching channel from the enabled TVTV.ca or Gracenote XMLTV guide.
/// Existing mappings are never overwritten; read-only mode disables writes.
/// </summary>
public sealed class NextPvrEpgAutoMapper
{
    private sealed record GuideChannel(string Id, string Name, int Number, int Minor, string[] NameTokens);

    private sealed record Channel(long Oid, string Name, int Number, int Minor);

    private static readonly Regex NumberedName = new(
        @"^\s*(?<number>\d+)(?:\.(?<minor>\d+))?\s+(?<name>.+?)\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex NameToken = new(
        @"[\p{L}\p{N}]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(30);

    private readonly string _databasePath;
    private readonly bool _readOnly;
    private readonly object _gate = new();
    private DateTimeOffset _lastRunUtc = DateTimeOffset.MinValue;
    private bool _running;

    public NextPvrEpgAutoMapper(string userDataDir, bool readOnly)
    {
        _databasePath = Path.Combine(userDataDir, "npvr.db3");
        _readOnly = readOnly;
    }

    public int RunIfDue(EpgSettings settings, DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            if (_readOnly || _running || nowUtc - _lastRunUtc < CheckInterval) return 0;
            _running = true;
            _lastRunUtc = nowUtc;
        }
        try
        {
            var associated = AssociateUnmappedActiveChannels(settings);
            if (associated > 0)
            {
                PortalLog.Info($"[epg-mapping] automatically associated {associated.ToString(CultureInfo.InvariantCulture)} active NextPVR channel(s).");
            }
            return associated;
        }
        finally
        {
            lock (_gate)
            {
                _running = false;
            }
        }
    }

    public object Status()
    {
        if (!File.Exists(_databasePath))
        {
            return new Dictionary<string, object?>
            {
                ["available"] = false,
                ["activeChannels"] = 0,
                ["unmappedActiveChannels"] = 0,
            };
        }
        using var connection = OpenDatabase(SqliteOpenMode.ReadOnly);
        var active = CountChannels(connection, unmappedOnly: false);
        var unmapped = CountChannels(connection, unmappedOnly: true);
        return new Dictionary<string, object?>
        {
            ["available"] = true,
            ["activeChannels"] = active,
            ["unmappedActiveChannels"] = unmapped,
        };
    }


    public object ListAssociations(EpgSettings? settings = null)
    {
        if (!File.Exists(_databasePath))
            return new { available = false, channels = Array.Empty<object>() };

        using var connection = OpenDatabase(SqliteOpenMode.ReadOnly);
        using var command = connection.CreateCommand();

        command.CommandText = """
            SELECT c.oid, c.name, c.number, c.minor,
                   coalesce(c.epg_source, ''),
                   coalesce(c.epg_mapping, '')
            FROM CHANNEL c
            WHERE EXISTS (
                SELECT 1 FROM CHANNEL_MAPPING cm
                WHERE cm.channel_oid = c.oid AND cm.enabled != 0
            )
            ORDER BY c.number, c.minor, c.oid
            """;

        var channels = new List<object>();

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var mapping = reader.GetString(5);
            string source = "";
            string mappingId = "";
            string guideFile = "";

            if (!string.IsNullOrWhiteSpace(mapping))
            {
                try
                {
                    var xml = XElement.Parse(mapping);
                    mappingId = xml.Element("mapping_id")?.Value ?? "";
                    guideFile = xml.Element("file")?.Value ?? "";

                    if (settings != null && guideFile.Length > 0 &&
                        SamePath(guideFile, settings.XmltvPath))
                        source = "local";
                    else if (settings != null && guideFile.Length > 0 &&
                        SamePath(guideFile, settings.TvtvXmltvPath))
                        source = "tvtv";
                    else if (settings != null && guideFile.Length > 0 &&
                        SamePath(guideFile, settings.GracenoteXmltvPath))
                        source = "gracenote";
                    else if (mappingId.EndsWith(".gracenote.com", StringComparison.OrdinalIgnoreCase))
                        source = "gracenote";
                    else if (mappingId.StartsWith("tvtv.ca.", StringComparison.OrdinalIgnoreCase))
                        source = "tvtv";
                    else
                        source = "other";
                }
                catch
                {
                    source = "other";
                }
            }

            channels.Add(new
            {
                oid = reader.GetInt64(0),
                name = reader.GetString(1),
                number = reader.GetInt32(2),
                minor = reader.GetInt32(3),
                epgSource = reader.GetString(4),
                source,
                mappingId,
                guideFile
            });
        }

        return new { available = true, channels };
    }

    private static bool SamePath(string left, string right)
    {
        try
        {
            return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private SqliteConnection OpenDatabase(SqliteOpenMode mode)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = mode,
            Pooling = false,
            DefaultTimeout = 5,
        };
        var connection = new SqliteConnection(builder.ToString());
        connection.Open();
        return connection;
    }

    private int AssociateUnmappedActiveChannels(EpgSettings settings)
    {
        if (!File.Exists(_databasePath)) return 0;
        var guides = new List<(string Path, IReadOnlyList<GuideChannel> Channels)>();
        AddGuide(guides, settings.Get(EpgSettings.TvtvSource), settings.TvtvXmltvPath);
        AddGuide(guides, settings.Get(EpgSettings.GracenoteSource), settings.GracenoteXmltvPath);
        AddGuide(guides, settings.Get(EpgSettings.LocalSource), settings.XmltvPath);
        if (guides.Count == 0) return 0;

        using var connection = OpenDatabase(SqliteOpenMode.ReadWrite);
        using var transaction = connection.BeginTransaction();
        var channels = ReadUnmappedActiveChannels(connection, transaction);
        var associated = 0;
        foreach (var channel in channels)
        {
            var match = FindMatch(channel, guides);
            if (!match.HasValue) continue;
            var mapping = new XElement("epg",
                new XElement("source", "XMLTV"),
                new XElement("file", match.Value.Path),
                new XElement("mapping_id", match.Value.Channel.Id),
                new XElement("mapping_name", match.Value.Channel.Name)).ToString(SaveOptions.None);
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                UPDATE CHANNEL
                SET epg_source = 'XMLTV', epg_mapping = $mapping
                WHERE oid = $oid
                    AND trim(coalesce(epg_mapping, '')) = ''
                    AND EXISTS (
                        SELECT 1 FROM CHANNEL_MAPPING cm
                        WHERE cm.channel_oid = CHANNEL.oid AND cm.enabled != 0
                    )
                """;
            command.Parameters.AddWithValue("$mapping", mapping);
            command.Parameters.AddWithValue("$oid", channel.Oid);
            associated += command.ExecuteNonQuery();
        }
        transaction.Commit();
        return associated;
    }

    private static void AddGuide(
        ICollection<(string Path, IReadOnlyList<GuideChannel> Channels)> guides,
        EpgOptions options,
        string path)
    {
        if (!options.Enabled || !File.Exists(path)) return;
        var channels = new List<GuideChannel>();
        foreach (var option in XmltvChannelTools.ReadChannels(path))
        {
            var match = NumberedName.Match(option.Name);
            if (!match.Success ||
                !int.TryParse(match.Groups["number"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ||
                !int.TryParse(match.Groups["minor"].Success ? match.Groups["minor"].Value : "0", NumberStyles.None, CultureInfo.InvariantCulture, out var minor))
            {
                continue;
            }
            channels.Add(new GuideChannel(option.Id, option.Name, number, minor, Tokens(match.Groups["name"].Value)));
        }
        guides.Add((path, channels));
    }

    private static List<Channel> ReadUnmappedActiveChannels(SqliteConnection connection, SqliteTransaction transaction)
    {
        var channels = new List<Channel>();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT c.oid, c.name, c.number, c.minor
            FROM CHANNEL c
            WHERE trim(coalesce(c.epg_mapping, '')) = ''
                AND EXISTS (
                    SELECT 1 FROM CHANNEL_MAPPING cm
                    WHERE cm.channel_oid = c.oid AND cm.enabled != 0
                )
            ORDER BY c.number, c.minor, c.oid
            """;
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            channels.Add(new Channel(
                reader.GetInt64(0),
                reader.IsDBNull(1) ? "" : reader.GetString(1),
                reader.IsDBNull(2) ? 0 : reader.GetInt32(2),
                reader.IsDBNull(3) ? 0 : reader.GetInt32(3)));
        }
        return channels;
    }

    private static (string Path, GuideChannel Channel)? FindMatch(
        Channel channel,
        IReadOnlyList<(string Path, IReadOnlyList<GuideChannel> Channels)> guides)
    {
        foreach (var guide in guides)
        {
            var sameNumber = guide.Channels.Where(candidate => candidate.Number == channel.Number).ToList();
            if (channel.Minor > 0)
            {
                var exactNumber = sameNumber.Where(candidate => candidate.Minor == channel.Minor).ToList();
                if (exactNumber.Count == 1) return (guide.Path, exactNumber[0]);
            }
            var channelTokens = Tokens(channel.Name);
            var nameMatches = sameNumber.Where(candidate => SharesStationToken(channelTokens, candidate.NameTokens)).ToList();
            if (nameMatches.Count == 1) return (guide.Path, nameMatches[0]);
            if (channel.Minor == 0 && sameNumber.Count == 1) return (guide.Path, sameNumber[0]);
        }
        return null;
    }

    private static string[] Tokens(string value) => NameToken.Matches(value)
        .Select(match => match.Value.ToUpperInvariant())
        .Where(token => token.Length >= 3 && !int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out _))
        .Distinct(StringComparer.Ordinal)
        .ToArray();

    private static bool SharesStationToken(IReadOnlyCollection<string> left, IReadOnlyCollection<string> right) =>
        left.Any(first => right.Any(second =>
            first.Equals(second, StringComparison.Ordinal) ||
            (first.Length >= 4 && second.StartsWith(first, StringComparison.Ordinal)) ||
            (second.Length >= 4 && first.StartsWith(second, StringComparison.Ordinal))));

    private static int CountChannels(SqliteConnection connection, bool unmappedOnly)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT count(*)
            FROM CHANNEL c
            WHERE EXISTS (
                SELECT 1 FROM CHANNEL_MAPPING cm
                WHERE cm.channel_oid = c.oid AND cm.enabled != 0
            )
            """ + (unmappedOnly ? " AND trim(coalesce(c.epg_mapping, '')) = ''" : "");
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }
}
