using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Suggests artwork already referenced by NextPVR's TV guide (EPG_EVENT.md5 holds a
/// https://zpmc.tmsimg.com/assets/... URL). The database is opened read-only and only a small
/// allow-listed remote image host is proxied for previews.
/// </summary>
public sealed class GridSuggestionsService
{
    private const int CacheTtlMs = 20_000;
    private const int UnavailableCacheTtlMs = 8_000;
    private const int MaxSuggestions = 12;
    private const int MaxPreviewBytes = 5_000_000;
    private const int MaxTitleQuery = 160;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly Regex AssetUrlPattern = new(
        @"^https://zpmc\.tmsimg\.com/assets/[A-Za-z0-9][A-Za-z0-9._-]*\.(?:jpg|jpeg|png|webp)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TvtvWebsiteAssetUrlPattern = new(
        @"^https://www\.tvtv\.ca/api/v2/gn/pi/assets/[A-Za-z0-9][A-Za-z0-9._-]*\.(?:jpg|jpeg|png|webp)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex BaseIdSuffix = new(@"_[A-Za-z]{0,5}\d{5,}$", RegexOptions.Compiled);
    private static readonly Regex EpisodeSuffix = new(@"\s+[Ss]\d{1,2}[Ee]\d{1,3}\b", RegexOptions.Compiled);
    private static readonly Regex YearSuffix = new(@"\s+\(?(?:19|20)\d{2}\)?$", RegexOptions.Compiled);
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);

    private readonly PortalConfig _config;
    private readonly HttpClient _http;
    private readonly object _gate = new();
    private CacheEntry? _cache;

    private sealed class CacheEntry
    {
        public required long LoadedAt { get; init; }
        public required bool Available { get; init; }
        public required DateTime FileMtimeUtc { get; init; }
        public required long FileLength { get; init; }
        public required int EventCount { get; init; }
        public required int AssetCount { get; init; }
        public required List<GridRow> Rows { get; init; }
    }

    private readonly record struct GridRow(string NormalizedTitle, string Url, string Start);

    public GridSuggestionsService(PortalConfig config) : this(config, null)
    {
    }

