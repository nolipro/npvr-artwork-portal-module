using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace NextPVR.ArtworkPortal.Tests;

public static class TvtvArtworkTests
{
    public static void Register(List<(string Name, Func<Task> Fn)> tests)
    {
        tests.Add(("tvtv.artwork-thumbnail-url", ThumbnailUrlValidation));
        tests.Add(("tvtv.artwork-unconfigured", Unconfigured));
        tests.Add(("tvtv.artwork-suggestions", SuggestionsFromGuide));
        tests.Add(("tvtv.artwork-preview", PreviewProxy));
        tests.Add(("tvtv.artwork-website-posters", WebsitePosters));
    }

    private const string Asset111 = "https://zpmc.tmsimg.com/assets/p111_b_v1_aa.jpg";
    private const string Asset222 = "https://zpmc.tmsimg.com/assets/p222_b_v1_ab.jpg";
    private const string Asset333 = "https://zpmc.tmsimg.com/assets/p333_b_v1_ac.jpg";
    private const string Asset444 = "https://zpmc.tmsimg.com/assets/p444_b_v1_ad.jpg";
    private const string Asset555 = "https://zpmc.tmsimg.com/assets/p555_b_v1_ae.jpg";

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public List<string> Requests { get; } = new();

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Requests) { Requests.Add(request.RequestUri!.ToString()); }
            return Task.FromResult(_responder(request));
        }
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

    private static string QueryValue(Uri uri, string key)
    {
        foreach (var part in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var index = part.IndexOf('=');
            var name = Uri.UnescapeDataString(index < 0 ? part : part[..index]);
            if (name == key) return Uri.UnescapeDataString(index < 0 ? "" : part[(index + 1)..]);
        }
        return "";
    }

    private static long Epoch(int year, int month, int day, int hour) =>
        new DateTimeOffset(year, month, day, hour, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();

    private static PortalConfig Configured(string subdir, out EpgSettings settings)
    {
        var config = TestConfig.Make(TestEnv.PathOf(subdir));
        settings = new EpgSettings(config.UserDataDir);
        settings.Save(new EpgOptions(true, "J0J 1R0", "antenna", "", "tvtv",
            "CAN-OTAJ0J1R0-DEFAULT", "lineupId", "-", "OTA", "Antenne locale (OTA)", 14, "", ""));
        return config;
    }

    private static void WriteGuide(PortalConfig config, string programmes)
    {
        var path = Path.Combine(config.UserDataDir, "artwork-portal", "tvtv.xml");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path,
            "<tv><channel id=\"tvtv.ca.45867\"><display-name>2.1 CBFTDT</display-name></channel>" +
            programmes + "</tv>");
    }

    private static string GridJson(params (string Title, string Start, string? Thumb)[] events)
    {
        var sb = new StringBuilder("{\"channels\":[{\"channelId\":\"45867\",\"channelNo\":\"2.1\",\"callSign\":\"CBFTDT\",\"events\":[");
        for (var i = 0; i < events.Length; i++)
        {
            if (i > 0) sb.Append(',');
            var (title, start, thumb) = events[i];
            sb.Append("{\"startTime\":\"").Append(start)
                .Append("\",\"endTime\":\"2026-12-27T23:59:00Z\"");
            if (thumb != null) sb.Append(",\"thumbnail\":\"").Append(thumb).Append('"');
            sb.Append(",\"program\":{\"title\":\"").Append(title).Append("\"}}");
        }
        sb.Append("]}]}");
        return sb.ToString();
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage ImageResponse(byte[] bytes, string contentType)
    {
        var res = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        res.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return res;
    }

    private static Task ThumbnailUrlValidation()
    {
        Check.Equal(Asset111, TvtvArtworkService.BuildThumbnailUrl("p111_b_v1_aa"), "thumbnail id maps to asset url");
        Check.Equal("https://zpmc.tmsimg.com/assets/GNLZZGG003XKTX4.jpg", TvtvArtworkService.BuildThumbnailUrl("GNLZZGG003XKTX4"), "sports id maps to asset url");
        Check.Equal(Asset111, TvtvArtworkService.BuildThumbnailUrl("https://zpmc.tmsimg.com/assets/p111_b_v1_aa.jpg"), "allow-listed full URL kept");
        Check.Equal(Asset111, TvtvArtworkService.BuildThumbnailUrl("//zpmc.tmsimg.com/assets/p111_b_v1_aa.jpg"), "protocol-relative URL normalized");
        foreach (var bad in new[]
        {
            null, "", "   ", "../p111", "a/b", "p111.jpg?x=1", "p111.gif", "..",
            "https://evil.test/assets/p111_b_v1_aa.jpg",
            "http://zpmc.tmsimg.com/assets/p111_b_v1_aa.jpg",
            "https://zpmc.tmsimg.com/assets/p111_b_v1_aa.exe",
            "https://zpmc.tmsimg.com/other/p111_b_v1_aa.jpg",
            new string('a', 81),
        })
        {
            Check.True(TvtvArtworkService.BuildThumbnailUrl(bad) == null, $"rejects thumbnail {bad}");
        }
        return Task.CompletedTask;
    }

    private static async Task Unconfigured()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var config = TestConfig.Make(TestEnv.PathOf("tvtv-artwork-unconfigured"));
        var settings = new EpgSettings(config.UserDataDir);
        var service = new TvtvArtworkService(config, settings,
            new StubHandler(_ => throw new InvalidOperationException("network must not be called")));
        var result = await service.GetSuggestionsAsync("Bluey");
        Check.Equal(false, result["available"], "unconfigured unavailable");
        Check.Equal("tvtvArtwork.unavailable", result["messageKey"], "unconfigured messageKey");
        Check.Equal("TVTV.ca XMLTV guide is missing or unreadable", result["message"], "unconfigured message");
        Check.Equal(0, ((IEnumerable<Dictionary<string, object?>>)result["suggestions"]!).Count(), "unconfigured no suggestions");

        await Check.ThrowsHttpAsync(() => service.GetSuggestionsAsync("   "), 400, "Invalid title for TVTV.ca search");
        await Check.ThrowsHttpAsync(() => service.GetSuggestionsAsync(new string('a', 161)), 400, "Invalid title for TVTV.ca search");
    }

    private static async Task SuggestionsFromGuide()
    {
        using var _ = PortalI18n.UseLanguage("en");
        const string guideProgrammes = """
            <programme start="20261227100000 +0000" stop="20261227103000 +0000" channel="tvtv.ca.45867"><title>Bluey</title></programme>
            <programme start="20261227150000 +0000" stop="20261227153000 +0000" channel="tvtv.ca.45867"><title>Bluey</title></programme>
            <programme start="20261227173000 +0000" stop="20261227180000 +0000" channel="tvtv.ca.45867"><title>Bluey S01E02</title></programme>
            <programme start="20261228010000 +0000" stop="20261228013000 +0000" channel="tvtv.ca.45867"><title>Bluey</title></programme>
            <programme start="20261227100000 +0000" stop="20261227103000 +0000" channel="tvtv.ca.45867"><title>Other Show</title></programme>
            """;
        var config = Configured("tvtv-artwork-suggestions", out var settings);
        WriteGuide(config, guideProgrammes);

        var t06 = Epoch(2026, 12, 27, 6);
        var t12 = Epoch(2026, 12, 27, 12);
        var t00 = Epoch(2026, 12, 28, 0);
        var grid06 = GridJson(
            ("Bluey", "2026-12-27T10:00:00Z", "p111_b_v1_aa"),
            ("Bluey", "2026-12-27T11:00:00Z", "p111_b_v1_aa"),
            ("Bluey", "2026-12-27T11:30:00Z", "p222_b_v1_ab"),
            ("Other Show", "2026-12-27T10:00:00Z", "p999_b_v1_aa"));
        var grid12 = GridJson(
            ("Bluey", "2026-12-27T15:00:00Z", "p111_b_v1_aa"),
            ("Bluey", "2026-12-27T17:30:00Z", "p333_b_v1_ac"),
            ("Bluey", "2026-12-27T17:45:00Z", null));
        var grid00 = GridJson(("Bluey", "2026-12-28T01:00:00Z", "p444_b_v1_ad"));
        var handler = new StubHandler(req =>
        {
            var time = QueryValue(req.RequestUri!, "time");
            return JsonResponse(time == t06.ToString() ? grid06
                : time == t12.ToString() ? grid12
                : time == t00.ToString() ? grid00
                : GridJson());
        });
        var service = new TvtvArtworkService(config, settings, handler);

        var res = await service.GetSuggestionsAsync("Bluey");
        Check.Equal(true, res["available"], "tvtv available");
        var list = ((IEnumerable<Dictionary<string, object?>>)res["suggestions"]!).ToList();
        Check.Equal(4, list.Count, "distinct tvtv suggestions");
        Check.Equal(Asset111, list[0]["url"], "most frequent artwork first");
        Check.Equal(3, list[0]["count"], "asset111 count");
        Check.Equal("2026-12-27T15:00:00Z", list[0]["lastSeen"], "asset111 last seen");
        Check.Equal("api/tvtv/preview?url=" + Uri.EscapeDataString(Asset111), list[0]["preview"], "tvtv preview endpoint");
        Check.Equal(Asset444, list[1]["url"], "most recent single occurrence second");
        Check.Equal(Asset333, list[2]["url"], "asset333 third");
        Check.Equal(Asset222, list[3]["url"], "asset222 last");

        var requestedTimes = handler.Requests.Select(u => QueryValue(new Uri(u), "time")).ToHashSet();
        Check.True(requestedTimes.SetEquals(new[] { t06.ToString(), t12.ToString(), t00.ToString() }),
            "only grid chunks containing the searched title are fetched");
        foreach (var url in handler.Requests)
        {
            Check.Contains("lineupId=CAN-OTAJ0J1R0-DEFAULT", url, "tvtv lineup in grid URL");
            Check.Contains("postalCode=J0J1R0", url, "tvtv postal code in grid URL");
            Check.Contains("timespan=6", url, "tvtv six-hour grid window");
        }

        // Normalized queries hit the same programmes.
        foreach (var q in new[] { "Bluey_99999", "Bluey_MV01249005", "BLUEY S01E02", "Blue" })
        {
            var same = await service.GetSuggestionsAsync(q);
            Check.Equal(4, ((IEnumerable<Dictionary<string, object?>>)same["suggestions"]!).Count(), $"normalized tvtv query {q}");
        }

        // A query with no match in the local guide returns no suggestions without calling the network.
        var before = handler.Requests.Count;
        var none = await service.GetSuggestionsAsync("Nothing");
        Check.Equal(true, none["available"], "no match still available");
        Check.Equal(0, ((IEnumerable<Dictionary<string, object?>>)none["suggestions"]!).Count(), "no tvtv suggestions");
        Check.Equal(before, handler.Requests.Count, "no grid request when the guide has no matching title");

        // Without tvtv.xml the service falls back to scanning the upcoming 48 hours.
        var fallbackConfig = Configured("tvtv-artwork-fallback", out var fallbackSettings);
        var fallbackHandler = new StubHandler(_ =>
            JsonResponse(GridJson(("Bluey", "2026-12-27T10:00:00Z", "p555_b_v1_ae"))));
        var fallback = new TvtvArtworkService(fallbackConfig, fallbackSettings, fallbackHandler);
        var fallbackRes = await fallback.GetSuggestionsAsync("Bluey");
        Check.Equal(true, fallbackRes["available"], "fallback available");
        var fallbackList = ((IEnumerable<Dictionary<string, object?>>)fallbackRes["suggestions"]!).ToList();
        Check.Equal(1, fallbackList.Count, "fallback suggestion");
        Check.Equal(Asset555, fallbackList[0]["url"], "fallback asset url");
        Check.Equal(8, fallbackHandler.Requests.Count, "fallback scans eight six-hour chunks");

        // All chunk requests failing → available:false with localized message.
        var failingConfig = Configured("tvtv-artwork-failing", out var failingSettings);
        WriteGuide(failingConfig, guideProgrammes);
        var failing = new TvtvArtworkService(failingConfig, failingSettings,
            new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.BadGateway)));
        var failed = await failing.GetSuggestionsAsync("Bluey");
        Check.Equal(false, failed["available"], "network failure unavailable");
        Check.Equal("tvtv.serviceUnavailable", failed["messageKey"], "network failure messageKey");
        Check.Equal("TVTV.ca is configured, but guide data is temporarily unavailable.", failed["message"], "network failure message");
    }

    private static async Task WebsitePosters()
    {
        using var _ = PortalI18n.UseLanguage("en");
        const string guideProgrammes = """
            <programme start="20261227100000 +0000" stop="20261227103000 +0000" channel="tvtv.ca.45867"><title>Fire Country</title></programme>
            """;
        var config = Configured("tvtv-artwork-website", out var settings);
        WriteGuide(config, guideProgrammes);
        const string websiteAsset = "https://www.tvtv.ca/api/v2/gn/pi/assets/p33708870_b_v12_ab.jpg";
        const string grid = """
            {"channels":[{"channelId":"45867","channelNo":"2.1","callSign":"CBFTDT","events":[
              {"startTime":"2026-12-27T10:00:00Z","endTime":"2026-12-27T11:00:00Z",
               "thumbnail":"p32384285_e_v4_aa",
               "program":{"title":"Fire Country","tmsId":"EP048482030063"}}
            ]}]}
            """;
        var handler = new StubHandler(req =>
        {
            if (req.RequestUri!.AbsolutePath == "/dlg/program")
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("<img src=\"/api/v2/gn/pi/assets/p33708870_b_v12_ab.jpg\">", Encoding.UTF8, "text/html")
                };
            return JsonResponse(grid);
        });
        var service = new TvtvArtworkService(config, settings, handler);
        var res = await service.GetSuggestionsAsync("Fire Country");
        Check.Equal(true, res["available"], "TVTV website search available");
        var list = ((IEnumerable<Dictionary<string, object?>>)res["suggestions"]!).ToList();
        Check.Equal(2, list.Count, "website poster included alongside guide artwork");
        Check.Equal("https://zpmc.tmsimg.com/assets/p32384285_e_v4_aa.jpg", list[0]["url"], "guide artwork first");
        Check.Equal(websiteAsset, list[1]["url"], "TVTV website poster URL alongside guide artwork");
        Check.Equal("api/tvtv/preview?url=" + Uri.EscapeDataString(websiteAsset), list[1]["preview"], "website poster preview endpoint");
        Check.True(handler.Requests.Any(u => u.Contains("/dlg/program?id=EP048482030063", StringComparison.Ordinal)), "program dialog endpoint queried for website artwork");
    }

    private static async Task PreviewProxy()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var config = TestConfig.Make(TestEnv.PathOf("tvtv-artwork-preview"));
        var settings = new EpgSettings(config.UserDataDir);
        var jpeg = TestImages.Jpg(24, 32, seed: 11);
        var handler = new StubHandler(_ => ImageResponse(jpeg, "image/jpeg"));
        var service = new TvtvArtworkService(config, settings, handler);

        var ok = PreviewContext();
        await service.HandlePreviewAsync(ok, Query(Asset111));
        Check.Equal(200, ok.Response.StatusCode, "tvtv preview jpeg status");
        Check.Equal("image/jpeg", ok.Response.ContentType, "tvtv preview jpeg content-type");
        Check.Equal("private, max-age=300", ok.Response.Headers.CacheControl.ToString(), "tvtv preview cache-control");
        Check.Equal("nosniff", ok.Response.Headers["X-Content-Type-Options"].ToString(), "tvtv preview nosniff");
        Check.True(((MemoryStream)ok.Response.Body).ToArray().SequenceEqual(jpeg), "tvtv preview jpeg bytes");

        const string websiteAsset = "https://www.tvtv.ca/api/v2/gn/pi/assets/p33708870_b_v12_ab.jpg";
        var web = PreviewContext();
        await service.HandlePreviewAsync(web, Query(websiteAsset));
        Check.Equal(200, web.Response.StatusCode, "tvtv website poster preview status");
        Check.Contains(websiteAsset, handler.Requests[^1], "TVTV website poster URL proxied");

        var before = handler.Requests.Count;
        var bad = PreviewContext();
        await Check.ThrowsHttpAsync(() => service.HandlePreviewAsync(bad, Query("https://evil.test/assets/x.jpg")),
            400, "Invalid TVTV.ca image URL");
        Check.Equal(before, handler.Requests.Count, "tvtv invalid preview URL made no request");
    }
}
