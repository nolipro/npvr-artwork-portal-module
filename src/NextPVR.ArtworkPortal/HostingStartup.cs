using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

[assembly: HostingStartup(typeof(NextPVR.ArtworkPortal.PortalHostingStartup))]

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Loaded by ASP.NET Core inside NextPVR's own process through
/// ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=NextPVR.ArtworkPortal.
/// </summary>
public sealed class PortalHostingStartup : IHostingStartup
{
    public void Configure(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services.TryAddSingleton<PortalRuntime>();
            services.AddHostedService<TvtvAutoUpdateService>();
            services.AddTransient<IStartupFilter, PortalStartupFilter>();
        });
    }
}

/// <summary>
/// Wraps NextPVR's Startup.Configure: next(app) runs NextPVR's pipeline first
/// (authentication, session, static files, MVC), then the portal middleware is appended.
/// </summary>
public sealed class PortalStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        return app =>
        {
            // Runs before NextPVR's own pipeline and buffers root HTML pages and the header
            // script so the Artwork Portal theme/nav link/sidebar entry can be injected in memory.
            app.UseNextPvrUiIntegration();
            next(app);
            app.Use(async (ctx, nextMw) =>
            {
                if (!IsPortalPath(ctx.Request.Path.Value))
                {
                    await nextMw().ConfigureAwait(false);
                    return;
                }
                var runtime = ctx.RequestServices.GetRequiredService<PortalRuntime>();
                await PortalMiddleware.HandleAsync(ctx, runtime).ConfigureAwait(false);
            });
        };
    }

    internal static bool IsPortalPath(string? path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        if (path == PortalInfo.BasePath) return true;
        return path.StartsWith(PortalInfo.BasePath + "/", StringComparison.Ordinal);
    }
}

public sealed class StaticAsset
{
    public required string ContentType { get; init; }
    public required byte[] Body { get; init; }
    public required bool IsIndex { get; init; }
}

/// <summary>Process-wide portal state: resolved configuration, services and embedded assets.</summary>
public sealed class PortalRuntime
{
    public PortalConfig Config { get; }
    public ThemePreference ThemePreference { get; }
    public LibraryService Library { get; }
    public MutationsService Mutations { get; }
    public GridSuggestionsService Grid { get; }
    public EpgSettings Epg { get; }
    public LocalXmltvSource LocalXmltv { get; }
    public TvtvNativeEpg Tvtv { get; }
    public GracenoteEpg Gracenote { get; }
    public NextPvrEpgAutoMapper EpgAutoMapper { get; }
    public TvtvArtworkService TvtvArtwork { get; }
    public XmltvArtworkService GracenoteArtwork { get; }
    public NextPvrArtworkService NextPvrArtwork { get; }
    public IReadOnlyDictionary<string, StaticAsset> Assets { get; }

    /// <summary>True when NPVR_THEME forces the original theme, ignoring the Settings choice.</summary>
    public bool ThemeEnvForced => !Config.ThemeEnabled;

    /// <summary>Effective theme: the Settings choice still applies only when NPVR_THEME allows it.</summary>
    public bool IsThemeEnabled => Config.ThemeEnabled && ThemePreference.Current == PortalTheme.Artwork;

    public PortalRuntime() : this(PortalConfig.Resolve())
    {
    }

    public PortalRuntime(PortalConfig config)
    {
        Config = config;
        ThemePreference = new ThemePreference(config.UserDataDir);
        Library = new LibraryService(config);
        Mutations = new MutationsService(config, Library);
        Grid = new GridSuggestionsService(config);
        Epg = new EpgSettings(config.UserDataDir);
        LocalXmltv = new LocalXmltvSource(Epg);
        Tvtv = new TvtvNativeEpg(config.UserDataDir);
        Gracenote = new GracenoteEpg(config.UserDataDir);
        EpgAutoMapper = new NextPvrEpgAutoMapper(config.UserDataDir, config.ReadOnly);
        TvtvArtwork = new TvtvArtworkService(config, Epg);
        GracenoteArtwork = new XmltvArtworkService(Epg.GracenoteXmltvPath, "gracenote");
        NextPvrArtwork = new NextPvrArtworkService(config);
        Assets = LoadAssets();
        config.LogResolved(IsThemeEnabled);
    }

