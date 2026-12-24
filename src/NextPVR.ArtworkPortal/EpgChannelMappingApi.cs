using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace NextPVR.ArtworkPortal;

public static class EpgChannelMappingApi
{
    private const int MaxBodyBytes = 256 * 1024;

    public static async Task GetAsync(HttpContext ctx, EpgChannelMappings mappings)
    {
        await JsonAsync(ctx, Shape(mappings.Read()));
    }

    public static async Task SaveAsync(HttpContext ctx, EpgSettings epg, EpgChannelMappings mappings)
    {
        if (!epg.Current.Enabled) throw new HttpError(409, "Enable local EPG before saving channel mappings.");
        if (ctx.Request.ContentLength > MaxBodyBytes) throw new HttpError(413, "Mapping payload too large.");
        using var buffer = new MemoryStream();
        var data = new byte[8192];
        int n;
        while ((n = await ctx.Request.Body.ReadAsync(data, ctx.RequestAborted)) > 0)
        {
            if (buffer.Length + n > MaxBodyBytes) throw new HttpError(413, "Mapping payload too large.");
            buffer.Write(data, 0, n);
        }
        try
        {
            using var doc = JsonDocument.Parse(buffer.ToArray(), new JsonDocumentOptions { MaxDepth = 8 });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("mappings", out var entries) || entries.ValueKind != JsonValueKind.Array ||
                entries.GetArrayLength() > 5000) throw new HttpError(400, "Invalid mapping array.");
            var list = new List<EpgChannelMappings.Association>();
            foreach (var entry in entries.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object ||
                    !entry.TryGetProperty("nextPvrId", out var next) || !next.TryGetInt64(out var id) ||
                    !entry.TryGetProperty("xmltvId", out var xmltv) || xmltv.ValueKind != JsonValueKind.String)
                    throw new HttpError(400, "Invalid mapping entry.");
                list.Add(new EpgChannelMappings.Association(id, xmltv.GetString() ?? ""));
            }
            await JsonAsync(ctx, Shape(mappings.Save(list)));
        }
        catch (JsonException) { throw new HttpError(400, "Invalid mapping JSON."); }
        catch (InvalidOperationException) { throw new HttpError(400, "Invalid mapping field."); }
    }

    private static object Shape(EpgChannelMappings.Snapshot snapshot) => new
    {
        databaseAvailable = snapshot.DatabaseAvailable,
        xmltvAvailable = snapshot.XmltvAvailable,
        nextPvrChannels = snapshot.NextPvrChannels.Select(c => new { id = c.Id, name = c.Name, number = c.Number }),
        xmltvChannels = snapshot.XmltvChannels.Select(c => new { id = c.Id, name = c.Name }),
        mappings = snapshot.Mappings.Select(m => new { nextPvrId = m.NextPvrId, xmltvId = m.XmltvId }),
        suggestions = snapshot.Suggestions.Select(s => new { nextPvrId = s.NextPvrId, xmltvId = s.XmltvId }),
        message = snapshot.Message,
        mode = "proposal-only",
        nativeNextPvrChanged = false
    };

    private static async Task JsonAsync(HttpContext ctx, object result)
    {
        ctx.Response.StatusCode = 200;
        ctx.Response.ContentType = "application/json; charset=utf-8";
        ctx.Response.Headers.CacheControl = "no-store";
        await JsonSerializer.SerializeAsync(ctx.Response.Body, result, cancellationToken: ctx.RequestAborted);
    }
}
