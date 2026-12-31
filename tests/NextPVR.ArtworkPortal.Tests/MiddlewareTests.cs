using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace NextPVR.ArtworkPortal.Tests;

public static class MiddlewareTests
{
    public static void Register(List<(string Name, Func<Task> Fn)> tests)
    {
        tests.Add(("middleware.portal-path-filter", PortalPathFilter));
        tests.Add(("middleware.redirects-and-login-bridge", RedirectsAndLoginBridge));
        tests.Add(("middleware.static-assets", StaticAssets));
        tests.Add(("middleware.api-me-and-auth", ApiMeAndAuth));
        tests.Add(("middleware.api-csrf-origin", ApiCsrfOrigin));
        tests.Add(("middleware.api-methods-and-unknown", ApiMethodsAndUnknown));
        tests.Add(("middleware.api-reads", ApiReads));
        tests.Add(("middleware.api-writes-and-limits", ApiWritesAndLimits));
        tests.Add(("middleware.api-theme-switch", ApiThemeSwitch));
        tests.Add(("middleware.api-tmdb-browser-admin", ApiTmdbBrowserAdmin));
        tests.Add(("middleware.read-only", ReadOnlyMode));
        tests.Add(("middleware.diagnostics", DiagnosticsEndpoint));
        tests.Add(("middleware.backups-api", BackupsApi));
        tests.Add(("middleware.grid-api", GridApi));
        tests.Add(("middleware.language", Language));
    }

    // ---------- test doubles ----------

    private sealed class FakeSession : ISession
    {
        private readonly Dictionary<string, byte[]> _store = new(StringComparer.Ordinal);
        public string Id { get; set; } = "test-session";
        public bool IsAvailable => true;
        public IEnumerable<string> Keys => _store.Keys;
        public void Clear() => _store.Clear();
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Remove(string key) => _store.Remove(key);
        public void Set(string key, byte[] value) => _store[key] = value;
        public bool TryGetValue(string key, out byte[] value) => _store.TryGetValue(key, out value!);
    }

    private sealed class FakeSessionFeature : ISessionFeature
    {
        public ISession Session { get; set; } = null!;
    }

#pragma warning disable ASPDEPR008 // test double implements the deprecated IWebHostBuilder interface used by HostingStartup
    private sealed class FakeWebHostBuilder : IWebHostBuilder
    {
        public Action<IServiceCollection>? ConfigureServicesAction { get; private set; }
        public IWebHost Build() => throw new NotSupportedException();
        public IWebHostBuilder ConfigureAppConfiguration(Action<WebHostBuilderContext, IConfigurationBuilder> configureDelegate) => this;
        public IWebHostBuilder ConfigureServices(Action<WebHostBuilderContext, IServiceCollection> configureServices) => this;
        public IWebHostBuilder ConfigureServices(Action<IServiceCollection> configureServices)
        {
            ConfigureServicesAction = configureServices;
            return this;
        }
        public string? GetSetting(string key) => null;
        public IWebHostBuilder UseSetting(string key, string? value) => this;
    }
#pragma warning restore ASPDEPR008

    // ---------- helpers ----------

    private const string Show = "Mid Show_42424";

    private sealed class Fixture
    {
        public required PortalConfig Config { get; init; }
        public required PortalRuntime Runtime { get; init; }
        public required byte[] Large { get; init; }
    }

    private static Fixture Build(string subdir, Dictionary<string, string?>? overrides = null)
    {
        var config = TestConfig.Make(TestEnv.PathOf(subdir), overrides ?? new Dictionary<string, string?> { ["MAX_UPLOAD_MB"] = "1" });
        var large = TestImages.LargeJpg(80, 120);
        File.WriteAllBytes(Path.Combine(config.ShowsDir, Show + ".jpg"), large);
        File.WriteAllBytes(Path.Combine(config.ShowsDir, Show + ".fanart.jpg"), large);
        TestConfig.WriteCatalog(config, Show, TestConfig.MinimalCatalog(config, Show, "poster", "fanart"));
        var runtime = new PortalRuntime(config);
        return new Fixture { Config = config, Runtime = runtime, Large = large };
    }

    private static FakeSession AuthedSession()
    {
        var s = new FakeSession();
        s.Set("session_authkey", Encoding.UTF8.GetBytes("1"));
        return s;
    }

    private static DefaultHttpContext Ctx(
        string pathAndQuery,
        string method = "GET",
        FakeSession? session = null,
        byte[]? body = null,
        Action<DefaultHttpContext>? setup = null,
        bool withSessionFeature = true)
    {
        var ctx = new DefaultHttpContext();
        var q = pathAndQuery.IndexOf('?');
        var path = q < 0 ? pathAndQuery : pathAndQuery[..q];
        var qs = q < 0 ? "" : pathAndQuery[q..];
        ctx.Request.Method = method;
        ctx.Request.Path = path;
        ctx.Request.QueryString = new QueryString(qs);
        ctx.Request.Scheme = "http";
        ctx.Request.Host = new HostString("npvr.test:8866");
        ctx.Response.Body = new MemoryStream();
        if (withSessionFeature)
        {
            ctx.Features.Set<ISessionFeature>(new FakeSessionFeature { Session = session ?? new FakeSession() });
        }
        if (body != null)
        {
            ctx.Request.Body = new MemoryStream(body);
            ctx.Request.ContentLength = body.Length;
        }
        setup?.Invoke(ctx);
        return ctx;
    }

    private static void Csrf(DefaultHttpContext ctx, string? origin = null)
    {
        ctx.Request.Headers["X-Portal-Action"] = "1";
        if (origin != null) ctx.Request.Headers.Origin = origin;
    }

    private static byte[] BodyBytes(DefaultHttpContext ctx) => ((MemoryStream)ctx.Response.Body).ToArray();

    private static string BodyText(DefaultHttpContext ctx) => Encoding.UTF8.GetString(BodyBytes(ctx));

    private static JsonElement BodyJson(DefaultHttpContext ctx) => TestJson.Parse(BodyText(ctx));

    private static async Task<DefaultHttpContext> SendAsync(PortalRuntime runtime, DefaultHttpContext ctx)
    {
        await PortalMiddleware.HandleAsync(ctx, runtime);
        return ctx;
    }

    private static async Task<DefaultHttpContext> GetAsync(PortalRuntime runtime, string pathAndQuery, bool authed = true, string? lang = null)
    {
        var session = authed ? AuthedSession() : null;
        return await SendAsync(runtime, Ctx(pathAndQuery, session: session, setup: c =>
        {
            if (lang != null) c.Request.Headers["X-Portal-Lang"] = lang;
        }));
    }

    private static async Task<DefaultHttpContext> PostJsonAsync(PortalRuntime runtime, string pathAndQuery, string json, string? lang = "en", string? origin = null)
    {
        return await SendAsync(runtime, Ctx(pathAndQuery, method: "POST", session: AuthedSession(), body: Encoding.UTF8.GetBytes(json), setup: c =>
        {
            Csrf(c, origin);
            if (lang != null) c.Request.Headers["X-Portal-Lang"] = lang;
        }));
    }

    private static async Task<DefaultHttpContext> PostBytesAsync(PortalRuntime runtime, string pathAndQuery, byte[] body, string? lang = "en", string? origin = null)
    {
        return await SendAsync(runtime, Ctx(pathAndQuery, method: "POST", session: AuthedSession(), body: body, setup: c =>
        {
            Csrf(c, origin);
            if (lang != null) c.Request.Headers["X-Portal-Lang"] = lang;
        }));
    }

    private static void CheckJsonError(DefaultHttpContext ctx, int status, string message, string what, string? lang = null)
    {
        Check.Equal(status, ctx.Response.StatusCode, what + " status");
        Check.Equal("application/json; charset=utf-8", ctx.Response.ContentType, what + " content-type");
        Check.Equal("no-store", ctx.Response.Headers.CacheControl.ToString(), what + " cache-control");
        var json = BodyJson(ctx);
        Check.Equal(message, json.GetProperty("error").GetString(), what + " error message");
        Check.Equal(1, json.EnumerateObject().Count(), what + " error has only 'error'");
    }

    private const string ExpectedCsp =
        "default-src 'self'; img-src 'self' data: blob:; style-src 'self' 'unsafe-inline'; " +
        "script-src 'self'; connect-src 'self'; font-src 'self'; object-src 'none'; " +
        "base-uri 'none'; frame-ancestors 'none'; form-action 'self'";

    // ---------- tests ----------

    private static Task PortalPathFilter()
    {
        // Path gate.
        Check.True(PortalStartupFilter.IsPortalPath("/artwork-portal"), "/artwork-portal");
        Check.True(PortalStartupFilter.IsPortalPath("/artwork-portal/"), "/artwork-portal/");
        Check.True(PortalStartupFilter.IsPortalPath("/artwork-portal/index.html"), "index");
        Check.True(PortalStartupFilter.IsPortalPath("/artwork-portal/api/me"), "api");
        Check.False(PortalStartupFilter.IsPortalPath("/artwork-portalx"), "prefix only is not the portal");
        Check.False(PortalStartupFilter.IsPortalPath("/other/artwork-portal"), "other prefix");
        Check.False(PortalStartupFilter.IsPortalPath("/"), "root");
        Check.False(PortalStartupFilter.IsPortalPath(""), "empty");
        Check.False(PortalStartupFilter.IsPortalPath(null), "null");

        // Hosting startup registers the runtime + startup filter.
        var builder = new FakeWebHostBuilder();
        new PortalHostingStartup().Configure(builder);
        Check.True(builder.ConfigureServicesAction != null, "hosting startup calls ConfigureServices");
        var services = new ServiceCollection();
        builder.ConfigureServicesAction!(services);
        var runtimeDesc = services.FirstOrDefault(d => d.ServiceType == typeof(PortalRuntime));
        Check.True(runtimeDesc != null && runtimeDesc.Lifetime == ServiceLifetime.Singleton, "PortalRuntime registered as singleton");
        using (var provider = services.BuildServiceProvider())
        {
            var filters = provider.GetServices<IStartupFilter>().ToArray();
            Check.Equal(1, filters.Length, "one startup filter registered");
            Check.True(filters[0] is PortalStartupFilter, "PortalStartupFilter registered");
        }

        // The filter runs NextPVR's pipeline first (next(app)), then appends the portal middleware.
        var fixture = Build("filter");
        using var sp = new ServiceCollection().AddSingleton(fixture.Runtime).BuildServiceProvider();
        var app = new ApplicationBuilder(sp);
        Action<IApplicationBuilder> next = a =>
        {
            a.Use(async (c, n) =>
            {
                c.Response.Headers["X-Next-Ran"] = "1";
                if (c.Request.Path == "/index.html")
                {
                    c.Response.StatusCode = 299;
                    return;
                }
                await n();
            });
        };
        new PortalStartupFilter().Configure(next)(app);
        var pipeline = app.Build();

        // NextPVR-handled path: short-circuits before the portal middleware.
        var c1 = Ctx("/index.html");
        pipeline(c1).GetAwaiter().GetResult();
        Check.Equal(299, c1.Response.StatusCode, "NextPVR pipeline short-circuit");
        Check.Equal("1", c1.Response.Headers["X-Next-Ran"].ToString(), "NextPVR middleware ran");

        // Unmatched NextPVR path: falls through to the appended portal middleware.
        var c2 = Ctx("/artwork-portal/api/me", setup: c => c.RequestServices = sp);
        c2.RequestServices = sp;
        pipeline(c2).GetAwaiter().GetResult();
        Check.Equal(200, c2.Response.StatusCode, "portal middleware handled /api/me");
        Check.Equal("1", c2.Response.Headers["X-Next-Ran"].ToString(), "NextPVR ran before portal middleware");
        Check.Equal(false, BodyJson(c2).GetProperty("authed").GetBoolean(), "unauthenticated me");

        // Portal path with trailing redirect (no slash) is handled by the appended middleware too.
        var c3 = Ctx("/artwork-portal", setup: c => c.RequestServices = sp);
        pipeline(c3).GetAwaiter().GetResult();
        Check.Equal(302, c3.Response.StatusCode, "portal root redirects");
        Check.Equal("/artwork-portal/index.html", c3.Response.Headers.Location.ToString(), "portal root location");

        // Lookalike path is not served by the portal (NextPVR pipeline ends with 404).
        var c4 = Ctx("/artwork-portalx/api/me", setup: c => c.RequestServices = sp);
        pipeline(c4).GetAwaiter().GetResult();
        Check.Equal(404, c4.Response.StatusCode, "lookalike path not handled by portal");
        return Task.CompletedTask;
    }

    private static async Task RedirectsAndLoginBridge()
    {
        var f = Build("redirects");

        foreach (var path in new[] { "/artwork-portal", "/artwork-portal/" })
        {
            var ctx = await SendAsync(f.Runtime, Ctx(path));
            Check.Equal(302, ctx.Response.StatusCode, $"{path} status");
            Check.Equal("/artwork-portal/index.html", ctx.Response.Headers.Location.ToString(), $"{path} location");
            Check.Equal("no-store", ctx.Response.Headers.CacheControl.ToString(), $"{path} cache-control");
            Check.Equal(0, BodyBytes(ctx).Length, $"{path} no body");
        }

        // HEAD gets the same redirect headers.
        var head = await SendAsync(f.Runtime, Ctx("/artwork-portal", method: "HEAD"));
        Check.Equal(302, head.Response.StatusCode, "HEAD redirect status");
        Check.Equal("/artwork-portal/index.html", head.Response.Headers.Location.ToString(), "HEAD redirect location");

        // NextPVR's unauthenticated .html redirect points at relative "login.html?salt=...".
        // From /artwork-portal/index.html that resolves to /artwork-portal/login.html, so the
        // portal bounces it to NextPVR's real login page, keeping the query string.
        var login = await SendAsync(f.Runtime, Ctx("/artwork-portal/login.html?salt=abc-123&x=1"));
        Check.Equal(302, login.Response.StatusCode, "login bridge status");
        Check.Equal("../login.html?salt=abc-123&x=1", login.Response.Headers.Location.ToString(), "login bridge location");
        Check.Equal("no-store", login.Response.Headers.CacheControl.ToString(), "login bridge cache-control");
        Check.Equal(0, BodyBytes(login).Length, "login bridge no body");

        var loginNoQuery = await SendAsync(f.Runtime, Ctx("/artwork-portal/login.html"));
        Check.Equal(302, loginNoQuery.Response.StatusCode, "login bridge no-query status");
        Check.Equal("../login.html", loginNoQuery.Response.Headers.Location.ToString(), "login bridge no-query location");

        // The bridge does not require a session and works for HEAD too.
        var loginHead = await SendAsync(f.Runtime, Ctx("/artwork-portal/login.html?salt=z", method: "HEAD"));
        Check.Equal(302, loginHead.Response.StatusCode, "login bridge HEAD status");
        Check.Equal("../login.html?salt=z", loginHead.Response.Headers.Location.ToString(), "login bridge HEAD location");
    }

