using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// "TVTV.ca" artwork source for Smart Artwork Search. TVTV.ca listings are Gracenote/TMS
/// grids; each event carries a TMS thumbnail id that maps to an allow-listed
/// https://zpmc.tmsimg.com/assets/... image. The configured TVTV.ca guide (tvtv.xml) tells
/// us which 6-hour grid windows contain the searched title, so only those chunks are fetched.
/// </summary>
public sealed class TvtvArtworkService
{
    private const int CacheTtlMs = 10 * 60 * 1000;
    private const int MaxSuggestions = 12;
    private const int MaxTitleQuery = 160;
    private const int MaxGuideBytes = 192 * 1024 * 1024;
    private const int MaxGridChunkBytes = 24 * 1024 * 1024;
    private const int MaxChunksPerQuery = 6;
    private const int MaxFallbackChunks = 8;
    private const int ChunkHours = 6;
    private const int MaxParallelFetches = 4;
    private const int MaxEventRowsPerChunk = 20_000;
    private const string UserAgent = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    private const string AssetPrefix = "https://zpmc.tmsimg.com/assets/";
    private const string WebsiteAssetBase = "https://www.tvtv.ca/api/v2/gn/pi/assets/";
    private const string WebsiteDialogBase = "https://www.tvtv.ca/dlg/program?id=";
    private const int MaxWebsiteFetchesPerQuery = 4;
    private const int WebsiteCacheHours = 24;
    private static readonly TimeSpan WebsiteBlockedDuration = TimeSpan.FromMinutes(15);

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly Regex ThumbnailIdPattern = new(
        @"^[A-Za-z0-9][A-Za-z0-9_-]{0,79}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex WebsiteAssetPattern = new(
        @"(?:src|url)=[""']/api/v2/gn/pi/assets/([A-Za-z0-9][A-Za-z0-9._-]*\.(?:jpg|jpeg|png|webp))[""']",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TmsIdPattern = new(
        @"^[A-Za-z0-9][A-Za-z0-9_-]{3,39}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly PortalConfig _config;
    private readonly EpgSettings _settings;
    private readonly HttpClient _http;
    private readonly XmltvArtworkService _localArtwork;
    private readonly object _gate = new();
    private readonly object _websiteGate = new();
    private readonly Dictionary<string, WebsiteArtworkEntry> _websiteCache = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset _websiteBlockedUntil = DateTimeOffset.MinValue;
    private GuideIndex? _indexCache;

    private sealed class WebsiteArtworkEntry
    {
        public string? Url { get; set; }
        public DateTimeOffset FetchedUtc { get; set; }
    }

    private sealed class GuideIndex
    {
        public required long LoadedAt { get; init; }
        public required DateTime FileMtimeUtc { get; init; }
        public required long FileLength { get; init; }
        public required List<GuideProgramme> Programmes { get; init; }
    }

    private readonly record struct GuideProgramme(string NormalizedTitle, DateTimeOffset Start);
    private readonly record struct EventRow(string NormalizedTitle, string Url, string Start, string TmsId);
    private sealed record Suggestion(string Url, string Preview, int Count, string LastSeen);

    public TvtvArtworkService(PortalConfig config, EpgSettings settings) : this(config, settings, null)
    {
    }

    internal TvtvArtworkService(PortalConfig config, EpgSettings settings, HttpMessageHandler? handler)
    {
        _config = config;
        _settings = settings;
        handler ??= new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
        };
        _http = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(25),
        };
        _localArtwork = new XmltvArtworkService(GuidePath, "tvtv", _http);
    }

    private string GuidePath => _settings.TvtvXmltvPath;

    internal static string? BuildThumbnailUrl(string? raw)
    {
        var value = (raw ?? "").Trim();
        if (value.Length == 0) return null;
        if (value.StartsWith("//", StringComparison.Ordinal)) value = "https:" + value;
        if (value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return GridSuggestionsService.TryValidatePreviewUrl(value, out _) ? value : null;
        if (!ThumbnailIdPattern.IsMatch(value) || value.Contains("..", StringComparison.Ordinal)) return null;
        var url = AssetPrefix + value + ".jpg";
        return GridSuggestionsService.TryValidateAssetUrl(url, out _) ? url : null;
    }

    private static bool IsConfigured(EpgOptions options) =>
        options.Enabled && options.Source == EpgSettings.TvtvSource &&
        options.PostalCode.Length > 0 && options.Reception.Length > 0 &&
        options.LineupId.Length > 0 && options.HeadendId.Length > 0;

    private static long ChunkEpoch(DateTimeOffset time)
    {
        var utc = time.ToUniversalTime();
        var start = new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour / ChunkHours * ChunkHours, 0, 0, TimeSpan.Zero);
        return start.ToUnixTimeSeconds();
    }

