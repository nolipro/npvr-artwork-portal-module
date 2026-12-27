using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Converts TVTV.ca / Gracenote JSON guide grids into XMLTV.
/// Channel ids stay compatible with existing NextPVR channel associations:
/// tvtv.ca.{sourceId}.
/// </summary>
public static class TvtvGridXmltv
{
    public sealed record BuildResult(
        XDocument Document, int Channels, int Programmes,
        DateTimeOffset? CoverageStart, DateTimeOffset? CoverageEnd);

    private sealed class Channel
    {
        public required string SourceId;
        public required string ChannelNo;
        public required string CallSign;
    }

    private sealed class Programme
    {
        public required string SourceId;
        public required DateTimeOffset Start;
        public required DateTimeOffset Stop;
        public required string Title;
        public string? SubTitle;
        public string? Description;
        public string? Rating;
        public string? Season;
        public string? Episode;
        public string? EpisodeTitle;
        public string? Icon;
    }

    public sealed class Builder
    {
        private const int MaxChannels = 5000;
        private const int MaxProgrammes = 500_000;
        private readonly Dictionary<string, Channel> _channels = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Programme> _programmes = new(StringComparer.Ordinal);

        public void AddGridJson(string json)
        {
            using var doc = Parse(json);
            AddGrid(doc.RootElement);
        }

        public void AddGrid(JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("channels", out var channels) ||
                channels.ValueKind != JsonValueKind.Array)
                throw new FormatException("Réponse TVTV invalide : liste de chaînes absente.");
            foreach (var channel in channels.EnumerateArray())
            {
                if (channel.ValueKind != JsonValueKind.Object) continue;
                var sourceId = Scalar(channel, "channelId");
                if (!IsSourceId(sourceId) || _channels.Count >= MaxChannels && !_channels.ContainsKey(sourceId))
                    continue;
                var channelNo = Clean(Scalar(channel, "channelNo"), 24);
                var callSign = Clean(Scalar(channel, "callSign"), 64);
                if (callSign.Length == 0) callSign = "Chaîne " + sourceId;
                if (!_channels.TryGetValue(sourceId, out var known))
                {
                    known = new Channel { SourceId = sourceId, ChannelNo = channelNo, CallSign = callSign };
                    _channels[sourceId] = known;
                }
                else
                {
                    if (known.ChannelNo.Length == 0) known.ChannelNo = channelNo;
                    if (known.CallSign.StartsWith("Chaîne ", StringComparison.Ordinal) && callSign.Length > 0)
                        known.CallSign = callSign;
                }

                if (!channel.TryGetProperty("events", out var events) || events.ValueKind != JsonValueKind.Array)
                    continue;
                foreach (var ev in events.EnumerateArray())
                {
                    if (ev.ValueKind != JsonValueKind.Object) continue;
                    var startText = Scalar(ev, "startTime");
                    var stopText = Scalar(ev, "endTime");
                    if (!TryTime(startText, out var start) || !TryTime(stopText, out var stop) || stop <= start)
                        continue;
                    var program = ev.TryGetProperty("program", out var p) && p.ValueKind == JsonValueKind.Object
                        ? p : default;
                    var title = Clean(program.ValueKind == JsonValueKind.Object
                        ? Scalar(program, "title") : "", 300);
                    if (title.Length == 0) title = Clean(Scalar(ev, "title"), 300);
                    if (title.Length == 0) continue;

                    var episodeTitle = Clean(program.ValueKind == JsonValueKind.Object
                        ? Scalar(program, "episodeTitle") : "", 300);
                    var key = sourceId + "|" + start.UtcDateTime.Ticks.ToString(CultureInfo.InvariantCulture);
                    if (_programmes.TryGetValue(key, out var existing))
                    {
                        if (existing.Stop >= stop) continue;
                    }
                    else if (_programmes.Count >= MaxProgrammes)
                        throw new FormatException("Le guide TVTV dépasse le nombre maximal d’émissions.");

                    _programmes[key] = new Programme
                    {
                        SourceId = sourceId,
                        Start = start,
                        Stop = stop,
                        Title = title,
                        SubTitle = episodeTitle.Length == 0 ? null : episodeTitle,
                        Description = Clean(program.ValueKind == JsonValueKind.Object
                            ? Scalar(program, "shortDesc") : "", 4000) is { Length: > 0 } d ? d : null,
                        Rating = Clean(program.ValueKind == JsonValueKind.Object
                            ? FirstNonEmpty(Scalar(program, "rating"), Scalar(ev, "rating")) : Scalar(ev, "rating"), 40) is { Length: > 0 } r ? r : null,
                        Season = Digits(program.ValueKind == JsonValueKind.Object ? Scalar(program, "season") : ""),
                        Episode = Digits(program.ValueKind == JsonValueKind.Object ? Scalar(program, "episode") : ""),
                        EpisodeTitle = null,
                        Icon = ThumbnailUrl(Scalar(ev, "thumbnail"))
                    };
                }
            }
        }