    private static async Task StaticAssets()
    {
        var f = Build("static");

        var index = await SendAsync(f.Runtime, Ctx("/artwork-portal/index.html"));
        Check.Equal(200, index.Response.StatusCode, "index status");
        Check.Equal("text/html; charset=utf-8", index.Response.ContentType, "index content-type");
        Check.Contains("no-store", index.Response.Headers.CacheControl.ToString(), "index cache-control");
        Check.Equal("no-store", index.Response.Headers["CDN-Cache-Control"].ToString(), "index CDN cache-control");
        Check.Equal("no-store", index.Response.Headers["Cloudflare-CDN-Cache-Control"].ToString(), "index Cloudflare cache-control");
        Check.Equal(ExpectedCsp, index.Response.Headers.ContentSecurityPolicy.ToString(), "index CSP");
        Check.Equal("nosniff", index.Response.Headers["X-Content-Type-Options"].ToString(), "index nosniff");
        Check.Equal("no-referrer", index.Response.Headers["Referrer-Policy"].ToString(), "index referrer-policy");
        Check.Equal("DENY", index.Response.Headers["X-Frame-Options"].ToString(), "index frame-options");
        var indexBytes = BodyBytes(index);
        Check.Equal(indexBytes.Length, (int)(index.Response.ContentLength ?? -1), "index content-length");
        var indexText = Encoding.UTF8.GetString(indexBytes);
        Check.Contains($"href=\"./style.css?v={PortalInfo.Version}\"", indexText, "versioned relative css");
        Check.Contains("src=\"./app.js?v=2.5.0-tvtv-auto\"", indexText, "versioned relative app.js");
        Check.Contains("data-i18n=\"session.required\"", indexText, "session notice");
        Check.Contains("href=\"./index.html?v=2.5.0\"", indexText, "reconnect link retriggers NextPVR login");
        Check.Contains("www.tvmaze.com", indexText, "TVmaze external link");
        Check.Contains("www.themoviedb.org", indexText, "TMDB external link");
        Check.Contains($"src=\"./i18n.js?v={PortalInfo.Version}\"", indexText, "versioned relative i18n.js");
        Check.Contains("src=\"./common.js?v=2.5.0\"", indexText, "versioned relative common.js");
        Check.Contains($"src=\"./detail.js?v={PortalInfo.Version}\"", indexText, "versioned relative detail.js");
        Check.Contains("id=\"readOnlyBadge\"", indexText, "read-only badge");
        Check.Contains("id=\"readOnlyNotice\"", indexText, "read-only notice");
        Check.Contains("id=\"btnBackups\"", indexText, "backups button");
        Check.False(indexText.Contains("id=\"btnEpg\"", StringComparison.Ordinal), "EPG button moved to NextPVR guide page");
        Check.Contains("id=\"btnDiagnostics\"", indexText, "diagnostics button");
        Check.Contains("id=\"backupsDialog\"", indexText, "backups dialog");
        Check.Contains("id=\"diagnosticsDialog\"", indexText, "diagnostics dialog");
        Check.Contains("id=\"epgNextpvrSource\"", indexText, "portal EPG dialog carries the NextPVR source status line");
        Check.False(indexText.Contains("id=\"loginForm\"", StringComparison.Ordinal), "no local password form");

        var assets = new (string Path, string ContentType)[]
        {
            ("/artwork-portal/style.css", "text/css; charset=utf-8"),
            ("/artwork-portal/theme-nextpvr.css", "text/css; charset=utf-8"),
            ("/artwork-portal/i18n.js", "application/javascript; charset=utf-8"),
            ("/artwork-portal/common.js", "application/javascript; charset=utf-8"),
            ("/artwork-portal/detail.js", "application/javascript; charset=utf-8"),
            ("/artwork-portal/app.js", "application/javascript; charset=utf-8"),
            ("/artwork-portal/epg.js", "application/javascript; charset=utf-8"),
            ("/artwork-portal/epg-nextpvr.js", "application/javascript; charset=utf-8"),
            ("/artwork-portal/epg-nextpvr.css", "text/css; charset=utf-8"),
            ("/artwork-portal/favicon.svg", "image/svg+xml"),
        };
        foreach (var (path, contentType) in assets)
        {
            var ctx = await SendAsync(f.Runtime, Ctx(path));
            Check.Equal(200, ctx.Response.StatusCode, path + " status");
            Check.Equal(contentType, ctx.Response.ContentType, path + " content-type");
            Check.Contains("no-store", ctx.Response.Headers.CacheControl.ToString(), path + " cache-control");
            Check.Equal("no-store", ctx.Response.Headers["Cloudflare-CDN-Cache-Control"].ToString(), path + " Cloudflare cache-control");
            Check.Equal("nosniff", ctx.Response.Headers["X-Content-Type-Options"].ToString(), path + " nosniff");
            Check.True(BodyBytes(ctx).Length > 0, path + " body non-empty");
            Check.Equal(0, ctx.Response.Headers.ContentSecurityPolicy.Count, path + " has no CSP header");
            if (path.EndsWith(".js", StringComparison.Ordinal))
            {
                var text = BodyText(ctx);
                Check.False(text.Contains("target=\"_blank\"", StringComparison.Ordinal), path + " has no new-window links");
                Check.False(text.Contains("'/api/", StringComparison.Ordinal) || text.Contains("`/api/", StringComparison.Ordinal), path + " has no absolute /api/ calls");
                Check.False(text.Contains("fetch('/api", StringComparison.Ordinal), path + " has no absolute fetch");
            }
        }

        // Both EPG clients register artwork-portal/tvtv.xml as an XMLTV source through NextPVR's
        // own service API, using the logged-in NextPVR session (no direct config.xml edits).
        var panelJs = BodyText(await SendAsync(f.Runtime, Ctx("/artwork-portal/epg-nextpvr.js")));
        var portalEpgJs = BodyText(await SendAsync(f.Runtime, Ctx("/artwork-portal/epg.js")));
        foreach (var (name, js) in new[] { ("embedded EPG panel", panelJs), ("portal EPG dialog", portalEpgJs) })
        {
            Check.Contains("../services/service?method=", js, name + " calls NextPVR services relatively");
            Check.Contains("setting.epg.sources", js, name + " reads NextPVR EPG sources");
            Check.Contains("setting.xmltv.addlineup", js, name + " adds the XMLTV lineup via NextPVR");
            Check.Contains("tvtvXmltvPath", js, name + " uses the server-reported tvtv.xml path");
            Check.Contains("tvtvXmltvAvailable", js, name + " waits for tvtv.xml to exist");
            Check.Contains("reloadEPGSources", js, name + " refreshes the NextPVR EPG Sources list");
            Check.Contains("epg.nextpvrSourceManual", js, name + " shows manual fallback instructions");
            Check.Contains("XMLTV\\s*\\[(.*)\\]", js, name + " recognizes the NextPVR XMLTV source label");
        }
        var portalI18n = BodyText(await SendAsync(f.Runtime, Ctx("/artwork-portal/i18n.js")));
        Check.Contains("'epg.nextpvrSourceManual': 'Source XMLTV non inscrite dans NextPVR.", portalI18n, "portal i18n French source fallback");
        Check.Contains("'epg.nextpvrSourceManual': 'XMLTV source is not registered in NextPVR.", portalI18n, "portal i18n English source fallback");

        // Embedded EPG panel stylesheet: two columns on desktop, single column fallback on narrow pages.
        var epgCss = BodyText(await SendAsync(f.Runtime, Ctx("/artwork-portal/epg-nextpvr.css")));
        Check.Contains("grid-template-columns: minmax(0, 1.45fr) minmax(290px, 1fr)", epgCss, "EPG panel two-column grid");
        Check.Contains(".ap-epg-status-card", epgCss, "EPG status card styles");
        Check.Contains(".ap-epg-progress.is-indeterminate .ap-epg-progress-bar", epgCss, "EPG panel indeterminate progress style");
        Check.Contains("@keyframes ap-epg-indeterminate", epgCss, "EPG panel indeterminate progress animation");
        Check.Contains("@media (prefers-reduced-motion: reduce)", epgCss, "EPG panel indeterminate motion fallback");
        Check.Contains("@media (max-width: 900px)", epgCss, "EPG panel responsive breakpoint");
        foreach (var (name, js) in new[] { ("embedded EPG panel", panelJs), ("portal EPG dialog", portalEpgJs) })
        {
            Check.Contains("is-indeterminate", js, name + " toggles indeterminate progress");
            Check.Contains("source === 'gracenote'", js, name + " uses indeterminate progress only for Gracenote");
        }

        // Theme stylesheet carries the Artwork Portal palette and stays self-contained.
        var themeCss = BodyText(await SendAsync(f.Runtime, Ctx("/artwork-portal/theme-nextpvr.css")));
        Check.Contains("--ap-accent: #f5a524", themeCss, "theme amber accent");
        Check.Contains("--ap-bg: #0a0f1a", themeCss, "theme navy background");
        Check.Contains(".card-login", themeCss, "theme styles NextPVR login");
        Check.Contains("body:has(.card-login) hr", themeCss, "theme hides NextPVR login separators");
        Check.Contains("#sidebar", themeCss, "theme styles NextPVR settings sidebar");
        Check.Contains(".guide-listing", themeCss, "theme styles NextPVR guide");
        Check.Contains(".guide-listing:not([class*=\"gc_\"])", themeCss, "theme keeps NextPVR genre colours on guide listings");
        Check.Contains(".guide-listing-airing-now:not([class*=\"gc_\"])", themeCss, "genre colour also wins on airing-now listings");
        Check.Contains(".bg-light:not([class*=\"gc_\"])", themeCss, "theme bg-light override does not clobber genre colours");
        var bgLightRule = themeCss.IndexOf(".bg-light:not([class*=\"gc_\"])", StringComparison.Ordinal);
        Check.False(themeCss.Contains("guide-listing-ready", StringComparison.Ordinal),
            "completed recording listings are not tinted green");
        foreach (var state in new[] { "scheduled", "recording", "failed", "conflict" })
        {
            var selector = $"div .guide-listing.guide-listing-{state}:not([class*=\"gc_\"])";
            Check.Contains(selector, themeCss, $"theme {state} guide state covers listings without a genre class");
            var stateRule = themeCss.IndexOf("div .guide-listing.guide-listing-" + state, StringComparison.Ordinal);
            Check.True(stateRule > bgLightRule && bgLightRule >= 0, $"theme {state} guide state follows and overrides bg-light");
        }
        var scheduledRuleAt = themeCss.IndexOf("div .guide-listing.guide-listing-scheduled,", StringComparison.Ordinal);
        Check.True(scheduledRuleAt >= 0, "theme scheduled guide rule present");
        var scheduledRule = themeCss.Substring(scheduledRuleAt, Math.Min(260, themeCss.Length - scheduledRuleAt));
        Check.Contains("color: #fff !important;", scheduledRule, "scheduled guide text stays white");
        Check.Contains(".channel-list-item:not([class*=\"gc_\"])", themeCss, "theme keeps NextPVR genre colours on channel cards");
        Check.Contains("#channelsGrid .channel-list-item", themeCss, "theme targets the channels grid cards");
        Check.Contains("#liveChannelsList .live-channel-list-item", themeCss, "theme targets the player live channel cards");
        Check.Contains("color: transparent !important;", themeCss, "stray quote text node stays invisible with the theme");
        Check.False(themeCss.Contains(".guide-listing {\n  background-color", StringComparison.Ordinal), "no unconditional guide-listing background");
        Check.False(themeCss.Contains(".guide-listing-airing-now {\n  background-color", StringComparison.Ordinal), "no unconditional airing-now background");
        Check.False(themeCss.Contains(".bg-light {\n  background-color", StringComparison.Ordinal), "no unconditional bg-light background");
        Check.False(themeCss.Contains("@import", StringComparison.OrdinalIgnoreCase), "theme has no imports");
        Check.False(themeCss.Contains("url(http", StringComparison.OrdinalIgnoreCase), "theme has no remote assets");
        Check.False(themeCss.Contains("artwork-portal/", StringComparison.OrdinalIgnoreCase), "theme does not target portal pages");

        // Settings -> Channels grid matches the Settings -> Devices list palette.
        var channelsStart = themeCss.IndexOf(".device-channels-table {", StringComparison.Ordinal);
        var channelsEnd = themeCss.IndexOf(".channelSelected {", channelsStart, StringComparison.Ordinal);
        Check.True(channelsStart >= 0 && channelsEnd > channelsStart, "channels grid CSS block present");
        var channelsCss = themeCss[channelsStart..channelsEnd];
        Check.Contains("border-collapse: separate !important;", channelsCss, "channels grid uses card rows");
        Check.Contains("border-spacing: 0 8px !important;", channelsCss, "channels grid rows are spaced like device cards");
        Check.Contains(".device-channels-table tbody tr td {", channelsCss, "channels cells themed");
        Check.Contains("background-color: var(--ap-panel) !important;", channelsCss, "channels rows use navy panel");
        Check.Contains("border-radius: var(--ap-radius-sm) 0 0 var(--ap-radius-sm);", channelsCss, "channels row left corners rounded");
        Check.Contains("border-radius: 0 var(--ap-radius-sm) var(--ap-radius-sm) 0;", channelsCss, "channels row right corners rounded");
        Check.Contains("color: var(--ap-accent-2) !important;", channelsCss, "channels names use amber primary");
        Check.Contains("color: var(--ap-muted) !important;", channelsCss, "channels details use muted text");
        Check.Contains("color: var(--ap-ok) !important;", channelsCss, "channels EPG source uses green success");
        Check.Contains(".device-channels-table.table-striped tbody tr:hover td", channelsCss, "channels hover themed");
        Check.Contains(".device-channels-table.table-striped tbody tr.channelSelected td", channelsCss, "selected channel row highlighted");
        Check.Contains("background-color: var(--ap-panel-2) !important;", channelsCss, "channels hover/selection uses alternate navy panel");
        Check.False(channelsCss.Contains("rgba(96, 165, 250", StringComparison.Ordinal), "channels grid selection no longer uses blue overlay");
        Check.False(channelsCss.Contains("rgba(245, 165, 36", StringComparison.Ordinal), "channels grid no longer uses amber overlay");
        foreach (var grey in new[] { "#6c757d", "#f8f9fa", "#e9ecef", "#dee2e6", "#ced4da", "#adb5bd", "#f2f2f2", "#d3d3d3" })
            Check.False(channelsCss.Contains(grey, StringComparison.OrdinalIgnoreCase), "channels grid no longer uses grey " + grey);

        // app.js uses relative API endpoints + NextPVR's own logout service + no local password login.
        var appJs = BodyText(await SendAsync(f.Runtime, Ctx("/artwork-portal/app.js")));
        Check.Contains("fetch('api/me'", appJs, "app.js relative api/me");
        Check.Contains("../service?method=session.logout", appJs, "app.js NextPVR logout");
        Check.Contains("showSession('session.required')", appJs, "app.js session notice");
        Check.Contains("nextPvrGuideUrl", appJs, "app.js maps the Open NextPVR button to the guide page");
        Check.Contains("guide.html", appJs, "Open NextPVR button opens guide.html instead of index.html");
        Check.False(appJs.Contains("api/login", StringComparison.Ordinal) || appJs.Contains("api/logout", StringComparison.Ordinal), "app.js has no local auth API");
        Check.Contains("P.api('api/backups')", appJs, "app.js lists backups");
        var epgJs = BodyText(await SendAsync(f.Runtime, Ctx("/artwork-portal/epg.js")));
        Check.False(epgJs.Contains("window.confirm", StringComparison.Ordinal), "portal guide refresh does not rely on window.confirm");
        var embedJs = BodyText(await SendAsync(f.Runtime, Ctx("/artwork-portal/epg-nextpvr.js")));
        Check.False(embedJs.Contains("window.confirm", StringComparison.Ordinal), "embedded guide refresh does not rely on window.confirm");
        Check.Contains("npvr_portal_lang", embedJs, "embedded guide follows the Artwork Portal language toggle");
        Check.Contains("api/backups/thumbnail?name=", appJs, "app.js embeds backup preview");
        Check.Contains("data-action=\"restore-backup\"", appJs, "restore action still present");
        Check.Contains("data-action=\"delete-backup\"", appJs, "delete action still present");
        Check.Contains("P.api('api/backups/restore'", appJs, "app.js restores backups");
        Check.Contains("P.api('api/backups/delete'", appJs, "app.js deletes backups");
        Check.Contains("data-action=\"delete-backup\"", appJs, "app.js renders a delete button per backup");
        Check.Contains("backups.deleteConfirm", appJs, "app.js confirms permanent backup deletion");
        Check.Contains("P.api('api/diagnostics')", appJs, "app.js loads diagnostics");
        Check.Contains("state.readOnly", appJs, "app.js honors read-only mode");
        Check.Contains("readOnlyBadge", appJs, "app.js toggles read-only badge");
        Check.Contains("readOnlyNotice", appJs, "app.js toggles read-only notice");
        Check.Contains("backups.confirm", appJs, "app.js confirms restore");
        Check.Contains("diagnostics.copy", appJs, "app.js copies diagnostics");
        var detailJs = BodyText(await SendAsync(f.Runtime, Ctx("/artwork-portal/detail.js")));
        Check.False(detailJs.Contains("heic", StringComparison.OrdinalIgnoreCase) || detailJs.Contains("heif", StringComparison.OrdinalIgnoreCase), "detail.js offers no HEIC/HEIF upload");
        Check.Contains("accept=\"image/jpeg,image/png,image/webp,image/gif\"", detailJs, "detail.js accepted formats");
        Check.Contains("value=\"grid\"", detailJs, "detail.js offers the TV guide source");
        Check.Contains("api/' + guideSource + '/suggestions?q='", detailJs, "detail.js queries the selected guide source");
        Check.Contains("value=\"tvtv\"", detailJs, "detail.js offers the TVTV.ca source");
        Check.Contains("value=\"gracenote\"", detailJs, "detail.js offers the Gracenote source");
        Check.Contains("'gracenote'", detailJs, "detail.js handles Gracenote source");
        Check.Contains("function tmsArtworkKind(url)", detailJs, "detail.js classifies TMS artwork by type and orientation");
        Check.Contains("if (type === 'p' || type === 'v') return 'poster';", detailJs, "detail.js accepts TMS poster and vertical-poster assets");
        Check.Contains("if (type === 'b') return variant === 'v' ? 'poster' : (variant === 'h' ? 'landscape' : 'background');", detailJs, "detail.js separates vertical key art posters from horizontal backgrounds");
        Check.Contains("if (kind === 'fanart' || kind === 'landscape') return cls === 'landscape';", detailJs, "detail.js excludes poster artwork from fanart/landscape");
        Check.True(detailJs.IndexOf("loadGuideGroups(title, kind),", StringComparison.Ordinal) < detailJs.IndexOf("loadNextPvrGroups(title, kind),", StringComparison.Ordinal), "auto artwork search prioritizes guide sources");
        Check.Contains("item.preview", detailJs, "detail.js uses the preview proxy");
        Check.Contains("readOnlyBlocked()", detailJs, "detail.js blocks mutations in read-only mode");
        Check.Contains("readOnly.notice", detailJs, "detail.js shows the read-only banner");
        var i18nJs = BodyText(await SendAsync(f.Runtime, Ctx("/artwork-portal/i18n.js")));
        Check.Contains("'readOnly.badge'", i18nJs, "i18n read-only badge key");
        Check.Contains("'Read-only'", i18nJs, "i18n English read-only label");
        Check.Contains("'detail.sourceGrid'", i18nJs, "i18n TV guide source key");
        Check.Contains("'detail.sourceTvtv'", i18nJs, "i18n TVTV.ca source key");
        Check.Contains("'detail.sourceGracenote'", i18nJs, "i18n Gracenote source key");
        Check.Contains("'detail.tvtvUnavailable'", i18nJs, "i18n TVTV.ca unavailable key");
        Check.Contains("'backups.restore'", i18nJs, "i18n restore key");
        Check.Contains("'backups.delete'", i18nJs, "i18n delete backup key");
        Check.Contains("'backups.deleteConfirm'", i18nJs, "i18n delete backup confirmation key");
        Check.Contains("'backups.deleted'", i18nJs, "i18n backup deleted key");
        Check.Contains("'diagnostics.copy'", i18nJs, "i18n diagnostics copy key");
        var styleCss = BodyText(await SendAsync(f.Runtime, Ctx("/artwork-portal/style.css")));
        Check.Contains(".badge-readonly", styleCss, "read-only badge styles");
        Check.Contains(".readonly-notice", styleCss, "read-only notice styles");
        Check.Contains(".backups-list", styleCss, "backups dialog styles");
        Check.Contains(".backup-thumb", styleCss, "backups thumbnail matches current layout");
        Check.Contains(".backup-actions", styleCss, "backup action buttons layout styles");
        Check.Contains(".diagnostics-json", styleCss, "diagnostics dialog styles");

        // HEAD on static assets: headers only.
        var head = await SendAsync(f.Runtime, Ctx("/artwork-portal/app.js", method: "HEAD"));
        Check.Equal(200, head.Response.StatusCode, "static HEAD status");
        Check.Equal("application/javascript; charset=utf-8", head.Response.ContentType, "static HEAD content-type");
        Check.True((head.Response.ContentLength ?? 0) > 0, "static HEAD content-length");
        Check.Equal(0, BodyBytes(head).Length, "static HEAD no body");

        // Methods other than GET/HEAD are rejected for static files.
        var post = await SendAsync(f.Runtime, Ctx("/artwork-portal/app.js", method: "POST", body: new byte[] { 1 }));
        Check.Equal(405, post.Response.StatusCode, "static POST status");
        Check.Equal("text/plain; charset=utf-8", post.Response.ContentType, "static POST content-type");
        Check.Equal("Method not allowed", BodyText(post), "static POST body");
        Check.Equal("nosniff", post.Response.Headers["X-Content-Type-Options"].ToString(), "static POST nosniff");

        // Unknown / nested / API-without-slash paths are plain 404s.
        foreach (var path in new[] { "/artwork-portal/unknown.js", "/artwork-portal/assets/app.js", "/artwork-portal/api", "/artwork-portal/index.html/", "/artwork-portal/.env" })
        {
            var ctx = await SendAsync(f.Runtime, Ctx(path));
            Check.Equal(404, ctx.Response.StatusCode, path + " status");
            Check.Equal("text/plain; charset=utf-8", ctx.Response.ContentType, path + " content-type");
            Check.Equal("Not found", BodyText(ctx), path + " body");
        }

        // Query strings do not affect asset lookup.
        var q = await SendAsync(f.Runtime, Ctx("/artwork-portal/favicon.svg?v=2"));
        Check.Equal(200, q.Response.StatusCode, "asset with query string");
    }

