using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace NextPVR.ArtworkPortal.Tests;

public static class NextPvrArtworkTests
{
    public static void Register(List<(string Name, Func<Task> Fn)> tests)
    {
        tests.Add(("nextpvr.url-validation-and-options", UrlValidationAndOptions));
        tests.Add(("nextpvr.local-service-search", LocalServiceSearch));
        tests.Add(("nextpvr.preview-proxy", PreviewProxy));
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public List<string> Requests { get; } = new();

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(_responder(request));
        }
    }

    private static HttpResponseMessage JsonResponse(string json, HttpStatusCode status = HttpStatusCode.OK)
    {
        var res = new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        return res;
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

    private static Task UrlValidationAndOptions()
    {
        Check.True(NextPvrArtworkService.TryNormalizeImageUrl(
            "https://artworks.thetvdb.com/banners/posters/73641-4_t.jpg", out var upgraded), "TVDB thumbnail accepted");
        Check.Equal("https://artworks.thetvdb.com/banners/posters/73641-4.jpg", upgraded, "TVDB thumbnail upgraded to full size");
        Check.True(NextPvrArtworkService.TryNormalizeImageUrl(
            "https://artworks.thetvdb.com/banners/fanart/original/73641-5.jpg", out var fanart), "TVDB fanart accepted");
        Check.Equal("https://artworks.thetvdb.com/banners/fanart/original/73641-5.jpg", fanart, "TVDB fanart unchanged");
        Check.True(NextPvrArtworkService.TryNormalizeImageUrl(
            "https://static.tvmaze.com/uploads/images/medium_portrait/560/1401459.jpg", out var tvmaze), "TVmaze accepted");
        Check.Equal("https://static.tvmaze.com/uploads/images/original_untouched/560/1401459.jpg", tvmaze, "TVmaze medium upgraded to original");
        Check.True(NextPvrArtworkService.TryNormalizeImageUrl(
            "https://static.tvmaze.com/uploads/images/original_untouched/560/1401459.jpg", out var tvmazeOriginal), "TVmaze original accepted");
        Check.Equal("https://static.tvmaze.com/uploads/images/original_untouched/560/1401459.jpg", tvmazeOriginal, "TVmaze original unchanged");
        Check.True(NextPvrArtworkService.TryNormalizeImageUrl(
            "https://image.tmdb.org/t/p/w342/abc.jpg", out _), "TMDB accepted");
        Check.True(NextPvrArtworkService.TryNormalizeImageUrl(
            "https://zpmc.tmsimg.com/assets/p24951908_e_v9_aa.jpg", out _), "TMS accepted");

        foreach (var bad in new[]
        {
            null,
            "",
            "http://artworks.thetvdb.com/banners/posters/73641-4.jpg",
            "https://evil.test/banners/posters/73641-4.jpg",
            "https://artworks.thetvdb.com.evil.test/banners/posters/73641-4.jpg",
            "https://artworks.thetvdb.com/banners/posters/73641-4.gif",
            "https://artworks.thetvdb.com/banners/posters/73641-4.jpg?x=1",
            "https://user@artworks.thetvdb.com/banners/posters/73641-4.jpg",
            "https://artworks.thetvdb.com:444/banners/posters/73641-4.jpg",
            "https://artworks.thetvdb.com/banners/../banners/posters/73641-4.jpg",
            "https://artworks.thetvdb.com/banners/images/missing/movie.jpg",
            "https://image.tmdb.org/other/abc.jpg",
            "https://static.tvmaze.com/other/1401459.jpg",
            "https://zpmc.tmsimg.com/other/p24951908_e_v9_aa.jpg",
            "javascript:alert(1)",
        })
        {
            Check.False(NextPvrArtworkService.TryNormalizeImageUrl(bad, out _), $"rejects image URL {bad}");
        }

        const string options = """
        [
          {"metadataPlugin":{"Name":"TheTVDB"},"itemName":"Les gags","images":[
            {"type":"poster","url":"https://artworks.thetvdb.com/banners/posters/1-1_t.jpg","size":"340x500"},
            {"type":"poster","url":"https://artworks.thetvdb.com/banners/posters/1-1_t.jpg","size":"340x500"},
            {"type":"fanart","url":"https://artworks.thetvdb.com/banners/fanart/original/1-2.jpg","size":"1920x1080"},
            {"type":"landscape","url":"https://artworks.thetvdb.com/banners/fanart/original/1-2_t.jpg","size":"640x360"},
            {"type":"poster","url":"https://artworks.thetvdb.com/banners/images/missing/movie.jpg","size":"680x1000"},
            {"type":"logo","url":"https://artworks.thetvdb.com/banners/logos/1.png","size":"800x310"}
          ]},
          {"metadataPlugin":{"Name":"TheTVDB"},"itemName":"Empty","images":[]},
          {"metadataPlugin":{"Name":"TVMAZE"},"itemName":"Gangs of Milano","images":[
            {"type":"poster","url":"https://static.tvmaze.com/uploads/images/medium_portrait/560/1401459.jpg","size":"210x295"}
          ]}
        ]
        """;
        var results = NextPvrArtworkService.ParseOptions(options, "Les gags");
        Check.Equal(2, results.Count, "groups with valid images");
        Check.Equal("Les gags", results[0]["name"], "exact normalized title ranked first");
        var images = (List<Dictionary<string, object?>>)results[0]["images"]!;
        Check.Equal(3, images.Count, "deduplicated and filtered images");
        Check.Equal("poster", images[0]["type"], "poster type");
        Check.Equal("https://artworks.thetvdb.com/banners/posters/1-1.jpg", images[0]["url"], "poster full size");
        Check.Equal("api/nextpvr/preview?url=" + Uri.EscapeDataString("https://artworks.thetvdb.com/banners/posters/1-1.jpg"), images[0]["preview"], "preview endpoint");
        Check.Equal("fanart", images[1]["type"], "fanart type");
        Check.Equal("landscape", images[2]["type"], "landscape type");
        Check.Equal("https://artworks.thetvdb.com/banners/fanart/original/1-2.jpg", images[2]["url"], "landscape full size");
        Check.Equal("TVMAZE", results[1]["plugin"], "plugin name kept");
        var tvmazeImages = (List<Dictionary<string, object?>>)results[1]["images"]!;
        Check.Equal("https://static.tvmaze.com/uploads/images/original_untouched/560/1401459.jpg", tvmazeImages[0]["url"], "TVmaze poster upgraded");
        return Task.CompletedTask;
    }

    private static async Task LocalServiceSearch()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var config = TestConfig.Make(TestEnv.PathOf("nextpvr-service"));
        const string pin = "0123456789abcdef0123456789abcdef";
        File.WriteAllText(Path.Combine(config.UserDataDir, "config.xml"),
            $"<Config><WebServer><Port>8866</Port><PinMD5>{pin}</PinMD5></WebServer></Config>");

        string? loginHash = null;
        var handler = new StubHandler(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri.Contains("method=session.initiate", StringComparison.Ordinal))
                return JsonResponse("{\"sid\":\"SID123\",\"salt\":\"SALT456\"}");
            if (uri.Contains("method=session.login", StringComparison.Ordinal))
            {
                loginHash = req.RequestUri.Query;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"stat\":\"ok\"}", Encoding.UTF8, "application/json") };
            }
            if (uri.Contains("method=recording.artwork.options", StringComparison.Ordinal))
                return JsonResponse("""
                [{"metadataPlugin":{"Name":"TheTVDB"},"itemName":"Les gags","images":[
                  {"type":"poster","url":"https://artworks.thetvdb.com/banners/posters/1-1_t.jpg","size":"340x500"},
                  {"type":"fanart","url":"https://artworks.thetvdb.com/banners/fanart/original/1-2.jpg","size":"1920x1080"}
                ]}]
                """);
            if (uri.Contains("method=session.logout", StringComparison.Ordinal))
                return JsonResponse("{\"stat\":\"ok\"}");
            return JsonResponse("[]", HttpStatusCode.NotFound);
        });

        var service = new NextPvrArtworkService(config, handler, "http://127.0.0.1:8866/services/service");
        var res = await service.GetOptionsAsync("Les gags");
        Check.Equal(true, res["available"], "service available");
        var results = (List<Dictionary<string, object?>>)res["results"]!;
        Check.Equal(1, results.Count, "one result group");
        var images = (List<Dictionary<string, object?>>)results[0]["images"]!;
        Check.Equal(2, images.Count, "two images");
        Check.Equal("https://artworks.thetvdb.com/banners/posters/1-1.jpg", images[0]["url"], "TVDB poster upgraded");

        var expectedHash = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(":" + pin + ":SALT456"))).ToLowerInvariant();
        Check.Contains("method=session.login", loginHash ?? "", "login called");
        Check.Contains("md5=" + expectedHash, loginHash ?? "", "PIN hash formula");
        var optionsRequest = handler.Requests.FirstOrDefault(r => r.Contains("method=recording.artwork.options", StringComparison.Ordinal)) ?? "";
        Check.Contains("text=Les%20gags", optionsRequest, "title encoded in options request");
        Check.Contains("sid=SID123", optionsRequest, "session id reused");
        var logoutRequest = handler.Requests.FirstOrDefault(r => r.Contains("method=session.logout", StringComparison.Ordinal)) ?? "";
        Check.Contains("sid=SID123", logoutRequest, "session logged out");

        // Missing config.xml -> graceful unavailable response.
        var missingConfig = TestConfig.Make(TestEnv.PathOf("nextpvr-service-missing"));
        var missing = new NextPvrArtworkService(missingConfig, new StubHandler(_ => throw new InvalidOperationException("must not call network")));
        var unavailable = await missing.GetOptionsAsync("Les gags");
        Check.Equal(false, unavailable["available"], "missing config unavailable");

        // Auth failure -> unavailable without throwing.
        var authFail = new NextPvrArtworkService(config, new StubHandler(req =>
            req.RequestUri!.ToString().Contains("method=session.initiate", StringComparison.Ordinal)
                ? JsonResponse("{\"sid\":\"S\",\"salt\":\"X\"}")
                : JsonResponse("{\"stat\":\"failed\"}")), "http://127.0.0.1:8866/services/service");
        var failed = await authFail.GetOptionsAsync("Les gags");
        Check.Equal(false, failed["available"], "auth failure unavailable");

        await Check.ThrowsHttpAsync(() => service.GetOptionsAsync("   "), 400, "Invalid title");
        await Check.ThrowsHttpAsync(() => service.GetOptionsAsync(new string('a', 161)), 400, "Invalid title");
    }

    private static async Task PreviewProxy()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var bytes = TestImages.Jpg();
        var handler = new StubHandler(req => ImageResponse(bytes, "image/jpeg"));
        var ctx = PreviewContext();
        await NextPvrArtworkService.HandlePreviewAsync(ctx,
            Query("https://artworks.thetvdb.com/banners/posters/73641-4_t.jpg"),
            new HttpClient(handler));
        Check.Equal(200, ctx.Response.StatusCode, "preview status");
        Check.Equal("image/jpeg", ctx.Response.ContentType, "preview content type");
        Check.Equal(1, handler.Requests.Count, "one upstream request");
        Check.Equal("https://artworks.thetvdb.com/banners/posters/73641-4.jpg", handler.Requests[0], "upstream URL upgraded");
        Check.True(((MemoryStream)ctx.Response.Body).ToArray().SequenceEqual(bytes), "preview bytes");

        var badCtx = PreviewContext();
        await Check.ThrowsHttpAsync(
            () => NextPvrArtworkService.HandlePreviewAsync(badCtx, Query("https://evil.test/banners/x.jpg"), new HttpClient(handler)),
            400, "Invalid NextPVR artwork image URL");

        var failCtx = PreviewContext();
        await NextPvrArtworkService.HandlePreviewAsync(failCtx,
            Query("https://static.tvmaze.com/uploads/images/medium_portrait/560/1401459.jpg"),
            new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound))));
        Check.Equal(404, failCtx.Response.StatusCode, "upstream status preserved");
    }
}