        public BuildResult Build(string? generator = null)
        {
            if (_channels.Count == 0 || _programmes.Count == 0)
                throw new FormatException("Le guide TVTV ne contient aucune chaîne ou émission.");
            var orderedChannels = _channels.Values
                .OrderBy(c => ChannelSortKey(c.ChannelNo), StringComparer.OrdinalIgnoreCase)
                .ThenBy(c => c.CallSign, StringComparer.OrdinalIgnoreCase)
                .ThenBy(c => c.SourceId, StringComparer.Ordinal)
                .ToList();
            var order = new Dictionary<string, int>(StringComparer.Ordinal);
            var channelElements = new List<XElement>(orderedChannels.Count);
            for (var i = 0; i < orderedChannels.Count; i++)
            {
                var channel = orderedChannels[i];
                order[channel.SourceId] = i;
                var label = channel.ChannelNo.Length == 0
                    ? channel.CallSign
                    : channel.ChannelNo + " " + channel.CallSign;
                channelElements.Add(new XElement("channel",
                    new XAttribute("id", "tvtv.ca." + channel.SourceId),
                    new XElement("display-name", label)));
            }

            var programmes = _programmes.Values
                .OrderBy(p => order.TryGetValue(p.SourceId, out var index) ? index : int.MaxValue)
                .ThenBy(p => p.Start.UtcTicks)
                .ThenBy(p => p.Stop.UtcTicks)
                .ToList();
            DateTimeOffset? coverageStart = null, coverageEnd = null;
            var programmeElements = new List<XElement>(programmes.Count);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var lastStop = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
            foreach (var p in programmes)
            {
                // Drop exact or nested overlaps caused by a provider updating one chunk.
                if (!seen.Add(p.SourceId + "|" + p.Start.UtcTicks)) continue;
                if (lastStop.TryGetValue(p.SourceId, out var previousStop) && p.Start < previousStop) continue;
                lastStop[p.SourceId] = p.Stop;
                if (coverageStart == null || p.Start < coverageStart) coverageStart = p.Start;
                if (coverageEnd == null || p.Stop > coverageEnd) coverageEnd = p.Stop;
                var programme = new XElement("programme",
                    new XAttribute("start", XmltvTime(p.Start)),
                    new XAttribute("stop", XmltvTime(p.Stop)),
                    new XAttribute("channel", "tvtv.ca." + p.SourceId),
                    new XElement("title", p.Title));
                if (!string.IsNullOrEmpty(p.SubTitle)) programme.Add(new XElement("sub-title", p.SubTitle));
                if (!string.IsNullOrEmpty(p.Description)) programme.Add(new XElement("desc", p.Description));
                if (!string.IsNullOrEmpty(p.Icon))
                    programme.Add(new XElement("icon", new XAttribute("src", p.Icon)));
                if (!string.IsNullOrEmpty(p.Rating))
                    programme.Add(new XElement("rating", new XElement("value", p.Rating)));
                var season = int.TryParse(p.Season, NumberStyles.None, CultureInfo.InvariantCulture, out var s) && s > 0 ? s : (int?)null;
                var episode = int.TryParse(p.Episode, NumberStyles.None, CultureInfo.InvariantCulture, out var e) && e > 0 ? e : (int?)null;
                if (season != null || episode != null)
                {
                    var ns = (season != null ? (season.Value - 1).ToString(CultureInfo.InvariantCulture) : "") + "." +
                             (episode != null ? (episode.Value - 1).ToString(CultureInfo.InvariantCulture) : "") + ".";
                    programme.Add(new XElement("episode-num", new XAttribute("system", "xmltv_ns"), ns));
                    if (season != null && episode != null)
                        programme.Add(new XElement("episode-num", new XAttribute("system", "onscreen"),
                            $"S{season.Value:00}E{episode.Value:00}"));
                }
                programmeElements.Add(programme);
            }
            if (programmeElements.Count == 0)
                throw new FormatException("Le guide TVTV ne contient aucune émission exploitable.");
            var tv = new XElement("tv",
                new XAttribute("generator-info-name", string.IsNullOrWhiteSpace(generator)
                    ? "Artwork Portal 2.5.0 TVTV.ca" : generator),
                new XAttribute("generator-info-url", "https://www.tvtv.ca"),
                channelElements, programmeElements);
            return new BuildResult(new XDocument(tv), channelElements.Count, programmeElements.Count,
                coverageStart, coverageEnd);
        }
    }

    public static BuildResult Parse(string json, string? generator = null)
    {
        var builder = new Builder();
        builder.AddGridJson(json);
        return builder.Build(generator);
    }

    private static JsonDocument Parse(string json)
    {
        try
        {
            return JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 24 });
        }
        catch (JsonException)
        {
            throw new FormatException("Réponse TVTV invalide (JSON illisible).");
        }
    }

    private static string Scalar(JsonElement obj, string key)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(key, out var value)) return "";
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? "",
            JsonValueKind.Number => value.GetRawText(),
            _ => ""
        };
    }

    private static string FirstNonEmpty(params string[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "";

    private static bool IsSourceId(string value) =>
        value.Length is > 0 and <= 16 && value.All(char.IsAsciiDigit);

    private static bool TryTime(string value, out DateTimeOffset time) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out time);

    internal static string? ThumbnailUrl(string? raw) =>
        TvtvArtworkService.BuildThumbnailUrl(raw);

    private static string Digits(string value)
    {
        var digits = value.Trim();
        return digits.Length is > 0 and <= 4 && digits.All(char.IsAsciiDigit) ? digits : "";
    }

    private static string Clean(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var sb = new StringBuilder(Math.Min(value.Length, maxLength));
        var lastSpace = false;
        for (var i = 0; i < value.Length && sb.Length < maxLength; i++)
        {
            var ch = value[i];
            if (char.IsHighSurrogate(ch))
            {
                if (i + 1 >= value.Length || !char.IsLowSurrogate(value[i + 1])) continue;
                sb.Append(ch).Append(value[++i]);
                lastSpace = false;
                continue;
            }
            if (char.IsLowSurrogate(ch)) continue;
            if (ch is '\r' or '\n' or '\t' or ' ')
            {
                if (!lastSpace && sb.Length > 0) { sb.Append(' '); lastSpace = true; }
                continue;
            }
            if (char.IsControl(ch) || !System.Xml.XmlConvert.IsXmlChar(ch)) continue;
            lastSpace = false;
            sb.Append(ch);
        }
        return sb.ToString().Trim();
    }

    private static string ChannelSortKey(string channelNo)
    {
        var parts = channelNo.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var sb = new StringBuilder();
        foreach (var part in parts)
        {
            if (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                sb.Append(n.ToString("00000", CultureInfo.InvariantCulture));
            else
                sb.Append(part);
            sb.Append('.');
        }
        return sb.Length == 0 ? "~" : sb.ToString();
    }

    private static string XmltvTime(DateTimeOffset time) =>
        time.ToUniversalTime().ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + " +0000";
}