    private static async Task ApiMeAndAuth()
    {
        var f = Build("me");
        var rt = f.Runtime;

        // /api/me is public and only reports session state.
        var meAnon = await SendAsync(rt, Ctx("/artwork-portal/api/me"));
        Check.Equal(200, meAnon.Response.StatusCode, "me anon status");
        Check.Equal("application/json; charset=utf-8", meAnon.Response.ContentType, "me content-type");
        Check.Equal("no-store", meAnon.Response.Headers.CacheControl.ToString(), "me cache-control");
        Check.Equal("nosniff", meAnon.Response.Headers["X-Content-Type-Options"].ToString(), "me nosniff");
        Check.Equal("no-referrer", meAnon.Response.Headers["Referrer-Policy"].ToString(), "me referrer-policy");
        Check.Equal("DENY", meAnon.Response.Headers["X-Frame-Options"].ToString(), "me frame-options");
        Check.Equal((int)(meAnon.Response.ContentLength ?? -1), BodyBytes(meAnon).Length, "me content-length");
        var meA = BodyJson(meAnon);
        Check.Equal(false, meA.GetProperty("authed").GetBoolean(), "me anon authed");
        Check.Equal(true, meA.GetProperty("configured").GetBoolean(), "me configured");

        var meAuthed = await SendAsync(rt, Ctx("/artwork-portal/api/me", session: AuthedSession()));
        Check.Equal(true, BodyJson(meAuthed).GetProperty("authed").GetBoolean(), "me authed");

        // Empty session value is not a session.
        var emptySession = new FakeSession();
        emptySession.Set("session_authkey", Array.Empty<byte>());
        var meEmpty = await SendAsync(rt, Ctx("/artwork-portal/api/me", session: emptySession));
        Check.Equal(false, BodyJson(meEmpty).GetProperty("authed").GetBoolean(), "empty session value is not authed");

        // Missing session feature (no UseSession) never throws; treated as unauthenticated.
        var meNoSession = await SendAsync(rt, Ctx("/artwork-portal/api/me", withSessionFeature: false));
        Check.Equal(200, meNoSession.Response.StatusCode, "me without session feature status");
        Check.Equal(false, BodyJson(meNoSession).GetProperty("authed").GetBoolean(), "me without session feature authed");

        // Protected endpoints require the NextPVR session.
        var protectedGets = new[]
        {
            "/artwork-portal/api/status",
            "/artwork-portal/api/shows",
            "/artwork-portal/api/show?base=x",
            "/artwork-portal/api/art?base=x&kind=poster",
        };
        foreach (var path in protectedGets)
        {
            var ctx = await SendAsync(rt, Ctx(path));
            CheckJsonError(ctx, 401, "Authentification requise (session NextPVR)", "anon " + path);
        }

        var statusNoSession = await SendAsync(rt, Ctx("/artwork-portal/api/status", withSessionFeature: false));
        CheckJsonError(statusNoSession, 401, "Authentification requise (session NextPVR)", "anon no session feature");

        // Auth check happens before CSRF / body parsing on POST.
        var anonPost = await SendAsync(rt, Ctx("/artwork-portal/api/cache/clear", method: "POST", body: new byte[] { 1, 2 }));
        CheckJsonError(anonPost, 401, "Authentification requise (session NextPVR)", "anon POST");

        // Empty session value is not authenticated for protected endpoints either.
        var emptyProtected = await SendAsync(rt, Ctx("/artwork-portal/api/status", session: emptySession));
        CheckJsonError(emptyProtected, 401, "Authentification requise (session NextPVR)", "empty session value");

        // Language variants of the 401 message.
        var en = await SendAsync(rt, Ctx("/artwork-portal/api/status", setup: c => c.Request.Headers["X-Portal-Lang"] = "en"));
        CheckJsonError(en, 401, "Authentication required (NextPVR session)", "en 401");

        // Authenticated reads succeed.
        var authed = await GetAsync(rt, "/artwork-portal/api/status");
        Check.Equal(200, authed.Response.StatusCode, "authed status");
        Check.Equal("no-store", authed.Response.Headers.CacheControl.ToString(), "status no-store");
    }

    private static async Task ApiCsrfOrigin()
    {
        var f = Build("csrf");
        var rt = f.Runtime;

        // Missing protection header.
        var missing = await SendAsync(rt, Ctx("/artwork-portal/api/cache/clear", method: "POST", session: AuthedSession()));
        CheckJsonError(missing, 403, "Requête refusée (en-tête de protection manquant)", "missing CSRF (fr)");

        var missingEn = await SendAsync(rt, Ctx("/artwork-portal/api/cache/clear", method: "POST", session: AuthedSession(),
            setup: c => c.Request.Headers["X-Portal-Lang"] = "en"));
        CheckJsonError(missingEn, 403, "Request refused (missing protection header)", "missing CSRF (en)");

        foreach (var bad in new[] { "0", "true", "yes", "1 ", " 1" })
        {
            var ctx = await SendAsync(rt, Ctx("/artwork-portal/api/cache/clear", method: "POST", session: AuthedSession(),
                setup: c => c.Request.Headers["X-Portal-Action"] = bad));
            CheckJsonError(ctx, 403, "Requête refusée (en-tête de protection manquant)", $"CSRF header '{bad}'");
        }

        // Origin checks (only when the Origin header is present).
        var badOrigins = new[]
        {
            "http://evil.test",
            "http://npvr.test:8866.evil.test",
            "http://npvr.test",
            "https://npvr.test:9999",
            "null",
            "not a url",
            "http://user@npvr.test:8866",
            "http://npvr.test:8866, http://evil.test",
        };
        foreach (var origin in badOrigins)
        {
            var ctx = await SendAsync(rt, Ctx("/artwork-portal/api/cache/clear", method: "POST", session: AuthedSession(), setup: c =>
            {
                Csrf(c, origin);
                c.Request.Headers["X-Portal-Lang"] = "en";
            }));
            if (origin == "http://user@npvr.test:8866")
            {
                // Uri.Authority excludes userinfo, so this is the same authority as the Host header.
                Check.Equal(200, ctx.Response.StatusCode, "origin with userinfo has matching authority");
                continue;
            }
            CheckJsonError(ctx, 403, "Origin not allowed", "origin " + origin);
        }

        var badOriginFr = await SendAsync(rt, Ctx("/artwork-portal/api/cache/clear", method: "POST", session: AuthedSession(),
            setup: c => Csrf(c, "http://evil.test")));
        CheckJsonError(badOriginFr, 403, "Origine non autorisée", "bad origin (fr)");

        // Matching origin (authority comparison is case-insensitive).
        foreach (var origin in new[] { "http://npvr.test:8866", "https://NPVR.TEST:8866", "http://npvr.test:8866/", "http://user@npvr.test:8866" })
        {
            var ctx = await SendAsync(rt, Ctx("/artwork-portal/api/cache/clear", method: "POST", session: AuthedSession(),
                setup: c => Csrf(c, origin)));
            Check.Equal(200, ctx.Response.StatusCode, "origin accepted " + origin);
            Check.Equal(true, BodyJson(ctx).GetProperty("ok").GetBoolean(), "origin accepted ok " + origin);
        }

        // No Origin header at all (same-origin fetch in some browsers, curl, etc.) is fine with the CSRF header.
        var noOrigin = await SendAsync(rt, Ctx("/artwork-portal/api/cache/clear", method: "POST", session: AuthedSession(),
            setup: c => Csrf(c)));
        Check.Equal(200, noOrigin.Response.StatusCode, "no Origin accepted");

        // CSRF failures prevent the mutation from running (no artwork created).
        var png = TestImages.Png();
        var blocked = await SendAsync(rt, Ctx($"/artwork-portal/api/art?base={Uri.EscapeDataString(Show)}&kind=banner", method: "POST", session: AuthedSession(), body: png));
        CheckJsonError(blocked, 403, "Requête refusée (en-tête de protection manquant)", "upload without CSRF");
        Check.False(File.Exists(Path.Combine(f.Config.ShowsDir, Show + ".banner.jpg")), "upload blocked by CSRF created no file");
        Check.False(Directory.Exists(f.Config.BackupDir), "upload blocked by CSRF created no backup");

        // GET requests ignore Origin/CSRF.
        var get = await SendAsync(rt, Ctx("/artwork-portal/api/status", session: AuthedSession(),
            setup: c => c.Request.Headers.Origin = "http://evil.test"));
        Check.Equal(200, get.Response.StatusCode, "GET ignores Origin");
    }

    private static async Task ApiMethodsAndUnknown()
    {
        var f = Build("methods");
        var rt = f.Runtime;

        var unknown = await GetAsync(rt, "/artwork-portal/api/unknown?x=1", lang: "en");
        CheckJsonError(unknown, 404, "Unknown endpoint", "GET unknown (en)");

        var unknownFr = await GetAsync(rt, "/artwork-portal/api/unknown");
        CheckJsonError(unknownFr, 404, "Endpoint inconnu", "GET unknown (fr)");

        var unknownNested = await GetAsync(rt, "/artwork-portal/api/status/extra", lang: "en");
        CheckJsonError(unknownNested, 404, "Unknown endpoint", "GET nested");

        var unknownPost = await PostJsonAsync(rt, "/artwork-portal/api/unknown", "{}");
        CheckJsonError(unknownPost, 404, "Unknown endpoint", "POST unknown");

        var mePost = await PostJsonAsync(rt, "/artwork-portal/api/me", "{}");
        CheckJsonError(mePost, 404, "Unknown endpoint", "POST me");

        // Unsupported methods: 405 for authenticated callers, 401 for anonymous ones.
        foreach (var method in new[] { "PUT", "DELETE", "PATCH", "OPTIONS" })
        {
            var ctx = await SendAsync(rt, Ctx("/artwork-portal/api/status", method: method, session: AuthedSession(),
                setup: c => c.Request.Headers["X-Portal-Lang"] = "en"));
            CheckJsonError(ctx, 405, "Method not allowed", method + " authed (en)");
        }

        var methodFr = await SendAsync(rt, Ctx("/artwork-portal/api/status", method: "DELETE", session: AuthedSession()));
        CheckJsonError(methodFr, 405, "Méthode non autorisée", "DELETE authed (fr)");

        // Unsupported methods do not run the endpoint (cache survives PUT /api/cache/clear).
        Directory.CreateDirectory(Path.Combine(f.Config.CacheDir, "thumbs", "aa"));
        var keep = Path.Combine(f.Config.CacheDir, "thumbs", "aa", "keep.jpg");
        File.WriteAllBytes(keep, new byte[10]);
        var put = await SendAsync(rt, Ctx("/artwork-portal/api/cache/clear", method: "PUT", session: AuthedSession(), setup: c => Csrf(c)));
        CheckJsonError(put, 405, "Méthode non autorisée", "PUT cache clear");
        Check.True(File.Exists(keep), "PUT cache/clear did not clear the cache");

        var anonDelete = await SendAsync(rt, Ctx("/artwork-portal/api/status", method: "DELETE"));
        CheckJsonError(anonDelete, 401, "Authentification requise (session NextPVR)", "DELETE anon");

        // HEAD on JSON endpoints: status + headers, no body.
        var headStatus = await SendAsync(rt, Ctx("/artwork-portal/api/status", method: "HEAD", session: AuthedSession(),
            setup: c => c.Request.Headers["X-Portal-Lang"] = "en"));
        Check.Equal(200, headStatus.Response.StatusCode, "HEAD status");
        Check.Equal("application/json; charset=utf-8", headStatus.Response.ContentType, "HEAD status content-type");
        Check.True((headStatus.Response.ContentLength ?? 0) > 100, "HEAD status content-length");
        Check.Equal(0, BodyBytes(headStatus).Length, "HEAD status no body");

        var headUnknown = await SendAsync(rt, Ctx("/artwork-portal/api/unknown", method: "HEAD", session: AuthedSession(),
            setup: c => c.Request.Headers["X-Portal-Lang"] = "en"));
        Check.Equal(404, headUnknown.Response.StatusCode, "HEAD unknown status");
        Check.Equal("application/json; charset=utf-8", headUnknown.Response.ContentType, "HEAD unknown content-type");
        Check.True((headUnknown.Response.ContentLength ?? 0) > 0, "HEAD unknown content-length");
        Check.Equal(0, BodyBytes(headUnknown).Length, "HEAD unknown no body");

        var headAnon = await SendAsync(rt, Ctx("/artwork-portal/api/status", method: "HEAD"));
        Check.Equal(401, headAnon.Response.StatusCode, "HEAD anon status");
        Check.Equal(0, BodyBytes(headAnon).Length, "HEAD anon no body");
        Check.True((headAnon.Response.ContentLength ?? 0) > 0, "HEAD anon content-length");
    }

