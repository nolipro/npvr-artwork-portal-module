using System.IO.Pipelines;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;

namespace NextPVR.ArtworkPortal.Tests;

public static class UiIntegrationTests
{
    public static void Register(List<(string Name, Func<Task> Fn)> tests)
    {
        tests.Add(("ui.index-transform", IndexTransform));
        tests.Add(("ui.theme-injection", ThemeInjection));
        tests.Add(("ui.theme-disabled", ThemeDisabled));
        tests.Add(("ui.settings-sidebar-transform", SettingsSidebarTransform));
        tests.Add(("ui.guide-portal-button", GuidePortalButton));
        tests.Add(("ui.theme-settings-panel", ThemeSettingsPanel));
        tests.Add(("ui.page-header-transform", PageHeaderTransform));
        tests.Add(("ui.response-capture-transform", ResponseCaptureTransform));
        tests.Add(("ui.response-capture-theme-disabled", ResponseCaptureThemeDisabled));
        tests.Add(("ui.theme-preference-runtime", ThemePreferenceRuntime));
        tests.Add(("ui.response-capture-compression-cache", ResponseCaptureWithCompressionAndCache));
    }

    private static Task IndexTransform()
    {
        var html = Encoding.UTF8.GetBytes("<!doctype html><html><head><title>NextPVR</title></head><body><div id=\"app\">\n<page_header></page_header>\n<h4>Available Storage</h4></div><script src=\"components/page-header.js\"></script></body></html>");
        var once = NextPvrUi.TransformHtml(html);
        var text = Encoding.UTF8.GetString(once);
        Check.False(text.Contains("artwork-portal-tile", StringComparison.Ordinal), "no home-page tile injected");
        Check.Contains("<script src=\"components/page-header.js?v=" + PortalInfo.Version + "\"></script>", text, "page-header script cache-busted");
        Check.Contains(ThemeLink, text, "theme link injected");
        Check.True(text.IndexOf(ThemeLink, StringComparison.Ordinal) < text.IndexOf("</head>", StringComparison.Ordinal), "theme link placed in head");

        var twice = NextPvrUi.TransformHtml(once);
        Check.True(twice.AsSpan().SequenceEqual(once), "index transform is idempotent");

        var unrelated = Encoding.UTF8.GetBytes("<html><body>no marker</body></html>");
        Check.True(NextPvrUi.TransformHtml(unrelated).AsSpan().SequenceEqual(unrelated), "unrelated HTML unchanged");
        return Task.CompletedTask;
    }

    private static string ThemeLink =>
        "<link id=\"nextpvr-theme\" rel=\"stylesheet\" href=\"artwork-portal/theme-nextpvr.css?v=" + PortalInfo.Version + "\">";

    private static Task ThemeInjection()
    {
        // Every root-level page with a head gets the theme link, whatever its name.
        var page = Encoding.UTF8.GetBytes("<!doctype html><html><head><title>TV Guide</title></head><body><div id=\"app\"></div></body></html>");
        var once = NextPvrUi.TransformHtml(page);
        var text = Encoding.UTF8.GetString(once);
        Check.Equal(1, CountOccurrences(text, ThemeLink), "theme link injected once");
        Check.True(text.IndexOf(ThemeLink, StringComparison.Ordinal) < text.IndexOf("</head>", StringComparison.Ordinal), "theme link placed before </head>");
        Check.True(NextPvrUi.TransformHtml(once).AsSpan().SequenceEqual(once), "theme injection is idempotent");

        // Case-insensitive head closing tag and BOM-bearing pages still work.
        var upper = Encoding.UTF8.GetBytes("\uFEFF<html><head></HEAD><body></body></html>");
        var upperText = Encoding.UTF8.GetString(NextPvrUi.TransformHtml(upper));
        Check.Contains(ThemeLink, upperText, "theme link injected before uppercase </HEAD>");

        // Pages without a head are left untouched rather than corrupted.
        var noHead = Encoding.UTF8.GetBytes("<html><body><page_header></page_header></body></html>");
        Check.True(NextPvrUi.TransformHtml(noHead).AsSpan().SequenceEqual(noHead), "page without head unchanged");
        return Task.CompletedTask;
    }

    private static Task ThemeDisabled()
    {
        var page = Encoding.UTF8.GetBytes("<!doctype html><html><head><title>TV Guide</title></head><body><div id=\"app\"></div><script src=\"components/page-header.js\"></script></body></html>");
        var text = Encoding.UTF8.GetString(NextPvrUi.TransformHtml(page, themeEnabled: false));
        Check.False(text.Contains("nextpvr-theme", StringComparison.Ordinal), "no theme link when disabled");
        Check.False(text.Contains("theme-nextpvr.css", StringComparison.Ordinal), "no theme stylesheet when disabled");
        Check.Contains("<script src=\"components/page-header.js?v=" + PortalInfo.Version + "\"></script>", text, "header script still cache-busted when disabled");

        // Sidebar and script transforms keep working with the theme off.
        var settings = Encoding.UTF8.GetBytes("<!doctype html><html><head><title>Settings</title></head><body><ul><li><a id=\"logout\" href=\"#\">Logout</a></li></ul><script src=\"components/page-header.js\"></script></body></html>");
        var settingsText = Encoding.UTF8.GetString(NextPvrUi.TransformHtml(settings, themeEnabled: false));
        Check.Contains("id=\"nav-artwork-portal-settings\"", settingsText, "sidebar link still injected when theme disabled");
        Check.Contains("<script src=\"components/page-header.js?v=" + PortalInfo.Version + "\"></script>", settingsText, "script still versioned when theme disabled");
        Check.False(settingsText.Contains("nextpvr-theme", StringComparison.Ordinal), "settings page has no theme link when disabled");
        return Task.CompletedTask;
    }

