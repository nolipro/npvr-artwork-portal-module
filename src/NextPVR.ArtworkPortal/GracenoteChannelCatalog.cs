using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Builds the complete Gracenote lineup catalog from zap2xml's cached grid
/// responses. The published XMLTV guide can be filtered to active or manually
/// selected channels, so the channel picker must not depend on it to list every
/// channel offered by the lineup.
/// </summary>
public static class GracenoteChannelCatalog
{
    public const string FileName = "channel-catalog.json";
    private const int MaxChannels = 2000;
    private const int MaxCandidateFiles = 8;
    private const long MaxGridFileBytes = 8 * 1024 * 1024;

    private static readonly Regex GridFileName = new(
        @"^\d+\.js\.gz$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex ChannelNumber = new(
        @"^\d+(?:\.\d+)?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex StationId = new(
        @"^\d+$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string PathFor(string gracenoteDirectory) =>
        Path.Combine(gracenoteDirectory, FileName);

    /// <summary>
    /// Reads the most recent valid grid response and returns every lineup
    /// channel sorted by natural channel number. Returns null when no usable
    /// cache file is available.
    /// </summary>
    public static IReadOnlyList<XmltvChannelOption>? BuildFromCache(string cacheDirectory)
    {
        FileInfo[] files;
        try
        {
            if (!Directory.Exists(cacheDirectory)) return null;
            files = new DirectoryInfo(cacheDirectory)
                .GetFiles("*.js.gz")
                .Where(file => GridFileName.IsMatch(file.Name))
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .ThenByDescending(file => file.Name, StringComparer.Ordinal)
                .Take(MaxCandidateFiles)
                .ToArray();
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        foreach (var file in files)
        {
            var channels = ReadGridChannels(file);
            if (channels is { Count: > 0 }) return channels;
        }
        return null;
    }

    /// <summary>
    /// Rebuilds and persists the catalog next to the Gracenote cache. Writing
    /// failures are logged but never prevent returning the freshly built list.
    /// </summary>
    public static IReadOnlyList<XmltvChannelOption>? RefreshFromCache(string gracenoteDirectory)
    {
        var channels = BuildFromCache(Path.Combine(gracenoteDirectory, "cache"));
        if (channels == null) return null;

        var catalogPath = PathFor(gracenoteDirectory);
        var tmp = catalogPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(gracenoteDirectory);
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new Utf8JsonWriter(stream))
            {
                writer.WriteStartObject();
                writer.WriteString("source", EpgSettings.GracenoteSource);
                writer.WriteString(
                    "generatedUtc",
                    DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                writer.WriteStartArray("channels");
                foreach (var channel in channels)
                {
                    writer.WriteStartObject();
                    writer.WriteString("id", channel.Id);
                    writer.WriteString("name", channel.Name);
                    if (!string.IsNullOrEmpty(channel.Logo))
                        writer.WriteString("logo", channel.Logo);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            File.Move(tmp, catalogPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            PortalLog.Warn("[gracenote] unable to write channel catalog: " + ex.Message);
            try
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return channels;
    }

    private static List<XmltvChannelOption>? ReadGridChannels(FileInfo file)
    {
        try
        {
            if (file.Length <= 0 || file.Length > MaxGridFileBytes) return null;
            using var stream = file.OpenRead();
            using var gzip = new GZipStream(stream, CompressionMode.Decompress);
            using var doc = JsonDocument.Parse(gzip, new JsonDocumentOptions { MaxDepth = 32 });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("channels", out var channelsNode) ||
                channelsNode.ValueKind != JsonValueKind.Array)
                return null;

            var byId = new Dictionary<string, XmltvChannelOption>(StringComparer.Ordinal);
            foreach (var item in channelsNode.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var station = ReadString(item, "channelId");
                var number = ReadString(item, "channelNo");
                var callSign = ReadString(item, "callSign");
                var logo = XmltvChannelTools.NormalizeLogoUrl(ReadString(item, "thumbnail"));
                if (station == null || number == null || callSign == null) continue;

                station = station.Trim();
                number = number.Trim();
                callSign = callSign.Trim();
                if (!StationId.IsMatch(station) ||
                    !ChannelNumber.IsMatch(number) ||
                    callSign.Length == 0 ||
                    callSign.Length > 200)
                    continue;

                number = NormalizeNumber(number);
                var id = "I" + number + "." + station + ".gracenote.com";
                var name = number + " " + callSign;
                if (id.Length > 256 || name.Length > 256) continue;

                if (!byId.TryGetValue(id, out var known))
                    byId[id] = new XmltvChannelOption(id, name, logo);
                else if (known.Logo == null && logo != null)
                    byId[id] = known with { Logo = logo };
                if (byId.Count > MaxChannels) return null;
            }

            return byId.Count == 0
                ? null
                : byId.Values
                    .OrderBy(channel => ChannelMajor(channel.Id))
                    .ThenBy(channel => ChannelMinor(channel.Id))
                    .ThenBy(channel => channel.Id, StringComparer.Ordinal)
                    .ToList();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private static string? ReadString(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var node)) return null;
        return node.ValueKind switch
        {
            JsonValueKind.String => node.GetString(),
            JsonValueKind.Number => node.GetRawText(),
            _ => null
        };
    }

    private static string NormalizeNumber(string value)
    {
        var parts = value.Split('.', 2);
        var major = parts[0].TrimStart('0');
        if (major.Length == 0) major = "0";
        return parts.Length == 2 ? major + "." + parts[1] : major;
    }

    private static int ChannelMajor(string id)
    {
        var value = id.StartsWith("I", StringComparison.OrdinalIgnoreCase)
            ? id[1..].Split('.')[0]
            : "";
        return int.TryParse(value, out var number) ? number : int.MaxValue;
    }

    private static int ChannelMinor(string id)
    {
        var parts = id.StartsWith("I", StringComparison.OrdinalIgnoreCase)
            ? id[1..].Split('.')
            : Array.Empty<string>();
        return parts.Length > 1 && int.TryParse(parts[1], out var number)
            ? number
            : int.MaxValue;
    }
}
