using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace NextPVR.ArtworkPortal;

/// <summary>EPG configuration, TVTV provider lookup and XMLTV export.</summary>
public static class EpgApi
{
    public static object Status(EpgSettings settings, TvtvNativeEpg tvtv)
    {
        var options = settings.Current;
        var guide = tvtv.Status(settings);
        var guidePath = settings.GuidePathFor(options.Source);
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["enabled"] = options.Enabled,
            ["source"] = options.Source,
            ["postalCode"] = options.PostalCode,
            ["reception"] = options.Reception,
            ["provider"] = options.Provider,
            ["lineupId"] = options.LineupId,
            ["headendId"] = options.HeadendId,
            ["device"] = options.Device,
            ["lineupType"] = options.LineupType,
            ["lineupName"] = options.LineupName,
            ["days"] = options.Days,
            ["autoUpdateTime"] = options.AutoUpdateTime,
            ["autoUpdateTimeZone"] = options.AutoUpdateTimeZone,
            ["guideFile"] = Path.GetFileName(guidePath),
            ["xmltvAvailable"] = options.Enabled && File.Exists(guidePath),
            ["localXmltvAvailable"] = File.Exists(settings.XmltvPath),
            ["tvtvXmltvAvailable"] = File.Exists(settings.TvtvXmltvPath),
            ["tvtvXmltvPath"] = settings.TvtvXmltvPath,
            ["remoteProviderAvailable"] = true,
            ["guide"] = guide,
            ["note"] = "Guide TVTV.ca téléchargé automatiquement selon le code postal, le type de réception et le lineup choisi."
        };
    }

    public static async Task ProvidersAsync(HttpContext ctx, TvtvNativeEpg tvtv)
    {
        var postal = ctx.Request.Query["postalCode"].ToString();
        var reception = ctx.Request.Query["reception"].ToString();
        try
        {
            var lookup = await tvtv.LookupProvidersAsync(postal, reception, ctx.RequestAborted).ConfigureAwait(false);
            await JsonAsync(ctx, new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["postalCode"] = lookup.PostalCode,
                ["reception"] = lookup.Reception,
                ["providers"] = lookup.Providers.Select(p => new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["lineupId"] = p.LineupId,
                    ["headendId"] = p.HeadendId,
                    ["device"] = p.Device,
                    ["type"] = p.Type,
                    ["name"] = p.Name,
                    ["location"] = p.Location,
                    ["recommended"] = p.Recommended
                }).ToArray(),
                ["notice"] = lookup.Notice
            }).ConfigureAwait(false);
        }
        catch (HttpError) { throw; }
        catch (TimeoutException) { throw new HttpError(504, "TVTV.ca n’a pas répondu à temps."); }
        catch (HttpRequestException) { throw new HttpError(502, "Impossible de joindre TVTV.ca pour l’instant."); }
        catch (FormatException ex) { throw new HttpError(502, ex.Message); }
        catch (OperationCanceledException) when (!ctx.RequestAborted.IsCancellationRequested)
        { throw new HttpError(504, "TVTV.ca n’a pas répondu à temps."); }
    }

    public static async Task SaveAsync(HttpContext ctx, EpgSettings settings, TvtvNativeEpg tvtv)
    {
        using var doc = await ReadJsonAsync(ctx);
        var obj = doc.RootElement;
        if (obj.ValueKind != JsonValueKind.Object) throw new HttpError(400, "Configuration invalide.");
        if (!obj.TryGetProperty("enabled", out var enabled) || enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new HttpError(400, "Le champ enabled doit être un booléen.");
        var source = String(obj, "source");
        if (source.Length == 0) source = EpgSettings.TvtvSource;
        var days = 14;
        if (obj.TryGetProperty("days", out var daysValue))
        {
            if (daysValue.ValueKind != JsonValueKind.Number || !daysValue.TryGetInt32(out days))
                throw new HttpError(400, "Nombre de jours invalide.");
        }
        var proposed = new EpgOptions(
            enabled.GetBoolean(),
            String(obj, "postalCode"),
            String(obj, "reception"),
            String(obj, "provider"),
            source,
            String(obj, "lineupId"),
            String(obj, "headendId"),
            String(obj, "device"),
            String(obj, "lineupType"),
            String(obj, "lineupName"),
            days,
            OptionalString(obj, "autoUpdateTime"),
            OptionalString(obj, "autoUpdateTimeZone"));
        settings.Save(proposed);
        var saved = settings.Current;
        if (saved.Enabled && saved.Source == EpgSettings.TvtvSource)
            tvtv.StartRefresh(saved);
        else
            tvtv.Cancel();
        await JsonAsync(ctx, Status(settings, tvtv)).ConfigureAwait(false);
    }

    public static async Task ImportAsync(HttpContext ctx, EpgSettings settings)
    {
        if (!settings.Current.Enabled || settings.Current.Source != EpgSettings.LocalSource)
            throw new HttpError(409, "Activez la source « fichier local » avant d’importer un guide JSON.");
        var bytes = await LimitedReadAsync(ctx);
        var xml = XmltvConverter.Convert(bytes);
        settings.WriteXmltv(xml);
        await JsonAsync(ctx, new { imported = true, xmltvAvailable = true });
    }

    public static async Task DownloadAsync(HttpContext ctx, EpgSettings settings)
    {
        if (!settings.Current.Enabled) throw new HttpError(404, "Le guide TV est désactivé.");
        var requested = ctx.Request.Query["source"].Count > 0
            ? ctx.Request.Query["source"].ToString()
            : settings.Current.Source;
        var source = EpgSettings.NormalizeSource(requested);
        var path = settings.GuidePathFor(source);
        if (!File.Exists(path))
            throw new HttpError(404, source == EpgSettings.TvtvSource
                ? "Aucun guide TVTV.ca n’a encore été téléchargé."
                : "Aucun guide local n’a été importé.");
        ctx.Response.StatusCode = 200;
        ctx.Response.ContentType = "application/xml; charset=utf-8";
        ctx.Response.Headers.CacheControl = "no-store";
        ctx.Response.Headers.ContentDisposition = source == EpgSettings.TvtvSource
            ? "attachment; filename=tvtv.xml"
            : "attachment; filename=artwork-portal-epg.xml";
        if (HttpMethods.IsHead(ctx.Request.Method)) return;
        await using var file = File.OpenRead(path);
        await file.CopyToAsync(ctx.Response.Body, ctx.RequestAborted);
    }

    private static string String(JsonElement obj, string key)
    {
        if (!obj.TryGetProperty(key, out var value)) return "";
        if (value.ValueKind != JsonValueKind.String) throw new HttpError(400, $"Champ {key} invalide.");
        return value.GetString() ?? "";
    }

    private static string OptionalString(JsonElement obj, string key)
    {
        if (!obj.TryGetProperty(key, out var value) || value.ValueKind == JsonValueKind.Null) return "";
        if (value.ValueKind != JsonValueKind.String) throw new HttpError(400, $"Champ {key} invalide.");
        return value.GetString() ?? "";
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpContext ctx)
    {
        var bytes = await LimitedReadAsync(ctx);
        try { return JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 }); }
        catch (JsonException) { throw new HttpError(400, "JSON invalide."); }
    }

    private static async Task<byte[]> LimitedReadAsync(HttpContext ctx)
    {
        if (ctx.Request.ContentLength is > XmltvConverter.MaxInputBytes)
            throw new HttpError(413, "Requête trop volumineuse.");
        using var stream = new MemoryStream();
        var buffer = new byte[8192];
        int count;
        while ((count = await ctx.Request.Body.ReadAsync(buffer, ctx.RequestAborted)) != 0)
        {
            if (stream.Length + count > XmltvConverter.MaxInputBytes)
                throw new HttpError(413, "Requête trop volumineuse.");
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