    private static int CountOccurrences(string text, string needle)
    {
        var count = 0;
        var idx = 0;
        while ((idx = text.IndexOf(needle, idx, StringComparison.Ordinal)) >= 0)
        {
            count++;
            idx += needle.Length;
        }
        return count;
    }

    private static Task SettingsSidebarTransform()
    {
        var html = Encoding.UTF8.GetBytes("<!doctype html><html><head><title>Settings</title></head><body><div id=\"app\"><nav id=\"sidebar\"><ul class=\"list-unstyled components\"><li><a id=\"showEPG\" href=\"#\"><span class=\"sidebar-label\">Guide</span></a></li><li><a id=\"logout\" href=\"#\"><span class=\"sidebar-label\">Logout</span></a></li></ul></nav><div id=\"content\"><div id=\"contentAbout\" class=\"content\" style=\"display: none\">About</div></div></div><script src=\"components/page-header.js\"></script></body></html>");
        var once = NextPvrUi.TransformHtml(html);
        var text = Encoding.UTF8.GetString(once);
        Check.Contains("id=\"nav-artwork-portal-settings\"", text, "settings link injected");
        Check.Contains("href=\"artwork-portal/index.html?v=" + PortalInfo.Version + "\"", text, "settings link target");
        Check.Contains("id=\"nav-artwork-theme-settings\"", text, "theme sidebar entry injected");
        var themeAt = text.IndexOf("id=\"nav-artwork-theme-settings\"", StringComparison.Ordinal);
        var linkAt = text.IndexOf("id=\"nav-artwork-portal-settings\"", StringComparison.Ordinal);
        var logoutAt = text.IndexOf("id=\"logout\"", StringComparison.Ordinal);
        Check.True(themeAt > 0 && linkAt > themeAt && logoutAt > linkAt, "theme entry placed before Artwork Portal and Logout");
        Check.Contains("fa fa-palette fa-fw sidebar-icon", text, "theme entry icon");
        Check.Contains("<span class=\"sidebar-label\" data-ap-en=\"Theme\" data-ap-fr=\"Thème\">Thème</span>", text, "theme entry localized label for collapsed rail");
        Check.Contains("fa-fw sidebar-icon", text, "settings link icon");
        Check.Contains("<span class=\"sidebar-label\">Artwork Portal</span>", text, "settings link label for collapsed rail");
        Check.False(text.Contains("artwork-portal-tile-wrap", StringComparison.Ordinal), "home tile not injected into settings page");
        Check.Contains("<script src=\"components/page-header.js?v=" + PortalInfo.Version + "\"></script>", text, "settings script cache-busted");

        var twice = NextPvrUi.TransformHtml(once);
        Check.True(twice.AsSpan().SequenceEqual(once), "settings transform is idempotent");

        var unrelated = Encoding.UTF8.GetBytes("<html><body>no marker</body></html>");
        Check.True(NextPvrUi.TransformHtml(unrelated).AsSpan().SequenceEqual(unrelated), "unrelated HTML unchanged");
        return Task.CompletedTask;
    }

