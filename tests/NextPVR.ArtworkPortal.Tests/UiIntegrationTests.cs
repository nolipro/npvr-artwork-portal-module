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
        tests.Add(("ui.settings-sidebar-transform", SettingsSidebarTransform));
        tests.Add(("ui.page-header-transform", PageHeaderTransform));
        tests.Add(("ui.response-capture-transform", ResponseCaptureTransform));
        tests.Add(("ui.response-capture-compression-cache", ResponseCaptureWithCompressionAndCache));
    }

    private static Task IndexTransform()
    {
        var html = Encoding.UTF8.GetBytes("<!doctype html><html><head><title>NextPVR</title></head><body><div id=\"app\">\n<page_header></page_header>\n<h4>Available Storage</h4></div><script src=\"components/page-header.js\"></script></body></html>");
        var once = NextPvrUi.TransformHtml(html);
        var text = Encoding.UTF8.GetString(once);
        Check.False(text.Contains("artwork-portal-tile", StringComparison.Ordinal), "no home-page tile injected");
        Check.Contains("<script src=\"components/page-header.js?v=" + PortalInfo.Version + "\"></script>", text, "page-header script cache-busted");

        var twice = NextPvrUi.TransformHtml(once);
        Check.True(twice.AsSpan().SequenceEqual(once), "index transform is idempotent");

        var unrelated = Encoding.UTF8.GetBytes("<html><body>no marker</body></html>");
        Check.True(NextPvrUi.TransformHtml(unrelated).AsSpan().SequenceEqual(unrelated), "unrelated HTML unchanged");
        return Task.CompletedTask;
    }

    private static Task SettingsSidebarTransform()
    {
        var html = Encoding.UTF8.GetBytes("<!doctype html><html><head><title>Settings</title></head><body><div id=\"app\"><nav id=\"sidebar\"><ul class=\"list-unstyled components\"><li><a id=\"showEPG\" href=\"#\"><span class=\"sidebar-label\">Guide</span></a></li><li><a id=\"logout\" href=\"#\"><span class=\"sidebar-label\">Logout</span></a></li></ul></nav></div><script src=\"components/page-header.js\"></script></body></html>");
        var once = NextPvrUi.TransformHtml(html);
        var text = Encoding.UTF8.GetString(once);
        Check.Contains("id=\"nav-artwork-portal-settings\"", text, "settings link injected");
        Check.Contains("href=\"artwork-portal/index.html?v=" + PortalInfo.Version + "\"", text, "settings link target");
        var linkAt = text.IndexOf("id=\"nav-artwork-portal-settings\"", StringComparison.Ordinal);
        var logoutAt = text.IndexOf("id=\"logout\"", StringComparison.Ordinal);
        Check.True(linkAt > 0 && logoutAt > linkAt, "settings link placed before Logout");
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
        var content = Encoding.UTF8.GetBytes("<!doctype html><html><body><div id=\"app\"><page_header></page_header><h4>Available Storage</h4></div><script src=\"components/page-header.js\"></script></body></html>");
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

        var ctx = new DefaultHttpContext();
        ctx.Request.Method = "GET";
        ctx.Request.Path = "/index.html";
        var original = new MemoryBodyFeature();
        ctx.Features.Set<IHttpResponseBodyFeature>(original);
        ctx.RequestServices = sp;
        await pipeline(ctx);

        var text = Encoding.UTF8.GetString(original.Memory.ToArray());
        Check.Equal(200, ctx.Response.StatusCode, "status preserved");
        Check.Contains("components/page-header.js?v=" + PortalInfo.Version, text, "captured HTML transformed");
        Check.Equal(Encoding.UTF8.GetByteCount(text), (int)(ctx.Response.ContentLength ?? -1), "content length updated");
        Check.Contains("no-store", ctx.Response.Headers.CacheControl.ToString(), "cache-control set");
        Check.Equal("no-store", ctx.Response.Headers["Cloudflare-CDN-Cache-Control"].ToString(), "Cloudflare no-store");

        // Non-target paths pass through untouched.
        var passthrough = new DefaultHttpContext();
        passthrough.Request.Method = "GET";
        passthrough.Request.Path = "/other.html";
        var other = new MemoryBodyFeature();
        passthrough.Features.Set<IHttpResponseBodyFeature>(other);
        passthrough.RequestServices = sp;
        await pipeline(passthrough);
        Check.True(other.Memory.ToArray().AsSpan().SequenceEqual(content), "other path response passed through untouched");
    }

    private static async Task ResponseCaptureWithCompressionAndCache()
    {
        var content = Encoding.UTF8.GetBytes("<!doctype html><html><body><div id=\"app\">\n<page_header></page_header>\n<h4>Available Storage</h4></div><script src=\"components/page-header.js\"></script></body></html>");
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
        Check.Contains("components/page-header.js?v=" + PortalInfo.Version, Encoding.UTF8.GetString(original.Memory.ToArray()), "transform applied despite compression/cache headers");
        Check.Contains("no-store", ctx.Response.Headers.CacheControl.ToString(), "cache-control set");
        Check.Equal("no-store", ctx.Response.Headers["Cloudflare-CDN-Cache-Control"].ToString(), "Cloudflare no-store");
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