    private static async Task ApiReads()
    {
        var f = Build("reads");
        var rt = f.Runtime;
        var baseQ = Uri.EscapeDataString(Show);

        // Status.
        var status = await GetAsync(rt, "/artwork-portal/api/status?refresh=1", lang: "en");
        Check.Equal(200, status.Response.StatusCode, "status 200");
        Check.Equal("application/json; charset=utf-8", status.Response.ContentType, "status content-type");
        Check.Equal("no-store", status.Response.Headers.CacheControl.ToString(), "status cache-control");
        var sj = BodyJson(status);
        Check.Equal(PortalInfo.Version, sj.GetProperty("version").GetString(), "status version");
        Check.Equal("../index.html", sj.GetProperty("nextpvrUrl").GetString(), "status nextpvrUrl");
        Check.Equal(Path.Combine(f.Config.UserDataDir, "media", "shows"), sj.GetProperty("showsDir").GetString(), "status showsDir");
        Check.Equal(Path.Combine(f.Config.UserDataDir, "thumbs"), sj.GetProperty("thumbsDir").GetString(), "status thumbsDir");
        Check.Equal("/config/media/shows", sj.GetProperty("containerShows").GetString(), "status containerShows");
        Check.Equal(1024L * 1024, sj.GetProperty("maxUploadBytes").GetInt64(), "status maxUploadBytes");
        Check.Equal(2048L, sj.GetProperty("tinyBytes").GetInt64(), "status tinyBytes");
        Check.Equal(0, sj.GetProperty("backups").GetProperty("count").GetInt32(), "status backups.count");
        Check.Equal(0L, sj.GetProperty("backups").GetProperty("bytes").GetInt64(), "status backups.bytes");
        Check.Equal(JsonValueKind.Null, sj.GetProperty("error").ValueKind, "status error null");
        Check.True(sj.GetProperty("scannedAt").GetInt64() > 0, "status scannedAt");
        var stats = sj.GetProperty("stats");
        Check.Equal(1, stats.GetProperty("shows").GetInt32(), "stats.shows");
        Check.Equal(2, stats.GetProperty("images").GetInt32(), "stats.images");
        Check.Equal(1, stats.GetProperty("incomplete").GetInt32(), "stats.incomplete");
        Check.Equal(0, stats.GetProperty("missingPoster").GetInt32(), "stats.missingPoster");
        Check.Equal(0, stats.GetProperty("missingFanart").GetInt32(), "stats.missingFanart");
        Check.Equal(1, stats.GetProperty("missingLandscape").GetInt32(), "stats.missingLandscape");
        Check.Equal(1, stats.GetProperty("missingBanner").GetInt32(), "stats.missingBanner");
        Check.Equal(0, stats.GetProperty("suspectShows").GetInt32(), "stats.suspectShows");
        Check.Equal(0, stats.GetProperty("noCatalog").GetInt32(), "stats.noCatalog");
        Check.Equal(2L * f.Large.Length, stats.GetProperty("totalBytes").GetInt64(), "stats.totalBytes");

        // Scan cache: an external change is only picked up with refresh=1.
        File.WriteAllBytes(Path.Combine(f.Config.ShowsDir, "Later_99999.jpg"), f.Large);
        var cached = await GetAsync(rt, "/artwork-portal/api/status", lang: "en");
        Check.Equal(1, BodyJson(cached).GetProperty("stats").GetProperty("shows").GetInt32(), "status cached scan");
        var refreshed = await GetAsync(rt, "/artwork-portal/api/status?refresh=1", lang: "en");
        Check.Equal(2, BodyJson(refreshed).GetProperty("stats").GetProperty("shows").GetInt32(), "status refreshed scan");

        // Shows list: filters, search, sort, pagination.
        var shows = await GetAsync(rt, "/artwork-portal/api/shows?q=mid&filter=incomplete&sort=title&perPage=12&page=1", lang: "en");
        Check.Equal(200, shows.Response.StatusCode, "shows 200");
        var lj = BodyJson(shows);
        Check.Equal(1, lj.GetProperty("total").GetInt32(), "shows total");
        Check.Equal(1, lj.GetProperty("page").GetInt32(), "shows page");
        Check.Equal(1, lj.GetProperty("pages").GetInt32(), "shows pages");
        Check.Equal(12, lj.GetProperty("perPage").GetInt32(), "shows perPage");
        Check.Equal("incomplete", lj.GetProperty("filter").GetString(), "shows filter");
        Check.Equal("title", lj.GetProperty("sort").GetString(), "shows sort");
        Check.Equal("mid", lj.GetProperty("q").GetString(), "shows q");
        Check.Equal(2, lj.GetProperty("stats").GetProperty("shows").GetInt32(), "shows stats");
        var item = lj.GetProperty("items")[0];
        Check.Equal(Show, item.GetProperty("base").GetString(), "item base");
        Check.Equal("Mid Show", item.GetProperty("title").GetString(), "item title");
        Check.Equal(true, item.GetProperty("hasCatalog").GetBoolean(), "item hasCatalog");
        Check.Equal(true, item.GetProperty("incomplete").GetBoolean(), "item incomplete");
        Check.Equal("landscape", item.GetProperty("missing")[0].GetString(), "item missing[0]");
        Check.Equal("banner", item.GetProperty("missing")[1].GetString(), "item missing[1]");
        Check.Equal(0, item.GetProperty("missing").GetArrayLength() - 2, "item missing length");
        Check.Equal(0, item.GetProperty("suspect").GetArrayLength(), "item suspect empty");
        var poster = item.GetProperty("arts").GetProperty("poster");
        Check.Equal(f.Large.Length, poster.GetProperty("size").GetInt64(), "item poster size");
        Check.Equal(false, poster.GetProperty("suspect").GetBoolean(), "item poster suspect");
        Check.False(poster.TryGetProperty("width", out _), "list items omit width (detail endpoint carries dimensions)");
        Check.Equal(false, item.GetProperty("arts").TryGetProperty("landscape", out _), "item omits missing art");

        var all = await GetAsync(rt, "/artwork-portal/api/shows", lang: "en");
        Check.Equal(2, BodyJson(all).GetProperty("total").GetInt32(), "all shows total");
        Check.Equal("all", BodyJson(all).GetProperty("filter").GetString(), "default filter");
        Check.Equal("title", BodyJson(all).GetProperty("sort").GetString(), "default sort");
        Check.Equal(48, BodyJson(all).GetProperty("perPage").GetInt32(), "default perPage");

        var badFilter = await GetAsync(rt, "/artwork-portal/api/shows?filter=bogus", lang: "en");
        CheckJsonError(badFilter, 400, "Unknown filter", "bad filter");
        var badSort = await GetAsync(rt, "/artwork-portal/api/shows?sort=bogus", lang: "en");
        CheckJsonError(badSort, 400, "Unknown sort", "bad sort");
        var badFilterFr = await GetAsync(rt, "/artwork-portal/api/shows?filter=bogus");
        CheckJsonError(badFilterFr, 400, "Filtre inconnu", "bad filter fr");

        // Show detail.
        var show = await GetAsync(rt, $"/artwork-portal/api/show?base={baseQ}", lang: "en");
        Check.Equal(200, show.Response.StatusCode, "show 200");
        var detail = BodyJson(show).GetProperty("show");
        Check.Equal(Show, detail.GetProperty("base").GetString(), "detail base");
        Check.Equal("Mid Show", detail.GetProperty("title").GetString(), "detail title");
        Check.Equal(true, detail.GetProperty("catalog").GetProperty("exists").GetBoolean(), "detail catalog exists");
        Check.Equal(true, detail.GetProperty("catalog").GetProperty("valid").GetBoolean(), "detail catalog valid");
        Check.Equal("1.2", detail.GetProperty("catalog").GetProperty("info").GetProperty("version").GetString(), "detail catalog version");
        Check.Equal(80, detail.GetProperty("arts").GetProperty("poster").GetProperty("width").GetInt32(), "detail poster width");
        Check.Equal(false, detail.GetProperty("arts").GetProperty("landscape").GetProperty("exists").GetBoolean(), "detail landscape missing");
        Check.Equal(1024L * 1024, detail.GetProperty("limits").GetProperty("maxUploadBytes").GetInt64(), "detail maxUploadBytes");
        Check.Equal(2048L, detail.GetProperty("limits").GetProperty("tinyBytes").GetInt64(), "detail tinyBytes");

        var showMissing = await GetAsync(rt, "/artwork-portal/api/show?base=Ghost", lang: "en");
        CheckJsonError(showMissing, 404, "Show not found", "show not found");
        var showNoBase = await GetAsync(rt, "/artwork-portal/api/show", lang: "en");
        CheckJsonError(showNoBase, 404, "Show not found", "show without base");

        // Artwork serving.
        var art = await GetAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=poster", lang: "en");
        Check.Equal(200, art.Response.StatusCode, "art 200");
        Check.Equal("image/jpeg", art.Response.ContentType, "art content-type");
        Check.Equal("private, no-cache", art.Response.Headers.CacheControl.ToString(), "art cache-control");
        Check.Equal("nosniff", art.Response.Headers["X-Content-Type-Options"].ToString(), "art nosniff");
        var etag = art.Response.Headers.ETag.ToString();
        Check.True(etag.StartsWith('"') && etag.EndsWith('"') && etag.Length >= 10, "art etag quoted");
        Check.True(BodyBytes(art).SequenceEqual(f.Large), "art body equals the file");
        Check.Equal(f.Large.Length, (int)(art.Response.ContentLength ?? -1), "art content-length");

        var notModified = await GetAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=poster", lang: "en");
        var condCtx = Ctx($"/artwork-portal/api/art?base={baseQ}&kind=poster", session: AuthedSession(), setup: c => c.Request.Headers.IfNoneMatch = etag);
        await SendAsync(rt, condCtx);
        Check.Equal(304, condCtx.Response.StatusCode, "art 304");
        Check.Equal(0, BodyBytes(condCtx).Length, "art 304 no body");
        Check.Equal("image/jpeg", condCtx.Response.ContentType, "art 304 content-type");
        Check.Equal(etag, condCtx.Response.Headers.ETag.ToString(), "art 304 etag");
        Check.Equal(200, notModified.Response.StatusCode, "art without If-None-Match");

        var versioned = await GetAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=poster&v=12345", lang: "en");
        Check.Equal(200, versioned.Response.StatusCode, "art versioned 200");
        Check.Equal("private, max-age=31536000, immutable", versioned.Response.Headers.CacheControl.ToString(), "art versioned cache-control");
        Check.True(BodyBytes(versioned).SequenceEqual(f.Large), "art versioned body");

        var emptyV = await GetAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=poster&v=", lang: "en");
        Check.Equal("private, no-cache", emptyV.Response.Headers.CacheControl.ToString(), "empty v is not versioned");

        var artHead = await SendAsync(rt, Ctx($"/artwork-portal/api/art?base={baseQ}&kind=poster", method: "HEAD", session: AuthedSession()));
        Check.Equal(200, artHead.Response.StatusCode, "art HEAD 200");
        Check.Equal(f.Large.Length, (int)(artHead.Response.ContentLength ?? -1), "art HEAD content-length");
        Check.Equal(0, BodyBytes(artHead).Length, "art HEAD no body");
        Check.Equal("image/jpeg", artHead.Response.ContentType, "art HEAD content-type");

        // Thumbnail generated into the module cache, not NextPVR's thumbs folder.
        var thumb = await GetAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=poster&thumb=1", lang: "en");
        Check.Equal(200, thumb.Response.StatusCode, "thumb 200");
        Check.Equal("image/jpeg", thumb.Response.ContentType, "thumb content-type");
        var thumbBytes = BodyBytes(thumb);
        Check.True(thumbBytes.Length > 100, "thumb body");
        Check.True(ImageTools.DetectImage(thumbBytes) is { Jpeg: true }, "thumb is jpeg");
        Check.True(thumbBytes.Length != etag.Length && thumb.Response.Headers.ETag.ToString() != etag, "thumb etag differs from full etag");
        var tmpThumb = TestEnv.PathOf("thumb-check.jpg");
        File.WriteAllBytes(tmpThumb, thumbBytes);
        var thumbDims = ImageTools.ImageInfo(tmpThumb);
        Check.True(thumbDims != null && thumbDims.Width == 80 && thumbDims.Height == 120, "thumb dims under 480 px cap are preserved");
        var cachedThumbs = Directory.GetFiles(Path.Combine(f.Config.CacheDir, "thumbs"), "*.jpg", SearchOption.AllDirectories);
        Check.Equal(1, cachedThumbs.Length, "thumb cached in module cache");
        Check.Equal(0, Directory.GetFiles(f.Config.ThumbsDir, "*", SearchOption.AllDirectories).Length, "NextPVR thumbs dir untouched");

        var thumb2 = await GetAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=poster&thumb=1", lang: "en");
        Check.Equal(thumb.Response.Headers.ETag.ToString(), thumb2.Response.Headers.ETag.ToString(), "thumb etag stable");
        Check.True(BodyBytes(thumb2).SequenceEqual(thumbBytes), "thumb bytes stable");

        // Art errors.
        var badKind = await GetAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=bogus", lang: "en");
        CheckJsonError(badKind, 400, "Invalid artwork type", "art invalid kind");
        var badKindFr = await GetAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=bogus");
        CheckJsonError(badKindFr, 400, "Type d’artwork invalide", "art invalid kind fr");
        var missingArt = await GetAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=landscape", lang: "en");
        CheckJsonError(missingArt, 404, "Image not found", "art missing");
        var missingBase = await GetAsync(rt, "/artwork-portal/api/art?base=Ghost&kind=poster", lang: "en");
        CheckJsonError(missingBase, 404, "Image not found", "art unknown base");

        // Cache clearing through the API.
        var clear = await SendAsync(rt, Ctx("/artwork-portal/api/cache/clear", method: "POST", session: AuthedSession(), setup: c =>
        {
            Csrf(c);
            c.Request.Headers["X-Portal-Lang"] = "en";
        }));
        Check.Equal(200, clear.Response.StatusCode, "cache clear 200");
        var cj = BodyJson(clear);
        Check.Equal(true, cj.GetProperty("ok").GetBoolean(), "cache clear ok");
        Check.Equal(1, cj.GetProperty("removedFiles").GetInt32(), "cache clear removedFiles");
        Check.Equal("library.cacheCleared", cj.GetProperty("messageKey").GetString(), "cache clear messageKey");
        Check.Equal("Cache cleared (1 file deleted)", cj.GetProperty("message").GetString(), "cache clear message");
        Check.Equal(0, Directory.GetFiles(Path.Combine(f.Config.CacheDir, "thumbs"), "*", SearchOption.AllDirectories).Length, "cache cleared");

        var clearAgain = await SendAsync(rt, Ctx("/artwork-portal/api/cache/clear", method: "POST", session: AuthedSession(), setup: c => Csrf(c)));
        var cj2 = BodyJson(clearAgain);
        Check.Equal("library.cacheEmpty", cj2.GetProperty("messageKey").GetString(), "second cache clear messageKey");
        Check.Equal("Cache déjà vide (0 fichier)", cj2.GetProperty("message").GetString(), "second cache clear message (fr default)");
        Check.Equal(0, cj2.GetProperty("removedFiles").GetInt32(), "second cache clear removedFiles");
    }