    private static IReadOnlyDictionary<string, StaticAsset> LoadAssets()
    {
        var assets = new Dictionary<string, StaticAsset>(StringComparer.Ordinal);
        Add(assets, "index.html", "text/html; charset=utf-8", isIndex: true);
        Add(assets, "i18n.js", "application/javascript; charset=utf-8");
        Add(assets, "common.js", "application/javascript; charset=utf-8");
        Add(assets, "detail.js", "application/javascript; charset=utf-8");
        Add(assets, "app.js", "application/javascript; charset=utf-8");
        Add(assets, "epg.js", "application/javascript; charset=utf-8");
        Add(assets, "epg-nextpvr.js", "application/javascript; charset=utf-8");
        Add(assets, "epg-nextpvr.css", "text/css; charset=utf-8");
        Add(assets, "guide-badges.js", "application/javascript; charset=utf-8");
        Add(assets, "guide-badges.css", "text/css; charset=utf-8");
        Add(assets, "style.css", "text/css; charset=utf-8");
        Add(assets, "theme-nextpvr.css", "text/css; charset=utf-8");
        Add(assets, "favicon.svg", "image/svg+xml");
        Add(assets, "tmdb-logo-approved.svg", "image/svg+xml");
        return assets;
    }

    private static void Add(Dictionary<string, StaticAsset> assets, string name, string contentType, bool isIndex = false)
    {
        var asm = typeof(PortalRuntime).Assembly;
        var resourceName = $"NextPVR.ArtworkPortal.wwwroot.{name}";
        using var stream = asm.GetManifestResourceStream(resourceName);
        if (stream == null)
        {
            PortalLog.Warn($"embedded asset missing: {resourceName}");
            return;
        }
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        assets[name] = new StaticAsset { ContentType = contentType, Body = ms.ToArray(), IsIndex = isIndex };
    }
}

