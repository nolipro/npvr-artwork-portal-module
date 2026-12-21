using System.IO.Pipelines;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Adds a generic Artwork Portal entry to NextPVR's own web UI without modifying any file on
/// disk: a tile on NextPVR's home page and a link in the shared navigation bar. Responses for
/// the two small static assets are transformed in memory after NextPVR's authentication and
/// static-file middleware have handled them.
/// </summary>
public static class NextPvrUi
{
    private const string TileAnchor = "<page_header></page_header>";
    private const string TileMarker = "artwork-portal-tile";
    private const string StyleAnchor = "</head>";
    private const string PageHeaderScriptTag = "<script src=\"components/page-header.js\"></script>";
    private const string HeaderAnchor = "<li id=\"nav-help\" class=\"nav-item\">";
    private const string HeaderMarker = "id=\"nav-artwork-portal\"";
    private const string SettingsMarker = "id=\"nav-artwork-portal-settings\"";
    private const string LogoutMarker = "id=\"logout\"";
    private const string TileLink = "artwork-portal/index.html?v=" + PortalInfo.Version;

    // Vue compiles #app's innerHTML as its template and drops <style> blocks that live inside
    // #app, so the tile styles must stay in <head> (outside the Vue root element).
    private const string StyleFragment = """
<style id="artwork-portal-tile-style">
  .artwork-portal-tile-wrap { margin: 4px 0 22px; }
  .artwork-portal-tile {
    display: inline-flex; align-items: center; gap: 14px; max-width: 520px; padding: 13px 16px;
    border-radius: 12px; border: 1px solid #2b3b59; color: #e8eefb; text-decoration: none;
    background: linear-gradient(135deg, #16213a 0%, #101a2d 100%);
    box-shadow: 0 8px 22px rgba(0, 0, 0, .25); transition: border-color .15s ease, transform .15s ease;
  }
  .artwork-portal-tile:hover, .artwork-portal-tile:focus {
    color: #fff; text-decoration: none; border-color: #f5a524; transform: translateY(-1px);
  }
  .artwork-portal-tile-logo {
    width: 42px; height: 42px; flex: 0 0 42px; border-radius: 10px; display: grid; place-items: center;
    color: #1b1203; background: linear-gradient(135deg, #ffc45c, #f5a524);
  }
  .artwork-portal-tile-logo svg { width: 24px; height: 24px; }
  .artwork-portal-tile-text { display: flex; flex-direction: column; line-height: 1.25; }
  .artwork-portal-tile-text strong { font-size: 1rem; }
  .artwork-portal-tile-text small { margin-top: 3px; color: #93a3c0; font-size: .8rem; }
  .artwork-portal-tile-arrow { margin-left: 6px; color: #93a3c0; font-size: 1.1rem; }
</style>
""";

    private static readonly string TileFragment = $$"""
<div class="artwork-portal-tile-wrap">
  <a class="artwork-portal-tile" href="{{TileLink}}" aria-label="Artwork Portal">
    <span class="artwork-portal-tile-logo" aria-hidden="true">
      <svg width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="4" width="18" height="14" rx="2"/><path d="M3 14l5-5 4 4 3-3 6 6"/><circle cx="8.5" cy="8.5" r="1.4"/><path d="M8 21h8"/></svg>
    </span>
    <span class="artwork-portal-tile-text">
      <strong>Artwork Portal</strong>
      <small>Posters · Fanarts · Landscapes · Banners</small>
    </span>
    <span class="artwork-portal-tile-arrow" aria-hidden="true">→</span>
  </a>
</div>
""";

    private static readonly string NavItem =
        "<li id=\"nav-artwork-portal\" class=\"nav-item\">" +
        $"<a class=\"nav-link\" href=\"{TileLink}\">Artwork Portal</a></li>";

    private static readonly string SettingsItem =
        "<li>" +
        $"<a id=\"nav-artwork-portal-settings\" href=\"{TileLink}\">" +
        "<i class=\"fa fa-image fa-fw sidebar-icon\"></i>" +
        "<span class=\"sidebar-label\">Artwork Portal</span></a></li>";

    private enum Target
    {
        None,
        Html,
        PageHeaderJs,
    }

    public static IApplicationBuilder UseNextPvrUiIntegration(this IApplicationBuilder app)
    {
        return app.Use(async (ctx, next) =>
        {
            var target = ResolveTarget(ctx.Request);
            if (target == Target.None)
            {
                await next().ConfigureAwait(false);
                return;
            }

            // Ask NextPVR for the current, uncompressed representation of these two files so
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
                    ? TransformHtml(captured)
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

    internal static byte[] TransformHtml(byte[] body)
    {
        var text = Encoding.UTF8.GetString(body);
        var updated = text;
        var changed = false;

        if (!updated.Contains(TileMarker, StringComparison.Ordinal))
        {
            var tileIdx = updated.IndexOf(TileAnchor, StringComparison.Ordinal);
            if (tileIdx >= 0)
            {
                updated = updated.Insert(tileIdx + TileAnchor.Length, "\n" + TileFragment);
                var headIdx = updated.IndexOf(StyleAnchor, StringComparison.Ordinal);
                if (headIdx >= 0)
                    updated = updated.Insert(headIdx, StyleFragment + "\n");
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
        if (path.Equals("/index.html", StringComparison.OrdinalIgnoreCase)
            || path.Equals("/settings.html", StringComparison.OrdinalIgnoreCase)
            || path == "/")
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
