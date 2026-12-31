using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using SkiaSharp;

namespace NextPVR.ArtworkPortal.Tests;

public static class ImageAndLibraryTests
{
    public static void Register(List<(string Name, Func<Task> Fn)> tests)
    {
        tests.Add(("image.detect-info-convert", ImageDetectInfoConvert));
        tests.Add(("image.thumbnails", ImageThumbnails));
        tests.Add(("library.scan-stats", LibraryScanStats));
        tests.Add(("library.filters-search-sort", LibraryFiltersSearchSort));
        tests.Add(("library.pagination", LibraryPagination));
        tests.Add(("library.detail", LibraryDetail));
        tests.Add(("library.serve-art", LibraryServeArt));
        tests.Add(("library.cache-clear", LibraryCacheClear));
    }

    // ---------- image tools ----------

    private static Task ImageDetectInfoConvert()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var jpg = TestImages.Jpg();
        var png = TestImages.Png();
        var webp = TestImages.Webp();
        var gif = TestImages.Gif();

        var dj = ImageTools.DetectImage(jpg);
        Check.True(dj is { Jpeg: true, Ext: "jpg", Mime: "image/jpeg" }, "detect jpeg");
        var dp = ImageTools.DetectImage(png);
        Check.True(dp is { Jpeg: false, Ext: "png", Mime: "image/png" }, "detect png");
        var dw = ImageTools.DetectImage(webp);
        Check.True(dw is { Jpeg: false, Ext: "webp", Mime: "image/webp" }, "detect webp");
        var dg = ImageTools.DetectImage(gif);
        Check.True(dg is { Jpeg: false, Ext: "gif", Mime: "image/gif" }, "detect gif");
        Check.True(ImageTools.DetectImage(null) == null, "null not detected");
        Check.True(ImageTools.DetectImage(new byte[5]) == null, "short not detected");
        Check.True(ImageTools.DetectImage(new byte[64]) == null, "zeros not detected");
        Check.True(ImageTools.DetectImage("RIFF1234WAVEfmt "u8.ToArray()) == null, "non-webp RIFF not detected");

        Directory.CreateDirectory(TestEnv.PathOf("img"));
        var pngPath = TestEnv.PathOf("img", "a.png");
        File.WriteAllBytes(pngPath, png);
        var pngDims = ImageTools.ImageInfo(pngPath);
        Check.True(pngDims != null, "png info");
        Check.Equal(60, pngDims!.Width, "png width");
        Check.Equal(40, pngDims.Height, "png height");
        Check.Equal(60, ImageTools.ImageInfo(pngPath)!.Width, "cached png width");

        var jpgOut = TestEnv.PathOf("img", "a.jpg");
        ImageTools.ConvertToJpeg(pngPath, jpgOut);
        var outBytes = File.ReadAllBytes(jpgOut);
        Check.True(ImageTools.DetectImage(outBytes) is { Jpeg: true }, "converted output is jpeg");
        var jpgDims = ImageTools.ImageInfo(jpgOut);
        Check.Equal(60, jpgDims!.Width, "converted width");
        Check.Equal(40, jpgDims.Height, "converted height");

        var webpPath = TestEnv.PathOf("img", "a.webp");
        File.WriteAllBytes(webpPath, webp);
        var webpJpg = TestEnv.PathOf("img", "a-webp.jpg");
        ImageTools.ConvertToJpeg(webpPath, webpJpg);
        var webpDims = ImageTools.ImageInfo(webpJpg);
        Check.Equal(60, webpDims!.Width, "webp converted width");
        Check.Equal(40, webpDims.Height, "webp converted height");
        Check.True(ImageTools.DetectImage(File.ReadAllBytes(webpJpg)) is { Jpeg: true }, "webp -> jpeg");

        var gifPath = TestEnv.PathOf("img", "a.gif");
        File.WriteAllBytes(gifPath, gif);
        var gifJpg = TestEnv.PathOf("img", "a-gif.jpg");
        ImageTools.ConvertToJpeg(gifPath, gifJpg);
        var gifDims = ImageTools.ImageInfo(gifJpg);
        Check.Equal(1, gifDims!.Width, "gif converted width");
        Check.Equal(1, gifDims.Height, "gif converted height");

