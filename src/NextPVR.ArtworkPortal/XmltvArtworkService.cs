using System.Net;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Local artwork source backed by an XMLTV guide (TVTV.ca or Gracenote).
/// Reads programme titles and allow-listed icon URLs, caches the index for
/// 10 minutes per file version, and proxies preview images through the portal.
/// </summary>
public sealed class XmltvArtworkService
{
    private sealed class GuideIndex
    {
        public required long LoadedAt { get; init; }
        public required DateTime FileMtimeUtc { get; init; }
        public required long FileLength { get; init; }
        public required List<ArtworkRow> Rows { get; init; }
    }

    private readonly record struct ArtworkRow(string NormalizedTitle, string Url, string Start);

    private const int CacheTtlMs = 10 * 60 * 1000;
    private const int MaxGuideBytes = 192 * 1024 * 1024;
    private const int MaxGuideRows = 100_000;
    private const int MaxSuggestions = 12;
    private const int MaxTitleQuery = 160;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _guidePath;
    private readonly string _source;
    private readonly HttpClient _http;
    private readonly object _gate = new();
    private GuideIndex? _indexCache;

    public XmltvArtworkService(string guidePath, string source) : this(guidePath, source, null)
    {
    }

    internal XmltvArtworkService(string guidePath, string source, HttpClient? http)
    {
        _guidePath = Path.GetFullPath(guidePath);
        _source = source;
        _http = http ?? new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
        })
        {
            Timeout = TimeSpan.FromSeconds(12),
        };
    }

    private string Key(string suffix) => _source + "Artwork." + suffix;

    private static Dictionary<string, object?> Unavailable(string messageKey) => new(StringComparer.Ordinal)
    {
        ["available"] = false,
        ["suggestions"] = new List<Dictionary<string, object?>>(),
        ["messageKey"] = messageKey,
        ["message"] = PortalI18n.T(messageKey),
    };

    private static Dictionary<string, object?> Available(List<ArtworkRow> rows, string normalized, string source)
    {
        var matches = rows.Where(row => row.NormalizedTitle == normalized).ToList();
        if (matches.Count == 0)
            matches = rows.Where(row => row.NormalizedTitle.StartsWith(normalized, StringComparison.Ordinal)).ToList();
        if (matches.Count == 0 && normalized.Length >= 3)
            matches = rows.Where(row => row.NormalizedTitle.Contains(normalized, StringComparison.Ordinal)).ToList();

        var suggestions = matches
            .GroupBy(row => row.Url, StringComparer.Ordinal)
            .Select(group => new
            {
                Url = group.Key,
                Count = group.Count(),
                Last = group.Select(row => row.Start).DefaultIfEmpty("").Max(StringComparer.Ordinal) ?? "",
            })
            .OrderByDescending(item => item.Count)
            .ThenByDescending(item => item.Last, StringComparer.Ordinal)
            .ThenBy(item => item.Url, StringComparer.Ordinal)
            .Take(MaxSuggestions)
            .Select(item => new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["url"] = item.Url,
                ["preview"] = "api/" + source + "/preview?url=" + Uri.EscapeDataString(item.Url),
                ["count"] = item.Count,
                ["lastSeen"] = item.Last,
            })
            .ToList();

        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["available"] = true,
            ["suggestions"] = suggestions,
        };
    }

    private async Task<GuideIndex?> LoadIndexAsync(CancellationToken ct)
    {
        FileInfo info;
        try
        {
            info = new FileInfo(_guidePath);
            if (!info.Exists || info.Length > MaxGuideBytes) return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        lock (_gate)
        {
            if (_indexCache != null && Environment.TickCount64 - _indexCache.LoadedAt < CacheTtlMs &&
                _indexCache.FileLength == info.Length && _indexCache.FileMtimeUtc == info.LastWriteTimeUtc)
            {
                return _indexCache;
            }
        }

        var rows = new List<ArtworkRow>();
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
            await using var input = new FileStream(_guidePath, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, 65536, useAsync: true);
            using var reader = XmlReader.Create(input, settings);
            reader.MoveToContent();
            while (!reader.EOF)
            {
                ct.ThrowIfCancellationRequested();
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "programme")
                {
                    if (XNode.ReadFrom(reader) is XElement programme)
                    {
                        var title = GridSuggestionsService.NormalizeTitle(programme.Element("title")?.Value);
                        var start = programme.Attribute("start")?.Value ?? "";
                        if (title.Length > 0)
                        {
                            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            foreach (var icon in programme.Elements("icon"))
                            {
                                if (rows.Count >= MaxGuideRows) break;
                                var rawUrl = (icon.Attribute("src")?.Value ?? "").Trim();
                                if (rawUrl.Length == 0 || !seen.Add(rawUrl)) continue;
                                if (GridSuggestionsService.TryValidateAssetUrl(rawUrl, out _))
                                    rows.Add(new ArtworkRow(title, rawUrl, start));
                            }
                        }
                    }
                }
                else
                {
                    reader.Read();
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException or InvalidOperationException)
        {
            return null;
        }

        var index = new GuideIndex
        {
            LoadedAt = Environment.TickCount64,
            FileMtimeUtc = info.LastWriteTimeUtc,
            FileLength = info.Length,
            Rows = rows,
        };
        lock (_gate)
        {
            _indexCache = index;
        }
        return index;
    }

    internal async Task<Dictionary<string, object?>> GetSuggestionsAsync(string? query, CancellationToken ct = default)
    {
        var raw = (query ?? "").Trim();
        if (raw.Length == 0 || raw.Length > MaxTitleQuery)
            throw new HttpError(400, PortalI18n.T(Key("titleInvalid")));
        var normalized = GridSuggestionsService.NormalizeTitle(raw);
        if (normalized.Length == 0)
            throw new HttpError(400, PortalI18n.T(Key("titleInvalid")));
        var index = await LoadIndexAsync(ct).ConfigureAwait(false);
        if (index == null) return Unavailable(Key("unavailable"));
        return Available(index.Rows, normalized, _source);
    }

    internal async Task HandleSuggestionsAsync(HttpContext ctx, IQueryCollection query)
    {
        var raw = query.TryGetValue("q", out var value) ? value.ToString() : "";
        var result = await GetSuggestionsAsync(raw, ctx.RequestAborted).ConfigureAwait(false);
        var body = JsonSerializer.SerializeToUtf8Bytes(result, result.GetType(), JsonOpts);
        ctx.Response.StatusCode = 200;
        ctx.Response.ContentType = "application/json; charset=utf-8";
        ctx.Response.Headers.CacheControl = "no-store";
        ctx.Response.ContentLength = body.Length;
        if (HttpMethods.IsHead(ctx.Request.Method)) return;
        await ctx.Response.Body.WriteAsync(body, ctx.RequestAborted).ConfigureAwait(false);
    }

    internal Task HandlePreviewAsync(HttpContext ctx, IQueryCollection query) =>
        GridSuggestionsService.HandleAssetPreviewAsync(ctx, query, _http, Key("invalidUrl"));
}
