using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Text.Json;

namespace NextPVR.ArtworkPortal.Tests;

public static class MutationsTests
{
    public static void Register(List<(string Name, Func<Task> Fn)> tests)
    {
        tests.Add(("mutations.upload-convert-catalog-backups", UploadConvertCatalogBackups));
        tests.Add(("mutations.upload-errors", UploadErrors));
        tests.Add(("mutations.url-import", UrlImport));
        tests.Add(("mutations.url-import-errors", UrlImportErrors));
        tests.Add(("mutations.network-reasons", NetworkReasons));
        tests.Add(("mutations.delete-art", DeleteArt));
        tests.Add(("mutations.catalog-actions", CatalogActions));
        tests.Add(("mutations.backup-pruning", BackupPruning));
    }

    // ---------- helpers ----------

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public List<(string Url, string UserAgent)> Requests { get; } = new();

        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!.ToString(), request.Headers.UserAgent.ToString()));
            return Task.FromResult(_responder(request));
        }

        public static HttpResponseMessage Ok(byte[] bytes, string contentType = "image/png")
        {
            var res = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            res.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
            return res;
        }

        public static HttpResponseMessage Redirect(string? location, HttpStatusCode code = HttpStatusCode.Found)
        {
            var res = new HttpResponseMessage(code);
            if (location != null) res.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
            return res;
        }

        public static HttpResponseMessage Status(HttpStatusCode code, string body = "error")
            => new(code) { Content = new StringContent(body) };
    }

    private sealed class UnknownLengthContent : HttpContent
    {
        private readonly byte[] _bytes;
        public UnknownLengthContent(byte[] bytes) => _bytes = bytes;

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => stream.WriteAsync(_bytes, 0, _bytes.Length);

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private sealed class Fixture
    {
        public required PortalConfig Config { get; init; }
        public required LibraryService Library { get; init; }
        public required MutationsService Mutations { get; init; }
        public required byte[] Large { get; init; }
        public required byte[] Tiny { get; init; }
    }

    private const string Show = "Show_10001";

    private static Fixture Build(string subdir = "config", Dictionary<string, string?>? overrides = null, HttpMessageHandler? handler = null)
    {
        var config = TestConfig.Make(TestEnv.PathOf(subdir), overrides);
        var large = TestImages.LargeJpg(80, 120);
        var tiny = TestImages.TinyJpg();
        File.WriteAllBytes(Path.Combine(config.ShowsDir, Show + ".jpg"), large);
        File.WriteAllBytes(Path.Combine(config.ShowsDir, Show + ".fanart.jpg"), large);
        File.WriteAllBytes(Path.Combine(config.ShowsDir, Show + ".landscape.jpg"), large);
        TestConfig.WriteCatalog(config, Show, TestConfig.MinimalCatalog(config, Show, "poster", "fanart", "landscape"));
        var lib = new LibraryService(config);
        var mut = new MutationsService(config, lib, handler);
        return new Fixture { Config = config, Library = lib, Mutations = mut, Large = large, Tiny = tiny };
    }

    private static string CatalogPath(PortalConfig config, string baseName = Show)
        => Path.Combine(config.ShowsDir, baseName + "-catalog.xml");

    private static Dictionary<string, string?> Body(params (string Key, string Value)[] pairs)
    {
        var d = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (k, v) in pairs) d[k] = v;
        return d;
    }

    private static JsonElement ReadManifest(string backupDir)
        => TestJson.Parse(File.ReadAllText(Path.Combine(backupDir, "manifest.json")));

    private static string[] ManifestFiles(JsonElement manifest)
        => manifest.GetProperty("files").EnumerateArray().Select(e => e.GetString()!).ToArray();

    private static void NoTempLeftovers(Fixture f)
    {
        var uploadTemps = Directory.GetFiles(f.Config.ShowsDir, ".portal-upload-*");
        Check.Equal(0, uploadTemps.Length, "no upload staging files left in media/shows");
        var tmpDir = Path.Combine(f.Config.CacheDir, "tmp");
        if (Directory.Exists(tmpDir))
            Check.Equal(0, Directory.GetFiles(tmpDir).Length, "tmp working dir empty");
    }

    // ---------- upload / convert / catalog / backups ----------

    private static async Task UploadConvertCatalogBackups()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var f = Build("upload");
        var catalogBefore = File.ReadAllText(CatalogPath(f.Config));

        // Add missing banner from PNG → converted to JPEG + catalog updated + backup of catalog.
        var png = TestImages.Png(60, 40);
        var added = await f.Mutations.HandleUploadAsync(Show, "banner", png);
        Check.Equal(true, added["ok"], "added ok");
        Check.Equal("mut.msgAdded", added["messageKey"], "added messageKey");
        Check.Equal("Image added", added["message"], "added message");
        Check.Equal(true, added["catalogUpdated"], "added catalogUpdated");
        Check.Equal(null, added["warning"], "added warning");

        var bannerFile = Path.Combine(f.Config.ShowsDir, Show + ".banner.jpg");
        Check.True(File.Exists(bannerFile), "banner file created");
        var bannerBytes = File.ReadAllBytes(bannerFile);
        Check.True(ImageTools.DetectImage(bannerBytes) is { Jpeg: true }, "banner converted to jpeg");
        Check.True(!bannerBytes.SequenceEqual(png), "banner bytes differ from png");
        var bannerDims = ImageTools.ImageInfo(bannerFile);
        Check.Equal(60, bannerDims!.Width, "banner width");
        Check.Equal(40, bannerDims.Height, "banner height");

        var catalogAfter = XmlCatalog.ParseCatalog(File.ReadAllText(CatalogPath(f.Config)));
        Check.True(catalogAfter.Valid, "catalog still valid");
        Check.Equal("/config/media/shows/" + Show + ".banner.jpg", catalogAfter.Info!.Banner, "catalog banner path");
        Check.Equal("/config/media/shows/" + Show + ".jpg", catalogAfter.Info.Poster, "catalog poster kept");
        Check.Equal("/config/media/shows/" + Show + ".fanart.jpg", catalogAfter.Info.Fanart, "catalog fanart kept");
        Check.Equal("/config/media/shows/" + Show + ".landscape.jpg", catalogAfter.Info.Landscape, "catalog landscape kept");

        var addedShow = (Dictionary<string, object?>)added["show"]!;
        var addedBanner = (Dictionary<string, object?>)((Dictionary<string, object?>)addedShow["arts"]!)["banner"]!;
        Check.Equal(true, addedBanner["exists"], "result show banner exists");
        Check.Equal((long)bannerBytes.Length, (long)addedBanner["size"]!, "result show banner size");
        Check.Equal(60, (int)addedBanner["width"]!, "result show banner width");

        var backupName = (string?)added["backup"];
        Check.True(!string.IsNullOrEmpty(backupName), "backup created because catalog changed");
        var backupDir = Path.Combine(f.Config.BackupDir, backupName!);
        Check.True(Directory.Exists(backupDir), "backup dir exists");
        Check.Equal(catalogBefore, File.ReadAllText(Path.Combine(backupDir, Show + "-catalog.xml")), "old catalog copied in backup");
        var manifest = ReadManifest(backupDir);
        Check.Equal("upload", manifest.GetProperty("action").GetString(), "manifest action");
        Check.Equal(Show, manifest.GetProperty("base").GetString(), "manifest base");
        Check.Equal("banner", manifest.GetProperty("kind").GetString(), "manifest kind");
        Check.Equal("upload", manifest.GetProperty("source").GetString(), "manifest source");
        Check.Equal(JsonValueKind.Null, manifest.GetProperty("previousFile").ValueKind, "manifest previousFile null");
        Check.Equal(Show + ".banner.jpg", manifest.GetProperty("newFile").GetString(), "manifest newFile");
        Check.Equal(0L, manifest.GetProperty("previousSize").GetInt64(), "manifest previousSize");
        Check.Equal((long)bannerBytes.Length, manifest.GetProperty("newSize").GetInt64(), "manifest newSize");
        Check.Equal($"{Show}-catalog.xml", string.Join(",", ManifestFiles(manifest)), "manifest files");
        NoTempLeftovers(f);

        // Replace poster with JPEG (no conversion, catalog unchanged, previous poster backed up).
        var newPoster = TestImages.Jpg(100, 150, seed: 77);
        var catalogSnapshot = File.ReadAllText(CatalogPath(f.Config));
        var replaced = await f.Mutations.HandleUploadAsync(Show, "poster", newPoster);
        Check.Equal(true, replaced["ok"], "replaced ok");
        Check.Equal("mut.msgReplaced", replaced["messageKey"], "replaced messageKey");
        Check.Equal("Image replaced", replaced["message"], "replaced message");
        Check.Equal(false, replaced["catalogUpdated"], "catalog unchanged");
        Check.Equal(null, replaced["warning"], "replaced no warning");
        Check.True(File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, Show + ".jpg")).SequenceEqual(newPoster), "poster replaced with exact jpeg");
        Check.Equal(catalogSnapshot, File.ReadAllText(CatalogPath(f.Config)), "catalog file unchanged");
        var replacedShow = (Dictionary<string, object?>)replaced["show"]!;
        var replacedPoster = (Dictionary<string, object?>)((Dictionary<string, object?>)replacedShow["arts"]!)["poster"]!;
        Check.Equal(100, (int)replacedPoster["width"]!, "new poster width");
        Check.Equal(150, (int)replacedPoster["height"]!, "new poster height");
        var replacedBackupName = (string?)replaced["backup"];
        Check.True(!string.IsNullOrEmpty(replacedBackupName), "replace backup dir");
        var replacedBackup = Path.Combine(f.Config.BackupDir, replacedBackupName!);
        Check.True(File.ReadAllBytes(Path.Combine(replacedBackup, Show + ".jpg")).SequenceEqual(f.Large), "old poster backed up");
        var manifest2 = ReadManifest(replacedBackup);
        Check.Equal("upload", manifest2.GetProperty("action").GetString(), "replace manifest action");
        Check.Equal(Show + ".jpg", manifest2.GetProperty("previousFile").GetString(), "replace manifest previousFile");
        Check.Equal(Show + ".jpg", manifest2.GetProperty("newFile").GetString(), "replace manifest newFile");
        Check.Equal((long)f.Large.Length, manifest2.GetProperty("previousSize").GetInt64(), "replace manifest previousSize");
        Check.Equal((long)newPoster.Length, manifest2.GetProperty("newSize").GetInt64(), "replace manifest newSize");
        Check.Equal(Show + ".jpg", string.Join(",", ManifestFiles(manifest2)), "replace manifest files");
        NoTempLeftovers(f);

        // Replace fanart with WebP → converts to JPEG.
        var webp = TestImages.Webp(50, 70);
        var webpReplaced = await f.Mutations.HandleUploadAsync(Show, "fanart", webp);
        Check.Equal("mut.msgReplaced", webpReplaced["messageKey"], "webp fanart messageKey");
        var fanartPath = Path.Combine(f.Config.ShowsDir, Show + ".fanart.jpg");
        Check.True(ImageTools.DetectImage(File.ReadAllBytes(fanartPath)) is { Jpeg: true }, "fanart converted to jpeg");
        Check.Equal(50, ImageTools.ImageInfo(fanartPath)!.Width, "fanart width");
        Check.Equal(70, ImageTools.ImageInfo(fanartPath)!.Height, "fanart height");

        // Replace with GIF → converts to JPEG (1x1 GIF).
        var gifReplaced = await f.Mutations.HandleUploadAsync(Show, "fanart", TestImages.Gif());
        Check.Equal("mut.msgReplaced", gifReplaced["messageKey"], "gif fanart messageKey");
        Check.Equal(1, ImageTools.ImageInfo(fanartPath)!.Width, "gif fanart width");
        Check.Equal(1, ImageTools.ImageInfo(fanartPath)!.Height, "gif fanart height");
        NoTempLeftovers(f);

        // Unreadable catalog: upload still succeeds, catalog untouched, warning returned.
        File.WriteAllText(CatalogPath(f.Config), "this is not xml");
        var warningUpload = await f.Mutations.HandleUploadAsync(Show, "fanart", TestImages.Jpg(64, 48, seed: 5));
        Check.Equal(true, warningUpload["ok"], "warning upload ok");
        Check.Equal(false, warningUpload["catalogUpdated"], "warning upload catalogUpdated false");
        Check.Equal("Image saved, but catalog.xml is unreadable and was not modified.", warningUpload["warning"], "warning message");
        Check.Equal("this is not xml", File.ReadAllText(CatalogPath(f.Config)), "unreadable catalog untouched");
        var warningBackup = Path.Combine(f.Config.BackupDir, (string)warningUpload["backup"]!);
        Check.Equal(Show + ".fanart.jpg", string.Join(",", ManifestFiles(ReadManifest(warningBackup))), "warning backup only has fanart");
        Check.True(!File.Exists(Path.Combine(warningBackup, Show + "-catalog.xml")), "unreadable catalog not backed up");
        NoTempLeftovers(f);
    }

    private static async Task UploadErrors()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var f = Build("errors", new Dictionary<string, string?> { ["MAX_UPLOAD_MB"] = "1" });

        await Check.ThrowsHttpAsync(() => f.Mutations.HandleUploadAsync(Show, "bogus", TestImages.Png()), 400, "Invalid artwork type");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleUploadAsync(Show, "banner", new byte[99]), 400, "Empty or invalid file");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleUploadAsync(Show, "banner", new byte[200]), 415, "Unrecognized format. Use JPEG, PNG, WebP or GIF.");
        var fakeJpeg = new byte[300];
        fakeJpeg[0] = 0xFF; fakeJpeg[1] = 0xD8; fakeJpeg[2] = 0xFF;
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleUploadAsync(Show, "banner", fakeJpeg), 415, "Unreadable or corrupted JPEG image");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleUploadAsync(Show, "banner", new byte[1024 * 1024 + 1]), 413, "File too large (max 1 MB)");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleUploadAsync("Ghost", "banner", TestImages.Png()), 404, "Show not found");
        // The show's existing files are untouched by failed uploads.
        Check.True(File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, Show + ".jpg")).SequenceEqual(f.Large), "poster unchanged after failed uploads");
        Check.True(!File.Exists(Path.Combine(f.Config.ShowsDir, Show + ".banner.jpg")), "no banner created by failed uploads");
        Check.True(!Directory.Exists(f.Config.BackupDir) || Directory.GetDirectories(f.Config.BackupDir).Length == 0, "no backups created by failed uploads");

        // French error message check.
        using (PortalI18n.UseLanguage("fr"))
        {
            await Check.ThrowsHttpAsync(() => f.Mutations.HandleUploadAsync(Show, "banner", new byte[200]), 415,
                "Format non reconnu. Utilisez JPEG, PNG, WebP ou GIF.");
        }
    }

    // ---------- URL import ----------

    private static async Task UrlImport()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var png = TestImages.Png(60, 40);
        var jpg = TestImages.Jpg(100, 150, seed: 88);
        var handler = new FakeHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            return path switch
            {
                "/poster.png" => FakeHandler.Ok(png, "image/png"),
                "/redirect" => FakeHandler.Redirect("next.jpg", HttpStatusCode.MovedPermanently),
                "/next.jpg" => FakeHandler.Ok(jpg, "image/jpeg"),
                "/tmp-redirect" => FakeHandler.Redirect("https://cdn.example.test/final.png", HttpStatusCode.TemporaryRedirect),
                "/final.png" => FakeHandler.Ok(png, "image/png"),
                _ => FakeHandler.Status(HttpStatusCode.NotFound),
            };
        });
        var f = Build("url", handler: handler);

        // Add banner from direct PNG URL.
        var added = await f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "banner"), ("url", " https://example.test/poster.png ")));
        Check.Equal("mut.msgAddedUrl", added["messageKey"], "url add messageKey");
        Check.Equal("Image added from URL", added["message"], "url add message");
        Check.Equal(true, added["catalogUpdated"], "url add catalogUpdated");
        Check.Equal(1, handler.Requests.Count, "one request");
        Check.Equal("https://example.test/poster.png", handler.Requests[0].Url, "request url trimmed");
        Check.Contains("NPVR-Artwork-Portal/2.0", handler.Requests[0].UserAgent, "user agent");
        var bannerPath = Path.Combine(f.Config.ShowsDir, Show + ".banner.jpg");
        Check.True(File.Exists(bannerPath), "banner created from url");
        Check.Equal(60, ImageTools.ImageInfo(bannerPath)!.Width, "url banner width");
        var manifest = ReadManifest(Path.Combine(f.Config.BackupDir, (string)added["backup"]!));
        Check.Equal("import-url", manifest.GetProperty("action").GetString(), "url manifest action");
        Check.Equal("url", manifest.GetProperty("source").GetString(), "url manifest source");

        // Replace poster through relative redirect (same host).
        handler.Requests.Clear();
        var replaced = await f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "poster"), ("url", "https://example.test/redirect")));
        Check.Equal("mut.msgReplacedUrl", replaced["messageKey"], "url replace messageKey");
        Check.Equal("Image replaced from URL", replaced["message"], "url replace message");
        Check.Equal(2, handler.Requests.Count, "two requests for one redirect");
        Check.Equal("https://example.test/redirect", handler.Requests[0].Url, "first request");
        Check.Equal("https://example.test/next.jpg", handler.Requests[1].Url, "relative redirect resolved");
        Check.True(File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, Show + ".jpg")).SequenceEqual(jpg), "poster replaced from url");

        // Replace poster through absolute cross-host redirect.
        handler.Requests.Clear();
        var cross = await f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "poster"), ("url", "https://example.test/tmp-redirect")));
        Check.Equal("mut.msgReplacedUrl", cross["messageKey"], "cross-host redirect ok");
        Check.Equal("https://cdn.example.test/final.png", handler.Requests[1].Url, "absolute redirect followed");
        Check.Equal(60, ImageTools.ImageInfo(Path.Combine(f.Config.ShowsDir, Show + ".jpg"))!.Width, "poster from final png");
        NoTempLeftovers(f);
    }

    private static async Task UrlImportErrors()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var png = TestImages.Png();
        var smallPng = new byte[50];
        png.AsSpan(0, 12).CopyTo(smallPng);
        var oneMb = 1024 * 1024;

        var handler = new FakeHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            return path switch
            {
                "/redirect-missing" => FakeHandler.Redirect(null),
                "/loop" => FakeHandler.Redirect("/loop"),
                "/to-ftp" => FakeHandler.Redirect("ftp://example.test/x.png"),
                "/404" => FakeHandler.Status(HttpStatusCode.NotFound),
                "/500" => FakeHandler.Status(HttpStatusCode.InternalServerError),
                "/not-image" => FakeHandler.Ok(Encoding.ASCII.GetBytes(new string('x', 300)), "application/octet-stream"),
                "/empty" => FakeHandler.Ok(Array.Empty<byte>(), "image/png"),
                "/small" => FakeHandler.Ok(smallPng, "image/png"),
                "/declared-too-large" => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent([1, 2, 3, 4, 5]) { Headers = { ContentLength = 200L * 1024 * 1024 } },
                },
                "/stream-too-large" => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new UnknownLengthContent(new byte[oneMb + 1000]),
                },
                "/throws-io" => throw new HttpRequestException("refused", new SocketException((int)SocketError.ConnectionRefused)),
                "/throws-cancel" => throw new TaskCanceledException("simulated timeout"),
                _ => FakeHandler.Status(HttpStatusCode.NotFound),
            };
        });
        var f = Build("url-errors", new Dictionary<string, string?> { ["MAX_UPLOAD_MB"] = "1" }, handler);

        await Check.ThrowsHttpAsync(() => f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "bogus"), ("url", "https://example.test/x"))), 400, "Invalid artwork type");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "banner"), ("url", "   "))), 400, "Missing URL");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "banner"), ("url", "not a url"))), 400, "Invalid URL (example: https://example.com/poster.jpg)");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "banner"), ("url", "ftp://example.test/a.jpg"))), 400, "Only http:// and https:// URLs are accepted");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "banner"), ("url", "https://example.test/" + new string('a', 4096)))), 400, "URL too long");

        // Missing show must be rejected before any remote request.
        handler.Requests.Clear();
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleImportUrlAsync(Body(("base", "Ghost"), ("kind", "banner"), ("url", "https://example.test/404"))), 404, "Show not found");
        Check.Equal(0, handler.Requests.Count, "no download for unknown show");

        await Check.ThrowsHttpAsync(() => f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "banner"), ("url", "https://example.test/redirect-missing"))), 502, "Remote redirect without a destination");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "banner"), ("url", "https://example.test/loop"))), 502, "Too many redirects");
        handler.Requests.Clear();
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "banner"), ("url", "https://example.test/to-ftp"))), 400, "Redirect to a disallowed protocol");
        Check.Equal(1, handler.Requests.Count, "ftp redirect not followed");

        await Check.ThrowsHttpAsync(() => f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "banner"), ("url", "https://example.test/404"))), 502, "Remote server responded 404 Not Found");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "banner"), ("url", "https://example.test/500"))), 502, "Remote server responded 500 Internal Server Error");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "banner"), ("url", "https://example.test/not-image"))), 415, "The URL does not point to a recognized image (JPEG, PNG, WebP or GIF)");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "banner"), ("url", "https://example.test/empty"))), 400, "Downloaded file is empty");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "banner"), ("url", "https://example.test/small"))), 400, "Downloaded image is empty or too small");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "banner"), ("url", "https://example.test/declared-too-large"))), 413, "Remote image too large (max 1 MB)");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "banner"), ("url", "https://example.test/stream-too-large"))), 413, "Remote image too large (max 1 MB)");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "banner"), ("url", "https://example.test/throws-io"))), 502, "Download failed: connection refused");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleImportUrlAsync(Body(("base", Show), ("kind", "banner"), ("url", "https://example.test/throws-cancel"))), 502, "Download failed: timed out (25 s)");

        Check.True(!File.Exists(Path.Combine(f.Config.ShowsDir, Show + ".banner.jpg")), "no banner created by failed URL imports");
        NoTempLeftovers(f);
    }

    private static Task NetworkReasons()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var f = Build("net-reasons", handler: new FakeHandler(_ => FakeHandler.Status(HttpStatusCode.NotFound)));
        var m = f.Mutations;

        Check.Equal("connection refused", m.NetworkReason(new SocketException((int)SocketError.ConnectionRefused)));
        Check.Equal("host not found", m.NetworkReason(new SocketException((int)SocketError.HostNotFound)));
        Check.Equal("host not found", m.NetworkReason(new SocketException((int)SocketError.NoData)));
        Check.Equal("timed out", m.NetworkReason(new SocketException((int)SocketError.TimedOut)));
        Check.Equal("connection reset", m.NetworkReason(new SocketException((int)SocketError.ConnectionReset)));
        Check.Equal("DNS temporarily unavailable", m.NetworkReason(new SocketException((int)SocketError.TryAgain)));
        Check.Equal("host unreachable", m.NetworkReason(new SocketException((int)SocketError.HostUnreachable)));
        Check.Equal("network unreachable", m.NetworkReason(new SocketException((int)SocketError.NetworkUnreachable)));
        Check.Equal("network error", m.NetworkReason(new SocketException((int)SocketError.SocketError)));
        Check.Equal("network error", m.NetworkReason(new SocketException((int)SocketError.AddressFamilyNotSupported)));
        Check.Equal("timed out (25 s)", m.NetworkReason(new OperationCanceledException()));
        Check.Equal("timed out (25 s)", m.NetworkReason(new TimeoutException()));
        Check.Equal("expired TLS certificate", m.NetworkReason(new AuthenticationException("The remote certificate has expired.")));
        Check.Equal("self-signed TLS certificate", m.NetworkReason(new AuthenticationException("Remote certificate is self-signed.")));
        Check.Equal("self-signed TLS certificate", m.NetworkReason(new AuthenticationException("SELF SIGNED CERTIFICATE")));
        Check.Equal("TLS certificate does not match host", m.NetworkReason(new AuthenticationException("The remote certificate name does not match the host.")));
        Check.Equal("invalid TLS certificate", m.NetworkReason(new AuthenticationException("some other TLS failure")));
        Check.Equal("network error", m.NetworkReason(new InvalidOperationException("boom")));
        Check.Equal("host not found", m.NetworkReason(new HttpRequestException(HttpRequestError.NameResolutionError, "x")));
        Check.Equal("connection refused", m.NetworkReason(new HttpRequestException("x", new SocketException((int)SocketError.ConnectionRefused))));
        Check.Equal("network error", m.NetworkReason(new AggregateException(new InvalidOperationException("inner"))));
        return Task.CompletedTask;
    }

    // ---------- delete artwork ----------

    private static async Task DeleteArt()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var f = Build("delete");
        // Extra show with only a poster and no catalog: after deleting the poster, it disappears from the library.
        File.WriteAllBytes(Path.Combine(f.Config.ShowsDir, "Lone_40004.jpg"), f.Large);
        var fanartBytes = File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, Show + ".fanart.jpg"));
        var catalogBefore = File.ReadAllText(CatalogPath(f.Config));

        var deleted = await f.Mutations.HandleDeleteArtAsync(Body(("base", Show), ("kind", "fanart")));
        Check.Equal(true, deleted["ok"], "delete ok");
        Check.Equal("mut.imageDeleted", deleted["messageKey"], "delete messageKey");
        Check.Equal("Image deleted (backup created)", deleted["message"], "delete message");
        Check.False(File.Exists(Path.Combine(f.Config.ShowsDir, Show + ".fanart.jpg")), "fanart file removed");
        var showAfter = (Dictionary<string, object?>)deleted["show"]!;
        var artsAfter = (Dictionary<string, object?>)showAfter["arts"]!;
        Check.Equal(false, ((Dictionary<string, object?>)artsAfter["fanart"]!)["exists"], "result show fanart exists false");
        Check.Equal(true, ((Dictionary<string, object?>)artsAfter["poster"]!)["exists"], "result show poster exists true");
        var catalogAfter = XmlCatalog.ParseCatalog(File.ReadAllText(CatalogPath(f.Config)));
        Check.True(catalogAfter.Valid, "catalog valid after delete");
        Check.True(catalogAfter.Info!.Fanart == null, "catalog FanArt removed");
        Check.Equal("/config/media/shows/" + Show + ".jpg", catalogAfter.Info.Poster, "catalog Poster kept");
        // Backup field is not part of the delete response (same as the original portal); inspect the newest backup directly.
        Check.False(deleted.ContainsKey("backup"), "delete response has no backup field");
        var dirs = Directory.GetDirectories(f.Config.BackupDir);
        Check.Equal(1, dirs.Length, "one backup dir");
        Check.True(File.ReadAllBytes(Path.Combine(dirs[0], Show + ".fanart.jpg")).SequenceEqual(fanartBytes), "fanart backed up");
        Check.Equal(catalogBefore, File.ReadAllText(Path.Combine(dirs[0], Show + "-catalog.xml")), "catalog backed up");
        var manifest = ReadManifest(dirs[0]);
        Check.Equal("delete-art", manifest.GetProperty("action").GetString(), "delete manifest action");
        Check.Equal("fanart", manifest.GetProperty("kind").GetString(), "delete manifest kind");
        Check.Equal(Show + ".fanart.jpg", manifest.GetProperty("deleted").GetString(), "delete manifest deleted");
        Check.Equal($"{Show}.fanart.jpg,{Show}-catalog.xml", string.Join(",", ManifestFiles(manifest)), "delete manifest files");

        await Check.ThrowsHttpAsync(() => f.Mutations.HandleDeleteArtAsync(Body(("base", Show), ("kind", "fanart"))), 404, "No image to delete for this type");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleDeleteArtAsync(Body(("base", Show), ("kind", "banner"))), 404, "No image to delete for this type");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleDeleteArtAsync(Body(("base", Show), ("kind", "bogus"))), 400, "Invalid artwork type");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleDeleteArtAsync(Body(("base", "Ghost"), ("kind", "poster"))), 404, "Show not found");

        // Deleting the last artwork of a show without catalog returns show = null.
        var lone = await f.Mutations.HandleDeleteArtAsync(Body(("base", "Lone_40004"), ("kind", "poster")));
        Check.Equal(true, lone["ok"], "lone delete ok");
        Check.Equal(JsonValueKind.Null, JsonSerializer.SerializeToElement(lone["show"]).ValueKind, "deleted last art show null");
        Check.False(File.Exists(Path.Combine(f.Config.ShowsDir, "Lone_40004.jpg")), "lone poster removed");
        Check.Equal(2, Directory.GetDirectories(f.Config.BackupDir).Length, "second backup created");
        NoTempLeftovers(f);
    }

    // ---------- catalog.xml actions ----------

    private static async Task CatalogActions()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var f = Build("catalog");
        var initialCatalog = """
<Catalog>
  <Version>1.2</Version>
  <Poster>/config/media/shows/old-name.jpg</Poster>
  <Landscape>/config/media/shows/ghost.landscape.jpg</Landscape>
  <Banner>/config/media/shows/ghost.banner.jpg</Banner>
  <Description>Keep me</Description>
</Catalog>
""";
        File.WriteAllText(CatalogPath(f.Config), initialCatalog);

        var fixedRes = await f.Mutations.HandleCatalogAsync(Body(("base", Show), ("action", "fix")));
        Check.Equal(true, fixedRes["ok"], "fix ok");
        Check.Equal("mut.catalogFixed", fixedRes["messageKey"], "fix messageKey");
        Check.Equal("Catalog repaired (4 changes)", fixedRes["message"], "fix message");
        var changes = (List<string>)fixedRes["changes"]!;
        Check.Equal("~ Poster|+ FanArt|~ Landscape|- Banner", string.Join("|", changes), "fix changes");
        var vars = (Dictionary<string, object?>)fixedRes["messageVars"]!;
        Check.Equal(4, vars["count"], "fix messageVars count");
        Check.Equal("s", vars["s"], "fix messageVars s");
        var fixedXml = File.ReadAllText(CatalogPath(f.Config));
        var fixedParsed = XmlCatalog.ParseCatalog(fixedXml);
        Check.True(fixedParsed.Valid, "fixed catalog valid");
        Check.Equal("/config/media/shows/" + Show + ".jpg", fixedParsed.Info!.Poster, "fixed poster");
        Check.Equal("/config/media/shows/" + Show + ".fanart.jpg", fixedParsed.Info.Fanart, "fixed fanart");
        Check.Equal("/config/media/shows/" + Show + ".landscape.jpg", fixedParsed.Info.Landscape, "fixed landscape");
        Check.True(fixedParsed.Info.Banner == null, "fixed banner removed");
        Check.Equal("Keep me", fixedParsed.Info.Description, "description preserved");
        var fixBackupDirs = Directory.GetDirectories(f.Config.BackupDir);
        Check.Equal(1, fixBackupDirs.Length, "fix backup created");
        Check.Equal(initialCatalog, File.ReadAllText(Path.Combine(fixBackupDirs[0], Show + "-catalog.xml")), "pre-fix catalog backed up");
        var fixManifest = ReadManifest(fixBackupDirs[0]);
        Check.Equal("fix-catalog", fixManifest.GetProperty("action").GetString(), "fix manifest action");
        Check.Equal(4, fixManifest.GetProperty("changes").GetArrayLength(), "fix manifest changes");

        // Second fix is a no-op (no new backup).
        var fixedAgain = await f.Mutations.HandleCatalogAsync(Body(("base", Show), ("action", "fix")));
        Check.Equal("mut.catalogAlreadyOk", fixedAgain["messageKey"], "second fix messageKey");
        Check.Equal("Catalog already consistent", fixedAgain["message"], "second fix message");
        Check.Equal(0, ((List<string>)fixedAgain["changes"]!).Count, "second fix no changes");
        Check.False(fixedAgain.ContainsKey("messageVars"), "second fix no messageVars");
        Check.Equal(1, Directory.GetDirectories(f.Config.BackupDir).Length, "second fix creates no backup");

        // Non-local Banner entries are not removed by fix.
        var withRemote = fixedXml.Replace("</Catalog>", "  <Banner>https://example.test/remote-banner.jpg</Banner>\n</Catalog>");
        File.WriteAllText(CatalogPath(f.Config), withRemote);
        var keepRemote = await f.Mutations.HandleCatalogAsync(Body(("base", Show), ("action", "fix")));
        Check.Equal(0, ((List<string>)keepRemote["changes"]!).Count, "remote banner untouched");
        Check.Contains("<Banner>https://example.test/remote-banner.jpg</Banner>", File.ReadAllText(CatalogPath(f.Config)));

        // Delete an invalid catalog.
        File.WriteAllText(CatalogPath(f.Config), "<Catalog><Version>1.2</Version>");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleCatalogAsync(Body(("base", Show), ("action", "fix"))), 409, "catalog.xml is unreadable. Delete it so NextPVR can regenerate it.");
        var deletedCatalog = await f.Mutations.HandleCatalogAsync(Body(("base", Show), ("action", "delete")));
        Check.Equal("mut.catalogDeleted", deletedCatalog["messageKey"], "catalog delete messageKey");
        Check.Equal("catalog.xml deleted — NextPVR will regenerate it", deletedCatalog["message"], "catalog delete message");
        Check.False(File.Exists(CatalogPath(f.Config)), "catalog file removed");
        var deletedShow = (Dictionary<string, object?>)deletedCatalog["show"]!;
        var deletedCatalogObj = (Dictionary<string, object?>)deletedShow["catalog"]!;
        Check.Equal(false, deletedCatalogObj["exists"], "show catalog exists false");
        Check.Equal(2, Directory.GetDirectories(f.Config.BackupDir).Length, "delete backup created");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleCatalogAsync(Body(("base", Show), ("action", "delete"))), 404, "No catalog.xml to delete");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleCatalogAsync(Body(("base", Show), ("action", "fix"))), 404, "No catalog.xml to repair");

        // Create a minimal catalog.
        var created = await f.Mutations.HandleCatalogAsync(Body(("base", Show), ("action", "create")));
        Check.Equal("mut.catalogCreated", created["messageKey"], "create messageKey");
        Check.Equal("Minimal catalog.xml created", created["message"], "create message");
        Check.True(File.Exists(CatalogPath(f.Config)), "catalog file created");
        var createdRaw = File.ReadAllText(CatalogPath(f.Config));
        Check.Contains("<Version>1.2</Version>", createdRaw);
        var createdParsed = XmlCatalog.ParseCatalog(createdRaw);
        Check.True(createdParsed.Valid, "created catalog valid");
        Check.Equal("/config/media/shows/" + Show + ".jpg", createdParsed.Info!.Poster, "created poster");
        Check.Equal("/config/media/shows/" + Show + ".landscape.jpg", createdParsed.Info.Landscape, "created landscape");
        Check.Equal("/config/media/shows/" + Show + ".fanart.jpg", createdParsed.Info.Fanart, "created fanart");
        Check.True(createdParsed.Info.Banner == null, "created banner absent");
        var createdShow = (Dictionary<string, object?>)created["show"]!;
        var createdCatalog = (Dictionary<string, object?>)createdShow["catalog"]!;
        Check.Equal(true, createdCatalog["exists"], "create show catalog exists true");
        Check.Equal(true, createdCatalog["valid"], "create show catalog valid true");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleCatalogAsync(Body(("base", Show), ("action", "create"))), 409, "A catalog.xml already exists for this show");

        await Check.ThrowsHttpAsync(() => f.Mutations.HandleCatalogAsync(Body(("base", Show), ("action", "bogus"))), 400, "Invalid action");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleCatalogAsync(Body(("base", "Ghost"), ("action", "fix"))), 404, "Show not found");
        NoTempLeftovers(f);
    }

    // ---------- backups / pruning ----------

    private static async Task BackupPruning()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var f = Build("prune", new Dictionary<string, string?> { ["BACKUP_KEEP"] = "5" });
        for (var i = 0; i < 7; i++)
        {
            var jpg = TestImages.Jpg(64, 48, seed: 100 + i);
            var res = await f.Mutations.HandleUploadAsync(Show, "fanart", jpg);
            Check.Equal("mut.msgReplaced", res["messageKey"], $"replace #{i} messageKey");
        }

        var dirs = Directory.GetDirectories(f.Config.BackupDir);
        Check.Equal(5, dirs.Length, "pruned to BACKUP_KEEP=5");
        foreach (var dir in dirs)
        {
            var manifest = ReadManifest(dir);
            Check.Equal("upload", manifest.GetProperty("action").GetString(), "kept manifest action");
            Check.Equal(Show, manifest.GetProperty("base").GetString(), "kept manifest base");
            Check.True(File.Exists(Path.Combine(dir, Show + ".fanart.jpg")), "kept backup contains fanart");
        }
        var stats = await f.Mutations.BackupStatsAsync();
        Check.Equal(5, stats["count"], "backup stats count");
        var expectedBytes = dirs.Sum(d => new FileInfo(Path.Combine(d, Show + ".fanart.jpg")).Length + new FileInfo(Path.Combine(d, "manifest.json")).Length);
        Check.Equal(expectedBytes, (long)stats["bytes"]!, "backup stats bytes");
        // Stats on a missing backup dir are zero.
        var emptyConfig = TestConfig.Make(TestEnv.PathOf("no-backups"));
        var emptyMutations = new MutationsService(emptyConfig, new LibraryService(emptyConfig));
        var zero = await emptyMutations.BackupStatsAsync();
        Check.Equal(0, zero["count"], "zero backups count");
        Check.Equal(0L, zero["bytes"], "zero backups bytes");
        Check.Equal(5, f.Config.BackupKeep, "config BackupKeep min 5");
    }
}
