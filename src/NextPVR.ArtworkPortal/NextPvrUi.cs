using System.IO.Pipelines;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Adds Artwork Portal links and the optional palette theme to NextPVR's own web UI without
/// modifying any file on disk: an entry in the shared top navigation bar, an entry in the
/// Settings page's left sidebar, and a stylesheet link in every root HTML page. Responses for
/// those static assets are transformed in memory after NextPVR's authentication and static-file
/// middleware have handled them.
/// </summary>
public static class NextPvrUi
{
    private const string PageHeaderScriptTag = "<script src=\"components/page-header.js\"></script>";
    private const string HeaderAnchor = "<li id=\"nav-help\" class=\"nav-item\">";
    private const string HeaderMarker = "id=\"nav-artwork-portal\"";
    private const string SettingsMarker = "id=\"nav-artwork-portal-settings\"";
    private const string LogoutMarker = "id=\"logout\"";
    private const string ThemeMarker = "id=\"nextpvr-theme\"";
    private const string PortalLink = "artwork-portal/index.html?v=" + PortalInfo.Version;
    private const string ThemeLink =
        "<link id=\"nextpvr-theme\" rel=\"stylesheet\" href=\"artwork-portal/theme-nextpvr.css?v=" +
        PortalInfo.Version + "\">";

    private static readonly string NavItem =
        "<li id=\"nav-artwork-portal\" class=\"nav-item\">" +
        $"<a class=\"nav-link\" href=\"{PortalLink}\">Artwork Portal</a></li>";

    private static readonly string SettingsItem =
        "<li>" +
        $"<a id=\"nav-artwork-portal-settings\" href=\"{PortalLink}\">" +
        "<i class=\"fa fa-image fa-fw sidebar-icon\"></i>" +
        "<span class=\"sidebar-label\">Artwork Portal</span></a></li>";

    private enum Target
    {
        None,
        Html,
        PageHeaderJs,
    }

