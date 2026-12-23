using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace NextPVR.ArtworkPortal;

internal static class TmdbSettings
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(12) };
    private static readonly object Gate = new();
    private static string FilePath => Path.Combine(
        Environment.GetEnvironmentVariable("NEXTPVR_DATADIR_USERDATA") ?? "/config/",
        "artwork-portal", "tmdb-token.txt");
    private static string EnvToken => Environment.GetEnvironmentVariable("TMDB_READ_ACCESS_TOKEN")?.Trim() ?? "";

    internal static string ReadToken()
    {
        if (EnvToken.Length > 0) return EnvToken;
        lock (Gate)
        {
            try { return File.Exists(FilePath) ? File.ReadAllText(FilePath).Trim() : ""; }
            catch (IOException) { return ""; }
            catch (UnauthorizedAccessException) { return ""; }
        }
    }
    private static async Task Json(HttpContext ctx, int status, object data)
    {
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/json; charset=utf-8";
        ctx.Response.Headers.CacheControl = "no-store";
        await JsonSerializer.SerializeAsync(ctx.Response.Body, data, cancellationToken: ctx.RequestAborted);
    }
    internal static Task HandleGetAsync(HttpContext ctx) => Json(ctx, 200, new
    {
        configured = ReadToken().Length > 0,
        managedByEnvironment = EnvToken.Length > 0,
        webConfigurationEnabled = Environment.GetEnvironmentVariable("PORTAL_ALLOW_TMDB_WEB_CONFIG") == "1" &&
                                  !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PORTAL_TMDB_ADMIN_KEY"))
    });

    internal static async Task HandlePostAsync(HttpContext ctx)
    {
        // Portal authentication alone is not verified to imply administrator privileges.
        // Deny web token mutations by default until an explicit operator opt-in.
        if (Environment.GetEnvironmentVariable("PORTAL_ALLOW_TMDB_WEB_CONFIG") != "1")
        { await Json(ctx, 403, new { error = "TMDB web configuration disabled by administrator" }); return; }

        // Separate administrator secret: NextPVR session_authkey alone is not an admin role.
        var configured = Environment.GetEnvironmentVariable("PORTAL_TMDB_ADMIN_KEY") ?? "";
        var supplied = ctx.Request.Headers["X-Portal-Tmdb-Admin"].ToString();
        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(configured));
        var actualHash = SHA256.HashData(Encoding.UTF8.GetBytes(supplied));
        if (configured.Length < 24 || supplied.Length == 0 ||
            !CryptographicOperations.FixedTimeEquals(expectedHash, actualHash))
        { await Json(ctx, 403, new { error = "Administrator authorization required" }); return; }
        if (EnvToken.Length > 0)
        {
            await Json(ctx, 409, new { error = "TMDB is managed by Docker environment" }); return;
        }
        if (ctx.Request.ContentLength is > 8192)
        { await Json(ctx, 413, new { error = "Request too large" }); return; }
        JsonDocument data;
        try { data = await JsonDocument.ParseAsync(ctx.Request.Body, cancellationToken: ctx.RequestAborted); }
        catch (JsonException) { await Json(ctx, 400, new { error = "Invalid JSON" }); return; }
        using (data)
        {
            var obj = data.RootElement;
            if (obj.ValueKind != JsonValueKind.Object)
            { await Json(ctx, 400, new { error = "Invalid request" }); return; }
            var action = obj.TryGetProperty("action", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() : "save";
            if (action == "remove")
            {
                lock (Gate) { if (File.Exists(FilePath)) File.Delete(FilePath); }
                await Json(ctx, 200, new { configured = false, managedByEnvironment = false }); return;
            }
            var token = obj.TryGetProperty("token", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()?.Trim() ?? "" : "";
            if (token.Length < 30 || token.Length > 4096 || token.Contains('\n') || token.Contains('\r'))
            { await Json(ctx, 400, new { error = "Invalid TMDB token" }); return; }
            // Validate the token before saving it.
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.themoviedb.org/3/authentication");
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var response = await Client.SendAsync(req, ctx.RequestAborted);
                if (!response.IsSuccessStatusCode)
                { await Json(ctx, 400, new { error = "TMDB rejected the token" }); return; }
            }
            catch (HttpRequestException) { await Json(ctx, 502, new { error = "TMDB unavailable" }); return; }
            catch (OperationCanceledException) when (!ctx.RequestAborted.IsCancellationRequested)
            { await Json(ctx, 504, new { error = "TMDB timeout" }); return; }
            lock (Gate)
            {
                var directory = Path.GetDirectoryName(FilePath)!;
                var newDirectory = !Directory.Exists(directory);
                Directory.CreateDirectory(directory);
                if (newDirectory && OperatingSystem.IsLinux())
                    File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                // Write to a temporary file, restrict permissions, then replace atomically.
                var temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(temp, token);
                    if (OperatingSystem.IsLinux())
                        File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                    File.Move(temp, FilePath, true);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            await Json(ctx, 200, new { configured = true, managedByEnvironment = false });
        }
    }
}