    internal GridSuggestionsService(PortalConfig config, HttpMessageHandler? handler)
    {
        _config = config;
        handler ??= new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
        };
        _http = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(12),
        };
    }

    private string DbPath => Path.Combine(_config.UserDataDir, "npvr.db3");

    internal static string NormalizeTitle(string? raw)
    {
        var text = (raw ?? "").Trim();
        if (text.Length == 0) return "";
        text = BaseIdSuffix.Replace(text, "");
        text = text.Replace('_', ' ');
        text = EpisodeSuffix.Replace(text, "");
        text = YearSuffix.Replace(text, "");
        text = Spaces.Replace(text, " ").Trim();
        return PortalUtil.NormalizeSearch(text);
    }

    internal static bool TryValidateAssetUrl(string? raw, out Uri uri)
    {
        uri = null!;
        var value = (raw ?? "").Trim();
        if (value.Length == 0 || value.Length > 320) return false;
        if (!AssetUrlPattern.IsMatch(value)) return false;
        if (value.Contains("..", StringComparison.Ordinal)) return false;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var parsed)) return false;
        if (!string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(parsed.Host, "zpmc.tmsimg.com", StringComparison.OrdinalIgnoreCase)
            || parsed.Port != 443
            || parsed.UserInfo.Length != 0
            || parsed.Query.Length != 0
            || parsed.Fragment.Length != 0
            || !parsed.AbsolutePath.StartsWith("/assets/", StringComparison.Ordinal))
        {
            return false;
        }
        uri = parsed;
        return true;
    }

    internal static bool TryValidateTvtvWebsiteAssetUrl(string? raw, out Uri uri)
    {
        uri = null!;
        var value = (raw ?? "").Trim();
        if (value.Length == 0 || value.Length > 320) return false;
        if (!TvtvWebsiteAssetUrlPattern.IsMatch(value)) return false;
        if (value.Contains("..", StringComparison.Ordinal)) return false;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var parsed)) return false;
        if (!string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(parsed.Host, "www.tvtv.ca", StringComparison.OrdinalIgnoreCase)
            || parsed.Port != 443
            || parsed.UserInfo.Length != 0
            || parsed.Query.Length != 0
            || parsed.Fragment.Length != 0
            || !parsed.AbsolutePath.StartsWith("/api/v2/gn/pi/assets/", StringComparison.Ordinal))
        {
            return false;
        }
        uri = parsed;
        return true;
    }

    internal static bool TryValidatePreviewUrl(string? raw, out Uri uri) =>
        TryValidateAssetUrl(raw, out uri) || TryValidateTvtvWebsiteAssetUrl(raw, out uri);

    private CacheEntry Unavailable(long loadedAt, DateTime mtime, long length) => new()
    {
        LoadedAt = loadedAt,
        Available = false,
        FileMtimeUtc = mtime,
        FileLength = length,
        EventCount = 0,
        AssetCount = 0,
        Rows = new List<GridRow>(),
    };

    private async Task<CacheEntry> GetSnapshotAsync(CancellationToken ct)
    {
        FileInfo? fi = null;
        try
        {
            var candidate = new FileInfo(DbPath);
            if (candidate.Exists) fi = candidate;
        }
        catch
        {
            fi = null;
        }

        var now = Environment.TickCount64;
        lock (_gate)
        {
            if (_cache != null)
            {
                var ttl = _cache.Available ? CacheTtlMs : UnavailableCacheTtlMs;
                if (now - _cache.LoadedAt < ttl)
                {
                    if (fi == null ? !_cache.Available
                        : (!_cache.Available || (_cache.FileLength == fi.Length && _cache.FileMtimeUtc == fi.LastWriteTimeUtc)))
                    {
                        return _cache;
                    }
                }
            }
        }

        CacheEntry entry;
        if (fi == null)
        {
            entry = Unavailable(now, DateTime.MinValue, 0);
        }
        else
        {
            try
            {
                var csb = new SqliteConnectionStringBuilder
                {
                    DataSource = DbPath,
                    Mode = SqliteOpenMode.ReadOnly,
                    Pooling = false,
                };
                var rows = new List<GridRow>();
                var assets = new HashSet<string>(StringComparer.Ordinal);
                var eventCount = 0;

                await using var conn = new SqliteConnection(csb.ToString());
                await conn.OpenAsync(ct).ConfigureAwait(false);
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT title, md5, start_time FROM EPG_EVENT WHERE title IS NOT NULL AND md5 IS NOT NULL AND md5 <> ''";
                await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
                while (await reader.ReadAsync(ct).ConfigureAwait(false))
                {
                    var title = reader.IsDBNull(0) ? "" : reader.GetString(0);
                    var url = reader.IsDBNull(1) ? "" : reader.GetString(1).Trim();
                    var start = reader.IsDBNull(2) ? "" : Convert.ToString(reader.GetValue(2), CultureInfo.InvariantCulture) ?? "";
                    var normalized = NormalizeTitle(title);
                    if (normalized.Length == 0) continue;
                    if (!TryValidateAssetUrl(url, out _)) continue;
                    eventCount++;
                    assets.Add(url);
                    rows.Add(new GridRow(normalized, url, start));
                }

                entry = new CacheEntry
                {
                    LoadedAt = Environment.TickCount64,
                    Available = true,
                    FileMtimeUtc = fi.LastWriteTimeUtc,
                    FileLength = fi.Length,
                    EventCount = eventCount,
                    AssetCount = assets.Count,
                    Rows = rows,
                };
            }
            catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException
                                          or InvalidOperationException or InvalidCastException or FormatException)
            {
                entry = Unavailable(Environment.TickCount64, fi.LastWriteTimeUtc, fi.Length);
            }
        }

        lock (_gate) { _cache = entry; }
        return entry;
    }

    internal async Task<Dictionary<string, object?>> GetSuggestionsAsync(string? query, CancellationToken ct = default)
    {
        var raw = (query ?? "").Trim();
        if (raw.Length == 0 || raw.Length > MaxTitleQuery)
            throw new HttpError(400, PortalI18n.T("grid.titleInvalid"));

        var snapshot = await GetSnapshotAsync(ct).ConfigureAwait(false);
        if (!snapshot.Available)
        {
            return new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["available"] = false,
                ["suggestions"] = new List<Dictionary<string, object?>>(),
                ["messageKey"] = "grid.unavailable",
                ["message"] = PortalI18n.T("grid.unavailable"),
            };
        }

        var normalized = NormalizeTitle(raw);
        if (normalized.Length == 0)
            throw new HttpError(400, PortalI18n.T("grid.titleInvalid"));

        var matched = snapshot.Rows.Where(r => r.NormalizedTitle == normalized).ToList();
        if (matched.Count == 0)
            matched = snapshot.Rows.Where(r => r.NormalizedTitle.StartsWith(normalized, StringComparison.Ordinal)).ToList();
        if (matched.Count == 0 && normalized.Length >= 3)
            matched = snapshot.Rows.Where(r => r.NormalizedTitle.Contains(normalized, StringComparison.Ordinal)).ToList();

        var suggestions = matched
            .GroupBy(r => r.Url, StringComparer.Ordinal)
            .Select(g => new
            {
                Url = g.Key,
                Count = g.Count(),
                Last = g.Select(x => x.Start).DefaultIfEmpty("").Max(StringComparer.Ordinal) ?? "",
            })
            .OrderByDescending(x => x.Count)
            .ThenByDescending(x => x.Last, StringComparer.Ordinal)
            .ThenBy(x => x.Url, StringComparer.Ordinal)
            .Take(MaxSuggestions)
            .Select(x => new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["url"] = x.Url,
                ["preview"] = "api/grid/preview?url=" + Uri.EscapeDataString(x.Url),
                ["count"] = x.Count,
                ["lastSeen"] = x.Last,
            })
            .ToList();

        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["available"] = true,
            ["suggestions"] = suggestions,
        };
    }

    internal async Task<Dictionary<string, object?>> GetDiagnosticsAsync(CancellationToken ct = default)
    {
        var snapshot = await GetSnapshotAsync(ct).ConfigureAwait(false);
        bool dbPresent;
        try { dbPresent = File.Exists(DbPath); }
        catch { dbPresent = false; }
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["available"] = snapshot.Available,
            ["databasePresent"] = dbPresent,
            ["events"] = snapshot.Available ? snapshot.EventCount : 0,
            ["assets"] = snapshot.Available ? snapshot.AssetCount : 0,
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
        HandleAssetPreviewAsync(ctx, query, _http, "grid.invalidUrl");

    internal static async Task HandleAssetPreviewAsync(HttpContext ctx, IQueryCollection query, HttpClient http, string invalidUrlKey)
    {
        var raw = query.TryGetValue("url", out var value) ? value.ToString() : "";
        if (!TryValidatePreviewUrl(raw, out var uri))
            throw new HttpError(400, PortalI18n.T(invalidUrlKey));

        HttpResponseMessage response;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, uri);
            req.Headers.TryAddWithoutValidation("User-Agent", "NPVR-Artwork-Portal/2.5");
            req.Headers.TryAddWithoutValidation("Accept", "image/*");
            response = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ctx.RequestAborted).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ctx.RequestAborted.IsCancellationRequested)
        {
            ctx.Response.StatusCode = 504;
            return;
        }
        catch (HttpRequestException)
        {
            ctx.Response.StatusCode = 502;
            return;
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                ctx.Response.StatusCode = (int)response.StatusCode;
                return;
            }
            var mime = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant();
            if (mime != "image/jpeg" && mime != "image/jpg" && mime != "image/png" && mime != "image/webp")
            {
                ctx.Response.StatusCode = 415;
                return;
            }
            if (response.Content.Headers.ContentLength is long length && length > MaxPreviewBytes)
            {
                ctx.Response.StatusCode = 413;
                return;
            }
            using var memory = new MemoryStream();
            try
            {
                await using var stream = await response.Content.ReadAsStreamAsync(ctx.RequestAborted).ConfigureAwait(false);
                var buffer = new byte[8192];
                int read;
                while ((read = await stream.ReadAsync(buffer.AsMemory(), ctx.RequestAborted).ConfigureAwait(false)) > 0)
                {
                    if (memory.Length + read > MaxPreviewBytes)
                    {
                        ctx.Response.StatusCode = 413;
                        return;
                    }
                    memory.Write(buffer, 0, read);
                }
            }
            catch (OperationCanceledException) when (!ctx.RequestAborted.IsCancellationRequested)
            {
                ctx.Response.StatusCode = 504;
                return;
            }
            catch (HttpRequestException)
            {
                ctx.Response.StatusCode = 502;
                return;
            }
            if (memory.Length == 0)
            {
                ctx.Response.StatusCode = 502;
                return;
            }
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = mime == "image/jpg" ? "image/jpeg" : mime!;
            ctx.Response.ContentLength = memory.Length;
            ctx.Response.Headers.CacheControl = "private, max-age=300";
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            if (HttpMethods.IsHead(ctx.Request.Method)) return;
            await ctx.Response.Body.WriteAsync(memory.ToArray(), ctx.RequestAborted).ConfigureAwait(false);
        }
    }
}
