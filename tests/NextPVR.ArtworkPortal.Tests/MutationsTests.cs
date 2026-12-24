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
        tests.Add(("mutations.backups-list-restore-undo", BackupsListRestoreUndo));
        tests.Add(("mutations.backup-delete", BackupDelete));
        tests.Add(("mutations.restore-create-catalog-undo", RestoreCreateCatalogUndo));
        tests.Add(("mutations.restore-prune-after-copy", RestorePruneAfterCopy));
        tests.Add(("mutations.restore-validation", RestoreValidation));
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

    // ---------- backup listing / restore / undo ----------

    private static List<string> StringList(object? value)
        => ((List<string>)value!).ToList();

    private static List<string> ManifestStringList(JsonElement manifest, string property)
        => manifest.GetProperty(property).EnumerateArray().Select(e => e.GetString()!).ToList();

    private static async Task BackupsListRestoreUndo()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var f = Build("restore");
        var catalogBefore = File.ReadAllText(CatalogPath(f.Config));

        // 1. Add a banner: the backup holds the previous catalog and records the file it creates.
        var added = await f.Mutations.HandleUploadAsync(Show, "banner", TestImages.Png(60, 40));
        var addBackupName = (string)added["backup"]!;
        var addBackupDir = Path.Combine(f.Config.BackupDir, addBackupName);
        var bannerPath = Path.Combine(f.Config.ShowsDir, Show + ".banner.jpg");
        var bannerBytes = File.ReadAllBytes(bannerPath);
        var catalogAfterBanner = File.ReadAllText(CatalogPath(f.Config));
        Check.True(catalogAfterBanner != catalogBefore, "catalog changed by banner add");
        var addManifest = ReadManifest(addBackupDir);
        Check.Equal(Show + "-catalog.xml", string.Join(",", ManifestFiles(addManifest)), "add backup files");
        Check.Equal(Show + ".banner.jpg", string.Join(",", ManifestStringList(addManifest, "addedFiles")), "add backup addedFiles");

        // 2. Replace the poster: the backup holds the previous poster and creates nothing.
        var newPoster = TestImages.Jpg(100, 150, seed: 77);
        var replaced = await f.Mutations.HandleUploadAsync(Show, "poster", newPoster);
        var replaceBackupName = (string)replaced["backup"]!;
        Check.True(replaceBackupName != addBackupName, "distinct backup names");
        var replaceManifest = ReadManifest(Path.Combine(f.Config.BackupDir, replaceBackupName));
        Check.Equal(Show + ".jpg", string.Join(",", ManifestFiles(replaceManifest)), "replace backup files");
        Check.Equal(0, ManifestStringList(replaceManifest, "addedFiles").Count, "replace backup creates nothing");

        // 3. Listing returns both backups, newest first, with their metadata.
        var listed = await f.Mutations.ListBackupsAsync();
        Check.Equal(2, listed["count"], "list count");
        var items = (List<Dictionary<string, object?>>)listed["backups"]!;
        Check.Equal(2, items.Count, "list items");
        for (var i = 1; i < items.Count; i++)
        {
            var byTime = string.CompareOrdinal((string?)items[i - 1]["time"], (string?)items[i]["time"]);
            var byName = string.CompareOrdinal((string?)items[i - 1]["name"], (string?)items[i]["name"]);
            Check.True(byTime > 0 || (byTime == 0 && byName > 0), "backups sorted by time then name descending");
        }
        var addItem = items.Single(x => (string?)x["name"] == addBackupName);
        var replaceItem = items.Single(x => (string?)x["name"] == replaceBackupName);
        Check.Equal("upload", addItem["action"], "list add action");
        Check.Equal("upload", replaceItem["action"], "list replace action");
        Check.Equal(Show, addItem["base"], "list base");
        Check.Equal(Show + "-catalog.xml", string.Join(",", StringList(addItem["files"])), "list add files");
        Check.Equal(Show + ".banner.jpg", string.Join(",", StringList(addItem["addedFiles"])), "list add addedFiles");
        Check.Equal(Show + ".jpg", string.Join(",", StringList(replaceItem["files"])), "list replace files");
        Check.Equal(Show + ".jpg", replaceItem["thumbnailFile"], "replacement backup previews saved poster");
        Check.Equal(null, addItem["thumbnailFile"], "catalog-only backup displays neutral placeholder");
        Check.Equal(0, StringList(replaceItem["addedFiles"]).Count, "list replace addedFiles empty");
        Check.True(((string)addItem["time"]!).Length > 0, "list time populated");
        var expectedBytes = Directory.GetDirectories(f.Config.BackupDir)
            .Sum(d => Directory.GetFiles(d).Sum(p => new FileInfo(p).Length));
        Check.Equal(expectedBytes, (long)listed["bytes"]!, "list bytes");
        Check.Equal(expectedBytes, (long)(await f.Mutations.BackupStatsAsync())["bytes"]!, "stats bytes match listing");

        // 4. Restore the banner-add backup: catalog reverts, banner is removed, poster is untouched.
        var restored = await f.Mutations.HandleRestoreBackupAsync(addBackupName);
        Check.Equal(true, restored["ok"], "restore ok");
        Check.Equal("backup.restored", restored["messageKey"], "restore messageKey");
        Check.Equal("Backup restored (pre-restore backup created)", restored["message"], "restore message");
        Check.Equal(Show, restored["base"], "restore base");
        Check.Equal(Show + "-catalog.xml", string.Join(",", StringList(restored["restored"])), "restore restored files");
        Check.Equal(Show + ".banner.jpg", string.Join(",", StringList(restored["removed"])), "restore removed added file");
        Check.Equal(catalogBefore, File.ReadAllText(CatalogPath(f.Config)), "catalog restored");
        Check.False(File.Exists(bannerPath), "banner removed by restore");
        Check.True(File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, Show + ".jpg")).SequenceEqual(newPoster), "poster untouched by banner restore");
        var preBackupName = (string)restored["backup"]!;
        Check.True(!string.IsNullOrEmpty(preBackupName), "pre-restore backup name");
        var preBackupDir = Path.Combine(f.Config.BackupDir, preBackupName);
        Check.True(Directory.Exists(preBackupDir), "pre-restore backup dir exists");
        var preManifest = ReadManifest(preBackupDir);
        Check.Equal("pre-restore", preManifest.GetProperty("action").GetString(), "pre-restore action");
        Check.Equal(Show, preManifest.GetProperty("base").GetString(), "pre-restore base");
        Check.Equal(addBackupName, preManifest.GetProperty("restoredBackup").GetString(), "pre-restore records source");
        Check.Equal($"{Show}-catalog.xml,{Show}.banner.jpg", string.Join(",", ManifestFiles(preManifest)), "pre-restore saved current state");
        Check.Equal(0, ManifestStringList(preManifest, "addedFiles").Count, "pre-restore creates nothing");
        Check.True(File.ReadAllBytes(Path.Combine(preBackupDir, Show + ".banner.jpg")).SequenceEqual(bannerBytes), "pre-restore contains current banner");
        Check.Equal(catalogAfterBanner, File.ReadAllText(Path.Combine(preBackupDir, Show + "-catalog.xml")), "pre-restore contains current catalog");
        NoTempLeftovers(f);

        // 5. Undo the restore by restoring the pre-restore backup.
        var undo = await f.Mutations.HandleRestoreBackupAsync(preBackupName);
        Check.Equal(true, undo["ok"], "undo ok");
        Check.Equal($"{Show}-catalog.xml,{Show}.banner.jpg", string.Join(",", StringList(undo["restored"])), "undo restored files");
        Check.Equal(0, StringList(undo["removed"]).Count, "undo removed nothing");
        Check.True(File.Exists(bannerPath), "undo restores banner");
        Check.True(File.ReadAllBytes(bannerPath).SequenceEqual(bannerBytes), "undo banner bytes");
        Check.Equal(catalogAfterBanner, File.ReadAllText(CatalogPath(f.Config)), "undo restores catalog");
        var undoPreName = (string)undo["backup"]!;
        Check.True(!string.IsNullOrEmpty(undoPreName), "undo pre-restore backup name");
        var undoPreManifest = ReadManifest(Path.Combine(f.Config.BackupDir, undoPreName));
        Check.Equal("pre-restore", undoPreManifest.GetProperty("action").GetString(), "undo pre backup action");
        Check.Equal(Show + "-catalog.xml", string.Join(",", ManifestFiles(undoPreManifest)), "undo pre backup saved current catalog");
        Check.Equal(Show + ".banner.jpg", string.Join(",", ManifestStringList(undoPreManifest, "addedFiles")), "undo pre backup records recreated file");
        NoTempLeftovers(f);

        // 6. Restoring the poster-replace backup brings the original poster back.
        var posterRestored = await f.Mutations.HandleRestoreBackupAsync(replaceBackupName);
        Check.Equal(Show + ".jpg", string.Join(",", StringList(posterRestored["restored"])), "poster restore files");
        Check.Equal(0, StringList(posterRestored["removed"]).Count, "poster restore removed nothing");
        Check.True(File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, Show + ".jpg")).SequenceEqual(f.Large), "original poster restored");
        Check.True(File.Exists(bannerPath), "banner still present after poster restore");
        NoTempLeftovers(f);
    }

    private static async Task BackupDelete()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var f = Build("backup-delete");

        // Two real backups: one catalog/banner operation and one poster replacement.
        var added = await f.Mutations.HandleUploadAsync(Show, "banner", TestImages.Png(60, 40));
        var addName = (string)added["backup"]!;
        var replaced = await f.Mutations.HandleUploadAsync(Show, "poster", TestImages.Jpg(100, 150, seed: 77));
        var replaceName = (string)replaced["backup"]!;
        Check.True(addName != replaceName, "distinct backups before delete");

        var addDir = Path.Combine(f.Config.BackupDir, addName);
        var replaceDir = Path.Combine(f.Config.BackupDir, replaceName);
        var expectedBytes = Directory.GetFiles(addDir).Sum(p => new FileInfo(p).Length);
        var beforeList = await f.Mutations.ListBackupsAsync();
        Check.Equal(2, beforeList["count"], "two backups before delete");
        var beforeBytes = (long)beforeList["bytes"]!;

        // Snapshot current artwork files and catalog: deleting a backup must not touch them.
        var posterAfterReplace = File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, Show + ".jpg"));
        var fanartBefore = File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, Show + ".fanart.jpg"));
        var bannerBefore = File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, Show + ".banner.jpg"));
        var catalogBefore = File.ReadAllText(CatalogPath(f.Config));

        // Delete trims the name first and removes only the targeted backup directory.
        var deleted = await f.Mutations.HandleDeleteBackupAsync("  " + addName + "  ");
        Check.Equal(true, deleted["ok"], "delete ok");
        Check.Equal("backup.deleted", deleted["messageKey"], "delete messageKey");
        Check.Equal("Backup permanently deleted", deleted["message"], "delete message");
        Check.Equal(addName, deleted["name"], "delete returns trimmed name");
        Check.Equal(Show, deleted["base"], "delete base");
        Check.Equal(expectedBytes, (long)deleted["bytes"]!, "delete reports removed bytes");
        Check.False(Directory.Exists(addDir), "deleted backup folder removed from disk");
        Check.True(Directory.Exists(replaceDir), "other backup untouched");

        Check.True(File.Exists(Path.Combine(f.Config.ShowsDir, Show + ".banner.jpg")), "banner untouched by backup delete");
        Check.True(File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, Show + ".banner.jpg")).SequenceEqual(bannerBefore), "banner bytes untouched");
        Check.True(File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, Show + ".jpg")).SequenceEqual(posterAfterReplace), "poster untouched by backup delete");
        Check.True(File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, Show + ".fanart.jpg")).SequenceEqual(fanartBefore), "fanart untouched by backup delete");
        Check.Equal(catalogBefore, File.ReadAllText(CatalogPath(f.Config)), "catalog untouched by backup delete");

        // Listing and stats reflect the deletion.
        var afterList = await f.Mutations.ListBackupsAsync();
        Check.Equal(1, afterList["count"], "list count after delete");
        var items = (List<Dictionary<string, object?>>)afterList["backups"]!;
        Check.Equal(replaceName, items.Single()["name"], "remaining backup is the other one");
        Check.Equal(beforeBytes - expectedBytes, (long)afterList["bytes"]!, "list bytes after delete");
        var stats = await f.Mutations.BackupStatsAsync();
        Check.Equal(1, stats["count"], "stats count after delete");
        Check.Equal(beforeBytes - expectedBytes, (long)stats["bytes"]!, "stats bytes after delete");
        NoTempLeftovers(f);

        // Invalid names are rejected before any filesystem access.
        foreach (var bad in new string?[]
        {
            null, "", "   ", ".", "..", "../x", "a/b", "a\\b", "20200101-000000-upload-x/../y",
            "20200101-000000-upload-Show 1", "20200101-000000-", "20200101-00000-upload-Show_1",
            "20200101-000000-upload-" + new string('a', 200), "abc", "20200101-000000-upload-Show_1\0x",
        })
        {
            await Check.ThrowsHttpAsync(() => f.Mutations.HandleDeleteBackupAsync(bad), 400, "Invalid backup name");
        }
        using (PortalI18n.UseLanguage("fr"))
        {
            await Check.ThrowsHttpAsync(() => f.Mutations.HandleDeleteBackupAsync("../x"), 400, "Nom de sauvegarde invalide");
        }

        // A well-formed name that does not exist is a 404 and leaves the real backup intact.
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleDeleteBackupAsync("20990101-000000-upload-Show_10001-aa"), 404, "Backup not found");
        Check.True(Directory.Exists(replaceDir), "unknown name does not remove the remaining backup");

        // A folder with an invalid manifest is refused and kept on disk.
        var invalidName = "20200101-000000-upload-Show_10001-zz";
        var invalidDir = Path.Combine(f.Config.BackupDir, invalidName);
        Directory.CreateDirectory(invalidDir);
        File.WriteAllText(Path.Combine(invalidDir, "manifest.json"), "{}");
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleDeleteBackupAsync(invalidName), 400, "Backup manifest is invalid or incomplete");
        Check.True(Directory.Exists(invalidDir), "invalid manifest folder is not deleted");
        Directory.Delete(invalidDir, true);

        // A symlink planted in the backups folder (even pointing to a valid backup) is refused
        // and its target is left untouched.
        var outsideRoot = TestEnv.PathOf("backup-delete-outside");
        var outsideDir = Path.Combine(outsideRoot, "target");
        Directory.CreateDirectory(outsideDir);
        File.WriteAllBytes(Path.Combine(outsideDir, Show + ".jpg"), new byte[] { 9, 9, 9 });
        File.WriteAllText(Path.Combine(outsideDir, "manifest.json"), JsonSerializer.Serialize(new
        {
            time = "2026-01-01T00:00:00.000Z",
            action = "upload",
            @base = Show,
            files = new[] { Show + ".jpg" },
        }));
        var linkName = "20200101-000000-upload-Show_10001-link";
        var linkPath = Path.Combine(f.Config.BackupDir, linkName);
        Directory.CreateSymbolicLink(linkPath, outsideDir);
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleDeleteBackupAsync(linkName), 400, "Backup manifest is invalid or incomplete");
        Check.True(Directory.Exists(outsideDir), "symlink target folder survives delete refusal");
        Check.True(File.Exists(Path.Combine(outsideDir, Show + ".jpg")), "symlink target file survives delete refusal");
        Directory.Delete(linkPath);

        // French message and deleting the last backup leaves empty stats.
        using (PortalI18n.UseLanguage("fr"))
        {
            var frDeleted = await f.Mutations.HandleDeleteBackupAsync(replaceName);
            Check.Equal("backup.deleted", frDeleted["messageKey"], "fr delete messageKey");
            Check.Equal("Sauvegarde supprimée définitivement", frDeleted["message"], "fr delete message");
        }
        Check.False(Directory.Exists(replaceDir), "second backup removed");
        var empty = await f.Mutations.ListBackupsAsync();
        Check.Equal(0, empty["count"], "no backups after deleting both");
        Check.Equal(0L, empty["bytes"], "no bytes after deleting both");
        Check.Equal(0, (await f.Mutations.BackupStatsAsync())["count"], "stats count zero after deleting both");
        Check.True(File.Exists(Path.Combine(f.Config.ShowsDir, Show + ".jpg")), "show files remain after deleting all backups");
        NoTempLeftovers(f);
    }

    private static async Task RestoreCreateCatalogUndo()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var f = Build("restore-create");
        await f.Mutations.HandleCatalogAsync(Body(("base", Show), ("action", "delete")));
        Check.False(File.Exists(CatalogPath(f.Config)), "catalog deleted before create");

        var created = await f.Mutations.HandleCatalogAsync(Body(("base", Show), ("action", "create")));
        Check.Equal("mut.catalogCreated", created["messageKey"], "catalog created");
        var createdXml = File.ReadAllText(CatalogPath(f.Config));

        var createBackup = Directory.GetDirectories(f.Config.BackupDir)
            .Select(d => (Dir: d, Manifest: ReadManifest(d)))
            .Single(x => x.Manifest.GetProperty("action").GetString() == "create-catalog");
        var createName = Path.GetFileName(createBackup.Dir);
        Check.Equal(0, ManifestFiles(createBackup.Manifest).Length, "create-catalog backup saves no existing file");
        Check.Equal(Show + "-catalog.xml", string.Join(",", ManifestStringList(createBackup.Manifest, "addedFiles")), "create-catalog backup records created file");

        var listed = await f.Mutations.ListBackupsAsync();
        var listedCreate = ((List<Dictionary<string, object?>>)listed["backups"]!)
            .Single(x => (string?)x["name"] == createName);
        Check.Equal(0, StringList(listedCreate["files"]).Count, "listed create-catalog has empty files");
        Check.Equal(Show + "-catalog.xml", string.Join(",", StringList(listedCreate["addedFiles"])), "listed create-catalog addedFiles");

        // Restoring the create-catalog backup deletes the catalog it created.
        var restored = await f.Mutations.HandleRestoreBackupAsync(createName);
        Check.Equal(0, StringList(restored["restored"]).Count, "create-catalog restore copies nothing");
        Check.Equal(Show + "-catalog.xml", string.Join(",", StringList(restored["removed"])), "create-catalog restore removes catalog");
        Check.False(File.Exists(CatalogPath(f.Config)), "catalog removed by restore");
        var preName = (string)restored["backup"]!;
        Check.True(!string.IsNullOrEmpty(preName), "pre-restore backup created for catalog removal");
        var preManifest = ReadManifest(Path.Combine(f.Config.BackupDir, preName));
        Check.Equal(Show + "-catalog.xml", string.Join(",", ManifestFiles(preManifest)), "pre-restore saved catalog");
        Check.Equal(0, ManifestStringList(preManifest, "addedFiles").Count, "pre-restore creates nothing");
        Check.Equal(createdXml, File.ReadAllText(Path.Combine(f.Config.BackupDir, preName, Show + "-catalog.xml")), "pre-restore catalog bytes");

        // Undoing restores the catalog and records that the undo itself re-created it.
        var undo = await f.Mutations.HandleRestoreBackupAsync(preName);
        Check.Equal(Show + "-catalog.xml", string.Join(",", StringList(undo["restored"])), "undo restores catalog");
        Check.Equal(0, StringList(undo["removed"]).Count, "undo removes nothing");
        Check.Equal(createdXml, File.ReadAllText(CatalogPath(f.Config)), "undo catalog bytes");
        var undoPreName = (string)undo["backup"]!;
        var undoPreManifest = ReadManifest(Path.Combine(f.Config.BackupDir, undoPreName));
        Check.Equal(0, ManifestFiles(undoPreManifest).Length, "undo pre backup saved no current file");
        Check.Equal(Show + "-catalog.xml", string.Join(",", ManifestStringList(undoPreManifest, "addedFiles")), "undo pre backup records recreated catalog");
        NoTempLeftovers(f);
    }

    private static void WriteSyntheticBackup(PortalConfig config, string name, string manifestJson, params string[] files)
    {
        var dir = Path.Combine(config.BackupDir, name);
        Directory.CreateDirectory(dir);
        foreach (var f in files) File.WriteAllBytes(Path.Combine(dir, f), new byte[] { 1, 2, 3 });
        File.WriteAllText(Path.Combine(dir, "manifest.json"), manifestJson);
    }

    private static async Task RestorePruneAfterCopy()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var f = Build("restore-prune", new Dictionary<string, string?> { ["BACKUP_KEEP"] = "5" });
        var year = DateTime.Now.Year;
        var oldPoster = TestImages.Jpg(90, 130, seed: 42);
        Check.False(oldPoster.SequenceEqual(f.Large), "restore fixture poster differs");

        // Source backup is the oldest directory and holds an older poster.
        var sourceName = $"{year - 3}0101-000000-upload-Show_10001-00";
        var sourceDir = Path.Combine(f.Config.BackupDir, sourceName);
        Directory.CreateDirectory(sourceDir);
        File.WriteAllBytes(Path.Combine(sourceDir, Show + ".jpg"), oldPoster);
        File.WriteAllText(Path.Combine(sourceDir, "manifest.json"), JsonSerializer.Serialize(new
        {
            time = $"{year - 3}-01-01T00:00:00.000Z",
            action = "upload",
            @base = Show,
            files = new[] { Show + ".jpg" },
        }));

        // Five newer backups fill the retention window.
        for (var i = 1; i <= 5; i++)
        {
            var newerName = $"{year - 1}010{i}-000000-upload-Show_10001-0{i}";
            WriteSyntheticBackup(f.Config, newerName, JsonSerializer.Serialize(new
            {
                time = $"{year - 1}-01-0{i}T00:00:00.000Z",
                action = "upload",
                @base = Show,
                files = Array.Empty<string>(),
            }));
        }

        var restored = await f.Mutations.HandleRestoreBackupAsync(sourceName);
        Check.Equal(true, restored["ok"], "oldest backup restored");
        Check.Equal(Show + ".jpg", string.Join(",", StringList(restored["restored"])), "oldest backup restored poster");
        Check.True(File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, Show + ".jpg")).SequenceEqual(oldPoster), "poster copied from source before pruning");

        var preName = (string)restored["backup"]!;
        Check.True(!string.IsNullOrEmpty(preName), "pre-restore backup kept");
        var remaining = Directory.GetDirectories(f.Config.BackupDir).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Check.Equal(5, remaining.Length, "pruned to BACKUP_KEEP=5 after restore");
        Check.False(remaining.Contains(sourceName), "oldest source backup pruned after copy");
        Check.True(remaining.Contains(preName), "pre-restore backup kept");
        Check.True(remaining.Contains($"{year - 1}0105-000000-upload-Show_10001-05"), "newer backups kept");
        Check.True(remaining.Contains($"{year - 1}0102-000000-upload-Show_10001-02"), "fifth newest backup kept");
        Check.False(remaining.Contains($"{year - 1}0101-000000-upload-Show_10001-01"), "second oldest pruned");
        NoTempLeftovers(f);
    }

    private static async Task RestoreValidation()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var f = Build("restore-validation");
        var posterBefore = File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, Show + ".jpg"));
        var catalogBefore = File.ReadAllText(CatalogPath(f.Config));

        // Invalid backup folder names are rejected before touching the filesystem.
        foreach (var bad in new string?[]
        {
            null, "", "   ", ".", "..", "../x", "a/b", "a\\b", "20200101-000000-upload-x/../y",
            "20200101-000000-upload-Show 1", "20200101-000000-", "20200101-00000-upload-Show_1",
            "20200101-000000-upload-" + new string('a', 200), "abc", "20200101-000000-upload-Show_1\0x",
        })
        {
            await Check.ThrowsHttpAsync(() => f.Mutations.HandleRestoreBackupAsync(bad), 400, "Invalid backup name");
        }
        using (PortalI18n.UseLanguage("fr"))
        {
            await Check.ThrowsHttpAsync(() => f.Mutations.HandleRestoreBackupAsync("../x"), 400, "Nom de sauvegarde invalide");
        }

        // A well-formed name that does not exist is a 404.
        await Check.ThrowsHttpAsync(() => f.Mutations.HandleRestoreBackupAsync("20990101-000000-upload-Show_10001-aa"), 404, "Backup not found");

        // Directories with invalid names or invalid manifests are ignored by the listing.
        var ignoredName = "not-a-backup";
        var ignoredDir = Path.Combine(f.Config.BackupDir, ignoredName);
        Directory.CreateDirectory(ignoredDir);
        File.WriteAllText(Path.Combine(ignoredDir, "manifest.json"), JsonSerializer.Serialize(new
        {
            time = "2026-01-01T00:00:00.000Z", action = "upload", @base = Show, files = Array.Empty<string>(),
        }));
        Check.Equal(0, (await f.Mutations.ListBackupsAsync())["count"], "invalid folder name skipped by listing");

        var counter = 0;
        async Task ExpectInvalid(string label, string? manifestJson, Action<string>? setup = null)
        {
            var name = $"20200101-000000-upload-Show_10001-{counter++:D2}";
            var dir = Path.Combine(f.Config.BackupDir, name);
            Directory.CreateDirectory(dir);
            setup?.Invoke(dir);
            if (manifestJson != null) File.WriteAllText(Path.Combine(dir, "manifest.json"), manifestJson);
            await Check.ThrowsHttpAsync(() => f.Mutations.HandleRestoreBackupAsync(name), 400, "Backup manifest is invalid or incomplete");
            var listed = await f.Mutations.ListBackupsAsync();
            Check.False(((List<Dictionary<string, object?>>)listed["backups"]!).Any(x => (string?)x["name"] == name), $"invalid manifest {label} skipped by listing");
            Directory.Delete(dir, true);
        }

        string Manifest(string action = "upload", string baseName = Show, string files = "[]", string? added = null, string? extra = null)
        {
            var addedPart = added != null ? $",\"addedFiles\":{added}" : "";
            var extraPart = extra != null ? "," + extra : "";
            return $"{{\"time\":\"2026-01-01T00:00:00.000Z\",\"action\":\"{action}\",\"base\":\"{baseName}\",\"files\":{files}{addedPart}{extraPart}}}";
        }

        await ExpectInvalid("missing manifest", null);
        await ExpectInvalid("empty manifest", "");
        await ExpectInvalid("malformed json", "{not json");
        await ExpectInvalid("non-object json", "[]");
        await ExpectInvalid("empty object", "{}");
        await ExpectInvalid("missing action", "{\"base\":\"" + Show + "\",\"files\":[]}");
        await ExpectInvalid("empty action", Manifest(action: ""));
        await ExpectInvalid("action too long", Manifest(action: new string('a', 65)));
        await ExpectInvalid("action non-string", "{\"action\":123,\"base\":\"" + Show + "\",\"files\":[]}");
        await ExpectInvalid("missing base", "{\"action\":\"upload\",\"files\":[]}");
        await ExpectInvalid("base with dot-dot", Manifest(baseName: "../Show"));
        await ExpectInvalid("base with slash", Manifest(baseName: "a/b"));
        await ExpectInvalid("base with backslash", Manifest(baseName: "a\\\\b"));
        await ExpectInvalid("missing files", "{\"action\":\"upload\",\"base\":\"" + Show + "\"}");
        await ExpectInvalid("files not array", Manifest(files: "\"Show_10001.jpg\""));
        await ExpectInvalid("files with number", Manifest(files: "[1]"));
        await ExpectInvalid("files with null", Manifest(files: "[null]"));
        await ExpectInvalid("files with empty name", Manifest(files: "[\"\"]"));
        await ExpectInvalid("file wrong base", Manifest(files: "[\"Other_10001.jpg\"]"));
        await ExpectInvalid("file disallowed suffix", Manifest(files: "[\"Show_10001.exe\"]"));
        await ExpectInvalid("file traversal", Manifest(files: "[\"../Show_10001.jpg\"]"));
        await ExpectInvalid("file traversal in middle", Manifest(files: "[\"Show_10001/../Show_10001.jpg\"]"));
        await ExpectInvalid("file manifest.json", Manifest(files: "[\"Show_10001.jpg/manifest.json\"]"));
        await ExpectInvalid("listed file missing from backup", Manifest(files: "[\"Show_10001.jpg\"]"));
        await ExpectInvalid("addedFiles not array", Manifest(added: "\"Show_10001.jpg\""));
        await ExpectInvalid("addedFiles with number", Manifest(added: "[1]"));
        await ExpectInvalid("addedFiles wrong base", Manifest(added: "[\"Other_10001.jpg\"]"));
        await ExpectInvalid("addedFiles disallowed suffix", Manifest(added: "[\"Show_10001.exe\"]"));
        await ExpectInvalid("addedFiles traversal", Manifest(added: "[\"../Show_10001.jpg\"]"));
        await ExpectInvalid("manifest too large", Manifest(extra: "\"pad\":\"" + new string('x', 512 * 1024) + "\""));

        // Nothing above modified the show, created a restore backup, or left temporary files.
        Check.True(File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, Show + ".jpg")).SequenceEqual(posterBefore), "poster untouched by invalid restores");
        Check.Equal(catalogBefore, File.ReadAllText(CatalogPath(f.Config)), "catalog untouched by invalid restores");
        var backupDirs = Directory.Exists(f.Config.BackupDir) ? Directory.GetDirectories(f.Config.BackupDir) : Array.Empty<string>();
        Check.Equal(1, backupDirs.Length, "only the ignored directory remains");
        Check.Equal(ignoredDir, backupDirs[0], "no restore backup created by invalid manifests");
        NoTempLeftovers(f);
    }
}