/// <summary>HTTP router and request handling for /artwork-portal/*, appended after NextPVR's pipeline.</summary>
public static class PortalMiddleware
{
    private const int MaxJsonBytes = 128 * 1024;
    private const string ContentSecurityPolicy =
        "default-src 'self'; img-src 'self' data: blob:; style-src 'self' 'unsafe-inline'; " +
        "script-src 'self'; connect-src 'self'; font-src 'self'; object-src 'none'; " +
        "base-uri 'none'; frame-ancestors 'none'; form-action 'self'";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static async Task HandleAsync(HttpContext ctx, PortalRuntime runtime)
    {
        var path = ctx.Request.Path.Value ?? "";
        var sub = path.Length > PortalInfo.BasePath.Length ? path[PortalInfo.BasePath.Length..] : "";
        var method = ctx.Request.Method;

        if (sub.Length == 0 || sub == "/")
        {
            ctx.Response.StatusCode = StatusCodes.Status302Found;
            ctx.Response.Headers.Location = PortalInfo.BasePath + "/index.html";
            ctx.Response.Headers.CacheControl = "no-store";
            return;
        }

        // NextPVR redirects unauthenticated .html requests to a RELATIVE "login.html?salt=...".
        // From /artwork-portal/index.html that resolves to /artwork-portal/login.html, which NextPVR
        // does not serve. Send the browser back to the real NextPVR login page.
        if (sub == "/login.html")
        {
            ctx.Response.StatusCode = StatusCodes.Status302Found;
            ctx.Response.Headers.Location = "../login.html" + ctx.Request.QueryString.Value;
            ctx.Response.Headers.CacheControl = "no-store";
            return;
        }

        if (!sub.StartsWith("/api/", StringComparison.Ordinal))
        {
            await ServeStaticAsync(ctx, runtime, sub, method).ConfigureAwait(false);
            return;
        }

        var started = Environment.TickCount64;
        using var _ = PortalI18n.UseLanguage(PortalI18n.ResolveRequest(ctx));
        try
        {
            await HandleApiAsync(ctx, runtime, sub["/api/".Length..], method).ConfigureAwait(false);
        }
        catch (HttpError e)
        {
            if (e.Status >= 500)
                PortalLog.Error($"{method} {path}: {e.Message}");
            await WriteErrorAsync(ctx, e.Status, e.Message).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
        {
            // client went away
        }
        catch (BadHttpRequestException e)
        {
            var status = e.StatusCode == StatusCodes.Status413PayloadTooLarge ? 413 : 400;
            var message = status == 413 ? PortalI18n.T("http.tooLarge") : PortalI18n.T("http.aborted");
            await WriteErrorAsync(ctx, status, message).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            PortalLog.Error($"unhandled error on {method} {path}", e);
            await WriteErrorAsync(ctx, 500, PortalI18n.T("error.internal")).ConfigureAwait(false);
        }
        finally
        {
            if (method != "GET" && method != "HEAD" && sub != "/api/art")
            {
                var status = ctx.Response.StatusCode;
                if (status >= 400)
                {
                    var ms = Environment.TickCount64 - started;
                    PortalLog.Warn($"[http] {method} {path} → {status} ({ms} ms)");
                }
            }
        }
    }

    // ---------- static assets ----------

    private static async Task ServeStaticAsync(HttpContext ctx, PortalRuntime runtime, string sub, string method)
    {
        if (sub.Length < 2 || sub[0] != '/' || sub.IndexOf('/', 1) >= 0
            || !runtime.Assets.TryGetValue(sub[1..], out var asset))
        {
            await WriteTextAsync(ctx, 404, "Not found").ConfigureAwait(false);
            return;
        }
        if (method != "GET" && method != "HEAD")
        {
            await WriteTextAsync(ctx, 405, "Method not allowed").ConfigureAwait(false);
            return;
        }

        ApplyBaseHeaders(ctx);
        ctx.Response.StatusCode = StatusCodes.Status200OK;
        ctx.Response.ContentType = asset.ContentType;
        ctx.Response.ContentLength = asset.Body.Length;
        ctx.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate, max-age=0";
        ctx.Response.Headers.Pragma = "no-cache";
        ctx.Response.Headers.Expires = "0";
        ctx.Response.Headers["CDN-Cache-Control"] = "no-store";
        ctx.Response.Headers["Cloudflare-CDN-Cache-Control"] = "no-store";
        if (asset.IsIndex)
        {
            ctx.Response.Headers.ContentSecurityPolicy = ContentSecurityPolicy;
        }
        if (method == "HEAD") return;
        try
        {
            await ctx.Response.Body.WriteAsync(asset.Body, ctx.RequestAborted).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
        {
        }
    }

    // ---------- API ----------

    private static async Task HandleApiAsync(HttpContext ctx, PortalRuntime runtime, string endpoint, string method)
    {
        if (endpoint == "me" && method == "GET")
        {
            await WriteJsonAsync(ctx, 200, new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["authed"] = IsAuthed(ctx),
                ["configured"] = true,
                ["readOnly"] = runtime.Config.ReadOnly,
            }).ConfigureAwait(false);
            return;
        }

        if (!IsAuthed(ctx))
            throw new HttpError(401, PortalI18n.T("http.authRequired"));

        var query = ctx.Request.Query;

        if (method is "GET" or "HEAD")
        {
            switch (endpoint)
            {
                case "epg/channels":
                    await EpgApi.ChannelsAsync(ctx, runtime.Epg).ConfigureAwait(false);
                    return;
                case "epg/logo":
                    await EpgApi.LogoAsync(ctx, query).ConfigureAwait(false);
                    return;
                case "epg/associations":
                    await WriteJsonAsync(ctx, 200, runtime.EpgAutoMapper.ListAssociations(runtime.Epg)).ConfigureAwait(false);
                    return;
                case "epg/config":
                    await WriteJsonAsync(ctx, 200, EpgApi.Status(runtime.Epg, runtime.Tvtv, runtime.Gracenote, runtime.EpgAutoMapper, query["source"].ToString(), runtime.LocalXmltv)).ConfigureAwait(false);
                    return;
                case "epg/providers":
                    await EpgApi.ProvidersAsync(ctx, runtime.Tvtv).ConfigureAwait(false);
                    return;
                case "epg/xmltv":
                    // XMLTV is available only to an authenticated portal session; it is
                    // intentionally not a public URL or an automatic NextPVR feed.
                    await EpgApi.DownloadAsync(ctx, runtime.Epg).ConfigureAwait(false);
                    return;
                case "tmdb/config":
                    await TmdbSettings.HandleGetAsync(ctx, runtime.Config.UserDataDir).ConfigureAwait(false);
                    return;
                case "tmdb/search":
                case "tmdb/images":
                case "tmdb/preview":
                    await TmdbSearchService.HandleAsync(ctx, runtime.Config.UserDataDir, endpoint, query).ConfigureAwait(false);
                    return;
                case "online/search":
                case "online/images":
                case "online/preview":
                    await ArtworkSearchService.HandleAsync(ctx, endpoint, query).ConfigureAwait(false);
                    return;
                case "grid/suggestions":
                    await runtime.Grid.HandleSuggestionsAsync(ctx, query).ConfigureAwait(false);
                    return;
                case "grid/preview":
                    await runtime.Grid.HandlePreviewAsync(ctx, query).ConfigureAwait(false);
                    return;
                case "tvtv/suggestions":
                    await runtime.TvtvArtwork.HandleSuggestionsAsync(ctx, query).ConfigureAwait(false);
                    return;
                case "tvtv/preview":
                    await runtime.TvtvArtwork.HandlePreviewAsync(ctx, query).ConfigureAwait(false);
                    return;
                case "gracenote/suggestions":
                    await runtime.GracenoteArtwork.HandleSuggestionsAsync(ctx, query).ConfigureAwait(false);
                    return;
                case "gracenote/preview":
                    await runtime.GracenoteArtwork.HandlePreviewAsync(ctx, query).ConfigureAwait(false);
                    return;
                case "nextpvr/artwork":
                    await runtime.NextPvrArtwork.HandleOptionsAsync(ctx, query).ConfigureAwait(false);
                    return;
                case "nextpvr/preview":
                    await runtime.NextPvrArtwork.HandlePreviewAsync(ctx, query).ConfigureAwait(false);
                    return;
                case "backups":
                    await WriteJsonAsync(ctx, 200, await runtime.Mutations.ListBackupsAsync().ConfigureAwait(false)).ConfigureAwait(false);
                    return;
                case "backups/thumbnail":
                    await runtime.Mutations.ServeBackupThumbnailAsync(ctx, LibraryService.QueryValue(query, "name")).ConfigureAwait(false);
                    return;
                case "diagnostics":
                    await WriteJsonAsync(ctx, 200, await DiagnosticsService.BuildAsync(runtime, ctx.RequestAborted).ConfigureAwait(false)).ConfigureAwait(false);
                    return;
                case "status":
                    await WriteJsonAsync(ctx, 200, await HandleStatusAsync(runtime, query).ConfigureAwait(false)).ConfigureAwait(false);
                    return;
                case "shows":
                    await WriteJsonAsync(ctx, 200, await runtime.Library.HandleShowsAsync(query).ConfigureAwait(false)).ConfigureAwait(false);
                    return;
                case "show":
                    await WriteJsonAsync(ctx, 200, await runtime.Library.HandleShowAsync(query).ConfigureAwait(false)).ConfigureAwait(false);
                    return;
                case "art":
                {
                    var baseName = LibraryService.QueryValue(query, "base") ?? "";
                    var kind = LibraryService.QueryValue(query, "kind") ?? "";
                    var wantThumb = LibraryService.QueryValue(query, "thumb") == "1";
                    var hasV = !string.IsNullOrEmpty(LibraryService.QueryValue(query, "v"));
                    await runtime.Library.ServeArtAsync(ctx, baseName, kind, wantThumb, hasV).ConfigureAwait(false);
                    return;
                }
                case "theme":
                    await WriteJsonAsync(ctx, 200, ThemeStateJson(runtime)).ConfigureAwait(false);
                    return;
            }
            throw new HttpError(404, PortalI18n.T("error.unknownEndpoint"));
        }

        if (method == "POST")
        {
            CheckCsrf(ctx);
            if (runtime.Config.ReadOnly)
                throw new HttpError(403, PortalI18n.T("http.readOnly"));
            switch (endpoint)
            {
                case "epg/config":
                    await EpgApi.SaveAsync(ctx, runtime.Epg, runtime.Tvtv, runtime.Gracenote, runtime.EpgAutoMapper, runtime.LocalXmltv).ConfigureAwait(false);
                    return;
                case "epg/refresh":
                    await EpgApi.RefreshAsync(ctx, runtime.Epg, runtime.Tvtv, runtime.Gracenote, runtime.LocalXmltv).ConfigureAwait(false);
                    return;
                case "epg/local/remove":
                    await EpgApi.RemoveLocalAsync(ctx, runtime.Epg, runtime.Tvtv,
                        runtime.Gracenote, runtime.EpgAutoMapper,
                        runtime.LocalXmltv).ConfigureAwait(false);
                    return;
                case "epg/import":
                    await EpgApi.ImportAsync(ctx, runtime.Epg).ConfigureAwait(false);
                    return;
                case "tmdb/config":
                    await TmdbSettings.HandlePostAsync(ctx, runtime.Config.UserDataDir).ConfigureAwait(false);
                    return;

                case "art":
                {
                    var maxMb = MaxUploadMb(runtime.Config);
                    var tooLarge = PortalI18n.T("mut.fileTooLarge", PortalI18n.Vars(("mb", maxMb)));
                    var declared = ctx.Request.ContentLength;
                    if (declared is > 0 && declared > runtime.Config.MaxUploadBytes)
                        throw new HttpError(413, tooLarge);
                    var buf = await ReadBodyAsync(ctx, runtime.Config.MaxUploadBytes, tooLarge).ConfigureAwait(false);
                    var baseName = LibraryService.QueryValue(query, "base") ?? "";
                    var kind = LibraryService.QueryValue(query, "kind") ?? "";
                    var result = await runtime.Mutations.HandleUploadAsync(baseName, kind, buf).ConfigureAwait(false);
                    var suffix = result.TryGetValue("catalogUpdated", out var cu) && cu is true ? " + catalog" : "";
                    PortalLog.Info($"[upload] {baseName} ({kind}) {buf.Length} {PortalLog.LogT("log.bytes")} → {LogMessage(result)}{suffix}");
                    await WriteJsonAsync(ctx, 200, result).ConfigureAwait(false);
                    return;
                }
                case "art/from-url":
                {
                    var body = await ReadJsonObjectAsync(ctx).ConfigureAwait(false);
                    var result = await runtime.Mutations.HandleImportUrlAsync(body).ConfigureAwait(false);
                    var baseName = body.TryGetValue("base", out var b) && b != null ? b : "";
                    var kind = body.TryGetValue("kind", out var k) && k != null ? k : "";
                    var url = body.TryGetValue("url", out var u) && u != null ? u : "";
                    if (url.Length > 160) url = url[..160];
                    PortalLog.Info($"[import-url] {baseName} ({kind}) ← {url} → {LogMessage(result)}");
                    await WriteJsonAsync(ctx, 200, result).ConfigureAwait(false);
                    return;
                }
                case "art/delete":
                {
                    var body = await ReadJsonObjectAsync(ctx).ConfigureAwait(false);
                    var result = await runtime.Mutations.HandleDeleteArtAsync(body).ConfigureAwait(false);
                    string target = PortalLog.LogT("log.lastFileDeleted");
                    if (result.TryGetValue("show", out var showObj) && showObj is Dictionary<string, object?> show
                        && show.TryGetValue("base", out var baseObj) && baseObj is string sb)
                    {
                        target = sb;
                    }
                    PortalLog.Info($"[delete-art] {target}");
                    await WriteJsonAsync(ctx, 200, result).ConfigureAwait(false);
                    return;
                }
                case "catalog":
                {
                    var body = await ReadJsonObjectAsync(ctx).ConfigureAwait(false);
                    var result = await runtime.Mutations.HandleCatalogAsync(body).ConfigureAwait(false);
                    var baseName = body.TryGetValue("base", out var b) && b != null ? b : "";
                    var action = body.TryGetValue("action", out var a) && a != null ? a : "";
                    PortalLog.Info($"[catalog:{action}] {baseName} → {LogMessage(result)}");
                    await WriteJsonAsync(ctx, 200, result).ConfigureAwait(false);
                    return;
                }
                case "cache/clear":
                {
                    var result = await runtime.Library.HandleClearCacheAsync().ConfigureAwait(false);
                    PortalLog.Info($"[cache] {LogMessage(result)}");
                    await WriteJsonAsync(ctx, 200, result).ConfigureAwait(false);
                    return;
                }
                case "backups/restore":
                {
                    var body = await ReadJsonObjectAsync(ctx).ConfigureAwait(false);
                    var name = body.TryGetValue("name", out var n) && n != null ? n.Trim() : "";
                    var result = await runtime.Mutations.HandleRestoreBackupAsync(name).ConfigureAwait(false);
                    PortalLog.Info($"[restore] {name} → {LogMessage(result)}");
                    await WriteJsonAsync(ctx, 200, result).ConfigureAwait(false);
                    return;
                }
                case "backups/delete":
                {
                    var body = await ReadJsonObjectAsync(ctx).ConfigureAwait(false);
                    var name = body.TryGetValue("name", out var n) && n != null ? n.Trim() : "";
                    var result = await runtime.Mutations.HandleDeleteBackupAsync(name).ConfigureAwait(false);
                    PortalLog.Info($"[delete-backup] {name} → {LogMessage(result)}");
                    await WriteJsonAsync(ctx, 200, result).ConfigureAwait(false);
                    return;
                }
                case "theme":
                {
                    var body = await ReadJsonObjectAsync(ctx).ConfigureAwait(false);
                    body.TryGetValue("theme", out var requested);
                    var normalized = PortalTheme.Normalize(requested);
                    if (normalized == null)
                        throw new HttpError(400, PortalI18n.T("theme.invalid"));
                    runtime.ThemePreference.Set(normalized);
                    PortalLog.Info(PortalLog.LogT("log.themeSelected",
                        PortalI18n.Vars(("theme", normalized))));
                    await WriteJsonAsync(ctx, 200, ThemeStateJson(runtime)).ConfigureAwait(false);
                    return;
                }
            }
            throw new HttpError(404, PortalI18n.T("error.unknownEndpoint"));
        }

        throw new HttpError(405, PortalI18n.T("error.methodNotAllowed"));
    }

    private static async Task<Dictionary<string, object?>> HandleStatusAsync(PortalRuntime runtime, IQueryCollection query)
    {
        Dictionary<string, object?>? stats = null;
        string? error = null;
        try
        {
            var scan = await runtime.Library.GetScanAsync(LibraryService.QueryValue(query, "refresh") == "1").ConfigureAwait(false);
            stats = scan.Stats.ToJson();
        }
        catch (Exception e)
        {
            error = e.Message;
        }

        Dictionary<string, object?> backups = new(StringComparer.Ordinal) { ["count"] = 0, ["bytes"] = 0L };
        try
        {
            backups = await runtime.Mutations.BackupStatsAsync().ConfigureAwait(false);
        }
        catch
        {
            // ignore, same as the original portal
        }

        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["version"] = PortalInfo.Version,
            ["readOnly"] = runtime.Config.ReadOnly,
            ["nextpvrUrl"] = runtime.Config.NextPvrUrl,
            ["showsDir"] = runtime.Config.ShowsDir,
            ["thumbsDir"] = runtime.Config.ThumbsDir,
            ["containerShows"] = runtime.Config.ContainerShows,
            ["maxUploadBytes"] = runtime.Config.MaxUploadBytes,
            ["tinyBytes"] = PortalConfig.TinyBytes,
            ["backups"] = backups,
            ["stats"] = stats,
            ["error"] = error,
            ["scannedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        };
    }

    private static Dictionary<string, object?> ThemeStateJson(PortalRuntime runtime)
        => new(StringComparer.Ordinal)
        {
            ["theme"] = runtime.ThemePreference.Current,
            ["enabled"] = runtime.IsThemeEnabled,
            ["envForced"] = runtime.ThemeEnvForced,
        };

    private static string LogMessage(Dictionary<string, object?> result)
    {
        var key = result.TryGetValue("messageKey", out var k) ? k as string : null;
        if (key == null) return "";
        var vars = result.TryGetValue("messageVars", out var v) ? v as IReadOnlyDictionary<string, object?> : null;
        return PortalLog.LogT(key, vars);
    }

    private static int MaxUploadMb(PortalConfig config)
        => (int)Math.Floor((double)config.MaxUploadBytes / 1048576.0 + 0.5);

    // ---------- auth / CSRF ----------

    public static bool IsAuthed(HttpContext ctx)
    {
        try
        {
            if (!ctx.Session.IsAvailable) return false;
            return ctx.Session.TryGetValue("session_authkey", out var value) && value is { Length: > 0 };
        }
        catch
        {
            return false;
        }
    }

    private static void CheckCsrf(HttpContext ctx)
    {
        if (ctx.Request.Headers["X-Portal-Action"].ToString() != "1")
            throw new HttpError(403, PortalI18n.T("http.csrfMissing"));

        var origin = ctx.Request.Headers.Origin.ToString();
        if (!string.IsNullOrEmpty(origin))
        {
            string? host = null;
            if (Uri.TryCreate(origin, UriKind.Absolute, out var uri))
            {
                host = uri.Authority;
            }
            if (!string.Equals(host, ctx.Request.Host.Value, StringComparison.OrdinalIgnoreCase))
                throw new HttpError(403, PortalI18n.T("http.badOrigin"));
        }
    }

    // ---------- body parsing ----------

    private static async Task<byte[]> ReadBodyAsync(HttpContext ctx, long limit, string tooLargeMessage)
    {
        if (ctx.Request.ContentLength is long declared && declared > limit)
            throw new HttpError(413, tooLargeMessage);

        using var ms = new MemoryStream();
        var buffer = new byte[64 * 1024];
        long total = 0;
        try
        {
            while (true)
            {
                var read = await ctx.Request.Body.ReadAsync(buffer.AsMemory(0, buffer.Length), ctx.RequestAborted).ConfigureAwait(false);
                if (read <= 0) break;
                total += read;
                if (total > limit)
                    throw new HttpError(413, tooLargeMessage);
                ms.Write(buffer, 0, read);
            }
        }
        catch (HttpError)
        {
            throw;
        }
        catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (BadHttpRequestException e)
        {
            if (e.StatusCode == StatusCodes.Status413PayloadTooLarge)
                throw new HttpError(413, tooLargeMessage);
            throw new HttpError(400, PortalI18n.T("http.aborted"));
        }
        catch (IOException)
        {
            throw new HttpError(400, PortalI18n.T("http.aborted"));
        }
        return ms.ToArray();
    }

    private static async Task<Dictionary<string, string?>> ReadJsonObjectAsync(HttpContext ctx)
    {
        var buf = await ReadBodyAsync(ctx, MaxJsonBytes, PortalI18n.T("http.tooLarge")).ConfigureAwait(false);
        var body = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (buf.Length == 0) return body;
        try
        {
            using var doc = JsonDocument.Parse(buf);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return body;
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                body[prop.Name] = prop.Value.ValueKind == JsonValueKind.String ? prop.Value.GetString() : null;
            }
        }
        catch (JsonException)
        {
            throw new HttpError(400, PortalI18n.T("http.invalidJson"));
        }
        return body;
    }

    // ---------- responses ----------

    private static void ApplyBaseHeaders(HttpContext ctx)
    {
        ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
        ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
        ctx.Response.Headers["X-Frame-Options"] = "DENY";
    }

    private static async Task WriteErrorAsync(HttpContext ctx, int status, string message)
    {
        if (ctx.Response.HasStarted)
        {
            ctx.Abort();
            return;
        }
        try
        {
            await WriteJsonAsync(ctx, status, new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["error"] = message,
            }).ConfigureAwait(false);
        }
        catch (Exception)
        {
            ctx.Abort();
        }
    }

    private static async Task WriteJsonAsync(HttpContext ctx, int status, object payload)
    {
        if (ctx.Response.HasStarted) return;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, payload.GetType(), JsonOpts);
        ApplyBaseHeaders(ctx);
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/json; charset=utf-8";
        ctx.Response.ContentLength = bytes.Length;
        ctx.Response.Headers.CacheControl = "no-store";
        if (status == 413)
        {
            ctx.Response.Headers.Connection = "close";
        }
        if (HttpMethods.IsHead(ctx.Request.Method)) return;
        try
        {
            await ctx.Response.Body.WriteAsync(bytes, ctx.RequestAborted).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
        {
        }
        catch (IOException)
        {
            // client disconnected
        }
    }

    private static async Task WriteTextAsync(HttpContext ctx, int status, string text)
    {
        var bytes = PortalUtil.Utf8NoBom.GetBytes(text);
        ApplyBaseHeaders(ctx);
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        ctx.Response.ContentLength = bytes.Length;
        if (HttpMethods.IsHead(ctx.Request.Method)) return;
        try
        {
            await ctx.Response.Body.WriteAsync(bytes, ctx.RequestAborted).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
        {
        }
        catch (IOException)
        {
        }
    }
}
