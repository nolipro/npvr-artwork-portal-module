// Artwork Portal 2.5.0 / feature/tvtv-epg: optional, TEST-ONLY TVTV source adapter.
// This adapter accepts authorized, already-structured guide data; it does NOT
// reverse-engineer protected TVTV endpoints or pretend TVTV offers an XMLTV API.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;

namespace NextPVR.ArtworkPortal;

public sealed class TvtvNativeEpg
{
    private const int MaxBytes = 32 * 1024 * 1024;
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    }) { Timeout = TimeSpan.FromSeconds(20) };

    private readonly string _directory;
    private readonly string _target;
    public TvtvNativeEpg(string userDataDir)
    {
        _directory = Path.Combine(userDataDir, "artwork-portal");
        _target = Path.Combine(_directory, "tvtv.xml");
    }

    private static bool TestEnabled =>
        string.Equals(Environment.GetEnvironmentVariable("TVTV_TEST_ONLY"), "1", StringComparison.Ordinal);

    public async Task StatusAsync(HttpContext ctx)
    {
        var file = new FileInfo(_target);
        await ctx.Response.WriteAsJsonAsync(new
        {
            enabled = TestEnabled,
            file = _target,
            present = file.Exists,
            bytes = file.Exists ? file.Length : 0,
            // Hashes are exposed only for the local, isolated test instance.
            sha256 = file.Exists && TestEnabled &&
                TvtvOfflineEnrichment.IsTestRequest(ctx.Request.Host)
                ? FileSha256ForTest(_target) : null,
            semanticSha256 = file.Exists && TestEnabled &&
                TvtvOfflineEnrichment.IsTestRequest(ctx.Request.Host)
                ? FileSemanticSha256ForTest(_target) : null,
            updatedUtc = file.Exists ? (DateTime?)file.LastWriteTimeUtc : null,
            note = "Independent XMLTV file. No NextPVR channel assignment or EPG refresh is performed."
        }).ConfigureAwait(false);
    }

    private static string FileSha256ForTest(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
    // XMLTV logical content hash: ignores formatting indentation and XML
    // serialization differences; keeps existing elements/attributes/values.
    private static string FileSemanticSha256ForTest(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = 32L * 1024 * 1024,
            MaxCharactersFromEntities = 0
        });
        var document = XDocument.Load(reader); // discard ignorable XML formatting whitespace
        var normalized = document.ToString(SaveOptions.DisableFormatting);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized))).ToLowerInvariant();
    }
    public async Task ImportAsync(HttpContext ctx)
    {
        if (!TestEnabled)
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            await ctx.Response.WriteAsJsonAsync(new { error = "Disabled: set TVTV_TEST_ONLY=1 on the isolated test container." });
            return;
        }
        if (ctx.Request.ContentLength > MaxBytes)
        {
            await RejectAsync(ctx, StatusCodes.Status413PayloadTooLarge, "Payload exceeds 32 MiB.");
            return;
        }
        try
        {
            var bytes = await ReadBoundedAsync(ctx.Request.Body, MaxBytes, ctx.RequestAborted).ConfigureAwait(false);
            var payload = Encoding.UTF8.GetString(bytes);
            string source = "uploaded";
            if (payload.TrimStart().StartsWith('{'))
            {
                using var parsed = JsonDocument.Parse(payload);
                if (parsed.RootElement.TryGetProperty("sourceUrl", out var u))
                {
                    if (parsed.RootElement.EnumerateObject().Count() != 1 || u.ValueKind != JsonValueKind.String)
                        throw new FormatException("Use {\"sourceUrl\":\"https://www.tvtv.ca/...\"} alone.");
                    var url = u.GetString() ?? "";
                    if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                        uri.Scheme != Uri.UriSchemeHttps || uri.Port != 443 ||
                        uri.UserInfo.Length != 0 ||
                        (uri.Host != "tvtv.ca" && uri.Host != "www.tvtv.ca"))
                        throw new FormatException("Only HTTPS tvtv.ca or www.tvtv.ca with default port is allowed.");
                    using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                    using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                        ctx.RequestAborted).ConfigureAwait(false);
                    if (response.StatusCode != HttpStatusCode.OK)
                        throw new FormatException("TVTV endpoint did not return HTTP 200; no redirects followed.");
                    if (response.Content.Headers.ContentLength > MaxBytes)
                        throw new FormatException("Remote payload is too large.");
                    await using var stream = await response.Content.ReadAsStreamAsync(ctx.RequestAborted).ConfigureAwait(false);
                    payload = Encoding.UTF8.GetString(await ReadBoundedAsync(stream, MaxBytes, ctx.RequestAborted).ConfigureAwait(false));
                    source = "tvtv.ca";
                }
            }

            // HTML is accepted ONLY when explicitly uploaded offline. The existing
            // sourceUrl retrieval continues to handle XMLTV/JSON, never HTML.
            var isOfflineHtml = source == "uploaded" &&
                (ctx.Request.ContentType?.Split(';')[0].Trim().Equals("text/html",
                    StringComparison.OrdinalIgnoreCase) ?? false);
                        XDocument doc;
            if (TvtvBatchEnrichment.IsRequest(payload))
            {
                if (!TvtvOfflineEnrichment.IsTestRequest(ctx.Request.Host))
                {
                    await RejectAsync(ctx, StatusCodes.Status403Forbidden,
                        "Batch enrichment is restricted to the isolated localhost:18867 test with both flags enabled.");
                    return;
                }
                doc = TvtvBatchEnrichment.EnrichFile(payload, _target);
                source = "offline-enrichment-batch";
            }
            else if (TvtvOfflineEnrichment.IsRequest(payload))
            {
                if (!TvtvOfflineEnrichment.IsTestRequest(ctx.Request.Host))
                {
                    await RejectAsync(ctx, StatusCodes.Status403Forbidden,
                        "Offline enrichment is restricted to authenticated localhost:18867 test with both flags enabled.");
                    return;
                }
                doc = TvtvOfflineEnrichment.EnrichFile(payload, _target);
                source = "offline-enrichment";
            }
            else if (isOfflineHtml)
            {
                doc = TvtvHtmlXmltv.Convert(payload);
                source = "tvtv-html-offline";
            }
            else doc = ParseGuide(payload);

            // Offline HTML imports only: merge against the existing multi-day XMLTV.
            // Never execute this path for XMLTV/JSON sourceUrl or enrichment requests.
            if (source == "tvtv-html-offline")
            {
                if (!string.Equals(ctx.Request.Host.Host, "localhost", StringComparison.OrdinalIgnoreCase) ||
                    ctx.Request.Host.Port != 18867)
                {
                    await RejectAsync(ctx, StatusCodes.Status403Forbidden,
                        "Manual multi-day merge is restricted to the isolated localhost:18867 test.");
                    return;
                }
                var merged = await TvtvXmltvMerge.MergeAndSaveAsync(
                    doc, _target, MaxBytes, ctx.RequestAborted).ConfigureAwait(false);
                doc = merged.Document;
                await ctx.Response.WriteAsJsonAsync(new
                {
                    ok = true, source, file = _target,
                    channels = doc.Root!.Elements("channel").Count(),
                    programmes = doc.Root.Elements("programme").Count(),
                    added = merged.Added, duplicates = merged.Duplicates,
                    enriched = merged.Enriched, unchanged = !merged.Changed,
                    backup = merged.BackupFile,
                    warning = "Assign this source manually in the test NextPVR UI; no EPG update was triggered."
                }).ConfigureAwait(false);
                return;
            }
            var xml = Encoding.UTF8.GetBytes(doc.ToString(SaveOptions.DisableFormatting));
            if (xml.Length > MaxBytes) throw new FormatException("Generated guide exceeds 32 MiB.");
            Directory.CreateDirectory(_directory);
            var temp = Path.Combine(_directory, ".tvtv-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                await File.WriteAllBytesAsync(temp, xml, ctx.RequestAborted).ConfigureAwait(false);
                File.Move(temp, _target, overwrite: true); // never touches epg.xml
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            await ctx.Response.WriteAsJsonAsync(new
            {
                ok = true, source, file = _target,
                channels = doc.Root!.Elements("channel").Count(),
                programmes = doc.Root.Elements("programme").Count(),
                warning = "Assign this source manually in the test NextPVR UI; no EPG update was triggered."
            }).ConfigureAwait(false);
        }
        catch (TvtvXmltvMerge.ConcurrentMergeException)
        { await RejectAsync(ctx, 409, "Existing guide changed during manual merge. Retry import."); }
        catch (IOException)
        { await RejectAsync(ctx, 409, "Could not safely persist the manual merge or backup."); }
        catch (JsonException) { await RejectAsync(ctx, 400, "Invalid JSON guide data."); }
        catch (XmlException) { await RejectAsync(ctx, 400, "Invalid XMLTV (DTD/external entities forbidden)."); }
        catch (FormatException ex) { await RejectAsync(ctx, 400, ex.Message); }
        catch (HttpRequestException) { await RejectAsync(ctx, 502, "TVTV source unavailable."); }
        catch (TaskCanceledException) when (!ctx.RequestAborted.IsCancellationRequested)
        { await RejectAsync(ctx, 504, "TVTV source timed out."); }
    }

    private static async Task RejectAsync(HttpContext ctx, int status, string message)
    {
        ctx.Response.StatusCode = status;
        await ctx.Response.WriteAsJsonAsync(new { error = message });
    }

    private static async Task<byte[]> ReadBoundedAsync(Stream stream, int limit, CancellationToken token)
    {
        using var buffer = new MemoryStream();
        var block = new byte[8192];
        while (true)
        {
            var read = await stream.ReadAsync(block.AsMemory(), token).ConfigureAwait(false);
            if (read == 0) break;
            if (buffer.Length + read > limit) throw new FormatException("Payload exceeds 32 MiB.");
            buffer.Write(block, 0, read);
        }
        return buffer.ToArray();
    }

    // XMLTV source or normalized TVTV JSON: no HTML scraping or vendor API assumptions.
    private static XDocument ParseGuide(string payload)
    {
        if (payload.TrimStart().StartsWith('<'))
        {
            using var reader = XmlReader.Create(new StringReader(payload), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaxBytes,
                MaxCharactersFromEntities = 0
            });
            var xml = XDocument.Load(reader);
            ValidateXmltv(xml);
            return xml;
        }
        using var json = JsonDocument.Parse(payload);
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("channels", out var channels) || channels.ValueKind != JsonValueKind.Array ||
            !root.TryGetProperty("programmes", out var programmes) || programmes.ValueKind != JsonValueKind.Array)
            throw new FormatException("Expected JSON object containing channels[] and programmes[].");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var channelElements = new List<XElement>();
        foreach (var ch in channels.EnumerateArray())
        {
            if (channelElements.Count >= 5000) throw new FormatException("Too many channels.");
            var id = Required(ch, "id");
            if (!ids.Add(id)) throw new FormatException("Duplicate channel id: " + id);
            var element = new XElement("channel", new XAttribute("id", id),
                new XElement("display-name", Required(ch, "displayName")));
            var icon = Optional(ch, "icon");
            if (icon != null && Uri.TryCreate(icon, UriKind.Absolute, out var uri) &&
                uri.Scheme == Uri.UriSchemeHttps)
                element.Add(new XElement("icon", new XAttribute("src", icon)));
            channelElements.Add(element);
        }
        var programElements = new List<XElement>();
        foreach (var p in programmes.EnumerateArray())
        {
            if (programElements.Count >= 100000) throw new FormatException("Too many programmes.");
            var channel = Required(p, "channel");
            if (!ids.Contains(channel)) throw new FormatException("Unknown channel: " + channel);
            if (!DateTimeOffset.TryParse(Required(p, "start"), CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var start) ||
                !DateTimeOffset.TryParse(Required(p, "stop"), CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var stop) || stop <= start)
                throw new FormatException("Invalid programme dates.");
            // Offsets must be present: never silently interpret local/UTC times.
            if (!HasOffset(Required(p, "start")) || !HasOffset(Required(p, "stop")))
                throw new FormatException("Programme times require timezone offsets (e.g. -05:00 or Z).");
            var program = new XElement("programme",
                new XAttribute("start", XmltvTime(start)), new XAttribute("stop", XmltvTime(stop)),
                new XAttribute("channel", channel), new XElement("title", Required(p, "title")));
            var description = Optional(p, "description");
            if (!string.IsNullOrWhiteSpace(description)) program.Add(new XElement("desc", description));
            var subtitle = Optional(p, "subtitle");
            if (!string.IsNullOrWhiteSpace(subtitle)) program.Add(new XElement("sub-title", subtitle));
            var category = Optional(p, "category");
            if (!string.IsNullOrWhiteSpace(category)) program.Add(new XElement("category", category));
            programElements.Add(program);
        }
        var doc = new XDocument(new XElement("tv", new XAttribute("generator-info-name", "Artwork Portal 2.5.0 TVTV native adapter"),
            channelElements, programElements));
        ValidateXmltv(doc);
        return doc;
    }

    private static string Required(JsonElement obj, string key) =>
        Optional(obj, key) is { Length: > 0 } s ? s : throw new FormatException("Required string missing: " + key);
    private static string? Optional(JsonElement obj, string key) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var val) &&
        val.ValueKind == JsonValueKind.String ? val.GetString()?.Trim() : null;
    private static bool HasOffset(string value) =>
        value.EndsWith('Z') ||
        (value.Length >= 6 && (value[^6] == '+' || value[^6] == '-') && value[^3] == ':');
    private static string XmltvTime(DateTimeOffset time) =>
        time.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + " " +
        time.ToString("zzz", CultureInfo.InvariantCulture).Replace(":", "");

    private static void ValidateXmltv(XDocument xml)
    {
        if (xml.Root?.Name != "tv") throw new FormatException("Root element must be <tv>.");
        var channels = xml.Root.Elements("channel").ToArray();
        var programs = xml.Root.Elements("programme").ToArray();
        if (channels.Length == 0 || programs.Length == 0)
            throw new FormatException("Guide must have channels and programmes.");
        if (channels.Length > 5000 || programs.Length > 100000)
            throw new FormatException("Guide exceeds allowed record counts.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in channels)
        {
            var id = (string?)c.Attribute("id");
            if (string.IsNullOrWhiteSpace(id) || !ids.Add(id) || !c.Elements("display-name").Any())
                throw new FormatException("Invalid or duplicate XMLTV channel.");
        }
        foreach (var p in programs)
        {
            if (!ids.Contains((string?)p.Attribute("channel") ?? "") ||
                p.Attribute("start") == null || p.Attribute("stop") == null || !p.Elements("title").Any())
                throw new FormatException("Programme missing channel, times or title.");
        }
    }
}
