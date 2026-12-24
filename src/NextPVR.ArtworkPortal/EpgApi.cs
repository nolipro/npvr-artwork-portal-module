using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace NextPVR.ArtworkPortal;

/// <summary>Offline EPG configuration and import/export. No external provider endpoints.</summary>
public static class EpgApi
{
    public static object Status(EpgSettings settings)
    {
        var options = settings.Current;
        return new
        {
            enabled = options.Enabled,
            postalCode = options.PostalCode,
            reception = options.Reception,
            provider = options.Provider,
            xmltvAvailable = options.Enabled && File.Exists(settings.XmltvPath),
            source = "local-json",
            remoteProviderAvailable = false,
            note = "TVTV.ca/TV Media API is not connected; import licensed or synthetic local guide data."
        };
    }

    public static async Task SaveAsync(HttpContext ctx, EpgSettings settings)
    {
        using var doc = await ReadJsonAsync(ctx);
        var obj = doc.RootElement;
        if (obj.ValueKind != JsonValueKind.Object) throw new HttpError(400, "Invalid configuration.");
        if (!obj.TryGetProperty("enabled", out var enabled) || enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new HttpError(400, "Enabled must be a boolean.");
        var postal = String(obj, "postalCode");
        var reception = String(obj, "reception");
        var provider = String(obj, "provider");
        settings.Save(new EpgOptions(enabled.GetBoolean(), postal, reception, provider));
        await JsonAsync(ctx, Status(settings));
    }

    public static async Task ImportAsync(HttpContext ctx, EpgSettings settings)
    {
        if (!settings.Current.Enabled) throw new HttpError(409, "Enable the EPG source first.");
        var bytes = await LimitedReadAsync(ctx);
        var xml = XmltvConverter.Convert(bytes);
        settings.WriteXmltv(xml);
        await JsonAsync(ctx, new { imported = true, xmltvAvailable = true });
    }

    public static async Task DownloadAsync(HttpContext ctx, EpgSettings settings)
    {
        if (!settings.Current.Enabled) throw new HttpError(404, "EPG is disabled.");
        var path = settings.XmltvPath;
        if (!File.Exists(path)) throw new HttpError(404, "No XMLTV guide has been imported.");
        ctx.Response.StatusCode = 200;
        ctx.Response.ContentType = "application/xml; charset=utf-8";
        ctx.Response.Headers.CacheControl = "no-store";
        ctx.Response.Headers.ContentDisposition = "attachment; filename=artwork-portal-epg.xml";
        if (HttpMethods.IsHead(ctx.Request.Method)) return;
        await using var file = File.OpenRead(path);
        await file.CopyToAsync(ctx.Response.Body, ctx.RequestAborted);
    }

    private static string String(JsonElement obj, string key)
    {
        if (!obj.TryGetProperty(key, out var value)) return "";
        if (value.ValueKind != JsonValueKind.String) throw new HttpError(400, $"Invalid {key}.");
        return value.GetString() ?? "";
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpContext ctx)
    {
        var bytes = await LimitedReadAsync(ctx);
        try { return JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 }); }
        catch (JsonException) { throw new HttpError(400, "Invalid JSON."); }
    }

    private static async Task<byte[]> LimitedReadAsync(HttpContext ctx)
    {
        if (ctx.Request.ContentLength is > XmltvConverter.MaxInputBytes)
            throw new HttpError(413, "Guide upload too large.");
        using var stream = new MemoryStream();
        var buffer = new byte[8192];
        int count;
        while ((count = await ctx.Request.Body.ReadAsync(buffer, ctx.RequestAborted)) != 0)
        {
            if (stream.Length + count > XmltvConverter.MaxInputBytes)
                throw new HttpError(413, "Guide upload too large.");
            stream.Write(buffer, 0, count);
        }
        return stream.ToArray();
    }

    private static async Task JsonAsync(HttpContext ctx, object payload)
    {
        ctx.Response.StatusCode = 200;
        ctx.Response.ContentType = "application/json; charset=utf-8";
        ctx.Response.Headers.CacheControl = "no-store";
        await JsonSerializer.SerializeAsync(ctx.Response.Body, payload, cancellationToken: ctx.RequestAborted);
    }
}