    private static Task ThemeSettingsPanel()
    {
        var html = Encoding.UTF8.GetBytes("<!doctype html><html><head><title>Settings</title></head><body><div id=\"app\"><nav id=\"sidebar\"><ul><li><a id=\"showEPG\" href=\"#\"><span class=\"sidebar-label\">Guide</span></a></li><li><a id=\"logout\" href=\"#\"><span class=\"sidebar-label\">Logout</span></a></li></ul></nav><div id=\"content\"><div id=\"contentAbout\" class=\"content\" style=\"display: none\">About</div></div></div><script src=\"components/page-header.js\"></script></body></html>");

        // Default: Artwork selected, panel injected inside #content, script wired to the portal API.
        var text = Encoding.UTF8.GetString(NextPvrUi.TransformHtml(html, lang: "en"));
        Check.Contains("id=\"contentArtworkTheme\"", text, "theme panel injected");
        Check.Contains("data-ap-theme=\"artwork\"", text, "artwork is the default selection");
        Check.Contains("data-ap-env-forced=\"false\"", text, "not env forced by default");
        Check.Contains("data-ap-theme-choice=\"artwork\" aria-pressed=\"true\"", text, "artwork button active");
        Check.Contains("data-ap-theme-choice=\"original\" aria-pressed=\"false\"", text, "original button inactive");
        Check.Contains("class=\"btn btn-primary\" data-ap-theme-choice=\"artwork\"", text, "active button uses primary style");
        Check.Contains("id=\"nav-artwork-theme-settings\"", text, "sidebar theme entry injected");
        Check.Contains("<span class=\"sidebar-label\" data-ap-en=\"Theme\" data-ap-fr=\"Thème\">Theme</span>", text, "theme sidebar label in English");
        Check.Contains("data-ap-en=\"NextPVR interface theme\" data-ap-fr=\"Thème de l’interface NextPVR\"", text, "panel heading carries both languages");
        Check.Contains("data-ap-error-en=\"Could not save the theme. Please try again.\" data-ap-error-fr=\"Impossible d’enregistrer le thème. Réessayez.\"", text, "panel error carries both languages");
        Check.Contains("preferredLanguage", text, "theme script follows NextPVR's preferred UI language");
        Check.Contains("data-ap-en", text, "theme script consumes English labels");
        Check.Contains("data-ap-fr", text, "theme script consumes French labels");
        Check.Contains("NextPVR interface theme", text, "localized panel heading");
        Check.Contains("NextPVR original", text, "original theme option label");
        Check.Contains("id=\"nextpvr-settings-theme-script\"", text, "panel script injected");
        Check.Contains("artwork-portal/api/theme", text, "script calls theme API");
        Check.Contains("X-Portal-Action", text, "script sends CSRF header");
        Check.True(text.IndexOf("id=\"contentArtworkTheme\"", StringComparison.Ordinal) > text.IndexOf("<div id=\"content\">", StringComparison.Ordinal), "panel inside #content");
        Check.True(text.IndexOf("id=\"contentArtworkTheme\"", StringComparison.Ordinal) < text.IndexOf("id=\"contentAbout\"", StringComparison.Ordinal), "panel placed before NextPVR panels");
        Check.Contains("id=\"nextpvr-theme\"", text, "theme stylesheet still injected by default");

        // Original selected through the Settings page, with no env override.
        var original = Encoding.UTF8.GetString(NextPvrUi.TransformHtml(html, themeEnabled: false,
            themeChoice: PortalTheme.Original, themeEnvForced: false, lang: "fr"));
        Check.False(original.Contains("nextpvr-theme", StringComparison.Ordinal), "original choice removes theme stylesheet");
        Check.Contains("data-ap-theme=\"original\"", original, "original choice reflected on panel");
        Check.Contains("data-ap-en=\"NextPVR original\" data-ap-fr=\"NextPVR d’origine\"", original, "original option carries both languages");
        Check.Contains("data-ap-env-forced=\"false\"", original, "user choice is not env forced");
        Check.Contains("data-ap-theme-choice=\"original\" aria-pressed=\"true\"", original, "original button active");
        Check.Contains("data-ap-theme-choice=\"artwork\" aria-pressed=\"false\"", original, "artwork button inactive");
        Check.Contains("Thème de l’interface NextPVR", original, "French panel heading");

        // NPVR_THEME=off: original forced, buttons locked and notice displayed.
        var forced = Encoding.UTF8.GetString(NextPvrUi.TransformHtml(html, themeEnabled: false,
            themeChoice: PortalTheme.Artwork, themeEnvForced: true, lang: "fr"));
        Check.False(forced.Contains("theme-nextpvr.css", StringComparison.Ordinal), "env forced has no theme stylesheet");
        Check.Contains("data-ap-env-forced=\"true\"", forced, "env forced flag set");
        Check.Contains("data-ap-theme-choice=\"artwork\" aria-pressed=\"true\"", forced, "artwork button active while env forced");
        Check.Contains("data-ap-theme-choice=\"original\" aria-pressed=\"false\"", forced, "original button inactive while env forced");
        Check.Contains("max-width: 320px;\" disabled>", forced, "theme buttons locked when env forced");
        Check.Contains("NPVR_THEME", forced, "env forced notice mentions NPVR_THEME");
        Check.Contains("forcé par la variable d’environnement", forced, "env forced notice localized");

        // Idempotent once injected (including the panel and script).
        var once = NextPvrUi.TransformHtml(html, lang: "en");
        var twice = NextPvrUi.TransformHtml(once, lang: "en");
        Check.True(twice.AsSpan().SequenceEqual(once), "panel transform is idempotent");
        // Pages without the Settings markers never receive the panel or script.
        var unrelated = Encoding.UTF8.GetBytes("<html><head></head><body><div id=\"content\"></div></body></html>");
        var unrelatedText = Encoding.UTF8.GetString(NextPvrUi.TransformHtml(unrelated));
        Check.False(unrelatedText.Contains("contentArtworkTheme", StringComparison.Ordinal), "non-settings page has no theme panel");
        Check.False(unrelatedText.Contains("nextpvr-settings-theme-script", StringComparison.Ordinal), "non-settings page has no theme script");
        return Task.CompletedTask;
    }