    private static bool TryParseStart(string? raw, out DateTimeOffset start)
    {
        start = default;
        var value = (raw ?? "").Trim();
        if (value.Length == 0) return false;
        if (value.Length >= 14 && DateTimeOffset.TryParseExact(value[..14], "yyyyMMddHHmmss",
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out start))
            return true;
        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out start);
    }

    private async Task<GuideIndex?> LoadIndexAsync(CancellationToken ct)
    {
        FileInfo fi;
        try
        {
            fi = new FileInfo(GuidePath);
            if (!fi.Exists) return null;
        }
        catch
        {
            return null;
        }

        lock (_gate)
        {
            if (_indexCache != null &&
                Environment.TickCount64 - _indexCache.LoadedAt < CacheTtlMs &&
                _indexCache.FileLength == fi.Length &&
                _indexCache.FileMtimeUtc == fi.LastWriteTimeUtc)
                return _indexCache;
        }

        var programmes = new List<GuideProgramme>();
        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                IgnoreComments = true,
                IgnoreWhitespace = true,
                IgnoreProcessingInstructions = true,
                MaxCharactersInDocument = MaxGuideBytes,
            };
            await using var stream = new FileStream(GuidePath, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, 64 * 1024, useAsync: true);
            using var reader = XmlReader.Create(stream, settings);
            reader.MoveToContent();
            while (!reader.EOF)
            {
                ct.ThrowIfCancellationRequested();
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "programme")
                {
                    if (XNode.ReadFrom(reader) is XElement programme)
                    {
                        var title = programme.Element("title")?.Value ?? "";
                        var normalized = GridSuggestionsService.NormalizeTitle(title);
                        if (normalized.Length > 0 && TryParseStart(programme.Attribute("start")?.Value, out var start))
                            programmes.Add(new GuideProgramme(normalized, start));
                    }
                    continue;
                }
                reader.Read();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException
                                      or FormatException or InvalidOperationException)
        {
            return null;
        }

        var entry = new GuideIndex
        {
            LoadedAt = Environment.TickCount64,
            FileMtimeUtc = fi.LastWriteTimeUtc,
            FileLength = fi.Length,
            Programmes = programmes,
        };
        lock (_gate) { _indexCache = entry; }
        return entry;
    }

    private static List<GuideProgramme> MatchProgrammes(List<GuideProgramme> programmes, string normalized)
    {
        var exact = programmes.Where(p => p.NormalizedTitle == normalized).ToList();
        if (exact.Count > 0) return exact;
        var prefix = programmes.Where(p => p.NormalizedTitle.StartsWith(normalized, StringComparison.Ordinal)).ToList();
        if (prefix.Count > 0) return prefix;
        if (normalized.Length < 3) return new List<GuideProgramme>();
        return programmes.Where(p => p.NormalizedTitle.Contains(normalized, StringComparison.Ordinal)).ToList();
    }

    private static Dictionary<string, object?> Unavailable(string messageKey = "tvtv.unavailable") => new(StringComparer.Ordinal)
    {
        ["available"] = false,
        ["suggestions"] = new List<Dictionary<string, object?>>(),
        ["messageKey"] = messageKey,
        ["message"] = PortalI18n.T(messageKey),
    };

    private static List<EventRow> MatchRows(IEnumerable<EventRow> rows, string normalized)
    {
        var list = rows as IList<EventRow> ?? rows.ToList();
        var matched = list.Where(r => r.NormalizedTitle == normalized).ToList();
        if (matched.Count == 0)
            matched = list.Where(r => r.NormalizedTitle.StartsWith(normalized, StringComparison.Ordinal)).ToList();
        if (matched.Count == 0 && normalized.Length >= 3)
            matched = list.Where(r => r.NormalizedTitle.Contains(normalized, StringComparison.Ordinal)).ToList();
        return matched;
    }

    private static List<Suggestion> BuildSuggestions(IEnumerable<EventRow> rows, string normalized)
    {
        var suggestions = MatchRows(rows, normalized)
            .GroupBy(r => r.Url, StringComparer.Ordinal)
            .Select(g => new Suggestion(
                g.Key,
                "api/tvtv/preview?url=" + Uri.EscapeDataString(g.Key),
                g.Count(),
                g.Select(x => x.Start).DefaultIfEmpty("").Max(StringComparer.Ordinal) ?? ""))
            .OrderByDescending(x => x.Count)
            .ThenByDescending(x => x.LastSeen, StringComparer.Ordinal)
            .ThenBy(x => x.Url, StringComparer.Ordinal)
            .Take(MaxSuggestions)
            .ToList();
        return suggestions;
    }

    private static List<Suggestion> ReadLocalSuggestions(Dictionary<string, object?> local)
    {
        var result = new List<Suggestion>();
        if (!local.TryGetValue("suggestions", out var value) || value is not List<Dictionary<string, object?>> list)
            return result;
        foreach (var item in list)
        {
            if (item == null) continue;
            var url = item.TryGetValue("url", out var u) ? u as string ?? "" : "";
            if (url.Length == 0 || !GridSuggestionsService.TryValidatePreviewUrl(url, out _)) continue;
            var preview = item.TryGetValue("preview", out var p) ? p as string ?? "" : "";
            if (preview.Length == 0) preview = "api/tvtv/preview?url=" + Uri.EscapeDataString(url);
            var count = item.TryGetValue("count", out var c) && c is int n ? n : 0;
            var last = item.TryGetValue("lastSeen", out var l) ? l as string ?? "" : "";
            result.Add(new Suggestion(url, preview, count, last));
        }
        return result;
    }

    private static string AssetKey(string url)
    {
        var name = url;
        var slash = name.LastIndexOf('/');
        if (slash >= 0) name = name[(slash + 1)..];
        var query = name.IndexOfAny(new[] { '?', '#' });
        if (query >= 0) name = name[..query];
        return name.ToLowerInvariant();
    }

    private static List<Suggestion> MergeSuggestions(params IEnumerable<Suggestion>[] groups)
    {
        var merged = new List<Suggestion>();
        var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenAssets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in groups)
        {
            foreach (var item in group)
            {
                if (merged.Count >= MaxSuggestions) return merged;
                if (!seenUrls.Add(item.Url)) continue;
                var assetKey = AssetKey(item.Url);
                if (assetKey.Length > 0 && !seenAssets.Add(assetKey)) continue;
                merged.Add(item);
            }
        }
        return merged;
    }

    private async Task<List<Suggestion>> BuildWebsiteSuggestionsAsync(
        IReadOnlyList<EventRow> rows, string normalized, CancellationToken ct)
    {
        var matched = MatchRows(rows, normalized);
        if (matched.Count == 0) return new List<Suggestion>();
        var targets = matched
            .Where(r => TmsIdPattern.IsMatch(r.TmsId ?? ""))
            .GroupBy(r => r.TmsId, StringComparer.OrdinalIgnoreCase)
            .Select(g => new { TmsId = g.Key, Count = g.Count(), Last = g.Select(x => x.Start).DefaultIfEmpty("").Max(StringComparer.Ordinal) ?? "" })
            .OrderByDescending(x => x.Count)
            .ThenByDescending(x => x.Last, StringComparer.Ordinal)
            .Take(MaxWebsiteFetchesPerQuery)
            .ToList();
        var suggestions = new List<Suggestion>();
        foreach (var target in targets)
        {
            var websiteUrl = await GetWebsiteArtworkAsync(target.TmsId, ct).ConfigureAwait(false);
            if (string.IsNullOrEmpty(websiteUrl)) continue;
            suggestions.Add(new Suggestion(
                websiteUrl,
                "api/tvtv/preview?url=" + Uri.EscapeDataString(websiteUrl),
                target.Count,
                target.Last));
        }
        return suggestions;
    }

    private async Task<string?> GetWebsiteArtworkAsync(string tmsId, CancellationToken ct)
    {
        var trimmed = (tmsId ?? "").Trim();
        if (!TmsIdPattern.IsMatch(trimmed)) return null;
        var key = trimmed.ToUpperInvariant();
        var now = DateTimeOffset.UtcNow;
        lock (_websiteGate)
        {
            if (now < _websiteBlockedUntil) return null;
            if (_websiteCache.TryGetValue(key, out var cached) &&
                cached.FetchedUtc > now.AddHours(-WebsiteCacheHours))
                return cached.Url;
        }
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linked.CancelAfter(TimeSpan.FromSeconds(9));
        string? resolved = null;
        var fetched = DateTimeOffset.UtcNow;
        var blocked = false;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, WebsiteDialogBase + Uri.EscapeDataString(trimmed));
            req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml");
            req.Headers.TryAddWithoutValidation("Accept-Language", "fr-CA,fr;q=0.9,en;q=0.8");
            req.Headers.TryAddWithoutValidation("HX-Request", "true");
            req.Headers.TryAddWithoutValidation("Referer", "https://www.tvtv.ca/");
            using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(false);
            if (res.StatusCode == HttpStatusCode.TooManyRequests)
            {
                blocked = true;
            }
            else if (res.IsSuccessStatusCode)
            {
                await using var stream = await res.Content.ReadAsStreamAsync(linked.Token).ConfigureAwait(false);
                using var reader = new StreamReader(stream, Encoding.UTF8);
                var html = await reader.ReadToEndAsync(linked.Token).ConfigureAwait(false);
                if (html.Length > 250_000) html = html[..250_000];
                var match = WebsiteAssetPattern.Match(html);
                if (match.Success)
                {
                    var candidate = WebsiteAssetBase + match.Groups[1].Value;
                    if (GridSuggestionsService.TryValidateTvtvWebsiteAssetUrl(candidate, out _))
                        resolved = candidate;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
        {
            resolved = null;
        }
        lock (_websiteGate)
        {
            if (blocked) _websiteBlockedUntil = DateTimeOffset.UtcNow.Add(WebsiteBlockedDuration);
            else _websiteCache[key] = new WebsiteArtworkEntry { Url = resolved, FetchedUtc = fetched };
        }
        return resolved;
    }

    private static Dictionary<string, object?> SerializeSuggestions(List<Suggestion> suggestions) =>
        new(StringComparer.Ordinal)
        {
            ["available"] = true,
            ["suggestions"] = suggestions.Select(x => new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["url"] = x.Url,
                ["preview"] = x.Preview,
                ["count"] = x.Count,
                ["lastSeen"] = x.LastSeen,
            }).ToList(),
        };

    internal async Task<Dictionary<string, object?>> GetSuggestionsAsync(string? query, CancellationToken ct = default)
    {
        var raw = (query ?? "").Trim();
        if (raw.Length == 0 || raw.Length > MaxTitleQuery)
            throw new HttpError(400, PortalI18n.T("tvtv.titleInvalid"));

        var normalized = GridSuggestionsService.NormalizeTitle(raw);
        if (normalized.Length == 0)
            throw new HttpError(400, PortalI18n.T("tvtv.titleInvalid"));

        var options = _settings.Get(EpgSettings.TvtvSource);
        var local = await _localArtwork.GetSuggestionsAsync(raw, ct).ConfigureAwait(false);
        var localAvailable = local.TryGetValue("available", out var localFlag) && localFlag is true;
        var localSuggestions = localAvailable ? ReadLocalSuggestions(local) : new List<Suggestion>();
        if (!IsConfigured(options)) return local;

        var index = await LoadIndexAsync(ct).ConfigureAwait(false);
        List<long> chunkTimes;
        if (index != null)
        {
            var matchedProgrammes = MatchProgrammes(index.Programmes, normalized);
            if (matchedProgrammes.Count == 0)
            {
                if (localSuggestions.Count > 0) return local;
                return SerializeSuggestions(new List<Suggestion>());
            }
            var nowEpoch = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            chunkTimes = matchedProgrammes
                .Select(p => ChunkEpoch(p.Start))
                .Distinct()
                .OrderBy(t => Math.Abs(t - nowEpoch))
                .ThenBy(t => t)
                .Take(MaxChunksPerQuery)
                .ToList();
        }
        else
        {
            // No local guide yet: scan the upcoming 48 hours.
            var first = ChunkEpoch(DateTimeOffset.UtcNow);
            chunkTimes = Enumerable.Range(0, MaxFallbackChunks)
                .Select(i => first + i * ChunkHours * 3600L)
                .ToList();
        }

        var rows = new List<EventRow>();
        var failures = 0;
        await Parallel.ForEachAsync(chunkTimes,
            new ParallelOptions { MaxDegreeOfParallelism = MaxParallelFetches, CancellationToken = ct },
            async (epoch, token) =>
            {
                try
                {
                    var chunkRows = await FetchChunkAsync(options, epoch, token).ConfigureAwait(false);
                    lock (rows) { rows.AddRange(chunkRows); }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception e) when (e is HttpRequestException or OperationCanceledException
                                              or IOException or FormatException or JsonException)
                {
                    Interlocked.Increment(ref failures);
                }
            }).ConfigureAwait(false);
        if (failures == chunkTimes.Count)
        {
            if (localSuggestions.Count > 0) return local;
            PortalLog.Warn($"[tvtv-artwork] all {failures.ToString(CultureInfo.InvariantCulture)} TVTV grid requests failed.");
            return Unavailable("tvtv.serviceUnavailable");
        }

        var liveSuggestions = BuildSuggestions(rows, normalized);
        var websiteSuggestions = await BuildWebsiteSuggestionsAsync(rows, normalized, ct).ConfigureAwait(false);
        var merged = MergeSuggestions(websiteSuggestions, liveSuggestions, localSuggestions);
        return SerializeSuggestions(merged);
    }

    private async Task<List<EventRow>> FetchChunkAsync(EpgOptions options, long epochSeconds, CancellationToken ct)
    {
        var url = TvtvNativeEpg.BuildGridUrl(options, epochSeconds);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linked.CancelAfter(TimeSpan.FromSeconds(25));
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
        req.Headers.TryAddWithoutValidation("Accept", "application/json");
        using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode)
            throw new HttpRequestException("TVTV grid returned HTTP " + (int)res.StatusCode);
        await using var stream = await res.Content.ReadAsStreamAsync(linked.Token).ConfigureAwait(false);
        using var memory = new MemoryStream();
        var buffer = new byte[16384];
        int read;
        while ((read = await stream.ReadAsync(buffer.AsMemory(), linked.Token).ConfigureAwait(false)) > 0)
        {
            if (memory.Length + read > MaxGridChunkBytes)
                throw new FormatException("TVTV grid chunk too large.");
            memory.Write(buffer, 0, read);
        }
        var json = Encoding.UTF8.GetString(memory.ToArray());
        var rows = new List<EventRow>();
        AddGridRows(json, rows);
        return rows;
    }

    private static void AddGridRows(string json, List<EventRow> rows)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 24 });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("channels", out var channels) ||
            channels.ValueKind != JsonValueKind.Array)
            throw new FormatException("Réponse TVTV invalide : liste de chaînes absente.");
        foreach (var channel in channels.EnumerateArray())
        {
            if (channel.ValueKind != JsonValueKind.Object ||
                !channel.TryGetProperty("events", out var events) ||
                events.ValueKind != JsonValueKind.Array)
                continue;
            foreach (var ev in events.EnumerateArray())
            {
                if (ev.ValueKind != JsonValueKind.Object) continue;
                var program = ev.TryGetProperty("program", out var p) && p.ValueKind == JsonValueKind.Object ? p : default;
                var title = program.ValueKind == JsonValueKind.Object ? Scalar(program, "title") : Scalar(ev, "title");
                var normalized = GridSuggestionsService.NormalizeTitle(title);
                if (normalized.Length == 0) continue;
                var url = BuildThumbnailUrl(Scalar(ev, "thumbnail"));
                if (url == null) continue;
                var tmsId = program.ValueKind == JsonValueKind.Object
                    ? Scalar(program, "tmsId")
                    : "";
                if (tmsId.Length == 0 && program.ValueKind == JsonValueKind.Object)
                    tmsId = Scalar(program, "id");
                if (tmsId.Length == 0) tmsId = Scalar(ev, "tmsId");
                rows.Add(new EventRow(normalized, url, Scalar(ev, "startTime"), tmsId.Trim()));
                if (rows.Count >= MaxEventRowsPerChunk) return;
            }
        }
    }

    private static string Scalar(JsonElement obj, string key)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(key, out var value)) return "";
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? "",
            JsonValueKind.Number => value.GetRawText(),
            _ => "",
        };
    }

    internal async Task HandleSuggestionsAsync(HttpContext ctx, IQueryCollection query)
    {
        var q = query.TryGetValue("q", out var value) ? value.ToString() : "";
        var payload = await GetSuggestionsAsync(q, ctx.RequestAborted).ConfigureAwait(false);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, payload.GetType(), JsonOpts);
        ctx.Response.StatusCode = 200;
        ctx.Response.ContentType = "application/json; charset=utf-8";
        ctx.Response.Headers.CacheControl = "no-store";
        ctx.Response.ContentLength = bytes.Length;
        if (HttpMethods.IsHead(ctx.Request.Method)) return;
        await ctx.Response.Body.WriteAsync(bytes, ctx.RequestAborted).ConfigureAwait(false);
    }

    internal Task HandlePreviewAsync(HttpContext ctx, IQueryCollection query) =>
        GridSuggestionsService.HandleAssetPreviewAsync(ctx, query, _http, "tvtv.invalidUrl");
}