        // Transparent pixels are flattened on white.
        var alphaPng = TestImages.Png(40, 20, transparentHalf: true);
        var alphaPath = TestEnv.PathOf("img", "alpha.png");
        File.WriteAllBytes(alphaPath, alphaPng);
        var alphaJpg = TestEnv.PathOf("img", "alpha.jpg");
        ImageTools.ConvertToJpeg(alphaPath, alphaJpg);
        using (var decoded = SKBitmap.Decode(alphaJpg))
        {
            Check.True(decoded != null, "decode alpha result");
            var left = decoded!.GetPixel(3, 3);
            var right = decoded.GetPixel(35, 3);
            Check.Equal((byte)255, left.Alpha, "left alpha");
            Check.True(left.Red > 240 && left.Green > 240 && left.Blue > 240, $"left should be white, got {left}");
            Check.Equal((byte)255, right.Alpha, "right alpha");
            Check.True(right.Red < 250 || right.Green < 250 || right.Blue < 250, "right should keep noise colors");
        }

        // Corrupt input.
        var badPath = TestEnv.PathOf("img", "bad.png");
        File.WriteAllBytes(badPath, new byte[512]);
        Check.True(ImageTools.ImageInfo(badPath) == null, "corrupt info is null");
        var badOut = TestEnv.PathOf("img", "bad.jpg");
        try
        {
            ImageTools.ConvertToJpeg(badPath, badOut);
            throw new CheckFailed("corrupt conversion should throw");
        }
        catch (HttpError e)
        {
            Check.Equal(415, e.Status, "corrupt conversion status");
            Check.Equal(PortalI18n.T("util.convertFailed"), e.Message);
        }
        return Task.CompletedTask;
    }

    private static Task ImageThumbnails()
    {
        Directory.CreateDirectory(TestEnv.PathOf("thumbs-src"));
        var large = TestEnv.PathOf("thumbs-src", "large.png");
        File.WriteAllBytes(large, TestImages.Png(1200, 800));
        var largeDims = ImageTools.ImageInfo(large);
        Check.Equal(1200, largeDims!.Width, "large width");
        Check.Equal(800, largeDims.Height, "large height");

        var dst = TestEnv.PathOf("thumbs-src", "large-thumb.jpg");
        Check.True(ImageTools.CreateThumbnail(large, dst), "thumbnail created");
        var thumbDims = ImageTools.ImageInfo(dst);
        Check.True(thumbDims != null, "thumbnail info");
        Check.Equal(480, thumbDims!.Width, "thumbnail width");
        Check.Equal(320, thumbDims.Height, "thumbnail height");
        Check.True(ImageTools.DetectImage(File.ReadAllBytes(dst)) is { Jpeg: true }, "thumbnail is jpeg");

        // The whole image must be scaled into the thumbnail, not a cropped top-left corner.
        var quadrants = TestEnv.PathOf("thumbs-src", "quadrants.jpg");
        File.WriteAllBytes(quadrants, TestImages.FourQuadrantsJpg());
        var quadThumb = TestEnv.PathOf("thumbs-src", "quadrants-thumb.jpg");
        Check.True(ImageTools.CreateThumbnail(quadrants, quadThumb), "quadrant thumbnail created");
        var quadDims = ImageTools.ImageInfo(quadThumb);
        Check.Equal(320, quadDims!.Width, "quadrant thumbnail width");
        Check.Equal(480, quadDims.Height, "quadrant thumbnail height");
        using (var decoded = SKBitmap.Decode(quadThumb))
        {
            Check.True(decoded != null, "decode quadrant thumbnail");
            var tl = decoded!.GetPixel(80, 120);
            var tr = decoded.GetPixel(240, 120);
            var bl = decoded.GetPixel(80, 360);
            var br = decoded.GetPixel(240, 360);
            Check.True(tl.Red > 180 && tl.Green < 90 && tl.Blue < 90, $"top-left should be red, got {tl}");
            Check.True(tr.Blue > 180 && tr.Red < 90 && tr.Green < 90, $"top-right should be blue, got {tr}");
            Check.True(bl.Green > 90 && bl.Red < 90 && bl.Blue < 90, $"bottom-left should be green, got {bl}");
            Check.True(br.Red > 180 && br.Green > 180 && br.Blue < 90, $"bottom-right should be yellow, got {br}");
        }

        var small = TestEnv.PathOf("thumbs-src", "small.png");
        File.WriteAllBytes(small, TestImages.Png(60, 40));
        var smallThumb = TestEnv.PathOf("thumbs-src", "small-thumb.jpg");
        Check.True(ImageTools.CreateThumbnail(small, smallThumb), "small thumbnail created");
        var smallDims = ImageTools.ImageInfo(smallThumb);
        Check.Equal(60, smallDims!.Width, "small thumb not upscaled (width)");
        Check.Equal(40, smallDims.Height, "small thumb not upscaled (height)");

        var corrupt = TestEnv.PathOf("thumbs-src", "corrupt.jpg");
        File.WriteAllBytes(corrupt, new byte[256]);
        var corruptDst = TestEnv.PathOf("thumbs-src", "corrupt-thumb.jpg");
        Check.False(ImageTools.CreateThumbnail(corrupt, corruptDst), "corrupt thumbnail returns false");
        Check.False(File.Exists(corruptDst), "corrupt thumbnail file not left behind");
        return Task.CompletedTask;
    }

    // ---------- library fixture ----------

    private sealed class Fixture
    {
        public required PortalConfig Config { get; init; }
        public required LibraryService Library { get; init; }
        public required byte[] Large { get; init; }
        public required byte[] Tiny { get; init; }
        public byte[]? AlphaPosterBytes { get; set; }
    }

    private static Fixture BuildFixture(string subdir = "config")
    {
        var config = TestConfig.Make(TestEnv.PathOf(subdir));
        var large = TestImages.LargeJpg(80, 120);
        var tiny = TestImages.TinyJpg();

        // Alpha Show_12345: poster + fanart + tiny banner, missing landscape, valid catalog.
        File.WriteAllBytes(Path.Combine(config.ShowsDir, "Alpha Show_12345.jpg"), large);
        File.WriteAllBytes(Path.Combine(config.ShowsDir, "Alpha Show_12345.fanart.jpg"), large);
        File.WriteAllBytes(Path.Combine(config.ShowsDir, "Alpha Show_12345.banner.jpg"), tiny);
        TestConfig.WriteCatalog(config, "Alpha Show_12345", TestConfig.MinimalCatalog(config, "Alpha Show_12345", "poster", "fanart", "banner"));

        // Beta: tiny poster only, no catalog, missing everything else.
        File.WriteAllBytes(Path.Combine(config.ShowsDir, "Beta.jpg"), tiny);

        // Gamma: complete with a valid catalog.
        File.WriteAllBytes(Path.Combine(config.ShowsDir, "Gamma.jpg"), large);
        File.WriteAllBytes(Path.Combine(config.ShowsDir, "Gamma.fanart.jpg"), large);
        File.WriteAllBytes(Path.Combine(config.ShowsDir, "Gamma.landscape.jpg"), large);
        File.WriteAllBytes(Path.Combine(config.ShowsDir, "Gamma.banner.jpg"), large);
        TestConfig.WriteCatalog(config, "Gamma", TestConfig.MinimalCatalog(config, "Gamma", "poster", "fanart", "landscape", "banner"));

        // Étoile_77777: complete with accents, valid catalog.
        File.WriteAllBytes(Path.Combine(config.ShowsDir, "Étoile_77777.jpg"), large);
        File.WriteAllBytes(Path.Combine(config.ShowsDir, "Étoile_77777.fanart.jpg"), large);
        File.WriteAllBytes(Path.Combine(config.ShowsDir, "Étoile_77777.landscape.jpg"), large);
        File.WriteAllBytes(Path.Combine(config.ShowsDir, "Étoile_77777.banner.jpg"), large);
        TestConfig.WriteCatalog(config, "Étoile_77777", TestConfig.MinimalCatalog(config, "Étoile_77777", "poster", "fanart", "landscape", "banner"));

        // Delta_55555: fanart only (no poster), no catalog.
        File.WriteAllBytes(Path.Combine(config.ShowsDir, "Delta_55555.fanart.jpg"), large);

        // Files that must be ignored by the scan.
        File.WriteAllText(Path.Combine(config.ShowsDir, "notes.txt"), "ignore me");
        File.WriteAllText(Path.Combine(config.ShowsDir, "Alpha Show_12345.jpg.bak"), "ignore me");
        Directory.CreateDirectory(Path.Combine(config.ShowsDir, "subdir"));
        File.WriteAllBytes(Path.Combine(config.ShowsDir, "subdir", "Nested.jpg"), tiny);

        return new Fixture
        {
            Config = config,
            Library = new LibraryService(config),
            Large = large,
            Tiny = tiny,
            AlphaPosterBytes = large,
        };
    }

    private static IQueryCollection Query(params (string Key, string Value)[] pairs)
    {
        var d = new Dictionary<string, StringValues>(StringComparer.Ordinal);
        foreach (var (k, v) in pairs) d[k] = v;
        return new QueryCollection(d);
    }

    private static List<Dictionary<string, object?>> Items(Dictionary<string, object?> result)
        => (List<Dictionary<string, object?>>)result["items"]!;

    private static Task LibraryScanStats()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var f = BuildFixture();
        var scan = f.Library.GetScanAsync().Result;
        Check.Equal(5, scan.List.Count, "show count");
        Check.Equal(5, scan.Stats.Shows, "stats.shows");
        Check.Equal(13, scan.Stats.Images, "stats.images");
        Check.Equal(3, scan.Stats.Incomplete, "stats.incomplete");
        Check.Equal(1, scan.Stats.MissingPoster, "stats.missingPoster");
        Check.Equal(1, scan.Stats.MissingFanart, "stats.missingFanart");
        Check.Equal(3, scan.Stats.MissingLandscape, "stats.missingLandscape");
        Check.Equal(2, scan.Stats.MissingBanner, "stats.missingBanner");
        Check.Equal(2, scan.Stats.SuspectShows, "stats.suspectShows");
        Check.Equal(2, scan.Stats.SuspectImages, "stats.suspectImages");
        Check.Equal(2, scan.Stats.NoCatalog, "stats.noCatalog");

        long expectedBytes = 11 * f.Large.Length + 2 * f.Tiny.Length;
        Check.Equal(expectedBytes, scan.Stats.TotalBytes, "stats.totalBytes");

        var titles = scan.List.Select(s => s.Title).ToArray();
        Check.Equal("Alpha Show|Beta|Delta|Étoile|Gamma", string.Join("|", titles), "sorted titles");

        var alpha = scan.ByBase["Alpha Show_12345"];
        Check.Equal("Alpha Show", alpha.Title, "title strips _NNNNN");
        Check.Equal("landscape", string.Join(",", alpha.Missing), "alpha missing");
        Check.Equal("banner", string.Join(",", alpha.Suspect), "alpha suspect");
        Check.True(alpha.Incomplete, "alpha incomplete");
        Check.True(alpha.Catalog != null, "alpha catalog");
        Check.Equal("Alpha Show_12345-catalog.xml", alpha.Catalog!.File, "catalog file name");

        var beta = scan.ByBase["Beta"];
        Check.Equal("fanart,landscape,banner", string.Join(",", beta.Missing), "beta missing");
        Check.Equal("poster", string.Join(",", beta.Suspect), "beta suspect");
        Check.True(beta.Catalog == null, "beta has no catalog");

        var delta = scan.ByBase["Delta_55555"];
        Check.Equal("poster,landscape,banner", string.Join(",", delta.Missing), "delta missing");
        Check.Equal("fanart", string.Join(",", delta.Arts.Keys), "delta arts");
        Check.Equal("Delta", delta.Title, "delta title");

        var gamma = scan.ByBase["Gamma"];
        Check.False(gamma.Incomplete, "gamma complete");
        Check.Equal(0, gamma.Missing.Length, "gamma no missing");
        Check.Equal(0, gamma.Suspect.Length, "gamma no suspect");

        Check.True(!scan.ByBase.ContainsKey("Nested"), "nested folder ignored");
        Check.True(!scan.ByBase.ContainsKey("notes"), "non-image ignored");
        Check.Equal(13, scan.List.Sum(s => s.Arts.Count), "arts total");
        return Task.CompletedTask;
    }

    private static async Task LibraryFiltersSearchSort()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var f = BuildFixture();

        var all = await f.Library.HandleShowsAsync(Query());
        Check.Equal(5, all["total"], "all total");
        Check.Equal(1, all["page"], "all page");
        Check.Equal(1, all["pages"], "all pages");
        Check.Equal(48, all["perPage"], "default perPage");
        Check.Equal("all", all["filter"], "all filter");
        Check.Equal("title", all["sort"], "all sort");
        Check.Equal("", all["q"], "all q");
        var stats = (Dictionary<string, object?>)all["stats"]!;
        Check.Equal(5, stats["shows"], "stats in shows response");
        var items = Items(all);
        Check.Equal("Alpha Show|Beta|Delta|Étoile|Gamma", string.Join("|", items.Select(i => i["title"])), "items order");

        var alphaItem = items[0];
        Check.Equal("Alpha Show_12345", alphaItem["base"], "item base");
        Check.Equal(true, alphaItem["hasCatalog"], "item hasCatalog");
        Check.Equal(true, alphaItem["incomplete"], "item incomplete");
        Check.Equal("landscape", string.Join(",", (string[])alphaItem["missing"]!), "item missing");
        Check.Equal("banner", string.Join(",", (string[])alphaItem["suspect"]!), "item suspect");
        var arts = (Dictionary<string, object?>)alphaItem["arts"]!;
        var poster = (Dictionary<string, object?>)arts["poster"]!;
        Check.Equal((long)f.Large.Length, (long)poster["size"]!, "poster size");
        Check.Equal(false, poster["suspect"], "poster not suspect");
        var banner = (Dictionary<string, object?>)arts["banner"]!;
        Check.Equal(true, banner["suspect"], "banner suspect");
        Check.Equal((long)f.Tiny.Length, (long)banner["size"]!, "banner size");
        Check.True(!arts.ContainsKey("landscape"), "missing art omitted from item arts");
        Check.True((long)alphaItem["updatedAt"]! > 0, "updatedAt set");

        var noPoster = await f.Library.HandleShowsAsync(Query(("filter", "no-poster")));
        Check.Equal("Delta_55555", string.Join("|", Items(noPoster).Select(i => i["base"])), "filter no-poster");
        Check.Equal("no-poster", noPoster["filter"], "filter echoed");

        var suspect = await f.Library.HandleShowsAsync(Query(("filter", "suspect")));
        Check.Equal("Alpha Show_12345|Beta", string.Join("|", Items(suspect).Select(i => i["base"])), "filter suspect");

        var incomplete = await f.Library.HandleShowsAsync(Query(("filter", "incomplete")));
        Check.Equal("Alpha Show_12345|Beta|Delta_55555", string.Join("|", Items(incomplete).Select(i => i["base"])), "filter incomplete");

        var noCatalog = await f.Library.HandleShowsAsync(Query(("filter", "no-catalog")));
        Check.Equal("Beta|Delta_55555", string.Join("|", Items(noCatalog).Select(i => i["base"])), "filter no-catalog");

        var complete = await f.Library.HandleShowsAsync(Query(("filter", "complete")));
        Check.Equal("Étoile_77777|Gamma", string.Join("|", Items(complete).Select(i => i["base"])), "filter complete");

        var searchShow = await f.Library.HandleShowsAsync(Query(("q", "  SHOW ")));
        Check.Equal("Alpha Show_12345", string.Join("|", Items(searchShow).Select(i => i["base"])), "search show");
        Check.Equal("  SHOW ", searchShow["q"], "q echoed raw");

        var searchAccent = await f.Library.HandleShowsAsync(Query(("q", "etoile")));
        Check.Equal("Étoile_77777", string.Join("|", Items(searchAccent).Select(i => i["base"])), "accent-insensitive search");

        var searchBase = await f.Library.HandleShowsAsync(Query(("q", "_55555")));
        Check.Equal("Delta_55555", string.Join("|", Items(searchBase).Select(i => i["base"])), "search base name");

        var searchNone = await f.Library.HandleShowsAsync(Query(("q", "zzzz")));
        Check.Equal(0, searchNone["total"], "search no result");
        Check.Equal(0, Items(searchNone).Count, "search no items");

        var issues = await f.Library.HandleShowsAsync(Query(("sort", "issues")));
        Check.Equal("Beta|Delta_55555|Alpha Show_12345|Étoile_77777|Gamma",
            string.Join("|", Items(issues).Select(i => i["base"])), "sort issues");

        var updated = await f.Library.HandleShowsAsync(Query(("sort", "updated")));
        Check.Equal(5, updated["total"], "sort updated total");
        Check.Equal("updated", updated["sort"], "sort echoed");

        await Check.ThrowsHttpAsync(() => f.Library.HandleShowsAsync(Query(("filter", "bogus"))), 400, "Unknown filter");
        await Check.ThrowsHttpAsync(() => f.Library.HandleShowsAsync(Query(("sort", "bogus"))), 400, "Unknown sort");
    }

    private static async Task LibraryPagination()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var config = TestConfig.Make(TestEnv.PathOf("many"));
        var tiny = TestImages.TinyJpg();
        for (var i = 1; i <= 15; i++)
        {
            var name = $"Show {i:00}_0000{i}";
            File.WriteAllBytes(Path.Combine(config.ShowsDir, $"{name}.jpg"), tiny);
        }
        var lib = new LibraryService(config);

        var p1 = await lib.HandleShowsAsync(Query(("perPage", "5"), ("page", "1")));
        Check.Equal(15, p1["total"], "pagination total");
        Check.Equal(12, p1["perPage"], "perPage min clamp 12");
        Check.Equal(2, p1["pages"], "pages with 15/12");
        Check.Equal(1, p1["page"], "page 1");
        Check.Equal(12, Items(p1).Count, "page 1 items");
        Check.Equal("Show 01_00001", Items(p1)[0]["base"], "first item");
        Check.Equal("Show 12_000012", Items(p1)[11]["base"], "last item page 1");

        var p2 = await lib.HandleShowsAsync(Query(("perPage", "12"), ("page", "2")));
        Check.Equal(2, p2["page"], "page 2");
        Check.Equal(3, Items(p2).Count, "page 2 items");
        Check.Equal("Show 13_000013", Items(p2)[0]["base"], "first item page 2");

        var p99 = await lib.HandleShowsAsync(Query(("perPage", "12"), ("page", "99")));
        Check.Equal(2, p99["page"], "page clamped to last");

        var p0 = await lib.HandleShowsAsync(Query(("perPage", "500"), ("page", "0")));
        Check.Equal(96, p0["perPage"], "perPage max clamp 96");
        Check.Equal(1, p0["page"], "page clamped to 1");
        Check.Equal(15, Items(p0).Count, "big perPage returns all 15");
    }

    private static async Task LibraryDetail()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var f = BuildFixture();
        var detail = await f.Library.GetShowDetailModelAsync("Alpha Show_12345");
        Check.Equal("Alpha Show_12345", detail.Base, "detail base");
        Check.Equal("Alpha Show", detail.Title, "detail title");
        Check.True(detail.Incomplete, "detail incomplete");
        Check.Equal("landscape", string.Join(",", detail.Missing), "detail missing");
        Check.Equal("banner", string.Join(",", detail.Suspect), "detail suspect");
        Check.Equal("/config/media/shows", detail.Config.ContainerShows, "detail containerShows");

        var poster = detail.Arts["poster"];
        Check.True(poster.Exists, "poster exists");
        Check.Equal(f.Large.Length, poster.Size, "poster size");
        Check.Equal(80, poster.Width, "poster width");
        Check.Equal(120, poster.Height, "poster height");
        Check.False(poster.Suspect, "poster not suspect");
        Check.Equal("Alpha Show_12345.jpg", poster.File, "poster file");

        var banner = detail.Arts["banner"];
        Check.True(banner.Exists, "banner exists");
        Check.True(banner.Suspect, "banner suspect");
        Check.Equal(8, banner.Width, "tiny banner width");
        Check.Equal(8, banner.Height, "tiny banner height");
        Check.False(detail.Arts["landscape"].Exists, "landscape missing");

        Check.True(detail.Catalog.Exists, "catalog exists");
        Check.True(detail.Catalog.Valid, "catalog valid");
        Check.Equal("Alpha Show_12345-catalog.xml", detail.Catalog.File, "catalog file");
        Check.Equal("1.2", detail.Catalog.Info!.Version, "catalog version");
        Check.Equal("Test show", detail.Catalog.Info.Description, "catalog description");
        Check.Equal(2, detail.Catalog.Info.EpisodeCount, "catalog episodes");

        var json = detail.ToJson();
        var jsonText = JsonSerializer.Serialize(json);
        using var doc = JsonDocument.Parse(jsonText);
        Check.Equal(
            typeof(PortalInfo).Assembly.GetName().Version?.ToString(3),
            PortalInfo.Version,
            "module version");
        Check.Equal("../index.html", doc.RootElement.GetProperty("nextpvrUrl").GetString());
        Check.Equal("/config/media/shows", doc.RootElement.GetProperty("containerShows").GetString());
        Check.Equal("1.2", doc.RootElement.GetProperty("catalog").GetProperty("info").GetProperty("version").GetString());
        Check.True(doc.RootElement.GetProperty("arts").GetProperty("landscape").GetProperty("exists").GetBoolean() == false, "json landscape missing");
        Check.Equal((long)PortalConfig.TinyBytes, doc.RootElement.GetProperty("limits").GetProperty("tinyBytes").GetInt64());
        Check.Equal(25L * 1024 * 1024, doc.RootElement.GetProperty("limits").GetProperty("maxUploadBytes").GetInt64());

        // Show without catalog, then with an unreadable catalog.
        var beta = await f.Library.GetShowDetailModelAsync("Beta");
        Check.False(beta.Catalog.Exists, "beta catalog absent");
        Check.Equal("Beta-catalog.xml", beta.Catalog.File, "beta catalog expected file name");
        Check.False(beta.Catalog.Valid, "beta catalog not valid");
        Check.Equal("poster", string.Join(",", beta.Suspect), "beta suspect");
        Check.Equal("fanart,landscape,banner", string.Join(",", beta.Missing), "beta missing");

        File.WriteAllText(Path.Combine(f.Config.ShowsDir, "Beta-catalog.xml"), "<Catalog><Version>1.2</Version>");
        f.Library.InvalidateScan();
        var beta2 = await f.Library.GetShowDetailModelAsync("Beta");
        Check.True(beta2.Catalog.Exists, "beta catalog now exists");
        Check.False(beta2.Catalog.Valid, "beta catalog invalid");
        Check.Equal(PortalI18n.T("util.catalogBadTags"), beta2.Catalog.Error);

        await Check.ThrowsHttpAsync(() => f.Library.GetShowDetailModelAsync("No Such Show"), 404, "Show not found");

        var handle = await f.Library.HandleShowAsync(Query(("base", "Gamma")));
        var wrapped = (Dictionary<string, object?>)handle["show"]!;
        Check.Equal("Gamma", wrapped["base"], "handleShow wraps detail");
        Check.Equal("Gamma", wrapped["title"], "handleShow title");
    }

    private static async Task LibraryServeArt()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var f = BuildFixture();
        var posterBytes = File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, "Alpha Show_12345.jpg"));
        Check.True(posterBytes.SequenceEqual(f.Large), "poster fixture bytes");

        DefaultHttpContext Ctx(string method = "GET")
        {
            var ctx = new DefaultHttpContext();
            ctx.Request.Method = method;
            ctx.Response.Body = new MemoryStream();
            return ctx;
        }

        // Full-size image.
        var ctx = Ctx();
        await f.Library.ServeArtAsync(ctx, "Alpha Show_12345", "poster", wantThumb: false, hasV: false);
        Check.Equal(200, ctx.Response.StatusCode, "art status");
        Check.Equal("image/jpeg", ctx.Response.ContentType, "art content type");
        Check.Equal("private, no-cache", ctx.Response.Headers.CacheControl.ToString(), "art cache-control");
        Check.Equal("nosniff", ctx.Response.Headers["X-Content-Type-Options"].ToString(), "art nosniff");
        var etag = ctx.Response.Headers.ETag.ToString();
        Check.True(etag.StartsWith('"') && etag.EndsWith('"') && etag.Length >= 20, "art etag");
        var body = ((MemoryStream)ctx.Response.Body).ToArray();
        Check.True(body.SequenceEqual(posterBytes), "art body equals file");

        // Conditional request.
        var ctx304 = Ctx();
        ctx304.Request.Headers.IfNoneMatch = etag;
        await f.Library.ServeArtAsync(ctx304, "Alpha Show_12345", "poster", wantThumb: false, hasV: false);
        Check.Equal(304, ctx304.Response.StatusCode, "conditional status");
        Check.Equal(0, (int)((MemoryStream)ctx304.Response.Body).Length, "304 has no body");

        // Versioned URL → immutable cache.
        var ctxV = Ctx();
        await f.Library.ServeArtAsync(ctxV, "Alpha Show_12345", "poster", wantThumb: false, hasV: true);
        Check.Equal("private, max-age=31536000, immutable", ctxV.Response.Headers.CacheControl.ToString(), "immutable cache-control");

        // HEAD.
        var ctxHead = Ctx("HEAD");
        await f.Library.ServeArtAsync(ctxHead, "Alpha Show_12345", "poster", wantThumb: false, hasV: false);
        Check.Equal(200, ctxHead.Response.StatusCode, "HEAD status");
        Check.Equal(posterBytes.Length, (int)(ctxHead.Response.ContentLength ?? -1), "HEAD content-length");
        Check.Equal(0, (int)((MemoryStream)ctxHead.Response.Body).Length, "HEAD no body");

        // Thumbnail (created in cacheDir/thumbs/<xx>/<sha1>.jpg).
        var ctxThumb = Ctx();
        await f.Library.ServeArtAsync(ctxThumb, "Alpha Show_12345", "poster", wantThumb: true, hasV: false);
        Check.Equal(200, ctxThumb.Response.StatusCode, "thumb status");
        var thumbBytes = ((MemoryStream)ctxThumb.Response.Body).ToArray();
        Check.True(thumbBytes.Length > 100, "thumb body non-empty");
        Check.True(ImageTools.DetectImage(thumbBytes) is { Jpeg: true }, "thumb is jpeg");
        var thumbFile = TestEnv.PathOf("thumbs-copy.jpg");
        File.WriteAllBytes(thumbFile, thumbBytes);
        var thumbDims = ImageTools.ImageInfo(thumbFile);
        Check.True(thumbDims != null && thumbDims.Width <= 480 && thumbDims.Height <= 480, $"thumb dims {thumbDims}");
        Check.Equal(80, thumbDims!.Width, "thumb width kept (80 is below the 480 px cap)");
        Check.Equal(120, thumbDims.Height, "thumb height kept (120 is below the 480 px cap)");
        var cachedThumbs = Directory.GetFiles(Path.Combine(f.Config.CacheDir, "thumbs"), "*.jpg", SearchOption.AllDirectories);
        Check.Equal(1, cachedThumbs.Length, "thumb cached under cacheDir/thumbs");
        Check.True(!Directory.Exists(f.Config.ThumbsDir) || Directory.GetFiles(f.Config.ThumbsDir, "*", SearchOption.AllDirectories).Length == 0, "NextPVR thumbs dir untouched");

        var ctxThumb2 = Ctx();
        await f.Library.ServeArtAsync(ctxThumb2, "Alpha Show_12345", "poster", wantThumb: true, hasV: false);
        Check.Equal(ctxThumb.Response.Headers.ETag.ToString(), ctxThumb2.Response.Headers.ETag.ToString(), "same thumb etag");
        Check.True(((MemoryStream)ctxThumb2.Response.Body).ToArray().SequenceEqual(thumbBytes), "same thumb body");

        // Errors.
        await Check.ThrowsHttpAsync(() => f.Library.ServeArtAsync(Ctx(), "Alpha Show_12345", "bogus", false, false), 400, "Invalid artwork type");
        await Check.ThrowsHttpAsync(() => f.Library.ServeArtAsync(Ctx(), "Alpha Show_12345", "landscape", false, false), 404, "Image not found");
        await Check.ThrowsHttpAsync(() => f.Library.ServeArtAsync(Ctx(), "Unknown", "poster", false, false), 404, "Image not found");
    }

    private static async Task LibraryCacheClear()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var config = TestConfig.Make(TestEnv.PathOf("cache-clear"));
        var lib = new LibraryService(config);

        // Empty cache.
        var empty = await lib.HandleClearCacheAsync();
        Check.Equal(true, empty["ok"], "empty ok");
        Check.Equal(0, empty["removedFiles"], "empty removedFiles");
        Check.Equal("library.cacheEmpty", empty["messageKey"], "empty messageKey");
        Check.Equal("Cache already empty (0 files)", empty["message"], "empty message");
        Check.False(empty.ContainsKey("messageVars"), "empty has no messageVars");

        // Populate both cleared locations.
        Directory.CreateDirectory(Path.Combine(config.ThumbsDir, "sub"));
        Directory.CreateDirectory(Path.Combine(config.CacheDir, "thumbs", "ab"));
        File.WriteAllBytes(Path.Combine(config.ThumbsDir, "one.jpg"), new byte[100]);
        File.WriteAllBytes(Path.Combine(config.ThumbsDir, "sub", "two.jpg"), new byte[200]);
        File.WriteAllBytes(Path.Combine(config.CacheDir, "thumbs", "ab", "three.jpg"), new byte[300]);
        // Keep a sentinel outside the cleared dirs to verify it is untouched.
        var keepFile = Path.Combine(config.CacheDir, "keep.txt");
        File.WriteAllText(keepFile, "keep");

        var cleared = await lib.HandleClearCacheAsync();
        Check.Equal(true, cleared["ok"], "cleared ok");
        Check.Equal(3, cleared["removedFiles"], "removedFiles");
        Check.Equal(600L, cleared["removedBytes"], "removedBytes");
        Check.Equal("library.cacheCleared", cleared["messageKey"], "cleared messageKey");
        Check.Equal("Cache cleared (3 files deleted)", cleared["message"], "cleared message");
        var vars = (Dictionary<string, object?>)cleared["messageVars"]!;
        Check.Equal(3, vars["files"], "messageVars.files");
        Check.Equal("s", vars["s"], "messageVars.s");
        Check.Equal(0, Directory.GetFileSystemEntries(config.ThumbsDir).Length, "thumbsDir emptied");
        Check.Equal(0, Directory.GetFileSystemEntries(Path.Combine(config.CacheDir, "thumbs")).Length, "cache thumbs emptied");
        Check.True(File.Exists(keepFile), "cacheDir sibling kept");

        // Singular message.
        File.WriteAllBytes(Path.Combine(config.ThumbsDir, "single.jpg"), new byte[50]);
        var single = await lib.HandleClearCacheAsync();
        Check.Equal(1, single["removedFiles"], "single removedFiles");
        Check.Equal("Cache cleared (1 file deleted)", single["message"], "single message");
        var vars1 = (Dictionary<string, object?>)single["messageVars"]!;
        Check.Equal("", vars1["s"], "singular s");

        // French message.
        using (PortalI18n.UseLanguage("fr"))
        {
            File.WriteAllBytes(Path.Combine(config.ThumbsDir, "deux.jpg"), new byte[10]);
            var fr = await lib.HandleClearCacheAsync();
            Check.Equal("Cache vidé (1 fichier supprimé)", fr["message"], "french message");
        }
    }
}