    private static Task PageHeaderTransform()
    {
        var js = Encoding.UTF8.GetBytes("Vue.component('page_header', { template: '<ul class=\"navbar-nav\">\\\n<li id=\"nav-channels\" class=\"nav-item\"></li>\\\n<li id=\"nav-help\" class=\"nav-item\"></li>\\\n</ul>' });");
        var once = NextPvrUi.TransformPageHeader(js);
        var text = Encoding.UTF8.GetString(once);
        Check.Contains("id=\"nav-artwork-portal\"", text, "nav item injected");
        Check.Contains("href=\"artwork-portal/index.html?v=" + PortalInfo.Version + "\"", text, "nav link target");
        var navAt = text.IndexOf("nav-artwork-portal", StringComparison.Ordinal);
        var helpAt = text.IndexOf("<li id=\"nav-help\"", StringComparison.Ordinal);
        Check.True(navAt > 0 && helpAt > navAt, "nav item placed before Help");

        var twice = NextPvrUi.TransformPageHeader(once);
        Check.True(twice.AsSpan().SequenceEqual(once), "nav transform is idempotent");

        var unrelated = Encoding.UTF8.GetBytes("console.log('other');");
        Check.True(NextPvrUi.TransformPageHeader(unrelated).AsSpan().SequenceEqual(unrelated), "unrelated JS unchanged");
        return Task.CompletedTask;
    }

    private static async Task ResponseCaptureTransform()
    {
        var content = Encoding.UTF8.GetBytes("<!doctype html><html><head><title>NextPVR</title></head><body><div id=\"app\"><page_header></page_header><h4>Available Storage</h4></div><script src=\"components/page-header.js\"></script></body></html>");
        var file = TestEnv.PathOf("ui-index.html");
        File.WriteAllBytes(file, content);

        var sp = new ServiceCollection().BuildServiceProvider();
        var app = new ApplicationBuilder(sp);
        app.UseNextPvrUiIntegration();
        app.Run(async ctx =>
        {
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "text/html; charset=utf-8";
            ctx.Response.ContentLength = content.Length;
            var feature = ctx.Features.Get<IHttpResponseBodyFeature>()!;
            await feature.SendFileAsync(file, 0, content.Length, ctx.RequestAborted);
        });
        var pipeline = app.Build();

        async Task<(DefaultHttpContext Ctx, MemoryBodyFeature Body)> RunAsync(string path, string method = "GET")
        {
            var request = new DefaultHttpContext();
            request.Request.Method = method;
            request.Request.Path = path;
            var body = new MemoryBodyFeature();
            request.Features.Set<IHttpResponseBodyFeature>(body);
            request.RequestServices = sp;
            await pipeline(request);
            return (request, body);
        }

        var (ctx, original) = await RunAsync("/index.html");
        var text = Encoding.UTF8.GetString(original.Memory.ToArray());
        Check.Equal(200, ctx.Response.StatusCode, "status preserved");
        Check.Contains("components/page-header.js?v=" + PortalInfo.Version, text, "captured HTML transformed");
        Check.Contains(ThemeLink, text, "theme link injected into captured HTML");
        Check.Equal(Encoding.UTF8.GetByteCount(text), (int)(ctx.Response.ContentLength ?? -1), "content length updated");
        Check.Contains("no-store", ctx.Response.Headers.CacheControl.ToString(), "cache-control set");
        Check.Equal("no-store", ctx.Response.Headers["Cloudflare-CDN-Cache-Control"].ToString(), "Cloudflare no-store");

        // Any other root-level NextPVR page is captured and themed too (e.g. TV Guide).
        var (guideCtx, guideBody) = await RunAsync("/guide.html");
        var guideText = Encoding.UTF8.GetString(guideBody.Memory.ToArray());
        Check.Contains(ThemeLink, guideText, "theme link injected into guide page");
        Check.Contains("no-store", guideCtx.Response.Headers.CacheControl.ToString(), "guide page cache-control set");

        // Guide badges are injected only into the native TV guide.
        Check.Contains("id=\"ap-guide-badges-style\"", guideText,
            "guide badges stylesheet injected");
        Check.Contains("id=\"ap-guide-badges-script\"", guideText,
            "guide badges script injected");
        Check.Contains("guide-badges.css?v=" + PortalInfo.Version, guideText,
            "versioned guide badges CSS");
        Check.Contains("guide-badges.js?v=" + PortalInfo.Version, guideText,
            "versioned guide badges JavaScript");

        Check.Equal(1, CountOccurrences(guideText, "id=\"ap-guide-badges-style\""),
            "guide badges stylesheet injected once");
        Check.Equal(1, CountOccurrences(guideText, "id=\"ap-guide-badges-script\""),
            "guide badges script injected once");

        Check.False(text.Contains("ap-guide-badges-style", StringComparison.Ordinal),
            "badges CSS absent from index page");
        Check.False(text.Contains("ap-guide-badges-script", StringComparison.Ordinal),
            "badges JavaScript absent from index page");


        // Non-target paths pass through untouched: portal pages, nested pages, non-HTML, non-GET.
        foreach (var (path, method) in new[]
                 {
                     ("/artwork-portal/index.html", "GET"),
                     ("/nested/page.html", "GET"),
                     ("/guide.css", "GET"),
                     ("/index.html", "HEAD"),
                 })
        {
            var (_, body) = await RunAsync(path, method);
            Check.True(body.Memory.ToArray().AsSpan().SequenceEqual(content), $"{method} {path} passed through untouched");
        }
    }

