using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace NextPVR.ArtworkPortal;

internal static class TmdbSearchService
{
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    { Timeout = TimeSpan.FromSeconds(15) };
    private static string Get(IQueryCollection q, string key) => q.TryGetValue(key, out var value) ? value.ToString() : "";
    internal static async Task HandleAsync(HttpContext ctx, string userDataDir, string endpoint, IQueryCollection query)
    {
        var token = TmdbSettings.ReadToken(userDataDir);
        if (string.IsNullOrWhiteSpace(token)) { ctx.Response.StatusCode = 503; return; }
        string remote;
        if (endpoint == "tmdb/search")
        {
            var title = Get(query, "q").Trim();
            if (title.Length is < 1 or > 160) { ctx.Response.StatusCode = 400; return; }
            remote = "https://api.themoviedb.org/3/search/multi?include_adult=false&language=fr-CA&query=" + Uri.EscapeDataString(title);
        }
        else if (endpoint == "tmdb/images")
        {
            var type = Get(query, "type");
            if (type != "movie" && type != "tv") { ctx.Response.StatusCode = 400; return; }
            if (!int.TryParse(Get(query, "id"), out var id) || id < 1) { ctx.Response.StatusCode = 400; return; }
            remote = $"https://api.themoviedb.org/3/{type}/{id}/images?include_image_language=fr,en,null";
        }
        else
        {
            var path = Get(query, "path");
            if (path.Length < 5 || path.Length > 180 || path[0] != '/' ||
                !System.Text.RegularExpressions.Regex.IsMatch(path, @"^/[a-zA-Z0-9_-]+\.(jpg|png|webp)$"))
            { ctx.Response.StatusCode = 400; return; }
            remote = "https://image.tmdb.org/t/p/w342" + path;
        }
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, remote);
            if (endpoint != "tmdb/preview") req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
            using var response = await Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ctx.RequestAborted);
            if (!response.IsSuccessStatusCode) { ctx.Response.StatusCode = (int)response.StatusCode; return; }
            var max = endpoint == "tmdb/preview" ? 5_000_000 : 1_000_000;
            if (response.Content.Headers.ContentLength is long size && size > max) { ctx.Response.StatusCode = 413; return; }
            await using var stream = await response.Content.ReadAsStreamAsync(ctx.RequestAborted);
            using var buffer = new System.IO.MemoryStream();
            var chunk = new byte[8192]; int count;
            while ((count = await stream.ReadAsync(chunk.AsMemory(), ctx.RequestAborted)) > 0)
            {
                if (buffer.Length + count > max) { ctx.Response.StatusCode = 413; return; }
                buffer.Write(chunk, 0, count);
            }
            if (endpoint == "tmdb/preview")
            {
                var mime = response.Content.Headers.ContentType?.MediaType;
                if (mime != "image/jpeg" && mime != "image/png" && mime != "image/webp")
                { ctx.Response.StatusCode = 415; return; }
                ctx.Response.ContentType = mime;
            }
            else
            {
                try { using var doc = JsonDocument.Parse(buffer.ToArray()); }
                catch (JsonException) { ctx.Response.StatusCode = 502; return; }
                ctx.Response.ContentType = "application/json; charset=utf-8";
            }
            ctx.Response.Headers.CacheControl = "private, max-age=300";
            await ctx.Response.Body.WriteAsync(buffer.ToArray(), ctx.RequestAborted);
        }
        catch (OperationCanceledException) when (!ctx.RequestAborted.IsCancellationRequested) { ctx.Response.StatusCode = 504; }
        catch (HttpRequestException) { ctx.Response.StatusCode = 502; }
    }
}
