using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Primitives;

namespace NextPVR.ArtworkPortal.Tests;

public static class GridTests
{
    public static void Register(List<(string Name, Func<Task> Fn)> tests)
    {
        tests.Add(("grid.validation-and-normalization", ValidationAndNormalization));
        tests.Add(("grid.suggestions-database", SuggestionsDatabase));
        tests.Add(("grid.preview-proxy", PreviewProxy));
    }

    private const string Asset1 = "https://zpmc.tmsimg.com/assets/p1_e_v1_aa.jpg";
    private const string Asset2 = "https://zpmc.tmsimg.com/assets/p2_e_v2_aa.jpg";
    private const string Asset3 = "https://zpmc.tmsimg.com/assets/p3_e_v3_aa.jpg";
    private const string Asset4 = "https://zpmc.tmsimg.com/assets/p4_e_v4_aa.jpg";

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public List<string> Requests { get; } = new();

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.ToString());
            return Task.FromResult(_responder(request));
        }
    }

    private sealed class ChunkedContent : HttpContent
    {
        private readonly byte[] _bytes;
        public ChunkedContent(byte[] bytes) => _bytes = bytes;

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            var offset = 0;
            while (offset < _bytes.Length)
            {
                var count = Math.Min(64 * 1024, _bytes.Length - offset);
                await stream.WriteAsync(_bytes.AsMemory(offset, count));
                offset += count;
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private static HttpResponseMessage ImageResponse(byte[] bytes, string contentType)
    {
        var res = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        res.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return res;
    }

    private static DefaultHttpContext PreviewContext()
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = "GET";
        ctx.Response.Body = new MemoryStream();
        return ctx;
    }

    private static IQueryCollection Query(string url)
        => new QueryCollection(new Dictionary<string, StringValues>(StringComparer.Ordinal)
        {
            ["url"] = new StringValues(url),
        });

    private static void CreateGridDb(PortalConfig config, params (string Title, string? Md5, string Start)[] rows)
    {
        var dbPath = Path.Combine(config.UserDataDir, "npvr.db3");
        var csb = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        };
        using (var conn = new SqliteConnection(csb.ToString()))
        {
            conn.Open();
            using (var create = conn.CreateCommand())
            {
                create.CommandText = "CREATE TABLE EPG_EVENT (oid INTEGER PRIMARY KEY AUTOINCREMENT, title TEXT NOT NULL, md5 TEXT, start_time TEXT NOT NULL)";
                create.ExecuteNonQuery();
            }
            foreach (var row in rows)
            {
                using var insert = conn.CreateCommand();
                insert.CommandText = "INSERT INTO EPG_EVENT (title, md5, start_time) VALUES ($title, $md5, $start)";
                insert.Parameters.AddWithValue("$title", row.Title);
                insert.Parameters.AddWithValue("$md5", (object?)row.Md5 ?? DBNull.Value);
                insert.Parameters.AddWithValue("$start", row.Start);
                insert.ExecuteNonQuery();
            }
        }
    }

    private static Task ValidationAndNormalization()
    {
        Check.True(GridSuggestionsService.TryValidateAssetUrl(Asset1, out var uri), "valid asset URL");
        Check.Equal("zpmc.tmsimg.com", uri.Host, "asset host");
        Check.True(GridSuggestionsService.TryValidateAssetUrl("  https://ZPMC.TMSIMG.COM/assets/p9_e_v1_aa.PNG  ", out _), "uppercase host and extension");
        Check.True(GridSuggestionsService.TryValidateAssetUrl("https://zpmc.tmsimg.com/assets/p123_e_v9_aa.webp", out _), "webp asset");

        foreach (var bad in new[]
        {
            null,
            "",
            "   ",
            "http://zpmc.tmsimg.com/assets/p1_e_v1_aa.jpg",
            "https://evil.test/assets/p1_e_v1_aa.jpg",
            "https://zpmc.tmsimg.com.evil.test/assets/p1_e_v1_aa.jpg",
            "https://zpmc.tmsimg.com:444/assets/p1_e_v1_aa.jpg",
            "https://user@zpmc.tmsimg.com/assets/p1_e_v1_aa.jpg",
            "https://zpmc.tmsimg.com/assets/../p1_e_v1_aa.jpg",
            "https://zpmc.tmsimg.com/assets/p1_e_v1_aa.gif",
            "https://zpmc.tmsimg.com/assets/p1_e_v1_aa.exe",
            "https://zpmc.tmsimg.com/assets/p1_e_v1_aa.jpg?x=1",
            "https://zpmc.tmsimg.com/assets/p1_e_v1_aa.jpg#frag",
            "https://zpmc.tmsimg.com/other/p1_e_v1_aa.jpg",
            "https://zpmc.tmsimg.com/assets/",
            "https://zpmc.tmsimg.com/assets/p1 e_v1_aa.jpg",
            "https://zpmc.tmsimg.com/assets/" + new string('a', 400) + ".jpg",
            "javascript:alert(1)",
            "file:///etc/passwd",
        })
        {
            Check.False(GridSuggestionsService.TryValidateAssetUrl(bad, out _), $"rejects asset URL {bad}");
        }

        Check.True(GridSuggestionsService.TryValidateTvtvWebsiteAssetUrl(
            "https://www.tvtv.ca/api/v2/gn/pi/assets/p33708870_b_v12_ab.jpg", out var websiteUri), "TVTV.ca website poster URL accepted");
        Check.Equal("www.tvtv.ca", websiteUri.Host, "TVTV.ca website asset host");
        Check.True(GridSuggestionsService.TryValidatePreviewUrl(
            "https://www.tvtv.ca/api/v2/gn/pi/assets/p34884733_b_v11_ab.jpg", out _), "website poster accepted by preview validator");
        foreach (var bad in new[]
        {
            "http://www.tvtv.ca/api/v2/gn/pi/assets/p1_b_v1_aa.jpg",
            "https://evil.test/api/v2/gn/pi/assets/p1_b_v1_aa.jpg",
            "https://www.tvtv.ca/api/v2/gn/pi/other/p1_b_v1_aa.jpg",
            "https://www.tvtv.ca/api/v2/gn/pi/assets/../p1_b_v1_aa.jpg",
            "https://www.tvtv.ca/api/v2/gn/pi/assets/p1_b_v1_aa.exe",
            "https://www.tvtv.ca/api/v2/gn/pi/assets/p1_b_v1_aa.jpg?w=240",
            "https://user@www.tvtv.ca/api/v2/gn/pi/assets/p1_b_v1_aa.jpg",
        })
        {
            Check.False(GridSuggestionsService.TryValidateTvtvWebsiteAssetUrl(bad, out _), $"rejects TVTV.ca website URL {bad}");
        }

        Check.Equal("bluey", GridSuggestionsService.NormalizeTitle("Bluey_12345"), "strip nextpvr id");
        Check.Equal("la course des tuques", GridSuggestionsService.NormalizeTitle("La course des tuques_MV01249005"), "strip TMS movie id suffix");
        Check.Equal("bluey", GridSuggestionsService.NormalizeTitle("Bluey S01E02"), "strip episode suffix");
        Check.Equal("bluey", GridSuggestionsService.NormalizeTitle("Bluey (2020)"), "strip year suffix");
        Check.Equal("bluey", GridSuggestionsService.NormalizeTitle("  Bluey__12345  "), "trim and normalize");
        Check.Equal("9-1-1", GridSuggestionsService.NormalizeTitle("9-1-1"), "keeps meaningful punctuation");
        Check.Equal("cafe", GridSuggestionsService.NormalizeTitle("Café_55555"), "accent-insensitive");
        Check.Equal("", GridSuggestionsService.NormalizeTitle("   "), "blank title");
        return Task.CompletedTask;
    }

    private static async Task SuggestionsDatabase()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var config = TestConfig.Make(TestEnv.PathOf("grid-db"));
        CreateGridDb(config,
            ("Bluey_12345", Asset1, "2026-01-01 10:00:00"),
            ("Bluey_12345", Asset1, "2026-01-02 10:00:00"),
            ("Bluey_12345", Asset2, "2026-01-03 10:00:00"),
            ("Bluey_99999", Asset1, "2026-01-04 10:00:00"),
            ("Bluey S01E02", Asset3, "2026-01-05 10:00:00"),
            ("Bluey (2020)", Asset4, "2026-01-06 10:00:00"),
            ("Bluey", "https://evil.test/assets/x.jpg", "2026-01-07 10:00:00"),
            ("Bluey", "http://zpmc.tmsimg.com/assets/x.jpg", "2026-01-07 10:00:00"),
            ("Bluey", "https://zpmc.tmsimg.com/assets/x.exe", "2026-01-07 10:00:00"),
            ("Bluey", "https://zpmc.tmsimg.com/assets/../x.jpg", "2026-01-07 10:00:00"),
            ("   ", Asset1, "2026-01-07 10:00:00"),
            ("Bluey", null, "2026-01-07 10:00:00"),
            ("Bluey", "", "2026-01-07 10:00:00"));

        var dbPath = Path.Combine(config.UserDataDir, "npvr.db3");
        var before = File.ReadAllBytes(dbPath);
        var service = new GridSuggestionsService(config, new StubHandler(_ => throw new InvalidOperationException("preview must not be called")));

        var res = await service.GetSuggestionsAsync("Bluey");
        Check.Equal(true, res["available"], "grid available");
        var suggestions = (IEnumerable<Dictionary<string, object?>>)res["suggestions"]!;
        var list = suggestions.ToList();
        Check.Equal(4, list.Count, "distinct asset suggestions");
        Check.Equal(Asset1, list[0]["url"], "most frequent first");
        Check.Equal(3, list[0]["count"], "asset1 count");
        Check.Equal("2026-01-04 10:00:00", list[0]["lastSeen"], "asset1 last seen");
        Check.Equal("api/grid/preview?url=" + Uri.EscapeDataString(Asset1), list[0]["preview"], "preview endpoint");
        // Ties on frequency are ordered by recency (last airing), then URL.
        Check.Equal(Asset4, list[1]["url"], "most recent single occurrence second");
        Check.Equal("2026-01-06 10:00:00", list[1]["lastSeen"], "asset4 last seen");
        Check.Equal(Asset3, list[2]["url"], "asset3 third");
        Check.Equal(Asset2, list[3]["url"], "asset2 last");
        Check.Equal(1, list[3]["count"], "asset2 count");

        // Different spellings of the same title hit the same normalized group.
        foreach (var q in new[] { "Bluey_12345", "bluey", "BLUEY (2020)", "Bluey S01E02" })
        {
            var same = await service.GetSuggestionsAsync(q);
            Check.Equal(4, ((IEnumerable<Dictionary<string, object?>>)same["suggestions"]!).Count(), $"normalized query {q}");
        }

        // Prefix and substring fallbacks.
        var prefix = await service.GetSuggestionsAsync("Blue");
        Check.Equal(4, ((IEnumerable<Dictionary<string, object?>>)prefix["suggestions"]!).Count(), "prefix search");
        var contains = await service.GetSuggestionsAsync("lue");
        Check.Equal(4, ((IEnumerable<Dictionary<string, object?>>)contains["suggestions"]!).Count(), "contains search");
        var none = await service.GetSuggestionsAsync("Nothing");
        Check.Equal(true, none["available"], "no match still available");
        Check.Equal(0, ((IEnumerable<Dictionary<string, object?>>)none["suggestions"]!).Count(), "no suggestions");

        // Blank/oversized titles are client errors.
        await Check.ThrowsHttpAsync(() => service.GetSuggestionsAsync("   "), 400, "Invalid title for TV guide search");
        await Check.ThrowsHttpAsync(() => service.GetSuggestionsAsync(new string('a', 161)), 400, "Invalid title for TV guide search");

        // Diagnostics counts valid rows/assets.
        var diag = await service.GetDiagnosticsAsync();
        Check.Equal(true, diag["available"], "diagnostics available");
        Check.Equal(true, diag["databasePresent"], "diagnostics databasePresent");
        Check.Equal(6, diag["events"], "diagnostics events");
        Check.Equal(4, diag["assets"], "diagnostics assets");

        // Read-only SQLite access must not alter the database file or leave journals.
        Check.True(File.ReadAllBytes(dbPath).SequenceEqual(before), "database untouched");
        Check.False(File.Exists(dbPath + "-wal"), "no WAL file");
        Check.False(File.Exists(dbPath + "-journal"), "no journal file");

        // Missing database → available:false.
        var missingConfig = TestConfig.Make(TestEnv.PathOf("grid-missing"));
        var missing = new GridSuggestionsService(missingConfig);
        var unavailable = await missing.GetSuggestionsAsync("Bluey");
        Check.Equal(false, unavailable["available"], "missing db unavailable");
        Check.Equal("grid.unavailable", unavailable["messageKey"], "missing db messageKey");
        Check.Equal("TV guide unavailable (npvr.db3 missing or unreadable)", unavailable["message"], "missing db message");
        Check.Equal(0, ((IEnumerable<Dictionary<string, object?>>)unavailable["suggestions"]!).Count(), "missing db no suggestions");
        var missingDiag = await missing.GetDiagnosticsAsync();
        Check.Equal(false, missingDiag["available"], "missing db diag available false");
        Check.Equal(false, missingDiag["databasePresent"], "missing db diag databasePresent false");

        // Corrupt database → available:false, no exception.
        var corruptConfig = TestConfig.Make(TestEnv.PathOf("grid-corrupt"));
        File.WriteAllText(Path.Combine(corruptConfig.UserDataDir, "npvr.db3"), "not a sqlite database");
        var corrupt = new GridSuggestionsService(corruptConfig);
        var corruptResult = await corrupt.GetSuggestionsAsync("Bluey");
        Check.Equal(false, corruptResult["available"], "corrupt db unavailable");
        Check.Equal("grid.unavailable", corruptResult["messageKey"], "corrupt db messageKey");
        Check.Equal(true, (await corrupt.GetDiagnosticsAsync())["databasePresent"], "corrupt db present");
    }

    private static async Task PreviewProxy()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var config = TestConfig.Make(TestEnv.PathOf("grid-preview"));
        var jpeg = TestImages.Jpg(24, 32, seed: 9);
        var png = TestImages.Png(20, 20);
        var responseKind = "ok";
        var handler = new StubHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            return responseKind switch
            {
                "404" => new HttpResponseMessage(HttpStatusCode.NotFound),
                "html" => ImageResponse(Encoding.UTF8.GetBytes("<html></html>"), "text/html"),
                "declared-large" => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent([1, 2, 3, 4])
                    {
                        Headers = { ContentLength = 5_000_001, ContentType = new MediaTypeHeaderValue("image/jpeg") },
                    },
                },
                "stream-large" => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ChunkedContent(new byte[5_000_001]) { Headers = { ContentType = new MediaTypeHeaderValue("image/jpeg") } },
                },
                "empty" => ImageResponse(Array.Empty<byte>(), "image/jpeg"),
                "throws-http" => throw new HttpRequestException("network down"),
                "throws-cancel" => throw new TaskCanceledException("timeout"),
                "redirect" => new HttpResponseMessage(HttpStatusCode.Found) { Headers = { Location = new Uri("https://zpmc.tmsimg.com/assets/p2_e_v2_aa.jpg") } },
                "png" => ImageResponse(png, "image/png"),
                _ => ImageResponse(jpeg, "image/jpeg"),
            };
        });
        var service = new GridSuggestionsService(config, handler);

        // Successful JPEG proxy: allow-listed host only, bounded cache, no sniffing.
        var ok = PreviewContext();
        await service.HandlePreviewAsync(ok, Query(Asset1));
        Check.Equal(200, ok.Response.StatusCode, "preview jpeg status");
        Check.Equal("image/jpeg", ok.Response.ContentType, "preview jpeg content-type");
        Check.Equal("private, max-age=300", ok.Response.Headers.CacheControl.ToString(), "preview cache-control");
        Check.Equal("nosniff", ok.Response.Headers["X-Content-Type-Options"].ToString(), "preview nosniff");
        Check.True(((MemoryStream)ok.Response.Body).ToArray().SequenceEqual(jpeg), "preview jpeg bytes");
        Check.Equal(Asset1, handler.Requests[^1], "preview requested exact asset URL");

        responseKind = "png";
        var pngCtx = PreviewContext();
        await service.HandlePreviewAsync(pngCtx, Query(Asset2));
        Check.Equal(200, pngCtx.Response.StatusCode, "preview png status");
        Check.Equal("image/png", pngCtx.Response.ContentType, "preview png content-type");
        Check.True(((MemoryStream)pngCtx.Response.Body).ToArray().SequenceEqual(png), "preview png bytes");

        // Invalid URL is rejected before any remote request.
        var requestsBefore = handler.Requests.Count;
        var bad = PreviewContext();
        await Check.ThrowsHttpAsync(() => service.HandlePreviewAsync(bad, Query("https://evil.test/assets/x.jpg")), 400, "Invalid TV guide image URL");
        Check.Equal(requestsBefore, handler.Requests.Count, "invalid URL made no request");

        // Remote failure statuses are relayed without swallowing.
        responseKind = "404";
        var notFound = PreviewContext();
        await service.HandlePreviewAsync(notFound, Query(Asset1));
        Check.Equal(404, notFound.Response.StatusCode, "preview relays 404");

        responseKind = "redirect";
        var redirect = PreviewContext();
        await service.HandlePreviewAsync(redirect, Query(Asset1));
        Check.Equal(302, redirect.Response.StatusCode, "redirect status relayed (not followed)");

        responseKind = "html";
        var html = PreviewContext();
        await service.HandlePreviewAsync(html, Query(Asset1));
        Check.Equal(415, html.Response.StatusCode, "non-image rejected 415");

        responseKind = "declared-large";
        var declaredLarge = PreviewContext();
        await service.HandlePreviewAsync(declaredLarge, Query(Asset1));
        Check.Equal(413, declaredLarge.Response.StatusCode, "declared too large 413");

        responseKind = "stream-large";
        var streamLarge = PreviewContext();
        await service.HandlePreviewAsync(streamLarge, Query(Asset1));
        Check.Equal(413, streamLarge.Response.StatusCode, "streamed too large 413");

        responseKind = "empty";
        var empty = PreviewContext();
        await service.HandlePreviewAsync(empty, Query(Asset1));
        Check.Equal(502, empty.Response.StatusCode, "empty body 502");

        responseKind = "throws-http";
        var httpError = PreviewContext();
        await service.HandlePreviewAsync(httpError, Query(Asset1));
        Check.Equal(502, httpError.Response.StatusCode, "http error 502");

        responseKind = "throws-cancel";
        var timeout = PreviewContext();
        await service.HandlePreviewAsync(timeout, Query(Asset1));
        Check.Equal(504, timeout.Response.StatusCode, "timeout 504");
    }
}