    private static async Task ResponseCaptureThemeDisabled()
    {
        var config = TestConfig.Make(TestEnv.Root, new Dictionary<string, string?> { ["NPVR_THEME"] = "off" });
        Check.False(config.ThemeEnabled, "NPVR_THEME=off disables the theme in config");
        var runtime = new PortalRuntime(config);
        var sp = new ServiceCollection().AddSingleton(runtime).BuildServiceProvider();

        var content = Encoding.UTF8.GetBytes("<!doctype html><html><head><title>Settings</title></head><body><div id=\"content\"></div><ul><li><a id=\"logout\" href=\"#\">Logout</a></li></ul><script src=\"components/page-header.js\"></script></body></html>");
        var app = new ApplicationBuilder(sp);
        app.UseNextPvrUiIntegration();
        app.Run(async ctx =>
        {
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "text/html; charset=utf-8";
            await ctx.Response.Body.WriteAsync(content, ctx.RequestAborted);
        });
        var pipeline = app.Build();

        var ctx = new DefaultHttpContext { RequestServices = sp };
        ctx.Request.Method = "GET";
        ctx.Request.Path = "/settings.html";
        var original = new MemoryBodyFeature();
        ctx.Features.Set<IHttpResponseBodyFeature>(original);
        await pipeline(ctx);

        var text = Encoding.UTF8.GetString(original.Memory.ToArray());
        Check.False(text.Contains("nextpvr-theme", StringComparison.Ordinal), "no theme link when NPVR_THEME=off");
        Check.False(text.Contains("theme-nextpvr.css", StringComparison.Ordinal), "no theme stylesheet when NPVR_THEME=off");
        Check.Contains("<script src=\"components/page-header.js?v=" + PortalInfo.Version + "\"></script>", text, "header script still cache-busted when theme disabled");
        Check.Contains("id=\"nav-artwork-portal-settings\"", text, "settings sidebar link still injected when theme disabled");
        Check.Contains("id=\"nav-artwork-theme-settings\"", text, "theme sidebar entry still injected when theme disabled");
        Check.Contains("data-ap-env-forced=\"true\"", text, "theme panel reports env forced when NPVR_THEME=off");
        Check.Contains("max-width: 320px;\" disabled>", text, "theme buttons locked when NPVR_THEME=off");
        Check.Equal(Encoding.UTF8.GetByteCount(text), (int)(ctx.Response.ContentLength ?? -1), "content length updated when theme disabled");
    }

    private static async Task ThemePreferenceRuntime()
    {
        var root = TestEnv.PathOf("ui-theme-pref");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        var config = TestConfig.Make(root);
        var runtime = new PortalRuntime(config);
        var sp = new ServiceCollection().AddSingleton(runtime).BuildServiceProvider();

        var content = Encoding.UTF8.GetBytes("<!doctype html><html><head><title>Settings</title></head><body><div id=\"app\"><nav id=\"sidebar\"><ul><li><a id=\"showEPG\" href=\"#\"><span class=\"sidebar-label\">Guide</span></a></li><li><a id=\"logout\" href=\"#\"><span class=\"sidebar-label\">Logout</span></a></li></ul></nav><div id=\"content\"><div id=\"contentAbout\" class=\"content\">About</div></div></div><script src=\"components/page-header.js\"></script></body></html>");
        var app = new ApplicationBuilder(sp);
        app.UseNextPvrUiIntegration();
        app.Run(async ctx =>
        {
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "text/html; charset=utf-8";
            await ctx.Response.Body.WriteAsync(content, ctx.RequestAborted);
        });
        var pipeline = app.Build();

        async Task<string> LoadSettingsAsync()
        {
            var ctx = new DefaultHttpContext { RequestServices = sp };
            ctx.Request.Method = "GET";
            ctx.Request.Path = "/settings.html";
            var body = new MemoryBodyFeature();
            ctx.Features.Set<IHttpResponseBodyFeature>(body);
            await pipeline(ctx);
            return Encoding.UTF8.GetString(body.Memory.ToArray());
        }

        // Default (Artwork): theme injected and panel selects Artwork.
        var artwork = await LoadSettingsAsync();
        Check.Contains(ThemeLink, artwork, "artwork default injects theme");
        Check.Contains("data-ap-theme=\"artwork\"", artwork, "artwork default panel state");
        Check.Contains("data-ap-env-forced=\"false\"", artwork, "artwork default not env forced");

        // Switching to Original through the runtime preference removes the theme on next request.
        runtime.ThemePreference.Set(PortalTheme.Original);
        var original = await LoadSettingsAsync();
        Check.False(original.Contains("nextpvr-theme", StringComparison.Ordinal), "original choice removes injected theme");
        Check.False(original.Contains("theme-nextpvr.css", StringComparison.Ordinal), "original choice has no theme stylesheet");
        Check.Contains("data-ap-theme=\"original\"", original, "panel reflects saved original choice");
        Check.Contains("data-ap-theme-choice=\"original\" aria-pressed=\"true\"", original, "original button active in panel");
        Check.Contains("id=\"nav-artwork-portal-settings\"", original, "sidebar link remains without theme");
        Check.Contains("id=\"nav-artwork-theme-settings\"", original, "theme entry remains without theme");

        // Back to Artwork: theme restored immediately on the next request.
        runtime.ThemePreference.Set(PortalTheme.Artwork);
        var restored = await LoadSettingsAsync();
        Check.Contains(ThemeLink, restored, "artwork choice restores injected theme");
        Check.Contains("data-ap-theme=\"artwork\"", restored, "panel reflects restored artwork choice");
    }

