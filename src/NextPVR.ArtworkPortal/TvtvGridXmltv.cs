using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Converts TVTV.ca / Gracenote JSON guide grids (and optional series/episode metadata
/// responses) into XMLTV. Channel ids stay compatible with existing NextPVR channel
/// associations: tvtv.ca.{sourceId}.
/// </summary>
public static class TvtvGridXmltv
{
    public sealed record BuildResult(
        XDocument Document, int Channels, int Programmes,
        DateTimeOffset? CoverageStart, DateTimeOffset? CoverageEnd);

    public sealed record EpisodeGuideTarget(string SeriesId, string Season, IReadOnlyList<string> TmsIds);

    public sealed class CreditMetadata
    {
        public string Role { get; set; } = "";
        public string Name { get; set; } = "";
        public string CharacterName { get; set; } = "";
    }

    public sealed class SeriesMetadata
    {
        public List<string> Genres { get; set; } = new();
        public string Description { get; set; } = "";
        public string Image { get; set; } = "";
        public string ReleaseYear { get; set; } = "";
        public List<CreditMetadata> Cast { get; set; } = new();
        public List<CreditMetadata> Crew { get; set; } = new();
    }

    public sealed class EpisodeMetadata
    {
        public string TmsId { get; set; } = "";
        public string OriginalAirDate { get; set; } = "";
        public List<string> Genres { get; set; } = new();
        public string Synopsis { get; set; } = "";
        public string Rating { get; set; } = "";
        public int Season { get; set; }
        public int Episode { get; set; }
        public string EpisodeTitle { get; set; } = "";
        public string ReleaseYear { get; set; } = "";
        public bool IsNew { get; set; }
        public bool IsLive { get; set; }
        public bool IsPremier { get; set; }
        public bool IsFinale { get; set; }
        public List<string> Tags { get; set; } = new();
    }

    private sealed class Channel
    {
        public required string SourceId;
        public required string ChannelNo;
        public required string CallSign;
        public string? Logo;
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
        public string? ReleaseYear;
        public string? TmsId;
        public string? SeriesId;
        public string? EpisodeTitle;
        public string? Icon;
        public bool IsGeneric;
        public string[] Filters = Array.Empty<string>();
        public string[] Tags = Array.Empty<string>();
        public string[] Flags = Array.Empty<string>();
    }

    public sealed class Builder
    {
        private const int MaxChannels = 5000;
        private const int MaxProgrammes = 500_000;
        private readonly Dictionary<string, Channel> _channels = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Programme> _programmes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, SeriesMetadata> _series = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, EpisodeMetadata> _episodes = new(StringComparer.OrdinalIgnoreCase);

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
                var channelLogo = NormalizeChannelLogo(Scalar(channel, "thumbnail"));
                if (callSign.Length == 0) callSign = "Chaîne " + sourceId;
                if (!_channels.TryGetValue(sourceId, out var known))
                {
                    known = new Channel { SourceId = sourceId, ChannelNo = channelNo, CallSign = callSign, Logo = channelLogo };
                    _channels[sourceId] = known;
                }
                else
                {
                    if (known.ChannelNo.Length == 0) known.ChannelNo = channelNo;
                    if (known.CallSign.StartsWith("Chaîne ", StringComparison.Ordinal) && callSign.Length > 0)
                        known.CallSign = callSign;
                    if (known.Logo == null && channelLogo != null) known.Logo = channelLogo;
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

                    var tmsId = program.ValueKind == JsonValueKind.Object
                        ? NormalizeTmsId(FirstNonEmpty(Scalar(program, "tmsId"), Scalar(program, "id")))
                        : "";
                    var seriesId = NormalizeSeriesId(FirstNonEmpty(
                        program.ValueKind == JsonValueKind.Object ? Scalar(program, "seriesId") : "",
                        Scalar(ev, "seriesId")));
                    var isGeneric = program.ValueKind == JsonValueKind.Object &&
                        (Scalar(program, "isGeneric").Trim() is "1" or "true" or "True" or "TRUE");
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
                        ReleaseYear = program.ValueKind == JsonValueKind.Object
                            ? Year(Scalar(program, "releaseYear")) : "",
                        TmsId = tmsId.Length == 0 ? null : tmsId,
                        SeriesId = seriesId.Length == 0 ? null : seriesId,
                        EpisodeTitle = null,
                        Icon = ThumbnailUrl(Scalar(ev, "thumbnail")),
                        IsGeneric = isGeneric,
                        Filters = ReadStringArray(ev, "filter", 8, 40, null),
                        Tags = ReadStringArray(ev, "tags", 12, 40, NormalizeTag),
                        Flags = ReadStringArray(ev, "flag", 8, 40, null)
                    };
                }
            }
        }

        public void AddOverviewDetails(string seriesId, string json)
        {
            var normalized = NormalizeSeriesId(seriesId);
            if (normalized.Length == 0) throw new FormatException("Identifiant de série TVTV invalide.");
            using var doc = Parse(json);
            var (series, episodes) = ParseOverviewDetails(doc.RootElement);
            AddSeriesMetadata(normalized, series);
            foreach (var episode in episodes) AddEpisodeMetadata(episode);
        }

        public void AddEpisodeGuide(string json)
        {
            using var doc = Parse(json);
            foreach (var episode in ParseEpisodeGuide(doc.RootElement))
                AddEpisodeMetadata(episode);
        }

        public void AddSeriesMetadata(string seriesId, SeriesMetadata metadata)
        {
            var normalized = NormalizeSeriesId(seriesId);
            if (normalized.Length == 0 || metadata == null) return;
            _series[normalized] = CloneSeries(metadata);
        }

        public void AddEpisodeMetadata(EpisodeMetadata episode)
        {
            if (episode == null) return;
            var key = NormalizeTmsId(episode.TmsId);
            if (key.Length == 0) return;
            if (_episodes.TryGetValue(key, out var existing))
            {
                var merged = MergeEpisodeMetadata(existing, episode);
                merged.TmsId = key;
                _episodes[key] = merged;
            }
            else
            {
                var copy = CloneEpisode(episode);
                copy.TmsId = key;
                _episodes[key] = copy;
            }
        }

        public IReadOnlyList<string> GetSeriesIds() =>
            _programmes.Values
                .Where(p => !p.IsGeneric && p.SeriesId is { Length: 10 } sid &&
                    (sid.StartsWith("SH", StringComparison.Ordinal) || sid.StartsWith("MV", StringComparison.Ordinal)))
                .Select(p => p.SeriesId!)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();

        public IReadOnlyList<string> GetProgrammeTmsIds() =>
            _programmes.Values
                .Where(p => !string.IsNullOrEmpty(p.TmsId))
                .Select(p => p.TmsId!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();

        public IReadOnlyList<EpisodeGuideTarget> GetEpisodeGuideTargets()
        {
            var groups = new Dictionary<(string SeriesId, int Season), HashSet<string>>();
            foreach (var p in _programmes.Values)
            {
                if (p.IsGeneric || p.SeriesId is not { Length: 10 } seriesId ||
                    !seriesId.StartsWith("SH", StringComparison.Ordinal) ||
                    p.TmsId is not { Length: 14 } tmsId ||
                    !tmsId.StartsWith("EP", StringComparison.Ordinal)) continue;
                var season = PositiveInt(p.Season);
                if (season == 0) continue;
                if (!groups.TryGetValue((seriesId, season), out var set))
                {
                    set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    groups[(seriesId, season)] = set;
                }
                set.Add(tmsId);
            }
            return groups
                .OrderBy(g => g.Key.SeriesId, StringComparer.Ordinal)
                .ThenBy(g => g.Key.Season)
                .Select(g => new EpisodeGuideTarget(
                    g.Key.SeriesId,
                    g.Key.Season.ToString(CultureInfo.InvariantCulture),
                    g.Value.OrderBy(t => t, StringComparer.Ordinal).ToList()))
                .ToList();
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
                var channelElement = new XElement("channel",
                    new XAttribute("id", "tvtv.ca." + channel.SourceId),
                    new XElement("display-name", label));
                if (!string.IsNullOrEmpty(channel.Logo))
                    channelElement.Add(new XElement("icon", new XAttribute("src", channel.Logo)));
                channelElements.Add(channelElement);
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

                var series = p.SeriesId != null && _series.TryGetValue(p.SeriesId, out var s) ? s : null;
                var episode = p.TmsId != null && _episodes.TryGetValue(p.TmsId, out var e) ? e : null;
                programmeElements.Add(BuildProgramme(p, series, episode));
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

        private XElement BuildProgramme(Programme p, SeriesMetadata? series, EpisodeMetadata? episode)
        {
            var season = PositiveInt(p.Season);
            if (season == 0 && episode != null && episode.Season > 0) season = episode.Season;
            var episodeNo = PositiveInt(p.Episode);
            if (episodeNo == 0 && episode != null && episode.Episode > 0) episodeNo = episode.Episode;
            var releaseYear = Year(p.ReleaseYear);
            if (releaseYear.Length == 0 && episode != null) releaseYear = Year(episode.ReleaseYear);
            if (releaseYear.Length == 0 && series != null) releaseYear = Year(series.ReleaseYear);

            var isMovie = (p.TmsId?.StartsWith("MV", StringComparison.Ordinal) ?? false) ||
                          p.Filters.Any(f => string.Equals(f, "filter-movie", StringComparison.OrdinalIgnoreCase));
            var isGeneric = p.IsGeneric;
            var isNew = HasToken(p.Flags, "New") || episode?.IsNew == true;
            var isLive = HasToken(p.Flags, "Live") || episode?.IsLive == true;
            var isPremier = HasToken(p.Flags, "Premiere") || HasToken(p.Flags, "Premier") ||
                            episode?.IsPremier == true;
            var isFinale = HasToken(p.Flags, "Finale") || episode?.IsFinale == true;
            var premiereCategory = season == 1 && episodeNo == 1 ? "Series Premiere" : "Season Premiere";
            const string finaleCategory = "Season Finale";

            var subtitle = p.SubTitle ?? "";
            if (subtitle.Length == 0 && episode != null) subtitle = Clean(episode.EpisodeTitle, 300);

            var description = "";
            if (episode != null) description = Clean(episode.Synopsis, 4000);
            if (description.Length == 0)
            {
                var gridDescription = p.Description ?? "";
                var seriesDescription = series != null ? Clean(series.Description, 4000) : "";
                description = seriesDescription.Length > gridDescription.Length
                    ? seriesDescription : gridDescription;
            }

            var seriesIcon = series != null && !string.IsNullOrWhiteSpace(series.Image)
                ? ThumbnailUrl(series.Image) : null;
            var icon = string.IsNullOrEmpty(p.Icon) ? seriesIcon : p.Icon;
            var secondaryIcon = !string.IsNullOrEmpty(p.Icon) && !string.IsNullOrEmpty(seriesIcon) &&
                                !string.Equals(p.Icon, seriesIcon, StringComparison.OrdinalIgnoreCase)
                ? seriesIcon : null;
            var rating = !string.IsNullOrEmpty(p.Rating)
                ? p.Rating
                : (episode != null ? Clean(episode.Rating, 40) : "");

            var genres = new List<string>();
            void AddGenre(string? raw)
            {
                var value = Clean(raw, 60);
                if (value.Length == 0 || genres.Count >= 16) return;
                if (genres.Any(g => string.Equals(g, value, StringComparison.OrdinalIgnoreCase))) return;
                genres.Add(value);
            }
            if (episode != null)
                foreach (var genre in episode.Genres) AddGenre(genre);
            if (series != null)
                foreach (var genre in series.Genres) AddGenre(genre);
            if (genres.Count == 0)
                foreach (var filter in p.Filters) AddGenre(FilterGenre(filter));
            if (isMovie) AddGenre("Movie");
            if (!isMovie && season > 0 && episodeNo > 0) AddGenre("Series");
            if (isLive) AddGenre("Live");
            if (isPremier) AddGenre(premiereCategory);
            if (isFinale) AddGenre(finaleCategory);

            var originalAirDate = episode != null ? ParseAirDate(episode.OriginalAirDate) : "";
            var dateText = "";
            if (!isMovie && originalAirDate.Length == 10)
                dateText = originalAirDate.Replace("-", "", StringComparison.Ordinal);
            else if (isMovie && releaseYear.Length == 4)
                dateText = releaseYear;

            var tags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var tag in p.Tags) tags.Add(NormalizeTag(tag));
            if (episode != null)
                foreach (var tag in episode.Tags) tags.Add(NormalizeTag(tag));
            var hasCc = tags.Contains("CC");
            var hasStereo = tags.Contains("Stereo");
            var hasDvs = tags.Contains("DVS");

            var programme = new XElement("programme",
                new XAttribute("start", XmltvTime(p.Start)),
                new XAttribute("stop", XmltvTime(p.Stop)),
                new XAttribute("channel", "tvtv.ca." + p.SourceId),
                new XElement("title", p.Title));
            if (!string.IsNullOrEmpty(subtitle)) programme.Add(new XElement("sub-title", subtitle));
            if (!string.IsNullOrEmpty(description)) programme.Add(new XElement("desc", description));

            if (series != null)
            {
                var credits = BuildCredits(series);
                if (credits.Count > 0) programme.Add(new XElement("credits", credits));
            }
            if (dateText.Length > 0) programme.Add(new XElement("date", dateText));
            foreach (var genre in genres)
                programme.Add(new XElement("category", genre));
            if (!string.IsNullOrEmpty(icon))
                programme.Add(new XElement("icon", new XAttribute("src", icon)));
            if (!string.IsNullOrEmpty(secondaryIcon))
                programme.Add(new XElement("icon", new XAttribute("src", secondaryIcon)));

            var tmsId = p.TmsId ?? "";
            var ddProgId = DdProgId(tmsId);
            if (ddProgId.Length > 0)
                programme.Add(new XElement("episode-num", new XAttribute("system", "dd_progid"), ddProgId));
            else if (tmsId.Length > 0)
                programme.Add(new XElement("episode-num", new XAttribute("system", "tms"), tmsId));
            if (season > 0 && episodeNo > 0)
            {
                var ns = (season - 1).ToString(CultureInfo.InvariantCulture) + "." +
                         (episodeNo - 1).ToString(CultureInfo.InvariantCulture) + ".";
                programme.Add(new XElement("episode-num", new XAttribute("system", "xmltv_ns"), ns));
                programme.Add(new XElement("episode-num", new XAttribute("system", "onscreen"),
                    $"S{season:00}E{episodeNo:00}"));
            }

            if (hasStereo || hasDvs)
            {
                var audio = new XElement("audio");
                if (hasStereo) audio.Add(new XElement("stereo", "stereo"));
                if (hasDvs) audio.Add(new XElement("description", "DVS"));
                programme.Add(audio);
            }
            if (isPremier) programme.Add(new XElement("premiere", premiereCategory));
            if (isFinale) programme.Add(new XElement("last-chance", finaleCategory));
            if (isNew)
                programme.Add(new XElement("new"));
            else if (!isGeneric && !isMovie &&
                     (tmsId.StartsWith("EP", StringComparison.Ordinal) ||
                      tmsId.StartsWith("SH", StringComparison.Ordinal)))
            {
                var previouslyShown = new XElement("previously-shown");
                if (originalAirDate.Length == 10)
                    previouslyShown.SetAttributeValue("start",
                        originalAirDate.Replace("-", "", StringComparison.Ordinal) + "000000");
                programme.Add(previouslyShown);
            }
            if (hasCc)
                programme.Add(new XElement("subtitles", new XAttribute("type", "teletext")));
            if (!string.IsNullOrEmpty(rating))
                programme.Add(new XElement("rating", new XElement("value", rating)));
            return programme;
        }

        private static List<XElement> BuildCredits(SeriesMetadata series)
        {
            var credits = new List<XElement>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(string tag, string? rawName, string? rawRole = null)
            {
                var name = Clean(rawName, 120);
                if (name.Length == 0 || credits.Count >= 80) return;
                var role = tag == "actor" ? Clean(rawRole, 120) : "";
                var key = tag + "|" + role + "|" + name;
                if (!seen.Add(key)) return;
                var element = new XElement(tag, name);
                if (role.Length > 0) element.SetAttributeValue("role", role);
                credits.Add(element);
            }
            static string RoleOf(CreditMetadata c) => (c.Role ?? "").Trim().ToLowerInvariant();

            foreach (var c in series.Crew)
                if (RoleOf(c).Contains("director", StringComparison.Ordinal)) Add("director", c.Name);
            foreach (var c in series.Cast)
            {
                var role = RoleOf(c);
                if (role.Contains("host", StringComparison.Ordinal) ||
                    role.Contains("presenter", StringComparison.Ordinal)) continue;
                if (role.Contains("guest", StringComparison.Ordinal)) Add("guest", c.Name);
                else Add("actor", c.Name, c.CharacterName);
            }
            foreach (var c in series.Crew)
            {
                var role = RoleOf(c);
                if (role.Contains("writer", StringComparison.Ordinal) ||
                    role.Contains("written", StringComparison.Ordinal) ||
                    role.Contains("teleplay", StringComparison.Ordinal))
                    Add("writer", c.Name);
            }
            foreach (var c in series.Crew)
                if (RoleOf(c).Contains("producer", StringComparison.Ordinal)) Add("producer", c.Name);
            foreach (var c in series.Cast)
            {
                var role = RoleOf(c);
                if (role.Contains("host", StringComparison.Ordinal) ||
                    role.Contains("presenter", StringComparison.Ordinal))
                    Add("presenter", c.Name);
            }
            foreach (var c in series.Crew)
            {
                var role = RoleOf(c);
                if (role.Contains("composer", StringComparison.Ordinal) ||
                    role.Contains("music", StringComparison.Ordinal))
                    Add("composer", c.Name);
            }
            return credits;
        }
    }

    public static BuildResult Parse(string json, string? generator = null)
    {
        var builder = new Builder();
        builder.AddGridJson(json);
        return builder.Build(generator);
    }

    public static (SeriesMetadata Series, List<EpisodeMetadata> Episodes) ParseOverviewDetails(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            throw new FormatException("Réponse TVTV invalide : détails de série absents.");
        var series = new SeriesMetadata
        {
            Description = Clean(ScalarCi(root, "seriesDescription"), 4000),
            Image = Clean(ScalarCi(root, "seriesImage"), 200),
            ReleaseYear = Year(ScalarCi(root, "releaseYear"))
        };
        AddDelimited(series.Genres, ScalarCi(root, "seriesGenres"), '|', 12, 60, null);

        JsonElement overviewTab = default;
        if (TryPropertyCi(root, "overviewTab", out var tab) && tab.ValueKind == JsonValueKind.Object)
            overviewTab = tab;

        void AddCredits(JsonElement listElement, List<CreditMetadata> target)
        {
            if (listElement.ValueKind != JsonValueKind.Array) return;
            foreach (var item in listElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || target.Count >= 40) continue;
                var name = Clean(ScalarCi(item, "name"), 120);
                if (name.Length == 0) continue;
                var role = Clean(ScalarCi(item, "role"), 60);
                var character = Clean(ScalarCi(item, "characterName"), 120);
                if (target.Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase) &&
                                    string.Equals(c.Role, role, StringComparison.OrdinalIgnoreCase) &&
                                    string.Equals(c.CharacterName, character, StringComparison.OrdinalIgnoreCase)))
                    continue;
                target.Add(new CreditMetadata { Role = role, Name = name, CharacterName = character });
            }
        }

        JsonElement cast = default, crew = default;
        var hasCast = false;
        var hasCrew = false;
        if (overviewTab.ValueKind == JsonValueKind.Object)
        {
            if (TryPropertyCi(overviewTab, "cast", out var c) && c.ValueKind == JsonValueKind.Array)
            {
                cast = c; hasCast = true;
            }
            if (TryPropertyCi(overviewTab, "crew", out var cr) && cr.ValueKind == JsonValueKind.Array)
            {
                crew = cr; hasCrew = true;
            }
        }
        if (!hasCast && TryPropertyCi(root, "cast", out var rootCast) && rootCast.ValueKind == JsonValueKind.Array)
            cast = rootCast;
        if (!hasCrew && TryPropertyCi(root, "crew", out var rootCrew) && rootCrew.ValueKind == JsonValueKind.Array)
            crew = rootCrew;
        if (cast.ValueKind == JsonValueKind.Array) AddCredits(cast, series.Cast);
        if (crew.ValueKind == JsonValueKind.Array) AddCredits(crew, series.Crew);

        var episodes = new List<EpisodeMetadata>();
        var byId = new Dictionary<string, EpisodeMetadata>(StringComparer.OrdinalIgnoreCase);
        void AddEpisode(JsonElement element)
        {
            var parsed = ParseEpisodeElement(element);
            if (parsed == null) return;
            if (byId.TryGetValue(parsed.TmsId, out var existing))
                byId[parsed.TmsId] = MergeEpisodeMetadata(existing, parsed);
            else
            {
                byId[parsed.TmsId] = parsed;
                episodes.Add(parsed);
            }
        }
        if (TryPropertyCi(root, "upcomingEpisodeTab", out var upcoming) && upcoming.ValueKind == JsonValueKind.Array)
            foreach (var item in upcoming.EnumerateArray()) AddEpisode(item);
        if (overviewTab.ValueKind == JsonValueKind.Object &&
            TryPropertyCi(overviewTab, "upcomingEpisode", out var one) && one.ValueKind == JsonValueKind.Object)
            AddEpisode(one);
        return (series, episodes);
    }

    public static List<EpisodeMetadata> ParseEpisodeGuide(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !TryPropertyCi(root, "episodeGuideTab", out var tab) || tab.ValueKind != JsonValueKind.Object)
            throw new FormatException("Réponse TVTV invalide : guide des épisodes absent.");
        var episodes = new List<EpisodeMetadata>();
        var byId = new Dictionary<string, EpisodeMetadata>(StringComparer.OrdinalIgnoreCase);
        void AddSeason(JsonElement season)
        {
            if (season.ValueKind != JsonValueKind.Object ||
                !TryPropertyCi(season, "episodes", out var list) || list.ValueKind != JsonValueKind.Array)
                return;
            foreach (var item in list.EnumerateArray())
            {
                if (episodes.Count >= 1000) return;
                var parsed = ParseEpisodeElement(item);
                if (parsed == null) continue;
                if (byId.TryGetValue(parsed.TmsId, out var existing))
                    byId[parsed.TmsId] = MergeEpisodeMetadata(existing, parsed);
                else
                {
                    byId[parsed.TmsId] = parsed;
                    episodes.Add(parsed);
                }
            }
        }
        if (TryPropertyCi(tab, "season", out var seasonElement))
        {
            if (seasonElement.ValueKind == JsonValueKind.Array)
                foreach (var item in seasonElement.EnumerateArray()) AddSeason(item);
            else AddSeason(seasonElement);
        }
        if (TryPropertyCi(tab, "seasons", out var seasons) && seasons.ValueKind == JsonValueKind.Array)
            foreach (var item in seasons.EnumerateArray())
                if (item.ValueKind == JsonValueKind.Object) AddSeason(item);
        return episodes;
    }

    public static EpisodeMetadata MergeEpisodeMetadata(EpisodeMetadata? current, EpisodeMetadata update)
    {
        var existing = current ?? new EpisodeMetadata();
        var merged = CloneEpisode(existing);
        if (update == null) return merged;
        if (!string.IsNullOrWhiteSpace(update.TmsId)) merged.TmsId = NormalizeTmsId(update.TmsId);
        if (!string.IsNullOrWhiteSpace(update.OriginalAirDate)) merged.OriginalAirDate = ParseAirDate(update.OriginalAirDate);
        if (!string.IsNullOrWhiteSpace(update.Synopsis)) merged.Synopsis = Clean(update.Synopsis, 4000);
        if (!string.IsNullOrWhiteSpace(update.Rating)) merged.Rating = Clean(update.Rating, 40);
        if (update.Season > 0) merged.Season = update.Season;
        if (update.Episode > 0) merged.Episode = update.Episode;
        if (!string.IsNullOrWhiteSpace(update.EpisodeTitle)) merged.EpisodeTitle = Clean(update.EpisodeTitle, 300);
        if (!string.IsNullOrWhiteSpace(update.ReleaseYear)) merged.ReleaseYear = Year(update.ReleaseYear);
        merged.IsNew |= update.IsNew;
        merged.IsLive |= update.IsLive;
        merged.IsPremier |= update.IsPremier;
        merged.IsFinale |= update.IsFinale;
        foreach (var genre in update.Genres ?? new List<string>())
        {
            var value = Clean(genre, 60);
            if (value.Length > 0 && !merged.Genres.Any(g => string.Equals(g, value, StringComparison.OrdinalIgnoreCase)))
                merged.Genres.Add(value);
        }
        foreach (var tag in update.Tags ?? new List<string>())
        {
            var value = NormalizeTag(tag);
            if (value.Length > 0 && !merged.Tags.Any(t => string.Equals(t, value, StringComparison.OrdinalIgnoreCase)))
                merged.Tags.Add(value);
        }
        return merged;
    }

    public static SeriesMetadata CloneSeries(SeriesMetadata source) => new()
    {
        Genres = source.Genres?.ToList() ?? new List<string>(),
        Description = source.Description ?? "",
        Image = source.Image ?? "",
        ReleaseYear = source.ReleaseYear ?? "",
        Cast = (source.Cast ?? new List<CreditMetadata>()).Select(c => new CreditMetadata
        {
            Role = c.Role ?? "", Name = c.Name ?? "", CharacterName = c.CharacterName ?? ""
        }).ToList(),
        Crew = (source.Crew ?? new List<CreditMetadata>()).Select(c => new CreditMetadata
        {
            Role = c.Role ?? "", Name = c.Name ?? "", CharacterName = c.CharacterName ?? ""
        }).ToList()
    };

    public static EpisodeMetadata CloneEpisode(EpisodeMetadata source) => new()
    {
        TmsId = source.TmsId ?? "",
        OriginalAirDate = source.OriginalAirDate ?? "",
        Genres = source.Genres?.ToList() ?? new List<string>(),
        Synopsis = source.Synopsis ?? "",
        Rating = source.Rating ?? "",
        Season = source.Season,
        Episode = source.Episode,
        EpisodeTitle = source.EpisodeTitle ?? "",
        ReleaseYear = source.ReleaseYear ?? "",
        IsNew = source.IsNew,
        IsLive = source.IsLive,
        IsPremier = source.IsPremier,
        IsFinale = source.IsFinale,
        Tags = source.Tags?.ToList() ?? new List<string>()
    };

    private static EpisodeMetadata? ParseEpisodeElement(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        var tmsId = NormalizeTmsId(FirstNonEmpty(ScalarCi(element, "tmsID"), ScalarCi(element, "tmsId")));
        if (tmsId.Length == 0) return null;
        var episode = new EpisodeMetadata
        {
            TmsId = tmsId,
            OriginalAirDate = ParseAirDate(ScalarCi(element, "originalAirDate")),
            Synopsis = Clean(FirstNonEmpty(ScalarCi(element, "synopsis"), ScalarCi(element, "description")), 4000),
            Rating = Clean(FirstNonEmpty(ScalarCi(element, "displayRating"), ScalarCi(element, "rating")), 40),
            Season = PositiveInt(FirstNonEmpty(ScalarCi(element, "seasonNumber"), ScalarCi(element, "season"))),
            Episode = PositiveInt(FirstNonEmpty(ScalarCi(element, "episodeNumber"), ScalarCi(element, "episode"))),
            EpisodeTitle = Clean(ScalarCi(element, "episodeTitle"), 300),
            ReleaseYear = Year(ScalarCi(element, "releaseYear")),
            IsNew = BoolScalar(element, "isNew"),
            IsLive = BoolScalar(element, "isLive"),
            IsPremier = BoolScalar(element, "isPremier"),
            IsFinale = BoolScalar(element, "isFinale")
        };
        AddDelimited(episode.Genres, ScalarCi(element, "programGenres"), '|', 12, 60, null);
        if (episode.Genres.Count == 0)
            AddDelimited(episode.Genres, ScalarCi(element, "genres"), '|', 12, 60, null);
        if (TryPropertyCi(element, "tags", out var tagsElement))
        {
            if (tagsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var tag in tagsElement.EnumerateArray())
                    if (tag.ValueKind == JsonValueKind.String) AddTag(episode.Tags, tag.GetString());
            }
            else if (tagsElement.ValueKind == JsonValueKind.String)
            {
                AddTag(episode.Tags, tagsElement.GetString());
            }
        }
        return episode;
    }

    private static void AddTag(List<string> target, string? raw)
    {
        if (raw == null) return;
        foreach (var part in raw.Split(new[] { '|', ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var tokens = part.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            foreach (var token in tokens) AddDelimited(target, token, '|', 12, 40, NormalizeTag);
        }
    }

    private static void AddDelimited(List<string> target, string raw, char separator, int maxCount,
        int maxLength, Func<string, string>? transform, params char[] extraSeparators)
    {
        if (string.IsNullOrWhiteSpace(raw)) return;
        IEnumerable<string> parts = raw.Split(new[] { separator }.Concat(extraSeparators).ToArray());
        foreach (var part in parts)
        {
            if (target.Count >= maxCount) return;
            var value = Clean(transform != null ? transform(part) : part, maxLength);
            if (value.Length == 0) continue;
            if (target.Any(t => string.Equals(t, value, StringComparison.OrdinalIgnoreCase))) continue;
            target.Add(value);
        }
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

    private static string ScalarCi(JsonElement obj, string key)
    {
        if (obj.ValueKind != JsonValueKind.Object || !TryPropertyCi(obj, key, out var value)) return "";
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? "",
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => ""
        };
    }

    private static bool TryPropertyCi(JsonElement obj, string key, out JsonElement value)
    {
        if (obj.ValueKind == JsonValueKind.Object)
        {
            if (obj.TryGetProperty(key, out value)) return true;
            foreach (var property in obj.EnumerateObject())
            {
                if (string.Equals(property.Name, key, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }
        value = default;
        return false;
    }

    private static bool BoolScalar(JsonElement obj, string key)
    {
        if (!TryPropertyCi(obj, key, out var value)) return false;
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => bool.TryParse(value.GetString(), out var b) && b,
            _ => false
        };
    }

    private static bool HasToken(IEnumerable<string> values, string token) =>
        values.Any(v => string.Equals(v?.Trim(), token, StringComparison.OrdinalIgnoreCase));

    private static string FirstNonEmpty(params string[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "";

    private static bool IsSourceId(string value) =>
        value.Length is > 0 and <= 16 && value.All(char.IsAsciiDigit);

    private static bool IsTmsIdLike(string value)
    {
        if (value.Length is < 10 or > 20 || !char.IsAsciiLetter(value[0]) || !char.IsAsciiLetter(value[1]))
            return false;
        for (var i = 2; i < value.Length; i++)
            if (!char.IsAsciiDigit(value[i])) return false;
        return true;
    }

    private static string NormalizeTmsId(string? value)
    {
        var normalized = Clean(value, 24).ToUpperInvariant();
        return IsTmsIdLike(normalized) ? normalized : "";
    }

    private static string NormalizeSeriesId(string? value)
    {
        var normalized = NormalizeTmsId(value);
        return normalized.Length == 10 &&
               (normalized.StartsWith("SH", StringComparison.Ordinal) ||
                normalized.StartsWith("MV", StringComparison.Ordinal))
            ? normalized : "";
    }

    private static bool TryTime(string value, out DateTimeOffset time) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out time);

    internal static string? ThumbnailUrl(string? raw) =>
        TvtvArtworkService.BuildThumbnailUrl(raw);

    internal static string? NormalizeChannelLogo(string? raw) =>
        XmltvChannelTools.NormalizeLogoUrl(raw);

    private static string Digits(string value)
    {
        var digits = value.Trim();
        return digits.Length is > 0 and <= 4 && digits.All(char.IsAsciiDigit) ? digits : "";
    }

    private static int PositiveInt(string? value)
    {
        var digits = Digits(value ?? "");
        if (digits.Length == 0) return 0;
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
            ? number : 0;
    }

    private static string Year(string? value)
    {
        var digits = Digits(value ?? "");
        if (digits.Length != 4 || digits == "0000") return "";
        return int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture) is >= 1800 and <= 2200
            ? digits : "";
    }

    private static string ParseAirDate(string? raw)
    {
        var value = (raw ?? "").Trim();
        if (value.Length < 10) return "";
        if (!DateOnly.TryParseExact(value[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date) || date.Year < 1800)
            return "";
        return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string NormalizeTag(string? raw)
    {
        var value = Clean(raw, 40);
        if (value.Equals("CC", StringComparison.OrdinalIgnoreCase)) return "CC";
        if (value.Equals("Stereo", StringComparison.OrdinalIgnoreCase)) return "Stereo";
        if (value.Equals("DVS", StringComparison.OrdinalIgnoreCase)) return "DVS";
        return value;
    }

    private static string FilterGenre(string raw)
    {
        var value = Clean(raw, 40);
        if (value.StartsWith("filter-", StringComparison.OrdinalIgnoreCase)) value = value[7..];
        value = value.Replace('-', ' ').Trim();
        if (value.Length == 0) return "";
        return char.ToUpperInvariant(value[0]) + value[1..];
    }

    private static string DdProgId(string tmsId)
    {
        if (tmsId.Length != 14) return "";
        var prefix = tmsId[..10];
        var suffix = tmsId[10..];
        if (!IsTmsIdLike(prefix) || prefix.Length != 10 || !suffix.All(char.IsAsciiDigit)) return "";
        return prefix + "." + suffix;
    }

    private static string[] ReadStringArray(JsonElement obj, string key, int maxCount, int maxLength,
        Func<string, string>? transform)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(key, out var value) ||
            value.ValueKind != JsonValueKind.Array)
            return Array.Empty<string>();
        var list = new List<string>();
        foreach (var item in value.EnumerateArray())
        {
            if (list.Count >= maxCount) break;
            if (item.ValueKind != JsonValueKind.String) continue;
            var raw = item.GetString() ?? "";
            var cleaned = Clean(transform != null ? transform(raw) : raw, maxLength);
            if (cleaned.Length == 0) continue;
            if (list.Any(x => string.Equals(x, cleaned, StringComparison.OrdinalIgnoreCase))) continue;
            list.Add(cleaned);
        }
        return list.ToArray();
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
