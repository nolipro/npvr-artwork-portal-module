using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;

namespace NextPVR.ArtworkPortal;

internal static class TmdbSettings
{
    private const int MaxFailedAttempts = 5;
    private const long LockoutMs = 5 * 60 * 1000;
    private const int MaxRequestBodyBytes = 8192;
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(12) };
    private static readonly object Gate = new();
    private static readonly object AttemptGate = new();
    private static readonly Dictionary<string, AttemptState> Attempts = new(StringComparer.Ordinal);

    private sealed class AttemptState
    {
        public int Failures;
        public long LockedUntil;
    }

    private static string TokenFilePath(string userDataDir) => Path.Combine(userDataDir, "artwork-portal", "tmdb-token.txt");
    private static string EnvToken => Environment.GetEnvironmentVariable("TMDB_READ_ACCESS_TOKEN")?.Trim() ?? "";
    private static string LegacyAdminKey => Environment.GetEnvironmentVariable("PORTAL_TMDB_ADMIN_KEY") ?? "";
    private static bool LegacyWebConfigEnabled =>
        Environment.GetEnvironmentVariable("PORTAL_ALLOW_TMDB_WEB_CONFIG") == "1" &&
        LegacyAdminKey.Length >= 24;
    private static bool BrowserSetupAllowed =>
        Environment.GetEnvironmentVariable("PORTAL_TMDB_BROWSER_SETUP") != "0";

    internal static string ReadToken(string userDataDir)
    {
        if (EnvToken.Length > 0) return EnvToken;
        lock (Gate)
        {
            try
            {
                var path = TokenFilePath(userDataDir);
                return File.Exists(path) ? File.ReadAllText(path).Trim() : "";
            }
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

    internal static Dictionary<string, object?> DiagnosticsState(string userDataDir) => new(StringComparer.Ordinal)
    {
        ["configured"] = ReadToken(userDataDir).Length > 0,
        ["managedByEnvironment"] = EnvToken.Length > 0,
        ["webConfigurationEnabled"] = LegacyWebConfigEnabled,
        ["browserSetupAvailable"] = EnvToken.Length == 0 && BrowserSetupAllowed && TryReadNextPvrAdmin(userDataDir, out _),
    };

    internal static Task HandleGetAsync(HttpContext ctx, string userDataDir) => Json(ctx, 200, new
    {
        configured = ReadToken(userDataDir).Length > 0,
        managedByEnvironment = EnvToken.Length > 0,
        webConfigurationEnabled = LegacyWebConfigEnabled,
        browserSetupAvailable = EnvToken.Length == 0 && BrowserSetupAllowed && TryReadNextPvrAdmin(userDataDir, out _),
        secureTransport = IsSecureTransport(ctx)
    });

    private static bool IsSecureTransport(HttpContext ctx)
    {
        if (ctx.Request.IsHttps) return true;
        if (string.Equals(ctx.Request.Headers["X-Forwarded-Proto"].ToString(), "https", StringComparison.OrdinalIgnoreCase))
            return true;
        var host = (ctx.Request.Host.Host ?? "").Trim('[', ']');
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
        return IPAddress.TryParse(host, out var ip) && IPAddress.IsLoopback(ip);
    }

    private static bool TryReadNextPvrAdmin(string userDataDir, out string passwordHash)
    {
        passwordHash = "";
        try
        {
            var path = Path.Combine(userDataDir, "config.xml");
            if (!File.Exists(path)) return false;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            });
            var root = XDocument.Load(reader).Root;
            var web = root?.Element("WebServer") ?? root?.Descendants("WebServer").FirstOrDefault();
            var hash = web?.Element("Password")?.Value?.Trim() ?? "";
            if (hash.Length == 0) return false;
            passwordHash = hash.ToLowerInvariant();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException or InvalidOperationException)
        {
            return false;
        }
    }

    internal static bool VerifyNextPvrAdminPassword(string userDataDir, string password)
    {
        if (string.IsNullOrEmpty(password) || password.Length > 1024) return false;
        if (!TryReadNextPvrAdmin(userDataDir, out var stored)) return false;
        var actual = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(password))).ToLowerInvariant();
        var expectedBytes = Encoding.UTF8.GetBytes(stored);
        var actualBytes = Encoding.UTF8.GetBytes(actual);
        return expectedBytes.Length == actualBytes.Length &&
               CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }

    private static string AttemptKey(HttpContext ctx)
        => (ctx.Session.Id ?? "") + "|" + (ctx.Connection.RemoteIpAddress?.ToString() ?? "");

    private static bool IsLockedOut(string key, out long remainingMs)
    {
        remainingMs = 0;
        var now = Environment.TickCount64;
        lock (AttemptGate)
        {
            if (!Attempts.TryGetValue(key, out var state)) return false;
            if (state.LockedUntil > now)
            {
                remainingMs = state.LockedUntil - now;
                return true;
            }
            if (state.LockedUntil != 0)
            {
                state.LockedUntil = 0;
                state.Failures = 0;
            }
            return false;
        }
    }

    private static void RecordFailure(string key)
    {
        var now = Environment.TickCount64;
        lock (AttemptGate)
        {
            if (Attempts.Count > 256)
            {
                foreach (var stale in Attempts.Where(kv => kv.Value.LockedUntil != 0 && kv.Value.LockedUntil <= now).Select(kv => kv.Key).ToList())
                    Attempts.Remove(stale);
            }
            if (!Attempts.TryGetValue(key, out var state))
            {
                state = new AttemptState();
                Attempts[key] = state;
            }
            state.Failures++;
            if (state.Failures >= MaxFailedAttempts)
            {
                state.Failures = 0;
                state.LockedUntil = now + LockoutMs;
            }
        }
    }

    private static void ClearFailures(string key)
    {
        lock (AttemptGate) { Attempts.Remove(key); }
    }

    private static bool IsValidLegacyKey(string supplied)
    {
        var configured = LegacyAdminKey;
        if (configured.Length < 24 || supplied.Length == 0) return false;
        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(configured));
        var actualHash = SHA256.HashData(Encoding.UTF8.GetBytes(supplied));
        return CryptographicOperations.FixedTimeEquals(expectedHash, actualHash);
    }

    private static async Task<byte[]> ReadLimitedBodyAsync(HttpContext ctx, int limit)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[4096];
        while (true)
        {
            var read = await ctx.Request.Body.ReadAsync(buffer, ctx.RequestAborted);
            if (read <= 0) break;
            if (ms.Length + read > limit)
                throw new HttpError(413, "Request too large");
            ms.Write(buffer, 0, read);
        }
        return ms.ToArray();
    }

    private static string JsonString(JsonElement obj, string name, bool trim = true)
    {
        if (!obj.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String) return "";
        var text = value.GetString() ?? "";
        return trim ? text.Trim() : text;
    }

    internal static async Task HandlePostAsync(HttpContext ctx, string userDataDir)
    {
        if (ctx.Request.ContentLength is > MaxRequestBodyBytes)
        { await Json(ctx, 413, new { error = "Request too large" }); return; }
        byte[] body;
        try { body = await ReadLimitedBodyAsync(ctx, MaxRequestBodyBytes); }
        catch (HttpError) { await Json(ctx, 413, new { error = "Request too large" }); return; }

        JsonDocument data;
        try { data = JsonDocument.Parse(body); }
        catch (JsonException) { await Json(ctx, 400, new { error = "Invalid JSON" }); return; }
        using (data)
        {
            var obj = data.RootElement;
            if (obj.ValueKind != JsonValueKind.Object)
            { await Json(ctx, 400, new { error = "Invalid request" }); return; }

            var action = obj.TryGetProperty("action", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() : "save";
            if (action != "save" && action != "remove")
            { await Json(ctx, 400, new { error = "Invalid request" }); return; }

            // Two supported administrator modes:
            // 1. Legacy env opt-in with a separate X-Portal-Tmdb-Admin key.
            // 2. Browser-only setup: re-enter the NextPVR administrator password over HTTPS/localhost.
            var suppliedLegacyKey = ctx.Request.Headers["X-Portal-Tmdb-Admin"].ToString();
            var authorized = LegacyWebConfigEnabled && IsValidLegacyKey(suppliedLegacyKey);
            var browserAvailable = BrowserSetupAllowed && TryReadNextPvrAdmin(userDataDir, out _);
            if (!authorized)
            {
                if (!browserAvailable && !LegacyWebConfigEnabled)
                { await Json(ctx, 403, new { error = "TMDB web configuration disabled by administrator" }); return; }
                if (!browserAvailable)
                { await Json(ctx, 403, new { error = "Administrator authorization required" }); return; }
                if (!IsSecureTransport(ctx))
                { await Json(ctx, 403, new { error = "HTTPS required for TMDB administrator setup" }); return; }

                var attemptKey = AttemptKey(ctx);
                if (IsLockedOut(attemptKey, out _))
                { await Json(ctx, 429, new { error = "Too many failed attempts. Try again later." }); return; }

                var adminPassword = JsonString(obj, "adminPassword", trim: false);
                if (!VerifyNextPvrAdminPassword(userDataDir, adminPassword))
                {
                    RecordFailure(attemptKey);
                    await Json(ctx, 403, new { error = "Administrator authorization required" }); return;
                }
                ClearFailures(attemptKey);
            }

            if (EnvToken.Length > 0)
            {
                await Json(ctx, 409, new { error = "TMDB is managed by Docker environment" }); return;
            }
            if (action == "remove")
            {
                var tokenPath = TokenFilePath(userDataDir);
                lock (Gate) { if (File.Exists(tokenPath)) File.Delete(tokenPath); }
                await Json(ctx, 200, new { configured = false, managedByEnvironment = false }); return;
            }

            var token = JsonString(obj, "token");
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
                var filePath = TokenFilePath(userDataDir);
                var directory = Path.GetDirectoryName(filePath)!;
                var newDirectory = !Directory.Exists(directory);
                Directory.CreateDirectory(directory);
                if (newDirectory && OperatingSystem.IsLinux())
                    File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                // Write to a temporary file, restrict permissions, then replace atomically.
                var temp = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(temp, token);
                    if (OperatingSystem.IsLinux())
                        File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                    File.Move(temp, filePath, true);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            await Json(ctx, 200, new { configured = true, managedByEnvironment = false });
        }
    }
}