    private static async Task ResponseCaptureWithCompressionAndCache()
    {
        var content = Encoding.UTF8.GetBytes("<!doctype html><html><head><title>NextPVR</title></head><body><div id=\"app\">\n<page_header></page_header>\n<h4>Available Storage</h4></div><script src=\"components/page-header.js\"></script></body></html>");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();
        services.AddResponseCompression();
        var sp = services.BuildServiceProvider();
        var app = new ApplicationBuilder(sp);
        // Mirrors NextPVR's pipeline: our capture middleware is outermost, response compression
        // and static-like content are inside it.
        app.UseNextPvrUiIntegration();
        app.UseResponseCompression();
        var sawStrippedHeaders = false;
        app.Run(async ctx =>
        {
            sawStrippedHeaders = string.IsNullOrEmpty(ctx.Request.Headers.AcceptEncoding.ToString())
                && string.IsNullOrEmpty(ctx.Request.Headers.IfNoneMatch.ToString())
                && string.IsNullOrEmpty(ctx.Request.Headers.IfModifiedSince.ToString());
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "text/html; charset=utf-8";
            ctx.Response.Headers.ETag = "\"original\"";
            ctx.Response.Headers.LastModified = "Wed, 21 Oct 2015 07:28:00 GMT";
            await ctx.Response.Body.WriteAsync(content, ctx.RequestAborted);
        });
        var pipeline = app.Build();

        var ctx = new DefaultHttpContext
        {
            RequestServices = sp,
        };
        ctx.Request.Method = "GET";
        ctx.Request.Path = "/index.html";
        ctx.Request.Headers.AcceptEncoding = "gzip, br";
        ctx.Request.Headers.IfNoneMatch = "\"original\"";
        ctx.Request.Headers.IfModifiedSince = "Wed, 21 Oct 2015 07:28:00 GMT";
        var original = new MemoryBodyFeature();
        ctx.Features.Set<IHttpResponseBodyFeature>(original);
        await pipeline(ctx);

        Check.True(sawStrippedHeaders, "conditional and encoding headers stripped before NextPVR");
        Check.Equal("", ctx.Response.Headers.ContentEncoding.ToString(), "response sent uncompressed");
        Check.Equal("", ctx.Response.Headers.ETag.ToString(), "stale etag removed");
        var compressedText = Encoding.UTF8.GetString(original.Memory.ToArray());
        Check.Contains("components/page-header.js?v=" + PortalInfo.Version, compressedText, "transform applied despite compression/cache headers");
        Check.Contains(ThemeLink, compressedText, "theme link applied despite compression/cache headers");
        Check.Contains("no-store", ctx.Response.Headers.CacheControl.ToString(), "cache-control set");
        Check.Equal("no-store", ctx.Response.Headers["Cloudflare-CDN-Cache-Control"].ToString(), "Cloudflare no-store");
    }

