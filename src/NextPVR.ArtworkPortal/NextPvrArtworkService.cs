using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Bridges the artwork metadata plugins enabled in NextPVR (Schedules Direct,
/// TMDB, TheTVDB, TVmaze, FanArt.tv) into the portal's online artwork search.
/// NextPVR's local service API is called server-side with the PIN hash stored
/// in config.xml; no secret is returned to the browser and only an allow-list
/// of remote image hosts can be proxied for previews.
/// </summary>
public sealed class NextPvrArtworkService
{
    private const int MaxTitleQuery = 160;
    private const int MaxGroups = 60;
    private const int MaxImagesPerGroup = 20;
    private const int MaxPreviewBytes = 5_000_000;
    private const int MaxUrlLength = 400;
    private const int ServiceTimeoutSeconds = 20;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly Regex AllowedImageExt = new(
        @"\.(?:jpe?g|png|webp)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TvdbThumbSuffix = new(
        @"_t(\.[a-z0-9]+)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TvmazeMediumPath = new(
        @"/uploads/images/medium_[a-z0-9_]+/",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> PreviewHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "zpmc.tmsimg.com",
        "static.tvmaze.com",
        "image.tmdb.org",
        "artworks.thetvdb.com",
        "assets.fanart.tv",
        "fanart.tv",
    };

    private readonly PortalConfig _config;
    private readonly HttpClient _http;
    private readonly string? _serviceBaseOverride;

    public NextPvrArtworkService(PortalConfig config) : this(config, null, null)
    {
    }

    internal NextPvrArtworkService(PortalConfig config, HttpMessageHandler? handler, string? serviceBaseOverride = null)
    {
        _config = config;
        _serviceBaseOverride = serviceBaseOverride;
        handler ??= new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
            UseCookies = false,
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(5),
        };
        _http = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(ServiceTimeoutSeconds),
        };
    }

    private static Dictionary<string, object?> Unavailable(string messageKey) => new(StringComparer.Ordinal)
    {
        ["available"] = false,
        ["results"] = new List<Dictionary<string, object?>>(),
        ["messageKey"] = messageKey,
        ["message"] = PortalI18n.T(messageKey),
    };

    private static string Md5Hex(string value)
        => Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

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

    private static string NormalizeName(string? raw)
    {
        var text = PortalUtil.NormalizeSearch((raw ?? "").Trim());
        var sb = new StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var ch in text)
        {
            if (char.IsLetterOrDigit(ch))
            {
                if (pendingSpace && sb.Length > 0) sb.Append(' ');
                sb.Append(ch);
                pendingSpace = false;
            }
            else
            {
                pendingSpace = true;
            }
        }
        return sb.ToString();
    }

    private bool TryResolveService(out string serviceBase, out string pinMd5)
    {
        serviceBase = "";
        pinMd5 = Md5Hex("");

        if (!string.IsNullOrEmpty(_serviceBaseOverride))
        {
            serviceBase = _serviceBaseOverride;
            pinMd5 = ReadPinMd5() ?? Md5Hex("");
            return true;
        }

        var port = 8866;
        try
        {
            var path = Path.Combine(_config.UserDataDir, "config.xml");
            if (!File.Exists(path)) return false;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
            });
            var root = XDocument.Load(reader).Root;
            var web = root?.Element("WebServer") ?? root?.Descendants("WebServer").FirstOrDefault();
            var portText = web?.Element("Port")?.Value?.Trim() ?? "";
            if (int.TryParse(portText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedPort)
                && parsedPort is > 0 and <= 65535)
            {
                port = parsedPort;
            }
            var pin = web?.Element("PinMD5")?.Value?.Trim().ToLowerInvariant() ?? "";
            if (Regex.IsMatch(pin, "^[0-9a-f]{32}$")) pinMd5 = pin;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException or InvalidOperationException)
        {
            return false;
        }

        serviceBase = $"http://127.0.0.1:{port.ToString(CultureInfo.InvariantCulture)}/services/service";
        return true;
    }

    private string? ReadPinMd5()
    {
        try
        {
            var path = Path.Combine(_config.UserDataDir, "config.xml");
            if (!File.Exists(path)) return null;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
            });
            var root = XDocument.Load(reader).Root;
            var web = root?.Element("WebServer") ?? root?.Descendants("WebServer").FirstOrDefault();
            var pin = web?.Element("PinMD5")?.Value?.Trim().ToLowerInvariant() ?? "";
            return Regex.IsMatch(pin, "^[0-9a-f]{32}$") ? pin : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException or InvalidOperationException)
        {
            return null;
        }
    }

    private async Task<string> ServiceGetAsync(string serviceBase, string query, CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linked.CancelAfter(TimeSpan.FromSeconds(ServiceTimeoutSeconds));
        using var req = new HttpRequestMessage(HttpMethod.Get, serviceBase + "?" + query);
        req.Headers.TryAddWithoutValidation("User-Agent", "NPVR-Artwork-Portal/2.5");
        req.Headers.TryAddWithoutValidation("Accept", "application/json, application/xml, text/xml");
        using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode)
            throw new HttpRequestException("NextPVR service returned HTTP " + (int)res.StatusCode);
        var body = await res.Content.ReadAsStringAsync(linked.Token).ConfigureAwait(false);
        if (body.Length > 2_000_000) throw new FormatException("NextPVR artwork response too large.");
        return body;
    }

    private static bool TryParseSession(string body, out string sid, out string salt)
    {
        sid = "";
        salt = "";
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                sid = Scalar(doc.RootElement, "sid");
                salt = Scalar(doc.RootElement, "salt");
                return sid.Length > 0 && salt.Length > 0;
            }
        }
        catch (JsonException)
        {
            // fall through to the XML/attribute form
        }
        var sidMatch = Regex.Match(body, "sid\\s*[=:]\\s*[\"']?([A-Za-z0-9_-]+)", RegexOptions.IgnoreCase);
        var saltMatch = Regex.Match(body, "salt\\s*[=:]\\s*[\"']?([A-Za-z0-9_-]+)", RegexOptions.IgnoreCase);
        if (!sidMatch.Success || !saltMatch.Success) return false;
        sid = sidMatch.Groups[1].Value;
        salt = saltMatch.Groups[1].Value;
        return true;
    }

    private static bool IsOkStatus(string body)
        => Regex.IsMatch(body, "stat[\"']?\\s*[=:]\\s*[\"']?ok\\b", RegexOptions.IgnoreCase);

    internal async Task<Dictionary<string, object?>> GetOptionsAsync(string? query, CancellationToken ct = default)
    {
        var raw = (query ?? "").Trim();
        if (raw.Length == 0 || raw.Length > MaxTitleQuery)
            throw new HttpError(400, PortalI18n.T("nextpvr.titleInvalid"));
        if (!TryResolveService(out var serviceBase, out var pinMd5))
            return Unavailable("nextpvr.unavailable");

        try
        {
            var init = await ServiceGetAsync(serviceBase,
                "method=session.initiate&format=json&device=artwork_portal&ver=1.0", ct).ConfigureAwait(false);
            if (!TryParseSession(init, out var sid, out var salt))
                return Unavailable("nextpvr.unavailable");

            var hash = Md5Hex(":" + pinMd5 + ":" + salt);
            var login = await ServiceGetAsync(serviceBase,
                "method=session.login&format=json&sid=" + Uri.EscapeDataString(sid) +
                "&md5=" + Uri.EscapeDataString(hash), ct).ConfigureAwait(false);
            if (!IsOkStatus(login))
                return Unavailable("nextpvr.unavailable");

            try
            {
                var options = await ServiceGetAsync(serviceBase,
                    "method=recording.artwork.options&format=json&sid=" + Uri.EscapeDataString(sid) +
                    "&text=" + Uri.EscapeDataString(raw), ct).ConfigureAwait(false);
                var results = ParseOptions(options, raw);
                return new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["available"] = true,
                    ["results"] = results,
                };
            }
            finally
            {
                await LogoutAsync(serviceBase, sid).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or FormatException
                                      or IOException or InvalidOperationException or OperationCanceledException)
        {
            PortalLog.Warn("[nextpvr-artwork] NextPVR artwork options unavailable: " + e.GetType().Name);
            return Unavailable("nextpvr.unavailable");
        }
    }

    private async Task LogoutAsync(string serviceBase, string sid)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await ServiceGetAsync(serviceBase,
                "method=session.logout&format=json&sid=" + Uri.EscapeDataString(sid), cts.Token).ConfigureAwait(false);
        }
        catch
        {
            // The search result is already available; a failed logout must not hide it.
        }
    }

    internal static List<Dictionary<string, object?>> ParseOptions(string json, string query)
    {
        var ranked = new List<(int Rank, int Order, Dictionary<string, object?> Group)>();
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            throw new FormatException("NextPVR artwork options response is not an array.");

        var normalizedQuery = NormalizeName(query);
        var order = 0;
        foreach (var group in doc.RootElement.EnumerateArray())
        {
            if (group.ValueKind != JsonValueKind.Object) continue;
            var plugin = "";
            if (group.TryGetProperty("metadataPlugin", out var metadataPlugin))
                plugin = Scalar(metadataPlugin, "Name").Trim();
            var name = Scalar(group, "itemName").Trim();
            if (name.Length == 0) continue;
            if (!group.TryGetProperty("images", out var images) || images.ValueKind != JsonValueKind.Array)
                continue;

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var output = new List<Dictionary<string, object?>>();
            foreach (var image in images.EnumerateArray())
            {
                if (output.Count >= MaxImagesPerGroup) break;
                if (image.ValueKind != JsonValueKind.Object) continue;
                var type = Scalar(image, "type").Trim().ToLowerInvariant();
                if (type is not ("poster" or "fanart" or "landscape" or "banner")) continue;
                var url = Scalar(image, "url").Trim();
                if (!TryNormalizeImageUrl(url, out var finalUrl)) continue;
                if (!seen.Add(type + "\n" + finalUrl)) continue;
                output.Add(new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["type"] = type,
                    ["url"] = finalUrl,
                    ["preview"] = "api/nextpvr/preview?url=" + Uri.EscapeDataString(finalUrl),
                    ["size"] = Scalar(image, "size").Trim(),
                });
            }
            if (output.Count == 0) continue;

            var normalizedName = NormalizeName(name);
            var rank = normalizedName == normalizedQuery ? 0
                : normalizedName.StartsWith(normalizedQuery, StringComparison.Ordinal) ? 1
                : normalizedQuery.Length >= 3 && normalizedName.Contains(normalizedQuery, StringComparison.Ordinal) ? 2
                : 3;
            ranked.Add((rank, order++, new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["plugin"] = plugin,
                ["name"] = name,
                ["images"] = output,
            }));
        }

        return ranked
            .OrderBy(x => x.Rank)
            .ThenBy(x => x.Order)
            .Take(MaxGroups)
            .Select(x => x.Group)
            .ToList();
    }

    private static bool IsAllowedHostPath(Uri uri)
    {
        if (!PreviewHosts.Contains(uri.Host)) return false;
        var path = uri.AbsolutePath;
        if (!AllowedImageExt.IsMatch(path)) return false;
        return uri.Host.ToLowerInvariant() switch
        {
            "zpmc.tmsimg.com" => path.StartsWith("/assets/", StringComparison.Ordinal),
            "static.tvmaze.com" => path.StartsWith("/uploads/images/", StringComparison.Ordinal),
            "image.tmdb.org" => path.StartsWith("/t/p/", StringComparison.Ordinal),
            "artworks.thetvdb.com" => path.StartsWith("/banners/", StringComparison.Ordinal),
            "assets.fanart.tv" => path.StartsWith("/fanart/", StringComparison.Ordinal),
            "fanart.tv" => true,
            _ => false,
        };
    }

    internal static bool TryNormalizeImageUrl(string? raw, out string finalUrl)
    {
        finalUrl = "";
        var value = (raw ?? "").Trim();
        if (value.Length == 0 || value.Length > MaxUrlLength) return false;
        if (value.Contains("..", StringComparison.Ordinal)) return false;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || uri.UserInfo.Length != 0
            || !uri.IsDefaultPort
            || uri.Query.Length != 0
            || uri.Fragment.Length != 0)
        {
            return false;
        }
        if (!IsAllowedHostPath(uri)) return false;

        var path = uri.AbsolutePath;
        if (path.Contains("/images/missing/", StringComparison.OrdinalIgnoreCase)) return false;

        // TheTVDB's search API returns 340x500 thumbnails (_t.jpg); the full-size
        // original uses the same path without the _t suffix.
        if (string.Equals(uri.Host, "artworks.thetvdb.com", StringComparison.OrdinalIgnoreCase))
        {
            var upgraded = TvdbThumbSuffix.Replace(path, "$1");
            if (!string.Equals(upgraded, path, StringComparison.Ordinal))
            {
                var builder = new UriBuilder(uri) { Path = upgraded };
                uri = builder.Uri;
            }
        }

        // NextPVR's TVmaze plugin returns 210x295 medium_portrait thumbnails; the
        // original_untouched path serves the full-size image at the same id.
        if (string.Equals(uri.Host, "static.tvmaze.com", StringComparison.OrdinalIgnoreCase))
        {
            var upgraded = TvmazeMediumPath.Replace(path, "/uploads/images/original_untouched/");
            if (!string.Equals(upgraded, path, StringComparison.Ordinal))
            {
                var builder = new UriBuilder(uri) { Path = upgraded };
                uri = builder.Uri;
            }
        }

        finalUrl = "https://" + uri.Host.ToLowerInvariant() + uri.AbsolutePath;
        return IsAllowedHostPath(uri);
    }

    internal async Task HandleOptionsAsync(HttpContext ctx, IQueryCollection query)
    {
        var q = query.TryGetValue("q", out var value) ? value.ToString() : "";
        var payload = await GetOptionsAsync(q, ctx.RequestAborted).ConfigureAwait(false);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, payload.GetType(), JsonOpts);
        ctx.Response.StatusCode = 200;
        ctx.Response.ContentType = "application/json; charset=utf-8";
        ctx.Response.Headers.CacheControl = "no-store";
        ctx.Response.ContentLength = bytes.Length;
        if (HttpMethods.IsHead(ctx.Request.Method)) return;
        await ctx.Response.Body.WriteAsync(bytes, ctx.RequestAborted).ConfigureAwait(false);
    }

    internal Task HandlePreviewAsync(HttpContext ctx, IQueryCollection query) =>
        HandlePreviewAsync(ctx, query, _http);

    internal static async Task HandlePreviewAsync(HttpContext ctx, IQueryCollection query, HttpClient http)
    {
        var raw = query.TryGetValue("url", out var value) ? value.ToString() : "";
        if (!TryNormalizeImageUrl(raw, out var finalUrl))
            throw new HttpError(400, PortalI18n.T("nextpvr.invalidUrl"));
        if (!Uri.TryCreate(finalUrl, UriKind.Absolute, out var uri))
            throw new HttpError(400, PortalI18n.T("nextpvr.invalidUrl"));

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