    public static IApplicationBuilder UseNextPvrUiIntegration(this IApplicationBuilder app, bool? themeEnabled = null)
    {
        return app.Use(async (ctx, next) =>
        {
            var target = ResolveTarget(ctx.Request);
            if (target == Target.None)
            {
                await next().ConfigureAwait(false);
                return;
            }

            // Theme injection follows the runtime configuration (NPVR_THEME). Tests may pass an
            // explicit override, and a missing runtime falls back to the default (enabled).
            var injectTheme = themeEnabled
                ?? ctx.RequestServices?.GetService<PortalRuntime>()?.Config.ThemeEnabled
                ?? true;

            // Ask NextPVR for the current, uncompressed representation of these files so
            // runtime injection is not bypassed by response compression or conditional caching.
            var requestHeaders = ctx.Request.Headers;
            requestHeaders.Remove("Accept-Encoding");
            requestHeaders.Remove("If-None-Match");
            requestHeaders.Remove("If-Modified-Since");
            requestHeaders.Remove("If-Range");
            requestHeaders.Remove("Range");

            var originalFeature = ctx.Features.Get<IHttpResponseBodyFeature>();
            if (originalFeature == null)
            {
                await next().ConfigureAwait(false);
                return;
            }

            using var buffer = new MemoryStream();
            ctx.Features.Set<IHttpResponseBodyFeature>(new BufferingBodyFeature(originalFeature, buffer));
            try
            {
                await next().ConfigureAwait(false);
            }
            finally
            {
                ctx.Features.Set(originalFeature);
            }

            var captured = buffer.ToArray();
            var output = captured;
            var contentType = ctx.Response.ContentType ?? "";
            var contentEncoding = ctx.Response.Headers.ContentEncoding.ToString();
            if (ctx.Response.StatusCode == StatusCodes.Status200OK
                && string.IsNullOrEmpty(contentEncoding)
                && MatchesContentType(target, contentType))
            {
                var transformed = target == Target.Html
                    ? TransformHtml(captured, injectTheme)
                    : TransformPageHeader(captured);
                if (!transformed.AsSpan().SequenceEqual(captured))
                {
                    output = transformed;
                    ctx.Response.ContentLength = output.Length;
                    ctx.Response.Headers.ContentLength = output.Length;
                    ApplyNoCacheHeaders(ctx.Response);
                }
            }

            if (output.Length > 0)
            {
                try
                {
                    await originalFeature.Stream.WriteAsync(output, ctx.RequestAborted).ConfigureAwait(false);
                    await originalFeature.Stream.FlushAsync(ctx.RequestAborted).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
                {
                    // client went away
                }
                catch (IOException)
                {
                    ctx.Abort();
                }
            }
        });
    }

    internal static byte[] TransformHtml(byte[] body, bool themeEnabled = true)
    {
        var text = Encoding.UTF8.GetString(body);
        var updated = text;
        var changed = false;

        if (themeEnabled && !updated.Contains(ThemeMarker, StringComparison.Ordinal))
        {
            var headIdx = updated.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
            if (headIdx >= 0)
            {
                updated = updated.Insert(headIdx, "    " + ThemeLink + "\n");
                changed = true;
            }
        }

        if (!updated.Contains(SettingsMarker, StringComparison.Ordinal))
        {
            var logoutIdx = updated.IndexOf(LogoutMarker, StringComparison.Ordinal);
            if (logoutIdx >= 0)
            {
                var liIdx = updated.LastIndexOf("<li>", logoutIdx, StringComparison.Ordinal);
                if (liIdx >= 0)
                {
                    updated = updated.Insert(liIdx, SettingsItem + "\n                        ");
                    changed = true;
                }
            }
        }

        var versionedScript = $"<script src=\"components/page-header.js?v={PortalInfo.Version}\"></script>";
        if (updated.Contains(PageHeaderScriptTag, StringComparison.Ordinal))
        {
            updated = updated.Replace(PageHeaderScriptTag, versionedScript, StringComparison.Ordinal);
            changed = true;
        }

        return changed ? Encoding.UTF8.GetBytes(updated) : body;
    }

    internal static byte[] TransformPageHeader(byte[] body)
    {
        var text = Encoding.UTF8.GetString(body);
        if (text.Contains(HeaderMarker, StringComparison.Ordinal)) return body;
        var idx = text.IndexOf(HeaderAnchor, StringComparison.Ordinal);
        if (idx < 0) return body;
        var updated = text[..idx] + NavItem + text[idx..];
        return Encoding.UTF8.GetBytes(updated);
    }

    private static Target ResolveTarget(HttpRequest request)
    {
        if (!HttpMethods.IsGet(request.Method)) return Target.None;
        var path = request.Path.Value ?? "";
        // Root-level NextPVR pages only: /artwork-portal/* and asset subfolders are excluded.
        if (path == "/")
            return Target.Html;
        if (path.StartsWith('/')
            && path.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
            && path.IndexOf('/', 1) < 0)
            return Target.Html;
        if (path.Equals("/components/page-header.js", StringComparison.OrdinalIgnoreCase))
            return Target.PageHeaderJs;
        return Target.None;
    }

    private static void ApplyNoCacheHeaders(HttpResponse response)
    {
        response.Headers.CacheControl = "no-store, no-cache, must-revalidate, max-age=0";
        response.Headers.Pragma = "no-cache";
        response.Headers.Expires = "0";
        response.Headers["CDN-Cache-Control"] = "no-store";
        response.Headers["Cloudflare-CDN-Cache-Control"] = "no-store";
        response.Headers.Remove("ETag");
        response.Headers.Remove("Last-Modified");
        response.Headers.Remove("Content-Encoding");
    }

    private static bool MatchesContentType(Target target, string contentType)
    {
        if (target == Target.Html)
            return contentType.Contains("text/html", StringComparison.OrdinalIgnoreCase);
        return contentType.Contains("javascript", StringComparison.OrdinalIgnoreCase)
            || contentType.Contains("ecmascript", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Captures static-file writes (including SendFileAsync) in memory so the response can be
    /// transformed before it is sent. Headers are left untouched until the wrapper is removed.
    /// </summary>
    private sealed class BufferingBodyFeature : IHttpResponseBodyFeature
    {
        private readonly IHttpResponseBodyFeature _inner;
        private readonly MemoryStream _buffer;
        private readonly PipeWriter _writer;

        public BufferingBodyFeature(IHttpResponseBodyFeature inner, MemoryStream buffer)
        {
            _inner = inner;
            _buffer = buffer;
            _writer = PipeWriter.Create(buffer, new StreamPipeWriterOptions(leaveOpen: true));
        }

        public Stream Stream => _buffer;
        public PipeWriter Writer => _writer;
        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task CompleteAsync() => Task.CompletedTask;
        public void DisableBuffering() { }

        public async Task SendFileAsync(string path, long offset, long? count, CancellationToken cancellationToken = default)
        {
            await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (offset > 0) fs.Seek(offset, SeekOrigin.Begin);
            var remaining = count ?? Math.Max(0, fs.Length - offset);
            var chunk = new byte[64 * 1024];
            while (remaining > 0)
            {
                var read = await fs.ReadAsync(chunk.AsMemory(0, (int)Math.Min(chunk.Length, remaining)),
                    cancellationToken).ConfigureAwait(false);
                if (read <= 0) break;
                await _buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                remaining -= read;
            }
        }
    }
}