    private static Task GuidePortalButton()
    {
        var html = Encoding.UTF8.GetBytes("""
<!DOCTYPE html>
<html>
<head><title>Guide Setup</title></head>
<body class="settings-body no-hscroll">
    <div class="container-fluid" id="app">
        <h5>Automatic EPG Update</h5>
        <form class="col-lg-3 col-md-4" onsubmit="return false;">
            <div class="form-row"><input type="text" id="epgUpdateTime"></div>
        </form>
        <hr />
        <h5>Schedules Direct</h5>
        <form class="col-lg-3 col-md-4">
            <div class="form-row"><input type="text" id="schedulesDirectUsername"></div>
            <div class="form-row"><button id="sdLogin" type="button" class="btn btn-secondary btn-sm col-8 d-none">Login</button></div>
        </form>
        <div id="updateDVBEPGModal" class="modal"></div>
    </div>
    <script src="vendor/vue/vue.min.js"></script>
</body>
</html>
""");
        var once = NextPvrUi.TransformHtml(html, lang: "fr");
        var text = Encoding.UTF8.GetString(once);

        // Embedded two-column EPG panel, directly under Schedules Direct and before the DVB modal.
        Check.Equal(1, CountOccurrences(text, "id=\"nextpvr-epg-section\""), "EPG panel injected once");
        Check.Equal(1, CountOccurrences(text, "id=\"nextpvr-epg-portal-button\""), "portal EPG button injected once");
        Check.Contains("href=\"artwork-portal/index.html?v=" + PortalInfo.Version + "&open=epg\"", text, "portal button opens the portal EPG dialog");
        Check.Contains("target=\"_top\"", text, "portal button escapes the settings iframe");
        Check.Contains("data-ap-en=\"TV guide (EPG)\" data-ap-fr=\"Guide TV (EPG)\"", text, "portal button carries both languages");
        var sdFormEnd = text.IndexOf("</form>", text.IndexOf("id=\"sdLogin\"", StringComparison.Ordinal), StringComparison.Ordinal);
        var sectionAt = text.IndexOf("id=\"nextpvr-epg-section\"", StringComparison.Ordinal);
        var modalAt = text.IndexOf("id=\"updateDVBEPGModal\"", StringComparison.Ordinal);
        var vueScriptAt = text.IndexOf("<script src=\"vendor/vue/vue.min.js\">", StringComparison.Ordinal);
        Check.True(sdFormEnd > 0 && modalAt > sdFormEnd && sectionAt > modalAt && vueScriptAt > sectionAt,
            "EPG panel placed under Schedules Direct, outside Vue's #app mount and before its scripts");
        Check.Contains("<div class=\"container-fluid\" id=\"nextpvr-epg-container\">", text, "EPG panel keeps the page container width");
        Check.Contains($"<link id=\"nextpvr-epg-style\" rel=\"stylesheet\" href=\"artwork-portal/epg-nextpvr.css?v={PortalInfo.Version}\">",
            text, "versioned EPG panel stylesheet in head");
        Check.True(text.IndexOf("id=\"nextpvr-epg-style\"", StringComparison.Ordinal) < text.IndexOf("</head>", StringComparison.Ordinal),
            "EPG stylesheet in head (inline styles inside #app are stripped by Vue)");

        // Maquette fields and controls.
        foreach (var id in new[]
        {
            "apEpgForm", "apEpgEnabled", "apEpgTvtvFields", "apEpgPostal", "apEpgReception", "apEpgLineup",
            "apEpgLineupHint", "apEpgAutoTime", "apEpgSave", "apEpgDownload", "apEpgImport", "apEpgFile",
            "apEpgFileButton", "apEpgFileName",
            "apEpgNextpvrSource", "apEpgSchedule", "apEpgStatusList", "apEpgProgress", "apEpgProgressBar", "apEpgStatusMessage"
        })
            Check.Contains("id=\"" + id + "\"", text, "EPG panel field " + id);
        Check.Contains("id=\"apEpgFile\" type=\"file\" accept=\".json,application/json\" class=\"ap-epg-file-input\" tabindex=\"-1\" aria-hidden=\"true\"", text, "native file input stays functional but visually hidden");
        Check.Contains("id=\"apEpgFileButton\" role=\"button\"", text, "localized accessible file chooser button");
        foreach (var id in new[]
        {
            "apEpgGracenoteFields", "apEpgGracenoteDays", "apEpgGracenoteDetailDays",
            "apEpgShowSd", "apEpgGracenoteCountry", "apEpgGracenotePostal",
            "apEpgGracenoteUsername", "apEpgGracenotePassword", "apEpgChannelSelection",
            "apEpgChannelModeActive", "apEpgChannelModeAll", "apEpgChannelModeSelected",
            "apEpgLoadChannels", "apEpgSelectAllChannels", "apEpgClearChannels", "apEpgHideUnselected",
            "apEpgChannelFilter", "apEpgChannelList"
        })
            Check.Contains("id=\"" + id + "\"", text, "EPG panel Gracenote/channel field " + id);
        Check.Contains("id=\"nextpvr-sd-section\" class=\"nextpvr-sd-section\"", text, "Schedules Direct section wrapped for the show/hide toggle");
        Check.Contains("<option value=\"gracenote\"", text, "Gracenote source option");
        Check.Contains("class=\"ap-epg-enable-option\"", text, "enable option moved into source action area");
        Check.Contains("data-ap-en=\"Choose file\" data-ap-fr=\"Choisir un fichier\"", text, "file chooser localized in both languages");
        Check.Contains("\"epg.noFile\":\"Aucun fichier sélectionné\"", text, "French file name placeholder in bundle");
        Check.Contains("\"epg.noFile\":\"No file selected\"", text, "English file name placeholder in bundle");
        Check.Contains("id=\"apEpgAutoTime\" type=\"time\"", text, "daily schedule time field");
        Check.Contains(">Enregistrer</button>", text, "save label");
        Check.Contains(">Télécharger XMLTV</a>", text, "XMLTV download label");
        Check.Contains(">État du guide</h4>", text, "status card title");
        Check.Contains(">Mise à jour automatique du guide</div>", text, "daily update heading");
        Check.Contains(">TVTV.ca (automatique)</option>", text, "automatic TVTV source label");
        Check.Contains(">Activer le téléchargement de cette source</span>", text, "enable checkbox label");
        Check.Contains("data-ap-en=\"Save\" data-ap-fr=\"Enregistrer\"", text, "save label carries both languages");

        // Embedded i18n bundle and external script.
        Check.Contains("id=\"nextpvr-epg-i18n\" type=\"application/json\"", text, "i18n bundle embedded");
        Check.Contains("\"epg.autoUpdateTitle\":\"Mise à jour automatique du guide\"", text, "French bundle complete");
        Check.Contains("\"epg.autoUpdateTitle\":\"Automatic EPG Update\"", text, "English bundle complete");
        Check.Contains("\"epg.hideUnselected\":\"Masquer les non sélectionnées\"", text, "French hide-unselected label in bundle");
        Check.Contains("\"epg.hideUnselected\":\"Hide unselected\"", text, "English hide-unselected label in bundle");
        Check.Contains("\"epg.refreshConfirm\":\"Start a download using the saved settings?\"", text, "refresh confirmation key in English bundle");
        Check.Contains("\"epg.refreshConfirm\":\"Lancer une acquisition avec les paramètres enregistrés ?\"", text, "refresh confirmation key in French bundle");
        Check.Contains("\"epg.nextpvrSourceManual\":\"Source XMLTV non inscrite dans NextPVR.", text, "French manual source fallback in bundle");
        Check.Contains("\"epg.nextpvrSourceManual\":\"XMLTV source is not registered in NextPVR.", text, "English manual source fallback in bundle");
        Check.Contains("\"epg.nextpvrSourceAdded\":\"Source XMLTV ajoutée automatiquement à NextPVR", text, "French automatic source message in bundle");
        Check.Equal(1, CountOccurrences(text, "id=\"nextpvr-epg-script\""), "panel script injected once");
        Check.Contains($"src=\"artwork-portal/epg-nextpvr.js?v={PortalInfo.Version}\"", text, "versioned panel script");
        Check.False(text.Contains("nextpvr-epg-guide-script", StringComparison.Ordinal), "old guide script removed");

        var twice = NextPvrUi.TransformHtml(once, lang: "fr");
        Check.True(twice.AsSpan().SequenceEqual(once), "EPG panel injection is idempotent");

        var english = Encoding.UTF8.GetString(NextPvrUi.TransformHtml(html, lang: "en"));
        Check.Contains(">Save</button>", english, "panel localized in English");
        Check.Contains(">Guide status</h4>", english, "status card localized in English");
        Check.Contains(">TV guide (EPG)</span>", english, "portal button localized in English");

        var originalTheme = Encoding.UTF8.GetString(NextPvrUi.TransformHtml(html,
            themeEnabled: false, themeChoice: "original", lang: "fr"));
        Check.Contains("id=\"nextpvr-epg-section\" class=\"ap-epg-embed ap-epg-original\"", originalTheme,
            "EPG panel harmonizes with the original NextPVR theme");
        var originalTwice = NextPvrUi.TransformHtml(Encoding.UTF8.GetBytes(originalTheme),
            themeEnabled: false, themeChoice: "original", lang: "fr");
        Check.True(originalTwice.AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(originalTheme)),
            "EPG original theme toggle is idempotent");
        var otherPage = Encoding.UTF8.GetString(NextPvrUi.TransformHtml(Encoding.UTF8.GetBytes(
            "<!doctype html><html><head><title>Settings</title></head><body><div id=\"app\"></div></body></html>"), lang: "fr"));
        Check.False(otherPage.Contains("nextpvr-epg", StringComparison.Ordinal), "EPG panel only injected on the guide setup page");
        return Task.CompletedTask;
    }

    private sealed class MemoryBodyFeature : IHttpResponseBodyFeature
    {
        public MemoryStream Memory { get; } = new();
        private readonly PipeWriter _writer;
        public MemoryBodyFeature() => _writer = PipeWriter.Create(Memory, new StreamPipeWriterOptions(leaveOpen: true));
        public Stream Stream => Memory;
        public PipeWriter Writer => _writer;
        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task CompleteAsync() => Task.CompletedTask;
        public void DisableBuffering() { }
        public async Task SendFileAsync(string path, long offset, long? count, CancellationToken cancellationToken = default)
        {
            await using var fs = File.OpenRead(path);
            fs.Seek(offset, SeekOrigin.Begin);
            var remaining = count ?? (fs.Length - offset);
            var buf = new byte[4096];
            while (remaining > 0)
            {
                var read = await fs.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, remaining)), cancellationToken);
                if (read <= 0) break;
                await Memory.WriteAsync(buf.AsMemory(0, read), cancellationToken);
                remaining -= read;
            }
        }
    }
}