    private static async Task ApiWritesAndLimits()
    {
        var f = Build("writes");
        var rt = f.Runtime;
        var baseQ = Uri.EscapeDataString(Show);

        // 1. Upload PNG as a missing banner: converted to JPEG, catalog repaired, backup created.
        var png = TestImages.Png(60, 40);
        var added = await PostBytesAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=banner", png);
        Check.Equal(200, added.Response.StatusCode, "upload add status");
        Check.Equal("application/json; charset=utf-8", added.Response.ContentType, "upload add content-type");
        Check.Equal("no-store", added.Response.Headers.CacheControl.ToString(), "upload add cache-control");
        var aj = BodyJson(added);
        Check.Equal(true, aj.GetProperty("ok").GetBoolean(), "upload add ok");
        Check.Equal("mut.msgAdded", aj.GetProperty("messageKey").GetString(), "upload add messageKey");
        Check.Equal("Image added", aj.GetProperty("message").GetString(), "upload add message");
        Check.Equal(true, aj.GetProperty("catalogUpdated").GetBoolean(), "upload add catalogUpdated");
        Check.Equal(JsonValueKind.Null, aj.GetProperty("warning").ValueKind, "upload add warning null");
        var backupName = aj.GetProperty("backup").GetString();
        Check.True(!string.IsNullOrEmpty(backupName), "upload add backup name");
        var backupDir = Path.Combine(f.Config.BackupDir, backupName!);
        Check.True(Directory.Exists(backupDir), "upload add backup dir exists");
        Check.True(File.Exists(Path.Combine(backupDir, Show + "-catalog.xml")), "upload add old catalog backed up");
        var manifest = TestJson.Parse(File.ReadAllText(Path.Combine(backupDir, "manifest.json")));
        Check.Equal("upload", manifest.GetProperty("action").GetString(), "upload manifest action");
        Check.Equal("upload", manifest.GetProperty("source").GetString(), "upload manifest source");
        Check.Equal(Show, manifest.GetProperty("base").GetString(), "upload manifest base");
        Check.Equal("banner", manifest.GetProperty("kind").GetString(), "upload manifest kind");

        var bannerFile = Path.Combine(f.Config.ShowsDir, Show + ".banner.jpg");
        Check.True(File.Exists(bannerFile), "banner file created");
        var bannerBytes = File.ReadAllBytes(bannerFile);
        Check.True(ImageTools.DetectImage(bannerBytes) is { Jpeg: true }, "banner converted to jpeg");
        Check.True(!bannerBytes.SequenceEqual(png), "banner bytes differ from uploaded png");
        Check.Equal(60, ImageTools.ImageInfo(bannerFile)!.Width, "banner width");
        Check.Equal(40, ImageTools.ImageInfo(bannerFile)!.Height, "banner height");
        var catalogAfter = XmlCatalog.ParseCatalog(File.ReadAllText(Path.Combine(f.Config.ShowsDir, Show + "-catalog.xml")));
        Check.True(catalogAfter.Valid, "catalog valid after upload");
        Check.Equal("/config/media/shows/" + Show + ".banner.jpg", catalogAfter.Info!.Banner, "catalog banner set");
        var respShow = aj.GetProperty("show");
        Check.Equal(Show, respShow.GetProperty("base").GetString(), "upload result show base");
        Check.Equal(true, respShow.GetProperty("arts").GetProperty("banner").GetProperty("exists").GetBoolean(), "upload result show banner exists");
        Check.Equal(60, respShow.GetProperty("arts").GetProperty("banner").GetProperty("width").GetInt32(), "upload result show banner width");
        Check.Equal(2, Directory.GetFiles(f.Config.ShowsDir, ".portal-upload-*").Length == 0 ? 2 : 0, "no upload temp files");

        // 2. Replace the poster with a JPEG: catalog unchanged, old poster backed up, bytes kept exact.
        var newPoster = TestImages.Jpg(100, 150, seed: 77);
        var replaced = await PostBytesAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=poster", newPoster);
        Check.Equal(200, replaced.Response.StatusCode, "upload replace status");
        var rj = BodyJson(replaced);
        Check.Equal("mut.msgReplaced", rj.GetProperty("messageKey").GetString(), "upload replace messageKey");
        Check.Equal("Image replaced", rj.GetProperty("message").GetString(), "upload replace message");
        Check.Equal(false, rj.GetProperty("catalogUpdated").GetBoolean(), "upload replace catalogUpdated false");
        Check.Equal(JsonValueKind.Null, rj.GetProperty("warning").ValueKind, "upload replace warning null");
        var replaceBackupName = rj.GetProperty("backup").GetString();
        Check.True(!string.IsNullOrEmpty(replaceBackupName) && replaceBackupName != backupName, "upload replace backup name");
        var replaceBackup = Path.Combine(f.Config.BackupDir, replaceBackupName!);
        Check.True(File.ReadAllBytes(Path.Combine(replaceBackup, Show + ".jpg")).SequenceEqual(f.Large), "old poster backed up");
        Check.Equal(Show + ".jpg", string.Join(",", TestJson.Parse(File.ReadAllText(Path.Combine(replaceBackup, "manifest.json"))).GetProperty("files").EnumerateArray().Select(e => e.GetString())), "replace manifest files");
        Check.True(File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, Show + ".jpg")).SequenceEqual(newPoster), "poster replaced with exact jpeg bytes");
        Check.Equal(100, rj.GetProperty("show").GetProperty("arts").GetProperty("poster").GetProperty("width").GetInt32(), "upload replace result width");
        Check.Equal(150, rj.GetProperty("show").GetProperty("arts").GetProperty("poster").GetProperty("height").GetInt32(), "upload replace result height");

        // 3. French server message for the same replace path (fanart with a smaller JPEG).
        var smallJpg = TestImages.Jpg(50, 70, seed: 78);
        var fr = await PostBytesAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=fanart", smallJpg, lang: "fr");
        var frj = BodyJson(fr);
        Check.Equal("mut.msgReplaced", frj.GetProperty("messageKey").GetString(), "upload fr messageKey");
        Check.Equal("Image remplacée", frj.GetProperty("message").GetString(), "upload fr message");

        // 4. Upload to a show without catalog: no catalog update, no backup, warning null.
        File.WriteAllBytes(Path.Combine(f.Config.ShowsDir, "Plain_55555.jpg"), f.Large);
        var plain = await PostBytesAsync(rt, $"/artwork-portal/api/art?base=Plain_55555&kind=banner", png);
        Check.Equal(200, plain.Response.StatusCode, "upload no-catalog status");
        var pj = BodyJson(plain);
        Check.Equal(true, pj.GetProperty("ok").GetBoolean(), "upload no-catalog ok");
        Check.Equal("mut.msgAdded", pj.GetProperty("messageKey").GetString(), "upload no-catalog messageKey");
        Check.Equal(false, pj.GetProperty("catalogUpdated").GetBoolean(), "upload no-catalog catalogUpdated false");
        Check.Equal(JsonValueKind.Null, pj.GetProperty("backup").ValueKind, "upload no-catalog backup null");
        Check.Equal(JsonValueKind.Null, pj.GetProperty("warning").ValueKind, "upload no-catalog warning null");
        Check.True(File.Exists(Path.Combine(f.Config.ShowsDir, "Plain_55555.banner.jpg")), "upload no-catalog banner created");
        Check.False(File.Exists(Path.Combine(f.Config.ShowsDir, "Plain_55555-catalog.xml")), "upload no-catalog did not invent a catalog");

        // 5. Upload validation errors.
        var badKind = await PostBytesAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=bogus", png);
        CheckJsonError(badKind, 400, "Invalid artwork type", "upload invalid kind");
        var badKindFr = await PostBytesAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=bogus", png, lang: "fr");
        CheckJsonError(badKindFr, 400, "Type d’artwork invalide", "upload invalid kind fr");
        var ghost = await PostBytesAsync(rt, $"/artwork-portal/api/art?base=Ghost&kind=banner", png);
        CheckJsonError(ghost, 404, "Show not found", "upload unknown show");
        var empty = await PostBytesAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=banner", Array.Empty<byte>());
        CheckJsonError(empty, 400, "Empty or invalid file", "upload empty body");
        var tinyGarbage = await PostBytesAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=banner", new byte[99]);
        CheckJsonError(tinyGarbage, 400, "Empty or invalid file", "upload <100 bytes");
        var garbage = await PostBytesAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=banner", new byte[200]);
        CheckJsonError(garbage, 415, "Unrecognized format. Use JPEG, PNG, WebP or GIF.", "upload unrecognized");
        var garbageFr = await PostBytesAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=banner", new byte[200], lang: "fr");
        CheckJsonError(garbageFr, 415, "Format non reconnu. Utilisez JPEG, PNG, WebP ou GIF.", "upload unrecognized fr");
        var fakeJpeg = new byte[300];
        fakeJpeg[0] = 0xFF; fakeJpeg[1] = 0xD8; fakeJpeg[2] = 0xFF;
        var corrupt = await PostBytesAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=banner", fakeJpeg);
        CheckJsonError(corrupt, 415, "Unreadable or corrupted JPEG image", "upload corrupt jpeg");
        var oneMb = 1024 * 1024;

        // Declared Content-Length over the upload limit → 413 before reading.
        var declaredCtx = Ctx($"/artwork-portal/api/art?base={baseQ}&kind=banner", method: "POST", session: AuthedSession(), body: png, setup: c =>
        {
            Csrf(c);
            c.Request.Headers["X-Portal-Lang"] = "en";
            c.Request.ContentLength = oneMb + 1;
        });
        await SendAsync(rt, declaredCtx);
        CheckJsonError(declaredCtx, 413, "File too large (max 1 MB)", "upload declared too large");
        Check.Equal("close", declaredCtx.Response.Headers.Connection.ToString(), "413 closes connection");

        // Undeclared (streamed) body over the upload limit → 413.
        var streamedCtx = Ctx($"/artwork-portal/api/art?base={baseQ}&kind=banner", method: "POST", session: AuthedSession(), body: new byte[oneMb + 1], setup: c =>
        {
            Csrf(c);
            c.Request.Headers["X-Portal-Lang"] = "en";
            c.Request.ContentLength = null;
        });
        await SendAsync(rt, streamedCtx);
        CheckJsonError(streamedCtx, 413, "File too large (max 1 MB)", "upload streamed too large");
        Check.Equal("close", streamedCtx.Response.Headers.Connection.ToString(), "413 streamed closes connection");

        var declaredFr = Ctx($"/artwork-portal/api/art?base={baseQ}&kind=banner", method: "POST", session: AuthedSession(), body: png, setup: c =>
        {
            Csrf(c);
            c.Request.ContentLength = oneMb + 1;
        });
        await SendAsync(rt, declaredFr);
        CheckJsonError(declaredFr, 413, "Fichier trop volumineux (max 1 Mo)", "upload declared too large fr");
        Check.False(File.Exists(Path.Combine(f.Config.ShowsDir, Show + ".landscape.jpg")), "failed uploads created no landscape");

        // 6. URL import: input validation happens without touching the network.
        var badUrl = await PostJsonAsync(rt, "/artwork-portal/api/art/from-url", JsonSerializer.Serialize(new { @base = Show, kind = "banner", url = "not a url" }));
        CheckJsonError(badUrl, 400, "Invalid URL (example: https://example.com/poster.jpg)", "from-url invalid url");
        var missingUrl = await PostJsonAsync(rt, "/artwork-portal/api/art/from-url", JsonSerializer.Serialize(new { @base = Show, kind = "banner" }));
        CheckJsonError(missingUrl, 400, "Missing URL", "from-url missing url");
        var ftpUrl = await PostJsonAsync(rt, "/artwork-portal/api/art/from-url", JsonSerializer.Serialize(new { @base = Show, kind = "banner", url = "ftp://example.test/a.jpg" }));
        CheckJsonError(ftpUrl, 400, "Only http:// and https:// URLs are accepted", "from-url ftp");
        var ghostUrl = await PostJsonAsync(rt, "/artwork-portal/api/art/from-url", JsonSerializer.Serialize(new { @base = "Ghost", kind = "banner", url = "https://example.test/a.jpg" }));
        CheckJsonError(ghostUrl, 404, "Show not found", "from-url unknown show");
        var badUrlKind = await PostJsonAsync(rt, "/artwork-portal/api/art/from-url", JsonSerializer.Serialize(new { @base = Show, kind = "bogus", url = "https://example.test/a.jpg" }));
        CheckJsonError(badUrlKind, 400, "Invalid artwork type", "from-url invalid kind");
        var numericUrl = await PostJsonAsync(rt, "/artwork-portal/api/art/from-url", $"{{\"base\":\"{Show}\",\"kind\":\"banner\",\"url\":123}}");
        CheckJsonError(numericUrl, 400, "Missing URL", "from-url numeric url treated as missing");

        // Invalid JSON and JSON body limits.
        var badJson = await PostJsonAsync(rt, "/artwork-portal/api/catalog", "{not json");
        CheckJsonError(badJson, 400, "Invalid JSON", "malformed json");
        var badJsonFr = await PostJsonAsync(rt, "/artwork-portal/api/catalog", "{not json", lang: "fr");
        CheckJsonError(badJsonFr, 400, "JSON invalide", "malformed json fr");
        var arrayJson = await PostJsonAsync(rt, "/artwork-portal/api/catalog", "[1,2,3]");
        CheckJsonError(arrayJson, 400, "Invalid action", "non-object json is treated as empty body");
        var emptyJson = await PostBytesAsync(rt, "/artwork-portal/api/catalog", Array.Empty<byte>());
        CheckJsonError(emptyJson, 400, "Invalid action", "empty json body");

        var jsonLimit = 128 * 1024;
        var bigJsonDeclared = Ctx("/artwork-portal/api/catalog", method: "POST", session: AuthedSession(), body: new byte[jsonLimit + 1], setup: c =>
        {
            Csrf(c);
            c.Request.Headers["X-Portal-Lang"] = "en";
        });
        await SendAsync(rt, bigJsonDeclared);
        CheckJsonError(bigJsonDeclared, 413, "Request body too large", "json declared too large");
        Check.Equal("close", bigJsonDeclared.Response.Headers.Connection.ToString(), "json 413 closes connection");

        var bigJsonStreamed = Ctx("/artwork-portal/api/catalog", method: "POST", session: AuthedSession(), body: new byte[jsonLimit + 1], setup: c =>
        {
            Csrf(c);
            c.Request.Headers["X-Portal-Lang"] = "en";
            c.Request.ContentLength = null;
        });
        await SendAsync(rt, bigJsonStreamed);
        CheckJsonError(bigJsonStreamed, 413, "Request body too large", "json streamed too large");

        var bigJsonFr = Ctx("/artwork-portal/api/catalog", method: "POST", session: AuthedSession(), body: new byte[jsonLimit + 1], setup: c => Csrf(c));
        await SendAsync(rt, bigJsonFr);
        CheckJsonError(bigJsonFr, 413, "Contenu trop volumineux", "json too large fr");

        // 7. Delete artwork: file + catalog entry removed, backup created; response has no backup field.
        await File.WriteAllTextAsync(Path.Combine(f.Config.ShowsDir, "Unrelated.txt"), "x");
        var del = await PostJsonAsync(rt, "/artwork-portal/api/art/delete", JsonSerializer.Serialize(new { @base = Show, kind = "fanart" }));
        Check.Equal(200, del.Response.StatusCode, "delete status");
        var dj = BodyJson(del);
        Check.Equal(true, dj.GetProperty("ok").GetBoolean(), "delete ok");
        Check.Equal("mut.imageDeleted", dj.GetProperty("messageKey").GetString(), "delete messageKey");
        Check.Equal("Image deleted (backup created)", dj.GetProperty("message").GetString(), "delete message");
        Check.False(dj.TryGetProperty("backup", out _), "delete response has no backup field");
        Check.Equal(false, dj.GetProperty("show").GetProperty("arts").GetProperty("fanart").GetProperty("exists").GetBoolean(), "delete result show fanart gone");
        Check.False(File.Exists(Path.Combine(f.Config.ShowsDir, Show + ".fanart.jpg")), "fanart file deleted");
        var catAfterDelete = XmlCatalog.ParseCatalog(File.ReadAllText(Path.Combine(f.Config.ShowsDir, Show + "-catalog.xml")));
        Check.True(catAfterDelete.Valid && catAfterDelete.Info!.Fanart == null, "catalog FanArt removed");
        Check.Equal("/config/media/shows/" + Show + ".jpg", catAfterDelete.Info!.Poster, "catalog poster kept");
        var deleteBackup = Directory.GetDirectories(f.Config.BackupDir).Select(d => (Dir: d, Manifest: TestJson.Parse(File.ReadAllText(Path.Combine(d, "manifest.json")))))
            .First(x => x.Manifest.GetProperty("action").GetString() == "delete-art");
        Check.True(File.Exists(Path.Combine(deleteBackup.Dir, Show + ".fanart.jpg")), "deleted fanart backed up");
        Check.True(File.Exists(Path.Combine(deleteBackup.Dir, Show + "-catalog.xml")), "catalog backed up before delete");

        var delAgain = await PostJsonAsync(rt, "/artwork-portal/api/art/delete", JsonSerializer.Serialize(new { @base = Show, kind = "fanart" }));
        CheckJsonError(delAgain, 404, "No image to delete for this type", "delete again");
        var delGhost = await PostJsonAsync(rt, "/artwork-portal/api/art/delete", JsonSerializer.Serialize(new { @base = "Ghost", kind = "poster" }));
        CheckJsonError(delGhost, 404, "Show not found", "delete unknown show");
        var delBadKind = await PostJsonAsync(rt, "/artwork-portal/api/art/delete", JsonSerializer.Serialize(new { @base = Show, kind = "bogus" }));
        CheckJsonError(delBadKind, 400, "Invalid artwork type", "delete invalid kind");

        // 8. catalog.xml actions.
        var fixOk = await PostJsonAsync(rt, "/artwork-portal/api/catalog", JsonSerializer.Serialize(new { @base = Show, action = "fix" }));
        Check.Equal(200, fixOk.Response.StatusCode, "catalog fix ok status");
        var fj = BodyJson(fixOk);
        Check.Equal("mut.catalogAlreadyOk", fj.GetProperty("messageKey").GetString(), "catalog fix ok messageKey");
        Check.Equal("Catalog already consistent", fj.GetProperty("message").GetString(), "catalog fix ok message");
        Check.Equal(0, fj.GetProperty("changes").GetArrayLength(), "catalog fix ok changes");

        var createExisting = await PostJsonAsync(rt, "/artwork-portal/api/catalog", JsonSerializer.Serialize(new { @base = Show, action = "create" }));
        CheckJsonError(createExisting, 409, "A catalog.xml already exists for this show", "catalog create existing");
        var badAction = await PostJsonAsync(rt, "/artwork-portal/api/catalog", JsonSerializer.Serialize(new { @base = Show, action = "bogus" }));
        CheckJsonError(badAction, 400, "Invalid action", "catalog invalid action");
        var badActionFr = await PostJsonAsync(rt, "/artwork-portal/api/catalog", JsonSerializer.Serialize(new { @base = Show, action = "bogus" }), lang: "fr");
        CheckJsonError(badActionFr, 400, "Action invalide", "catalog invalid action fr");
        var catGhost = await PostJsonAsync(rt, "/artwork-portal/api/catalog", JsonSerializer.Serialize(new { @base = "Ghost", action = "fix" }));
        CheckJsonError(catGhost, 404, "Show not found", "catalog unknown show");

        var delCat = await PostJsonAsync(rt, "/artwork-portal/api/catalog", JsonSerializer.Serialize(new { @base = Show, action = "delete" }));
        Check.Equal(200, delCat.Response.StatusCode, "catalog delete status");
        var dcj = BodyJson(delCat);
        Check.Equal("mut.catalogDeleted", dcj.GetProperty("messageKey").GetString(), "catalog delete messageKey");
        Check.Equal("catalog.xml deleted — NextPVR will regenerate it", dcj.GetProperty("message").GetString(), "catalog delete message");
        Check.Equal(false, dcj.GetProperty("show").GetProperty("catalog").GetProperty("exists").GetBoolean(), "catalog delete result exists false");
        Check.False(File.Exists(Path.Combine(f.Config.ShowsDir, Show + "-catalog.xml")), "catalog file deleted");

        var delCatAgain = await PostJsonAsync(rt, "/artwork-portal/api/catalog", JsonSerializer.Serialize(new { @base = Show, action = "delete" }));
        CheckJsonError(delCatAgain, 404, "No catalog.xml to delete", "catalog delete again");
        var fixMissing = await PostJsonAsync(rt, "/artwork-portal/api/catalog", JsonSerializer.Serialize(new { @base = Show, action = "fix" }));
        CheckJsonError(fixMissing, 404, "No catalog.xml to repair", "catalog fix missing");

        var created = await PostJsonAsync(rt, "/artwork-portal/api/catalog", JsonSerializer.Serialize(new { @base = Show, action = "create" }));
        Check.Equal(200, created.Response.StatusCode, "catalog create status");
        var crj = BodyJson(created);
        Check.Equal("mut.catalogCreated", crj.GetProperty("messageKey").GetString(), "catalog create messageKey");
        Check.Equal("Minimal catalog.xml created", crj.GetProperty("message").GetString(), "catalog create message");
        Check.True(File.Exists(Path.Combine(f.Config.ShowsDir, Show + "-catalog.xml")), "catalog file created");
        var createdXml = XmlCatalog.ParseCatalog(File.ReadAllText(Path.Combine(f.Config.ShowsDir, Show + "-catalog.xml")));
        Check.True(createdXml.Valid, "created catalog is valid");
        Check.Equal("1.2", createdXml.Info!.Version, "created catalog version");
        Check.Equal("/config/media/shows/" + Show + ".jpg", createdXml.Info.Poster, "created catalog poster");
        Check.True(createdXml.Info.Banner != null, "created catalog lists banner");
        Check.True(createdXml.Info.Fanart == null, "created catalog omits deleted fanart");
        Check.Equal(true, crj.GetProperty("show").GetProperty("catalog").GetProperty("exists").GetBoolean(), "catalog create result exists");

        // 9. Backup stats reflect every backup created so far.
        var status = await GetAsync(rt, "/artwork-portal/api/status?refresh=1", lang: "en");
        var backups = BodyJson(status).GetProperty("backups");
        var backupDirs = Directory.GetDirectories(f.Config.BackupDir);
        Check.Equal(backupDirs.Length, backups.GetProperty("count").GetInt32(), "backups count matches disk");
        Check.True(backups.GetProperty("bytes").GetInt64() > 0, "backups bytes > 0");

        // No temporary upload staging files left behind.
        Check.Equal(0, Directory.GetFiles(f.Config.ShowsDir, ".portal-upload-*").Length, "no .portal-upload temp files");
        var tmpDir = Path.Combine(f.Config.CacheDir, "tmp");
        if (Directory.Exists(tmpDir)) Check.Equal(0, Directory.GetFiles(tmpDir).Length, "cache tmp dir empty");
    }

    private static async Task ApiThemeSwitch()
    {
        var f = Build("theme-switch");

        var unauth = await GetAsync(f.Runtime, "/artwork-portal/api/theme", authed: false);
        Check.Equal(401, unauth.Response.StatusCode, "theme GET requires auth");

        var initial = await GetAsync(f.Runtime, "/artwork-portal/api/theme");
        Check.Equal(200, initial.Response.StatusCode, "theme GET status");
        var initialJson = BodyJson(initial);
        Check.Equal("artwork", initialJson.GetProperty("theme").GetString(), "default theme is artwork");
        Check.True(initialJson.GetProperty("enabled").GetBoolean(), "theme enabled by default");
        Check.False(initialJson.GetProperty("envForced").GetBoolean(), "theme not env forced");

        var noCsrf = await SendAsync(f.Runtime, Ctx("/artwork-portal/api/theme", method: "POST", session: AuthedSession(),
            body: Encoding.UTF8.GetBytes("{\"theme\":\"original\"}")));
        Check.Equal(403, noCsrf.Response.StatusCode, "theme POST requires CSRF header");

        var invalid = await PostJsonAsync(f.Runtime, "/artwork-portal/api/theme", "{\"theme\":\"bogus\"}", lang: "en");
        CheckJsonError(invalid, 400, "Unknown theme", "theme invalid value");
        Check.True(f.Runtime.IsThemeEnabled, "invalid value leaves theme enabled");

        var original = await PostJsonAsync(f.Runtime, "/artwork-portal/api/theme", "{\"theme\":\"original\"}", lang: "en");
        Check.Equal(200, original.Response.StatusCode, "theme original status");
        var originalJson = BodyJson(original);
        Check.Equal("original", originalJson.GetProperty("theme").GetString(), "theme original response");
        Check.False(originalJson.GetProperty("enabled").GetBoolean(), "original disables theme");
        Check.False(originalJson.GetProperty("envForced").GetBoolean(), "original is a user choice, not env forced");
        Check.False(f.Runtime.IsThemeEnabled, "runtime reflects original choice");
        Check.Equal("original", new ThemePreference(f.Config.UserDataDir).Current, "original choice persisted to user data");

        var reloadedRuntime = new PortalRuntime(f.Config);
        Check.False(reloadedRuntime.IsThemeEnabled, "saved original choice survives restart");
        var afterReload = await GetAsync(reloadedRuntime, "/artwork-portal/api/theme");
        Check.Equal("original", BodyJson(afterReload).GetProperty("theme").GetString(), "theme GET reflects saved choice");

        var artwork = await PostJsonAsync(f.Runtime, "/artwork-portal/api/theme", "{\"theme\":\"artwork\"}", lang: "en");
        Check.Equal(200, artwork.Response.StatusCode, "theme artwork status");
        Check.True(BodyJson(artwork).GetProperty("enabled").GetBoolean(), "artwork re-enables theme");
        Check.True(f.Runtime.IsThemeEnabled, "runtime reflects artwork choice");

        // NPVR_THEME=off forces the original theme and locks the effective state.
        var forced = Build("theme-switch-env", new Dictionary<string, string?>
        {
            ["MAX_UPLOAD_MB"] = "1",
            ["NPVR_THEME"] = "off",
        });
        var forcedGet = await GetAsync(forced.Runtime, "/artwork-portal/api/theme");
        var forcedJson = BodyJson(forcedGet);
        Check.Equal("artwork", forcedJson.GetProperty("theme").GetString(), "saved choice still reported");
        Check.False(forcedJson.GetProperty("enabled").GetBoolean(), "env off disables effective theme");
        Check.True(forcedJson.GetProperty("envForced").GetBoolean(), "env off reports envForced");

        var forcedPost = await PostJsonAsync(forced.Runtime, "/artwork-portal/api/theme", "{\"theme\":\"artwork\"}", lang: "en");
        Check.Equal(200, forcedPost.Response.StatusCode, "env-forced POST accepted");
        var forcedPostJson = BodyJson(forcedPost);
        Check.Equal("artwork", forcedPostJson.GetProperty("theme").GetString(), "env-forced choice saved");
        Check.False(forcedPostJson.GetProperty("enabled").GetBoolean(), "env off still wins over saved artwork choice");
        Check.True(forcedPostJson.GetProperty("envForced").GetBoolean(), "env forced still reported");
    }

    private static async Task ApiTmdbBrowserAdmin()
    {
        var envNames = new[] { "PORTAL_ALLOW_TMDB_WEB_CONFIG", "PORTAL_TMDB_ADMIN_KEY", "PORTAL_TMDB_BROWSER_SETUP", "TMDB_READ_ACCESS_TOKEN" };
        var saved = envNames.ToDictionary(n => n, n => Environment.GetEnvironmentVariable(n));
        foreach (var name in envNames) Environment.SetEnvironmentVariable(name, null);
        try
        {
            var f = Build("tmdb-browser-admin");
            var rt = f.Runtime;
            const string password = "TestPass!42";
            var tokenFile = Path.Combine(f.Config.UserDataDir, "artwork-portal", "tmdb-token.txt");

            FakeSession AuthedAs(string id) { var s = AuthedSession(); s.Id = id; return s; }
            async Task<DefaultHttpContext> TmdbPost(string sessionId, string json, string scheme = "https")
                => await SendAsync(rt, Ctx("/artwork-portal/api/tmdb/config", method: "POST", session: AuthedAs(sessionId),
                    body: Encoding.UTF8.GetBytes(json), setup: c => { Csrf(c); c.Request.Scheme = scheme; }));

            var unauth = await GetAsync(rt, "/artwork-portal/api/tmdb/config", authed: false);
            Check.Equal(401, unauth.Response.StatusCode, "tmdb config requires auth");

            var initial = await GetAsync(rt, "/artwork-portal/api/tmdb/config", lang: "en");
            var ij = BodyJson(initial);
            Check.Equal(200, initial.Response.StatusCode, "tmdb config GET");
            Check.False(ij.GetProperty("configured").GetBoolean(), "tmdb initially unconfigured");
            Check.False(ij.GetProperty("browserSetupAvailable").GetBoolean(), "browser setup unavailable without config.xml");
            Check.False(ij.GetProperty("webConfigurationEnabled").GetBoolean(), "legacy web config disabled by default");

            var noConfig = await TmdbPost("tmdb-noconfig", "{\"token\":\"short\",\"adminPassword\":\"" + password + "\"}");
            CheckJsonError(noConfig, 403, "TMDB web configuration disabled by administrator", "tmdb browser setup disabled");

            var hash = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(password))).ToLowerInvariant();
            File.WriteAllText(Path.Combine(f.Config.UserDataDir, "config.xml"),
                $"<?xml version=\"1.0\"?><Settings><WebServer><Username>PVR</Username><Password>{hash}</Password></WebServer></Settings>");

            var ready = await GetAsync(rt, "/artwork-portal/api/tmdb/config", lang: "en");
            var rj = BodyJson(ready);
            Check.True(rj.GetProperty("browserSetupAvailable").GetBoolean(), "browser setup available with NextPVR admin config");
            Check.False(rj.GetProperty("secureTransport").GetBoolean(), "plain HTTP non-loopback reported insecure");

            var insecure = await TmdbPost("tmdb-http", "{\"token\":\"short\",\"adminPassword\":\"" + password + "\"}", scheme: "http");
            CheckJsonError(insecure, 403, "HTTPS required for TMDB administrator setup", "browser setup requires HTTPS or localhost");

            var wrong = await TmdbPost("tmdb-wrong", "{\"token\":\"short\",\"adminPassword\":\"bad\"}");
            CheckJsonError(wrong, 403, "Administrator authorization required", "wrong NextPVR password denied");

            var empty = await TmdbPost("tmdb-empty", "{\"token\":\"short\"}");
            CheckJsonError(empty, 403, "Administrator authorization required", "empty NextPVR password denied");

            var good = await TmdbPost("tmdb-good", "{\"token\":\"short\",\"adminPassword\":\"" + password + "\"}");
            CheckJsonError(good, 400, "Invalid TMDB token", "correct NextPVR password passes auth and reaches token validation");

            Directory.CreateDirectory(Path.GetDirectoryName(tokenFile)!);
            File.WriteAllText(tokenFile, "placeholder-token");
            var removed = await TmdbPost("tmdb-good", "{\"action\":\"remove\",\"adminPassword\":\"" + password + "\"}");
            Check.Equal(200, removed.Response.StatusCode, "remove with NextPVR password status");
            Check.False(File.Exists(tokenFile), "remove deletes token file");

            var badAction = await TmdbPost("tmdb-good", "{\"action\":\"bogus\",\"adminPassword\":\"" + password + "\"}");
            CheckJsonError(badAction, 400, "Invalid request", "invalid tmdb action rejected");

            for (var i = 0; i < 5; i++)
            {
                var fail = await TmdbPost("tmdb-lock", "{\"token\":\"short\",\"adminPassword\":\"bad\"}");
                CheckJsonError(fail, 403, "Administrator authorization required", "failed attempt " + i);
            }
            var locked = await TmdbPost("tmdb-lock", "{\"token\":\"short\",\"adminPassword\":\"" + password + "\"}");
            CheckJsonError(locked, 429, "Too many failed attempts. Try again later.", "locked after repeated failures");

            // Legacy explicit env opt-in still works without NextPVR config-based setup.
            var legacy = Build("tmdb-legacy-admin");
            var legacyKey = "0123456789abcdef0123456789abcdef";
            Environment.SetEnvironmentVariable("PORTAL_ALLOW_TMDB_WEB_CONFIG", "1");
            Environment.SetEnvironmentVariable("PORTAL_TMDB_ADMIN_KEY", legacyKey);
            Environment.SetEnvironmentVariable("PORTAL_TMDB_BROWSER_SETUP", "0");
            var lj = BodyJson(await GetAsync(legacy.Runtime, "/artwork-portal/api/tmdb/config", lang: "en"));
            Check.True(lj.GetProperty("webConfigurationEnabled").GetBoolean(), "legacy key config reported");
            Check.False(lj.GetProperty("browserSetupAvailable").GetBoolean(), "browser setup disabled by env");
            var legacyBadKey = await SendAsync(legacy.Runtime, Ctx("/artwork-portal/api/tmdb/config", method: "POST", session: AuthedAs("tmdb-legacy-bad"),
                body: Encoding.UTF8.GetBytes("{\"token\":\"short\"}"), setup: c => { Csrf(c); c.Request.Headers["X-Portal-Tmdb-Admin"] = "wrong"; }));
            CheckJsonError(legacyBadKey, 403, "Administrator authorization required", "legacy wrong key denied");
            var legacyGood = await SendAsync(legacy.Runtime, Ctx("/artwork-portal/api/tmdb/config", method: "POST", session: AuthedAs("tmdb-legacy-good"),
                body: Encoding.UTF8.GetBytes("{\"token\":\"short\"}"), setup: c => { Csrf(c); c.Request.Headers["X-Portal-Tmdb-Admin"] = legacyKey; }));
            CheckJsonError(legacyGood, 400, "Invalid TMDB token", "legacy valid key reaches token validation");

            // Docker env token remains authoritative.
            Environment.SetEnvironmentVariable("TMDB_READ_ACCESS_TOKEN", "managed-token-from-docker");
            var mj = BodyJson(await GetAsync(legacy.Runtime, "/artwork-portal/api/tmdb/config", lang: "en"));
            Check.True(mj.GetProperty("configured").GetBoolean(), "env token reports configured");
            Check.True(mj.GetProperty("managedByEnvironment").GetBoolean(), "env token managed by environment");
            Check.False(mj.GetProperty("browserSetupAvailable").GetBoolean(), "browser setup hidden when env token managed");
        }
        finally
        {
            foreach (var kv in saved) Environment.SetEnvironmentVariable(kv.Key, kv.Value);
        }
    }

    private static void CreateGridDb(PortalConfig config, params (string Title, string? Md5, string Start)[] rows)
    {
        var dbPath = Path.Combine(config.UserDataDir, "npvr.db3");
        var csb = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        };
        using var conn = new SqliteConnection(csb.ToString());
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

    private static async Task ReadOnlyMode()
    {
        var f = Build("read-only", new Dictionary<string, string?>
        {
            ["MAX_UPLOAD_MB"] = "1",
            ["PORTAL_READ_ONLY"] = "1",
        });
        var rt = f.Runtime;
        var baseQ = Uri.EscapeDataString(Show);

        Directory.CreateDirectory(Path.Combine(f.Config.CacheDir, "thumbs", "aa"));
        var cacheFile = Path.Combine(f.Config.CacheDir, "thumbs", "aa", "keep.jpg");
        File.WriteAllBytes(cacheFile, new byte[10]);
        var catalogBefore = File.ReadAllText(Path.Combine(f.Config.ShowsDir, Show + "-catalog.xml"));
        var posterBefore = File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, Show + ".jpg"));
        Directory.CreateDirectory(Path.Combine(f.Config.UserDataDir, "artwork-portal"));
        var tokenFile = Path.Combine(f.Config.UserDataDir, "artwork-portal", "tmdb-token.txt");
        File.WriteAllText(tokenFile, "placeholder-token");

        // /api/me exposes readOnly for both anonymous and authenticated callers.
        var meAnon = await SendAsync(rt, Ctx("/artwork-portal/api/me"));
        Check.Equal(true, BodyJson(meAnon).GetProperty("readOnly").GetBoolean(), "read-only exposed in /api/me anon");
        var meAuthed = await SendAsync(rt, Ctx("/artwork-portal/api/me", session: AuthedSession()));
        Check.Equal(true, BodyJson(meAuthed).GetProperty("readOnly").GetBoolean(), "read-only exposed in /api/me authed");

        // Status reports readOnly true; a normal runtime reports false.
        var status = await GetAsync(rt, "/artwork-portal/api/status?refresh=1", lang: "en");
        Check.Equal(200, status.Response.StatusCode, "read-only status 200");
        Check.Equal(true, BodyJson(status).GetProperty("readOnly").GetBoolean(), "status readOnly true");
        var writable = Build("read-write");
        var normalMe = await SendAsync(writable.Runtime, Ctx("/artwork-portal/api/me"));
        Check.Equal(false, BodyJson(normalMe).GetProperty("readOnly").GetBoolean(), "writable /api/me readOnly false");
        var normalStatus = await GetAsync(writable.Runtime, "/artwork-portal/api/status", lang: "en");
        Check.Equal(false, BodyJson(normalStatus).GetProperty("readOnly").GetBoolean(), "writable status readOnly false");

        // Auth (401) and CSRF (403) still run before the read-only gate.
        var anonPost = await SendAsync(rt, Ctx("/artwork-portal/api/cache/clear", method: "POST", body: Encoding.UTF8.GetBytes("{}"),
            setup: c => c.Request.Headers["X-Portal-Lang"] = "en"));
        CheckJsonError(anonPost, 401, "Authentication required (NextPVR session)", "read-only anon POST is 401");
        var noCsrf = await SendAsync(rt, Ctx("/artwork-portal/api/cache/clear", method: "POST", session: AuthedSession(),
            setup: c => c.Request.Headers["X-Portal-Lang"] = "en"));
        CheckJsonError(noCsrf, 403, "Request refused (missing protection header)", "read-only missing CSRF is 403 CSRF");

        // Every write endpoint is refused with 403 http.readOnly in English and French.
        var posts = new (string Path, string Body)[]
        {
            ("/artwork-portal/api/cache/clear", "{}"),
            ($"/artwork-portal/api/art?base={baseQ}&kind=banner", "{}"),
            ("/artwork-portal/api/art/from-url", JsonSerializer.Serialize(new { @base = Show, kind = "banner", url = "https://example.test/x.jpg" })),
            ("/artwork-portal/api/art/delete", JsonSerializer.Serialize(new { @base = Show, kind = "fanart" })),
            ("/artwork-portal/api/catalog", JsonSerializer.Serialize(new { @base = Show, action = "delete" })),
            ("/artwork-portal/api/theme", "{\"theme\":\"original\"}"),
            ("/artwork-portal/api/tmdb/config", "{\"action\":\"remove\"}"),
            ("/artwork-portal/api/backups/restore", JsonSerializer.Serialize(new { name = "20990101-000000-upload-Show_1-aa" })),
            ("/artwork-portal/api/backups/delete", JsonSerializer.Serialize(new { name = "20990101-000000-upload-Show_1-aa" })),
            ("/artwork-portal/api/unknown", "{}"),
        };
        foreach (var (path, body) in posts)
        {
            var en = await PostJsonAsync(rt, path, body, lang: "en");
            CheckJsonError(en, 403, "Portal is in read-only mode: changes are disabled", "read-only POST " + path);
            var fr = await PostBytesAsync(rt, path, Encoding.UTF8.GetBytes(body), lang: "fr");
            CheckJsonError(fr, 403, "Portail en lecture seule : les modifications sont désactivées", "read-only POST fr " + path);
        }

        // Blocked writes had no side effect.
        Check.True(File.Exists(cacheFile), "read-only cache clear did not delete cache");
        Check.False(File.Exists(Path.Combine(f.Config.ShowsDir, Show + ".banner.jpg")), "read-only upload did not create banner");
        Check.Equal(catalogBefore, File.ReadAllText(Path.Combine(f.Config.ShowsDir, Show + "-catalog.xml")), "read-only catalog unchanged");
        Check.True(File.Exists(Path.Combine(f.Config.ShowsDir, Show + ".fanart.jpg")), "read-only delete did not remove fanart");
        Check.True(File.ReadAllBytes(Path.Combine(f.Config.ShowsDir, Show + ".jpg")).SequenceEqual(posterBefore), "read-only poster unchanged");
        Check.Equal("artwork", new ThemePreference(f.Config.UserDataDir).Current, "read-only theme preference unchanged");
        Check.True(File.Exists(tokenFile), "read-only tmdb remove did not delete token");
        Check.False(Directory.Exists(f.Config.BackupDir), "read-only writes created no backups");

        // Read endpoints stay available in read-only mode.
        var reads = new[]
        {
            "/artwork-portal/api/status",
            "/artwork-portal/api/shows",
            "/artwork-portal/api/show?base=" + baseQ,
            "/artwork-portal/api/art?base=" + baseQ + "&kind=poster",
            "/artwork-portal/api/theme",
            "/artwork-portal/api/tmdb/config",
            "/artwork-portal/api/backups",
            "/artwork-portal/api/diagnostics",
            "/artwork-portal/api/grid/suggestions?q=Bluey",
            "/artwork-portal/api/tvtv/suggestions?q=Bluey",
        };
        foreach (var path in reads)
        {
            var ctx = await GetAsync(rt, path, lang: "en");
            Check.Equal(200, ctx.Response.StatusCode, "read-only GET allowed " + path);
        }
        var grid = await GetAsync(rt, "/artwork-portal/api/grid/suggestions?q=Bluey", lang: "en");
        Check.Equal(false, BodyJson(grid).GetProperty("available").GetBoolean(), "read-only grid unavailable without database");
        var badPreview = await GetAsync(rt, "/artwork-portal/api/grid/preview?url=" + Uri.EscapeDataString("https://evil.test/x.jpg"), lang: "en");
        CheckJsonError(badPreview, 400, "Invalid TV guide image URL", "read-only grid preview still validates URL");
        var index = await SendAsync(rt, Ctx("/artwork-portal/index.html"));
        Check.Equal(200, index.Response.StatusCode, "read-only static index allowed");
    }

    private static async Task DiagnosticsEndpoint()
    {
        var envNames = new[] { "PORTAL_TMDB_ADMIN_KEY", "TMDB_READ_ACCESS_TOKEN", "PORTAL_ALLOW_TMDB_WEB_CONFIG", "PORTAL_TMDB_BROWSER_SETUP" };
        var saved = envNames.ToDictionary(n => n, n => Environment.GetEnvironmentVariable(n));
        foreach (var name in envNames) Environment.SetEnvironmentVariable(name, null);
        try
        {
            var f = Build("diagnostics");
            var rt = f.Runtime;

            // Auth required, even in read-only mode.
            var anon = await GetAsync(rt, "/artwork-portal/api/diagnostics", authed: false, lang: "en");
            CheckJsonError(anon, 401, "Authentication required (NextPVR session)", "diagnostics requires auth");

            const string adminKey = "fake-admin-key-DO-NOT-LEAK-1234567890";
            const string envToken = "fake-tmdb-env-token-DO-NOT-LEAK-abcdef";
            const string fileToken = "fake-tmdb-file-token-DO-NOT-LEAK-zyxwvu";
            var tokenFile = Path.Combine(f.Config.UserDataDir, "artwork-portal", "tmdb-token.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(tokenFile)!);
            File.WriteAllText(tokenFile, fileToken);

            var diag = await GetAsync(rt, "/artwork-portal/api/diagnostics", lang: "en");
            Check.Equal(200, diag.Response.StatusCode, "diagnostics 200");
            Check.Equal("application/json; charset=utf-8", diag.Response.ContentType, "diagnostics content-type");
            Check.Equal("no-store", diag.Response.Headers.CacheControl.ToString(), "diagnostics no-store");
            var raw = BodyText(diag);
            var dj = TestJson.Parse(raw);
            Check.Equal(PortalInfo.Version, dj.GetProperty("version").GetString(), "diagnostics version");
            Check.Equal(PortalInfo.Version, dj.GetProperty("moduleDependencyVersion").GetString(), "diagnostics moduleDependencyVersion");
            var rtInfo = dj.GetProperty("runtime");
            Check.False(string.IsNullOrEmpty(rtInfo.GetProperty("framework").GetString()), "diagnostics framework");
            Check.False(string.IsNullOrEmpty(rtInfo.GetProperty("dotnetVersion").GetString()), "diagnostics dotnetVersion");
            Check.False(string.IsNullOrEmpty(rtInfo.GetProperty("os").GetString()), "diagnostics os");
            Check.False(string.IsNullOrEmpty(rtInfo.GetProperty("architecture").GetString()), "diagnostics architecture");
            var cfg = dj.GetProperty("config");
            Check.Equal(false, cfg.GetProperty("readOnly").GetBoolean(), "diagnostics config.readOnly");
            Check.Equal(true, cfg.GetProperty("themeEnabled").GetBoolean(), "diagnostics config.themeEnabled");
            Check.Equal("artwork", cfg.GetProperty("theme").GetString(), "diagnostics config.theme");
            Check.Equal(1024L * 1024, cfg.GetProperty("maxUploadBytes").GetInt64(), "diagnostics config.maxUploadBytes");
            Check.Equal(80, cfg.GetProperty("backupKeep").GetInt32(), "diagnostics config.backupKeep");
            Check.Equal("en", cfg.GetProperty("lang").GetString(), "diagnostics config.lang");
            Check.Equal("/artwork-portal", cfg.GetProperty("basePath").GetString(), "diagnostics config.basePath");
            var storage = dj.GetProperty("storage");
            Check.Equal(f.Config.UserDataDir, storage.GetProperty("userDataDir").GetString(), "diagnostics storage.userDataDir");
            Check.Equal(f.Config.ShowsDir, storage.GetProperty("showsDir").GetString(), "diagnostics storage.showsDir");
            Check.Equal(f.Config.ThumbsDir, storage.GetProperty("thumbsDir").GetString(), "diagnostics storage.thumbsDir");
            Check.Equal(f.Config.BackupDir, storage.GetProperty("backupDir").GetString(), "diagnostics storage.backupDir");
            Check.Equal(f.Config.CacheDir, storage.GetProperty("cacheDir").GetString(), "diagnostics storage.cacheDir");
            Check.Equal("/config/media/shows", storage.GetProperty("containerShows").GetString(), "diagnostics storage.containerShows");
            Check.Equal(true, storage.GetProperty("showsDirExists").GetBoolean(), "diagnostics storage.showsDirExists");
            Check.Equal(false, storage.GetProperty("npvrDatabasePresent").GetBoolean(), "diagnostics storage.npvrDatabasePresent");
            var tmdb = dj.GetProperty("tmdb");
            Check.Equal(true, tmdb.GetProperty("configured").GetBoolean(), "diagnostics tmdb.configured from file");
            Check.Equal(false, tmdb.GetProperty("managedByEnvironment").GetBoolean(), "diagnostics tmdb.managedByEnvironment false");
            Check.Equal(false, tmdb.GetProperty("webConfigurationEnabled").GetBoolean(), "diagnostics tmdb.webConfigurationEnabled false");
            Check.Equal(false, tmdb.GetProperty("browserSetupAvailable").GetBoolean(), "diagnostics tmdb.browserSetupAvailable false");
            var gridInfo = dj.GetProperty("grid");
            Check.Equal(false, gridInfo.GetProperty("available").GetBoolean(), "diagnostics grid.available false");
            Check.Equal(false, gridInfo.GetProperty("databasePresent").GetBoolean(), "diagnostics grid.databasePresent false");
            Check.Equal(0, gridInfo.GetProperty("events").GetInt32(), "diagnostics grid.events");
            Check.Equal(0, gridInfo.GetProperty("assets").GetInt32(), "diagnostics grid.assets");
            Check.Equal(1, dj.GetProperty("stats").GetProperty("shows").GetInt32(), "diagnostics stats.shows");
            Check.Equal(2, dj.GetProperty("stats").GetProperty("images").GetInt32(), "diagnostics stats.images");
            Check.True(dj.GetProperty("scannedAt").GetInt64() > 0, "diagnostics scannedAt");
            Check.Equal(0, dj.GetProperty("backups").GetProperty("count").GetInt32(), "diagnostics backups.count");
            Check.Equal(0L, dj.GetProperty("backups").GetProperty("bytes").GetInt64(), "diagnostics backups.bytes");

            // With environment secrets configured, only booleans are reported and no secret leaks.
            Environment.SetEnvironmentVariable("PORTAL_TMDB_ADMIN_KEY", adminKey);
            Environment.SetEnvironmentVariable("PORTAL_ALLOW_TMDB_WEB_CONFIG", "1");
            Environment.SetEnvironmentVariable("TMDB_READ_ACCESS_TOKEN", envToken);
            var diagEnv = await GetAsync(rt, "/artwork-portal/api/diagnostics", lang: "en");
            var rawEnv = BodyText(diagEnv);
            var ej = TestJson.Parse(rawEnv);
            Check.Equal(true, ej.GetProperty("tmdb").GetProperty("configured").GetBoolean(), "diagnostics tmdb configured via env");
            Check.Equal(true, ej.GetProperty("tmdb").GetProperty("managedByEnvironment").GetBoolean(), "diagnostics tmdb managedByEnvironment true");
            Check.Equal(true, ej.GetProperty("tmdb").GetProperty("webConfigurationEnabled").GetBoolean(), "diagnostics tmdb webConfigurationEnabled true");
            Check.Equal(false, ej.GetProperty("tmdb").GetProperty("browserSetupAvailable").GetBoolean(), "diagnostics tmdb browserSetupAvailable false with env token");
            foreach (var secret in new[] { adminKey, envToken, fileToken, "placeholder-token" })
                Check.False(rawEnv.Contains(secret, StringComparison.Ordinal), "diagnostics report never contains secrets");
            foreach (var envName in new[] { "PORTAL_TMDB_ADMIN_KEY", "TMDB_READ_ACCESS_TOKEN" })
                Check.False(rawEnv.Contains(envName, StringComparison.Ordinal), "diagnostics report never contains env names");

            // Read-only runtime is allowed and reports the flag.
            var ro = Build("diagnostics-ro", new Dictionary<string, string?>
            {
                ["MAX_UPLOAD_MB"] = "1",
                ["PORTAL_READ_ONLY"] = "1",
            });
            var roResp = await GetAsync(ro.Runtime, "/artwork-portal/api/diagnostics", lang: "en");
            Check.Equal(200, roResp.Response.StatusCode, "diagnostics allowed in read-only mode");
            Check.Equal(true, BodyJson(roResp).GetProperty("config").GetProperty("readOnly").GetBoolean(), "diagnostics config.readOnly true");

            // With a TV guide database, grid counts are reported.
            var gf = Build("diagnostics-grid");
            CreateGridDb(gf.Config, ("Bluey", "https://zpmc.tmsimg.com/assets/p1_e_v1_aa.jpg", "2026-01-01 10:00:00"));
            var grt = new PortalRuntime(gf.Config);
            var gj = BodyJson(await GetAsync(grt, "/artwork-portal/api/diagnostics", lang: "en"));
            Check.Equal(true, gj.GetProperty("grid").GetProperty("available").GetBoolean(), "diagnostics grid available with database");
            Check.Equal(true, gj.GetProperty("grid").GetProperty("databasePresent").GetBoolean(), "diagnostics grid databasePresent true");
            Check.Equal(1, gj.GetProperty("grid").GetProperty("events").GetInt32(), "diagnostics grid events with database");
            Check.Equal(1, gj.GetProperty("grid").GetProperty("assets").GetInt32(), "diagnostics grid assets with database");
            Check.Equal(true, gj.GetProperty("storage").GetProperty("npvrDatabasePresent").GetBoolean(), "diagnostics storage npvrDatabasePresent true");
        }
        finally
        {
            foreach (var kv in saved) Environment.SetEnvironmentVariable(kv.Key, kv.Value);
        }
    }

    private static async Task BackupsApi()
    {
        var f = Build("backups-api");
        var rt = f.Runtime;
        var baseQ = Uri.EscapeDataString(Show);

        var anonList = await GetAsync(rt, "/artwork-portal/api/backups", authed: false, lang: "en");
        CheckJsonError(anonList, 401, "Authentication required (NextPVR session)", "backups requires auth");
        var anonRestore = await SendAsync(rt, Ctx("/artwork-portal/api/backups/restore", method: "POST", body: Encoding.UTF8.GetBytes("{}"),
            setup: c => c.Request.Headers["X-Portal-Lang"] = "en"));
        CheckJsonError(anonRestore, 401, "Authentication required (NextPVR session)", "restore requires auth");
        var anonDelete = await SendAsync(rt, Ctx("/artwork-portal/api/backups/delete", method: "POST", body: Encoding.UTF8.GetBytes("{}"),
            setup: c => c.Request.Headers["X-Portal-Lang"] = "en"));
        CheckJsonError(anonDelete, 401, "Authentication required (NextPVR session)", "delete requires auth");

        var empty = await GetAsync(rt, "/artwork-portal/api/backups", lang: "en");
        Check.Equal(200, empty.Response.StatusCode, "backups empty 200");
        Check.Equal("application/json; charset=utf-8", empty.Response.ContentType, "backups content-type");
        Check.Equal("no-store", empty.Response.Headers.CacheControl.ToString(), "backups no-store");
        var ej = BodyJson(empty);
        Check.Equal(0, ej.GetProperty("count").GetInt32(), "backups empty count");
        Check.Equal(0L, ej.GetProperty("bytes").GetInt64(), "backups empty bytes");
        Check.Equal(0, ej.GetProperty("backups").GetArrayLength(), "backups empty list");

        // Upload a missing banner: creates a backup with the old catalog and the added banner.
        var initialCatalog = File.ReadAllText(Path.Combine(f.Config.ShowsDir, Show + "-catalog.xml"));
        var added = await PostBytesAsync(rt, $"/artwork-portal/api/art?base={baseQ}&kind=banner", TestImages.Png(60, 40));
        Check.Equal(200, added.Response.StatusCode, "upload for backup status");
        var backupName = BodyJson(added).GetProperty("backup").GetString()!;
        var catalogAfterBanner = File.ReadAllText(Path.Combine(f.Config.ShowsDir, Show + "-catalog.xml"));
        Check.True(catalogAfterBanner != initialCatalog, "banner upload changed catalog");

        var list = await GetAsync(rt, "/artwork-portal/api/backups", lang: "en");
        var lj = BodyJson(list);
        Check.Equal(1, lj.GetProperty("count").GetInt32(), "backups count after upload");
        Check.True(lj.GetProperty("bytes").GetInt64() > 0, "backups bytes after upload");
        var entry = lj.GetProperty("backups")[0];
        Check.Equal(backupName, entry.GetProperty("name").GetString(), "backups entry name");
        Check.Equal("upload", entry.GetProperty("action").GetString(), "backups entry action");
        Check.Equal(Show, entry.GetProperty("base").GetString(), "backups entry base");
        Check.Equal(Show + "-catalog.xml", string.Join(",", entry.GetProperty("files").EnumerateArray().Select(e => e.GetString())), "backups entry files");
        Check.Equal(Show + ".banner.jpg", string.Join(",", entry.GetProperty("addedFiles").EnumerateArray().Select(e => e.GetString())), "backups entry addedFiles");
        Check.False(string.IsNullOrEmpty(entry.GetProperty("time").GetString()), "backups entry time");

        // Restore requires CSRF.
        var noCsrf = await SendAsync(rt, Ctx("/artwork-portal/api/backups/restore", method: "POST", session: AuthedSession(),
            body: Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { name = backupName })),
            setup: c => c.Request.Headers["X-Portal-Lang"] = "en"));
        CheckJsonError(noCsrf, 403, "Request refused (missing protection header)", "restore requires CSRF");

        // Validation through the API.
        var badName = await PostJsonAsync(rt, "/artwork-portal/api/backups/restore", JsonSerializer.Serialize(new { name = "../x" }), lang: "en");
        CheckJsonError(badName, 400, "Invalid backup name", "restore invalid name via API");
        var noName = await PostJsonAsync(rt, "/artwork-portal/api/backups/restore", "{}", lang: "en");
        CheckJsonError(noName, 400, "Invalid backup name", "restore missing name via API");
        var notFound = await PostJsonAsync(rt, "/artwork-portal/api/backups/restore", JsonSerializer.Serialize(new { name = "20990101-000000-upload-Show_10001-aa" }), lang: "en");
        CheckJsonError(notFound, 404, "Backup not found", "restore unknown via API");

        var restored = await PostJsonAsync(rt, "/artwork-portal/api/backups/restore", JsonSerializer.Serialize(new { name = backupName }), lang: "en");
        Check.Equal(200, restored.Response.StatusCode, "restore status");
        Check.Equal("application/json; charset=utf-8", restored.Response.ContentType, "restore content-type");
        Check.Equal("no-store", restored.Response.Headers.CacheControl.ToString(), "restore no-store");
        var rj = BodyJson(restored);
        Check.Equal(true, rj.GetProperty("ok").GetBoolean(), "restore ok");
        Check.Equal("backup.restored", rj.GetProperty("messageKey").GetString(), "restore messageKey");
        Check.Equal("Backup restored (pre-restore backup created)", rj.GetProperty("message").GetString(), "restore message");
        Check.Equal(Show, rj.GetProperty("base").GetString(), "restore base");
        Check.Equal(Show + "-catalog.xml", string.Join(",", rj.GetProperty("restored").EnumerateArray().Select(e => e.GetString())), "restore restored list");
        Check.Equal(Show + ".banner.jpg", string.Join(",", rj.GetProperty("removed").EnumerateArray().Select(e => e.GetString())), "restore removed list");
        Check.False(string.IsNullOrEmpty(rj.GetProperty("backup").GetString()), "restore pre-backup name");
        Check.False(File.Exists(Path.Combine(f.Config.ShowsDir, Show + ".banner.jpg")), "restore removed banner");
        Check.Equal(initialCatalog, File.ReadAllText(Path.Combine(f.Config.ShowsDir, Show + "-catalog.xml")), "restore reverted catalog");

        // Listing after restore shows both the original and the pre-restore backup.
        var after = BodyJson(await GetAsync(rt, "/artwork-portal/api/backups", lang: "en"));
        Check.Equal(2, after.GetProperty("count").GetInt32(), "backups count after restore");
        var afterItems = after.GetProperty("backups").EnumerateArray().ToList();
        Check.True(afterItems.Any(x => x.GetProperty("name").GetString() == backupName), "original backup still listed");
        var preEntry = afterItems.Single(x => x.GetProperty("action").GetString() == "pre-restore");
        Check.Equal(Show + "-catalog.xml," + Show + ".banner.jpg", string.Join(",", preEntry.GetProperty("files").EnumerateArray().Select(e => e.GetString())), "pre-restore entry saved current files");
        Check.Equal(0, preEntry.GetProperty("addedFiles").GetArrayLength(), "pre-restore entry creates nothing");

        var status = BodyJson(await GetAsync(rt, "/artwork-portal/api/status?refresh=1", lang: "en"));
        Check.Equal(2, status.GetProperty("backups").GetProperty("count").GetInt32(), "status backup count after restore");

        // Delete requires CSRF.
        var noCsrfDelete = await SendAsync(rt, Ctx("/artwork-portal/api/backups/delete", method: "POST", session: AuthedSession(),
            body: Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { name = backupName })),
            setup: c => c.Request.Headers["X-Portal-Lang"] = "en"));
        CheckJsonError(noCsrfDelete, 403, "Request refused (missing protection header)", "delete requires CSRF");

        // Validation through the API.
        var badDeleteName = await PostJsonAsync(rt, "/artwork-portal/api/backups/delete", JsonSerializer.Serialize(new { name = "../x" }), lang: "en");
        CheckJsonError(badDeleteName, 400, "Invalid backup name", "delete invalid name via API");
        var noDeleteName = await PostJsonAsync(rt, "/artwork-portal/api/backups/delete", "{}", lang: "en");
        CheckJsonError(noDeleteName, 400, "Invalid backup name", "delete missing name via API");
        var missingDelete = await PostJsonAsync(rt, "/artwork-portal/api/backups/delete", JsonSerializer.Serialize(new { name = "20990101-000000-upload-Show_10001-aa" }), lang: "en");
        CheckJsonError(missingDelete, 404, "Backup not found", "delete unknown via API");

        // Delete the original upload backup: the directory is removed, shows are untouched.
        var expectedDeletedBytes = Directory.GetFiles(Path.Combine(f.Config.BackupDir, backupName)).Sum(p => new FileInfo(p).Length);
        var deleted = await PostJsonAsync(rt, "/artwork-portal/api/backups/delete", JsonSerializer.Serialize(new { name = backupName }), lang: "en");
        Check.Equal(200, deleted.Response.StatusCode, "delete status");
        Check.Equal("application/json; charset=utf-8", deleted.Response.ContentType, "delete content-type");
        Check.Equal("no-store", deleted.Response.Headers.CacheControl.ToString(), "delete no-store");
        var delj = BodyJson(deleted);
        Check.Equal(true, delj.GetProperty("ok").GetBoolean(), "delete ok");
        Check.Equal("backup.deleted", delj.GetProperty("messageKey").GetString(), "delete messageKey");
        Check.Equal("Backup permanently deleted", delj.GetProperty("message").GetString(), "delete message");
        Check.Equal(backupName, delj.GetProperty("name").GetString(), "delete name");
        Check.Equal(Show, delj.GetProperty("base").GetString(), "delete base");
        Check.Equal(expectedDeletedBytes, delj.GetProperty("bytes").GetInt64(), "delete bytes");
        Check.False(Directory.Exists(Path.Combine(f.Config.BackupDir, backupName)), "delete removed backup dir");
        Check.Equal(initialCatalog, File.ReadAllText(Path.Combine(f.Config.ShowsDir, Show + "-catalog.xml")), "delete did not modify catalog");
        Check.False(File.Exists(Path.Combine(f.Config.ShowsDir, Show + ".banner.jpg")), "delete did not recreate banner");

        var afterDelete = BodyJson(await GetAsync(rt, "/artwork-portal/api/backups", lang: "en"));
        Check.Equal(1, afterDelete.GetProperty("count").GetInt32(), "backups count after delete");
        var remainingEntry = afterDelete.GetProperty("backups").EnumerateArray().Single();
        Check.Equal(preEntry.GetProperty("name").GetString(), remainingEntry.GetProperty("name").GetString(), "pre-restore backup remains after delete");
        var statusAfterDelete = BodyJson(await GetAsync(rt, "/artwork-portal/api/status?refresh=1", lang: "en"));
        Check.Equal(1, statusAfterDelete.GetProperty("backups").GetProperty("count").GetInt32(), "status backup count after delete");

        // Invalid manifest is reported as a 400 (restore and delete) and the folder is kept on delete.
        var invalidName = "20200101-000000-upload-Show_10001-zz";
        var invalidDir = Path.Combine(f.Config.BackupDir, invalidName);
        Directory.CreateDirectory(invalidDir);
        File.WriteAllText(Path.Combine(invalidDir, "manifest.json"), "{}");
        var invalidManifest = await PostJsonAsync(rt, "/artwork-portal/api/backups/restore", JsonSerializer.Serialize(new { name = invalidName }), lang: "en");
        CheckJsonError(invalidManifest, 400, "Backup manifest is invalid or incomplete", "restore invalid manifest via API");
        var invalidDelete = await PostJsonAsync(rt, "/artwork-portal/api/backups/delete", JsonSerializer.Serialize(new { name = invalidName }), lang: "en");
        CheckJsonError(invalidDelete, 400, "Backup manifest is invalid or incomplete", "delete invalid manifest via API");
        Check.True(Directory.Exists(invalidDir), "invalid manifest folder kept after refused delete");
        Directory.Delete(invalidDir, true);

        // Deleting the last backup works in French and empties the listing.
        var preName = preEntry.GetProperty("name").GetString()!;
        var frDeleted = await PostBytesAsync(rt, "/artwork-portal/api/backups/delete",
            Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { name = preName })), lang: "fr");
        Check.Equal(200, frDeleted.Response.StatusCode, "fr delete status");
        Check.Equal("Sauvegarde supprimée définitivement", BodyJson(frDeleted).GetProperty("message").GetString(), "fr delete message");
        Check.Equal(0, BodyJson(await GetAsync(rt, "/artwork-portal/api/backups", lang: "en")).GetProperty("count").GetInt32(), "no backups after deleting the last one");
    }

    private static async Task GridApi()
    {
        var f = Build("grid-api");
        var rt = f.Runtime;
        const string asset = "https://zpmc.tmsimg.com/assets/p1_e_v1_aa.jpg";

        var anonSug = await GetAsync(rt, "/artwork-portal/api/grid/suggestions?q=Bluey", authed: false, lang: "en");
        CheckJsonError(anonSug, 401, "Authentication required (NextPVR session)", "grid suggestions requires auth");
        var anonPreview = await GetAsync(rt, "/artwork-portal/api/grid/preview?url=" + Uri.EscapeDataString(asset), authed: false, lang: "en");
        CheckJsonError(anonPreview, 401, "Authentication required (NextPVR session)", "grid preview requires auth");

        // Missing database: available false with 200 and a localized reason.
        var missing = await GetAsync(rt, "/artwork-portal/api/grid/suggestions?q=Bluey", lang: "en");
        Check.Equal(200, missing.Response.StatusCode, "grid missing db status");
        Check.Equal("application/json; charset=utf-8", missing.Response.ContentType, "grid missing content-type");
        Check.Equal("no-store", missing.Response.Headers.CacheControl.ToString(), "grid suggestions no-store");
        var mj = BodyJson(missing);
        Check.Equal(false, mj.GetProperty("available").GetBoolean(), "grid missing available false");
        Check.Equal("grid.unavailable", mj.GetProperty("messageKey").GetString(), "grid missing messageKey");
        Check.Equal("TV guide unavailable (npvr.db3 missing or unreadable)", mj.GetProperty("message").GetString(), "grid missing message");
        Check.Equal(0, mj.GetProperty("suggestions").GetArrayLength(), "grid missing no suggestions");

        // Blank, missing or oversized query is rejected.
        var blank = await GetAsync(rt, "/artwork-portal/api/grid/suggestions?q=", lang: "en");
        CheckJsonError(blank, 400, "Invalid title for TV guide search", "grid blank title");
        var missingQ = await GetAsync(rt, "/artwork-portal/api/grid/suggestions", lang: "en");
        CheckJsonError(missingQ, 400, "Invalid title for TV guide search", "grid missing q");
        var longQ = await GetAsync(rt, "/artwork-portal/api/grid/suggestions?q=" + new string('a', 161), lang: "en");
        CheckJsonError(longQ, 400, "Invalid title for TV guide search", "grid long title");
        var blankFr = await GetAsync(rt, "/artwork-portal/api/grid/suggestions?q=", lang: "fr");
        CheckJsonError(blankFr, 400, "Titre invalide pour la recherche dans la grille TV", "grid blank title fr");

        // Preview validates the URL before any remote call.
        var badPreview = await GetAsync(rt, "/artwork-portal/api/grid/preview?url=" + Uri.EscapeDataString("https://evil.test/assets/x.jpg"), lang: "en");
        CheckJsonError(badPreview, 400, "Invalid TV guide image URL", "grid preview invalid host");
        var noUrl = await GetAsync(rt, "/artwork-portal/api/grid/preview", lang: "en");
        CheckJsonError(noUrl, 400, "Invalid TV guide image URL", "grid preview missing url");
        var httpUrl = await GetAsync(rt, "/artwork-portal/api/grid/preview?url=" + Uri.EscapeDataString("http://zpmc.tmsimg.com/assets/p1_e_v1_aa.jpg"), lang: "en");
        CheckJsonError(httpUrl, 400, "Invalid TV guide image URL", "grid preview http rejected");

        // With a database, suggestions are returned most frequent first, with a relative preview URL.
        var dbFixture = Build("grid-api-db");
        CreateGridDb(dbFixture.Config,
            ("Bluey_12345", asset, "2026-01-01 10:00:00"),
            ("Bluey S01E02", asset, "2026-01-02 10:00:00"),
            ("Bluey", "https://zpmc.tmsimg.com/assets/p2_e_v2_aa.jpg", "2026-01-03 10:00:00"));
        var dbRt = new PortalRuntime(dbFixture.Config);
        var ok = await GetAsync(dbRt, "/artwork-portal/api/grid/suggestions?q=Bluey", lang: "en");
        Check.Equal(200, ok.Response.StatusCode, "grid suggestions status");
        Check.Equal("application/json; charset=utf-8", ok.Response.ContentType, "grid suggestions content-type");
        var sj = BodyJson(ok);
        Check.Equal(true, sj.GetProperty("available").GetBoolean(), "grid suggestions available");
        var sugg = sj.GetProperty("suggestions");
        Check.Equal(2, sugg.GetArrayLength(), "grid suggestions count");
        Check.Equal(asset, sugg[0].GetProperty("url").GetString(), "grid most frequent first");
        Check.Equal(2, sugg[0].GetProperty("count").GetInt32(), "grid first count");
        Check.Equal("2026-01-02 10:00:00", sugg[0].GetProperty("lastSeen").GetString(), "grid first lastSeen");
        Check.Equal("api/grid/preview?url=" + Uri.EscapeDataString(asset), sugg[0].GetProperty("preview").GetString(), "grid preview URL is relative");
        Check.Equal("https://zpmc.tmsimg.com/assets/p2_e_v2_aa.jpg", sugg[1].GetProperty("url").GetString(), "grid second suggestion");

        // TVTV.ca artwork endpoints follow the same auth/validation contract.
        var anonTvtv = await GetAsync(rt, "/artwork-portal/api/tvtv/suggestions?q=Bluey", authed: false, lang: "en");
        CheckJsonError(anonTvtv, 401, "Authentication required (NextPVR session)", "tvtv suggestions requires auth");
        var anonTvtvPreview = await GetAsync(rt, "/artwork-portal/api/tvtv/preview?url=" + Uri.EscapeDataString(asset), authed: false, lang: "en");
        CheckJsonError(anonTvtvPreview, 401, "Authentication required (NextPVR session)", "tvtv preview requires auth");

        var missingTvtv = await GetAsync(rt, "/artwork-portal/api/tvtv/suggestions?q=Bluey", lang: "en");
        Check.Equal(200, missingTvtv.Response.StatusCode, "tvtv unconfigured status");
        Check.Equal("application/json; charset=utf-8", missingTvtv.Response.ContentType, "tvtv unconfigured content-type");
        Check.Equal("no-store", missingTvtv.Response.Headers.CacheControl.ToString(), "tvtv suggestions no-store");
        var tj = BodyJson(missingTvtv);
        Check.Equal(false, tj.GetProperty("available").GetBoolean(), "tvtv unconfigured available false");
        Check.Equal("tvtvArtwork.unavailable", tj.GetProperty("messageKey").GetString(), "tvtv unconfigured messageKey");
        Check.Equal("TVTV.ca XMLTV guide is missing or unreadable", tj.GetProperty("message").GetString(), "tvtv unconfigured message");
        Check.Equal(0, tj.GetProperty("suggestions").GetArrayLength(), "tvtv unconfigured no suggestions");

        var blankTvtv = await GetAsync(rt, "/artwork-portal/api/tvtv/suggestions?q=", lang: "en");
        CheckJsonError(blankTvtv, 400, "Invalid title for TVTV.ca search", "tvtv blank title");
        var blankTvtvFr = await GetAsync(rt, "/artwork-portal/api/tvtv/suggestions?q=", lang: "fr");
        CheckJsonError(blankTvtvFr, 400, "Titre invalide pour la recherche TVTV.ca", "tvtv blank title fr");
        var longTvtv = await GetAsync(rt, "/artwork-portal/api/tvtv/suggestions?q=" + new string('a', 161), lang: "en");
        CheckJsonError(longTvtv, 400, "Invalid title for TVTV.ca search", "tvtv long title");
        var badTvtvPreview = await GetAsync(rt, "/artwork-portal/api/tvtv/preview?url=" + Uri.EscapeDataString("https://evil.test/assets/x.jpg"), lang: "en");
        CheckJsonError(badTvtvPreview, 400, "Invalid TVTV.ca image URL", "tvtv preview invalid host");
    }

    private static async Task Language()
    {
        var f = Build("language");
        var rt = f.Runtime;

        async Task<string?> ErrorFor(Action<DefaultHttpContext>? setup)
        {
            var ctx = await SendAsync(rt, Ctx("/artwork-portal/api/show?base=Ghost", session: AuthedSession(), setup: setup));
            Check.Equal(404, ctx.Response.StatusCode, "localized error status");
            return BodyJson(ctx).GetProperty("error").GetString();
        }

        Check.Equal("Œuvre introuvable", await ErrorFor(null), "default language is French");
        Check.Equal("Œuvre introuvable", await ErrorFor(c => c.Request.Headers["X-Portal-Lang"] = "fr"), "explicit fr");
        Check.Equal("Show not found", await ErrorFor(c => c.Request.Headers["X-Portal-Lang"] = "en"), "explicit en");
        Check.Equal("Show not found", await ErrorFor(c => c.Request.Headers["X-Portal-Lang"] = "EN-gb"), "explicit en-GB");
        Check.Equal("Œuvre introuvable", await ErrorFor(c => c.Request.Headers["X-Portal-Lang"] = "fr-CA"), "explicit fr-CA");
        Check.Equal("Show not found", await ErrorFor(c => c.Request.Headers.AcceptLanguage = "en-US,en;q=0.9"), "Accept-Language en");
        Check.Equal("Œuvre introuvable", await ErrorFor(c => c.Request.Headers.AcceptLanguage = "de-DE,fr-CA;q=0.8"), "Accept-Language falls back to fr entry");
        Check.Equal("Show not found", await ErrorFor(c => c.Request.Headers.AcceptLanguage = "de-DE,en;q=0.5"), "Accept-Language picks en entry");
        Check.Equal("Œuvre introuvable", await ErrorFor(c => c.Request.Headers.AcceptLanguage = "de-DE"), "unknown Accept-Language → French default");
        Check.Equal("Show not found", await ErrorFor(c =>
        {
            c.Request.Headers["X-Portal-Lang"] = "en";
            c.Request.Headers.AcceptLanguage = "fr-CA";
        }), "X-Portal-Lang wins over Accept-Language");

        // Language applies inside mutation handlers too (validation error before any filesystem work).
        var uploadFr = await PostBytesAsync(rt, $"/artwork-portal/api/art?base={Uri.EscapeDataString(Show)}&kind=banner", new byte[200], lang: "fr");
        CheckJsonError(uploadFr, 415, "Format non reconnu. Utilisez JPEG, PNG, WebP ou GIF.", "mutation language fr");
        var uploadEn = await PostBytesAsync(rt, $"/artwork-portal/api/art?base={Uri.EscapeDataString(Show)}&kind=banner", new byte[200], lang: "en");
        CheckJsonError(uploadEn, 415, "Unrecognized format. Use JPEG, PNG, WebP or GIF.", "mutation language en");

        // The language AsyncLocal must not leak from the explicit header path into the next request.
        var after = await ErrorFor(null);
        Check.Equal("Œuvre introuvable", after, "language scope restored after request");
    }
}
