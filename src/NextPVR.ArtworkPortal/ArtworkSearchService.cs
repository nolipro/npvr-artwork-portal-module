using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace NextPVR.ArtworkPortal;

// Server-side TVmaze gateway; never accepts an arbitrary remote URL.
internal static class ArtworkSearchService
{
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    { Timeout = TimeSpan.FromSeconds(12) };
    private static string Get(IQueryCollection q, string key) => q.TryGetValue(key, out var value) ? value.ToString() : "";

    internal static async Task HandleAsync(HttpContext ctx, string endpoint, IQueryCollection query)
    {
        string remote;
        if (endpoint == "online/search")
        {
            var title = Get(query, "q").Trim();
            if (title.Length is < 1 or > 160) { ctx.Response.StatusCode = 400; return; }
            remote = "https://api.tvmaze.com/search/shows?q=" + Uri.EscapeDataString(title);
        }
        else if (endpoint == "online/images")
        {
            if (!int.TryParse(Get(query, "id"), out var id) || id < 1) { ctx.Response.StatusCode = 400; return; }
            remote = $"https://api.tvmaze.com/shows/{id}/images";
        }
        else
        {
            // Only TVmaze's known image host is allowed, with a restricted path.
            var raw = Get(query, "url");
            if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri) ||
                uri.Scheme != "https" ||
                !string.Equals(uri.Host, "static.tvmaze.com", StringComparison.OrdinalIgnoreCase) ||
                !uri.AbsolutePath.StartsWith("/uploads/images/", StringComparison.Ordinal) ||
                uri.UserInfo.Length != 0 || uri.Port != 443)
            { ctx.Response.StatusCode = 400; return; }
            remote = uri.GetLeftPart(UriPartial.Path);
        }
        try
        {
            using var response = await Client.GetAsync(remote, HttpCompletionOption.ResponseHeadersRead, ctx.RequestAborted);
            if (!response.IsSuccessStatusCode) { ctx.Response.StatusCode = (int)response.StatusCode; return; }
            var max = endpoint == "online/preview" ? 5_000_000 : 1_000_000;
            if (response.Content.Headers.ContentLength is long length && length > max)
            { ctx.Response.StatusCode = 413; return; }
            await using var stream = await response.Content.ReadAsStreamAsync(ctx.RequestAborted);
            using var memory = new System.IO.MemoryStream();
            var buffer = new byte[8192];
            int n;
            while ((n = await stream.ReadAsync(buffer.AsMemory(), ctx.RequestAborted)) > 0)
            {
                if (memory.Length + n > max) { ctx.Response.StatusCode = 413; return; }
                memory.Write(buffer, 0, n);
            }
            if (endpoint == "online/preview")
            {
                var type = response.Content.Headers.ContentType?.MediaType;
                if (type != "image/jpeg" && type != "image/png" && type != "image/webp")
                { ctx.Response.StatusCode = 415; return; }
                ctx.Response.ContentType = type;
            }
            else
            {
                try { using var json = JsonDocument.Parse(memory.ToArray()); }
                catch (JsonException) { ctx.Response.StatusCode = 502; return; }
                ctx.Response.ContentType = "application/json; charset=utf-8";
            }
            ctx.Response.Headers.CacheControl = "private, max-age=300";
            await ctx.Response.Body.WriteAsync(memory.ToArray(), ctx.RequestAborted);
        }
        catch (OperationCanceledException) when (!ctx.RequestAborted.IsCancellationRequested)
        { ctx.Response.StatusCode = 504; }
        catch (HttpRequestException)
        { ctx.Response.StatusCode = 502; }
    }
}
