using System.Text.Json;
using System.Xml;
using Microsoft.AspNetCore.Http;

namespace NextPVR.ArtworkPortal;

/// <summary>EPG configuration, TVTV provider lookup, channel list and XMLTV export.</summary>
public static class EpgApi
{
    private const int MaxBodyBytes = 2 * 1024 * 1024;
    private const long MaxGracenoteImportChars = 2 * 1024 * 1024;

    public static object Status(
        EpgSettings settings,
        TvtvNativeEpg tvtv,
        GracenoteEpg gracenote,
        NextPvrEpgAutoMapper autoMapper,
        string? requestedSource = null)
    {
        var source = EpgSettings.NormalizeSource(
            string.IsNullOrWhiteSpace(requestedSource) ? settings.DefaultSource : requestedSource);
        var current = settings.Get(source);
        object guide;
        if (source == EpgSettings.GracenoteSource)
        {
            guide = gracenote.Status(current);
        }
        else if (source == EpgSettings.TvtvSource)
        {
            tvtv.EnsureFresh(current);
            guide = tvtv.Status(current);
        }
        else
        {
            var localFile = new FileInfo(settings.XmltvPath);
            guide = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["running"] = false,
                ["phase"] = localFile.Exists ? "Guide disponible" : "Aucun guide importé",
                ["detail"] = null,
                ["completed"] = localFile.Exists ? 1 : 0,
                ["total"] = localFile.Exists ? 1 : 0,
                ["percent"] = localFile.Exists ? 100 : 0,
                ["updatedUtc"] = localFile.Exists ? new DateTimeOffset(localFile.LastWriteTimeUtc, TimeSpan.Zero) : null,
                ["available"] = localFile.Exists,
                ["bytes"] = localFile.Exists ? localFile.Length : 0
            };
        }
        var guidePath = settings.GuidePathFor(source);
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["enabled"] = current.Enabled,
            ["source"] = source,
            ["postalCode"] = current.PostalCode,
            ["country"] = current.Country,
            ["reception"] = current.Reception,
            ["provider"] = current.Provider,
            ["lineupId"] = current.LineupId,
            ["headendId"] = current.HeadendId,
            ["device"] = current.Device,
            ["lineupType"] = current.LineupType,
            ["lineupName"] = current.LineupName,
            ["days"] = current.Days,
            ["detailDays"] = EpgSettings.ResolveDetailDays(current.Days, current.DetailDays),
            ["autoUpdateTime"] = current.AutoUpdateTime,
            ["autoUpdateTimeZone"] = current.AutoUpdateTimeZone,
            ["channelMode"] = current.ChannelMode,
            ["selectedChannels"] = current.SelectedChannels ?? Array.Empty<string>(),
            ["guideFile"] = Path.GetFileName(guidePath),
            ["xmltvAvailable"] =
                (source == EpgSettings.GracenoteSource || current.Enabled) &&
                File.Exists(guidePath),
            ["localXmltvAvailable"] = File.Exists(settings.XmltvPath),
            ["tvtvEnabled"] = settings.Get(EpgSettings.TvtvSource).Enabled,
            ["tvtvXmltvAvailable"] = File.Exists(settings.TvtvXmltvPath),
            ["tvtvXmltvPath"] = settings.TvtvXmltvPath,
            ["gracenoteEnabled"] = settings.Get(EpgSettings.GracenoteSource).Enabled,
            ["gracenoteXmltvAvailable"] = File.Exists(settings.GracenoteXmltvPath),
            ["gracenoteXmltvPath"] = settings.GracenoteXmltvPath,
            ["gracenoteCredentialsConfigured"] = gracenote.HasCredentialOverride,
            ["autoMapping"] = autoMapper.Status(),
            ["remoteProviderAvailable"] = source == EpgSettings.TvtvSource,
            ["guide"] = guide,
            ["note"] = source switch
            {
                EpgSettings.GracenoteSource => "Le guide Gracenote est généré par le pipeline zap2xml, immédiatement à l’activation puis selon l’horaire quotidien configuré.",
                EpgSettings.LocalSource => "Importez un fichier JSON local pour générer un XMLTV.",
                _ => "Guide TVTV.ca téléchargé automatiquement selon le code postal, le type de réception et le lineup choisi."
            }
        };
    }

    public static async Task ChannelsAsync(HttpContext ctx, EpgSettings settings)
    {
        var requested = ctx.Request.Query["source"];
        var source = EpgSettings.NormalizeSource(requested.Count > 0 ? requested.ToString() : settings.DefaultSource);
        var path = settings.GuidePathFor(source);
        var available = File.Exists(path);

        IReadOnlyList<XmltvChannelOption> channels;

        if (source == EpgSettings.GracenoteSource)
        {
            var gracenoteDirectory = Path.Combine(
                Path.GetDirectoryName(path)!,
                "gracenote");
            var catalogPath = GracenoteChannelCatalog.PathFor(gracenoteDirectory);

            var catalog = ReadGracenoteCatalog(catalogPath);
            if (catalog == null)
                catalog = GracenoteChannelCatalog.RefreshFromCache(gracenoteDirectory);

            if (catalog != null)
            {
                channels = catalog
                    .OrderBy(c => ChannelMajor(c.Id))
                    .ThenBy(c => ChannelMinor(c.Id))
                    .ThenBy(c => c.Id, StringComparer.Ordinal)
                    .ToArray();
            }
            else
            {
                channels = available
                    ? XmltvChannelTools.ReadChannels(path)
                    : Array.Empty<XmltvChannelOption>();
            }
        }
        else
        {
            channels = available
                ? XmltvChannelTools.ReadChannels(path)
                : Array.Empty<XmltvChannelOption>();
        }

        await JsonAsync(ctx, new
        {
            source,
            available,
            channels = channels.Select(c => new { id = c.Id, name = c.Name }).ToArray()
        }).ConfigureAwait(false);
    }



    private static int ChannelMajor(string id)
    {
        var value = id.StartsWith("I", StringComparison.OrdinalIgnoreCase)
            ? id[1..].Split('.')[0]
            : "";

        return int.TryParse(value, out var number)
            ? number
            : int.MaxValue;
    }

    private static int ChannelMinor(string id)
    {
        var parts = id.StartsWith("I", StringComparison.OrdinalIgnoreCase)
            ? id[1..].Split('.')
            : Array.Empty<string>();

        return parts.Length > 1 && int.TryParse(parts[1], out var number)
            ? number
            : int.MaxValue;
    }

    private static IReadOnlyList<XmltvChannelOption>? ReadGracenoteCatalog(
        string catalogPath)
    {
        const long maxCatalogBytes = 2 * 1024 * 1024;
        const int maxChannels = 2000;

        if (!File.Exists(catalogPath))
            return null;

        var file = new FileInfo(catalogPath);

        if (file.Length == 0 || file.Length > maxCatalogBytes)
            return null;

        try
        {
            using var stream = File.OpenRead(catalogPath);
            using var doc = JsonDocument.Parse(stream);

            var root = doc.RootElement;

            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("source", out var source) ||
                source.GetString() != EpgSettings.GracenoteSource ||
                !root.TryGetProperty("channels", out var channels) ||
                channels.ValueKind != JsonValueKind.Array)
                return null;

            var result = new List<XmltvChannelOption>();
            var ids = new HashSet<string>(StringComparer.Ordinal);

            foreach (var item in channels.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !item.TryGetProperty("id", out var idNode) ||
                    !item.TryGetProperty("name", out var nameNode) ||
                    idNode.ValueKind != JsonValueKind.String ||
                    nameNode.ValueKind != JsonValueKind.String)
                    return null;

                var id = (idNode.GetString() ?? "").Trim();
                var name = (nameNode.GetString() ?? "").Trim();

                if (id.Length == 0 || id.Length > 256 ||
                    name.Length == 0 || name.Length > 256)
                    return null;

                if (!ids.Add(id))
                    continue;

                result.Add(new XmltvChannelOption(id, name));

                if (result.Count > maxChannels)
                    return null;
            }

            return result.Count > 0 ? result : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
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

    public static async Task SaveAsync(
        HttpContext ctx,
        EpgSettings settings,
        TvtvNativeEpg tvtv,
        GracenoteEpg gracenote,
        NextPvrEpgAutoMapper autoMapper)
    {
        using var doc = await ReadJsonAsync(ctx).ConfigureAwait(false);
        var obj = doc.RootElement;
        if (obj.ValueKind != JsonValueKind.Object) throw new HttpError(400, "Configuration invalide.");
        if (!obj.TryGetProperty("enabled", out var enabled) ||
            enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new HttpError(400, "Le champ enabled doit être un booléen.");
        var source = String(obj, "source");
        if (source.Length == 0) source = EpgSettings.TvtvSource;
        var country = OptionalString(obj, "country");
        var channelMode = OptionalString(obj, "channelMode");
        if (channelMode.Length == 0) channelMode = "all";
        var selectedChannels = StringArray(obj, "selectedChannels");
        var days = 14;
        if (obj.TryGetProperty("days", out var daysValue))
        {
            if (daysValue.ValueKind != JsonValueKind.Number || !daysValue.TryGetInt32(out days))
                throw new HttpError(400, "Nombre de jours invalide.");
        }
        var detailDays = 0;
        if (obj.TryGetProperty("detailDays", out var detailDaysValue))
        {
            if (detailDaysValue.ValueKind != JsonValueKind.Number || !detailDaysValue.TryGetInt32(out detailDays))
                throw new HttpError(400, "Nombre de jours de détails invalide.");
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
            OptionalString(obj, "autoUpdateTimeZone"),
            country,
            channelMode,
            selectedChannels,
            detailDays);
        var validated = EpgSettings.Validate(proposed);
        var gracenoteUsername = OptionalString(obj, "gracenoteUsername");
        var gracenotePassword = OptionalString(obj, "gracenotePassword");
        if (validated.Source == EpgSettings.GracenoteSource &&
            (gracenoteUsername.Length > 0 || gracenotePassword.Length > 0))
        {
            gracenote.SaveCredentials(gracenoteUsername, gracenotePassword);
        }
        settings.Save(validated);
        if (validated.Source == EpgSettings.TvtvSource && validated.Enabled) tvtv.StartRefresh(validated);
        else if (validated.Source == EpgSettings.TvtvSource) tvtv.Cancel();
        if (validated.Source == EpgSettings.GracenoteSource && !validated.Enabled) gracenote.Cancel();
        await JsonAsync(ctx, Status(settings, tvtv, gracenote, autoMapper, validated.Source)).ConfigureAwait(false);
    }

    public static async Task RefreshAsync(
        HttpContext ctx,
        EpgSettings settings,
        TvtvNativeEpg tvtv,
        GracenoteEpg gracenote)
    {
        var requested = ctx.Request.Query["source"];
        var source = requested.Count > 0
            ? EpgSettings.NormalizeSource(requested.ToString())
            : EpgSettings.GracenoteSource;
        if (source == EpgSettings.TvtvSource)
        {
            var options = settings.Get(EpgSettings.TvtvSource);
            if (!options.Enabled)
                throw new HttpError(409, "TVTV.ca est désactivé.");
            if (!tvtv.StartRefresh(options))
                throw new HttpError(409,
                    "Acquisition TVTV.ca déjà en cours ou configuration incomplète.");
        }
        else if (source == EpgSettings.GracenoteSource)
        {
            var options = settings.Get(EpgSettings.GracenoteSource);
            if (!options.Enabled)
                throw new HttpError(409, "Gracenote est désactivé.");
            if (!gracenote.StartRefresh(options))
                throw new HttpError(409,
                    "Acquisition déjà en cours ou configuration Gracenote incomplète.");
        }
        else
        {
            throw new HttpError(409, "Cette source ne peut pas être téléchargée.");
        }

        ctx.Response.StatusCode = StatusCodes.Status202Accepted;

        await ctx.Response.WriteAsJsonAsync(new
        {
            started = true,
            source
        }).ConfigureAwait(false);
    }

    public static async Task ImportAsync(HttpContext ctx, EpgSettings settings)
    {
        var requested = ctx.Request.Query["source"];
        var source = EpgSettings.NormalizeSource(requested.Count > 0 ? requested.ToString() : settings.DefaultSource);
        if (!settings.Get(source).Enabled ||
            (source != EpgSettings.LocalSource && source != EpgSettings.GracenoteSource))
        {
            throw new HttpError(409, "Activez la source d’importation avant d’importer un guide.");
        }
        var content = await LimitedReadAsync(ctx).ConfigureAwait(false);
        if (source == EpgSettings.GracenoteSource)
        {
            ValidateGracenoteXmltv(content);
            settings.WriteGracenoteXmltv(content);
        }
        else
        {
            var xml = XmltvConverter.Convert(content);
            settings.WriteXmltv(xml);
        }
        await JsonAsync(ctx, new { imported = true, xmltvAvailable = true }).ConfigureAwait(false);
    }

    public static async Task DownloadAsync(HttpContext ctx, EpgSettings settings)
    {
        var requested = ctx.Request.Query["source"];
        var source = EpgSettings.NormalizeSource(requested.Count > 0 ? requested.ToString() : settings.DefaultSource);
        if (source != EpgSettings.GracenoteSource &&
            !settings.Get(source).Enabled)
            throw new HttpError(404, "Le guide TV est désactivé.");
        var path = settings.GuidePathFor(source);
        if (!File.Exists(path))
            throw new HttpError(404, source switch
            {
                EpgSettings.TvtvSource => "Aucun guide TVTV.ca n’a encore été téléchargé.",
                EpgSettings.GracenoteSource => "Aucun guide Gracenote n’a été importé.",
                _ => "Aucun guide local n’a été importé."
            });
        ctx.Response.StatusCode = 200;
        ctx.Response.ContentType = "application/xml; charset=utf-8";
        ctx.Response.Headers.CacheControl = "no-store";
        ctx.Response.Headers.ContentDisposition = source switch
        {
            EpgSettings.TvtvSource => "attachment; filename=tvtv.xml",
            EpgSettings.GracenoteSource => "attachment; filename=gracenote.xml",
            _ => "attachment; filename=artwork-portal-epg.xml"
        };
        if (HttpMethods.IsHead(ctx.Request.Method)) return;
        await using var file = File.OpenRead(path);
        await file.CopyToAsync(ctx.Response.Body, ctx.RequestAborted).ConfigureAwait(false);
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

    private static string[] StringArray(JsonElement obj, string key)
    {
        if (!obj.TryGetProperty(key, out var value)) return Array.Empty<string>();
        if (value.ValueKind != JsonValueKind.Array) throw new HttpError(400, $"Champ {key} invalide.");
        var result = new List<string>();
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String) throw new HttpError(400, $"Champ {key} invalide.");
            result.Add(item.GetString() ?? "");
            if (result.Count > 2000) throw new HttpError(400, "La sélection dépasse 2 000 chaînes.");
        }
        return result.ToArray();
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpContext ctx)
    {
        var bytes = await LimitedReadAsync(ctx).ConfigureAwait(false);
        try { return JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 }); }
        catch (JsonException) { throw new HttpError(400, "JSON invalide."); }
    }

    private static async Task<byte[]> LimitedReadAsync(HttpContext ctx)
    {
        if (ctx.Request.ContentLength is > MaxBodyBytes)
            throw new HttpError(413, "Requête trop volumineuse.");
        using var stream = new MemoryStream();
        var buffer = new byte[8192];
        int count;
        while ((count = await ctx.Request.Body.ReadAsync(buffer, ctx.RequestAborted).ConfigureAwait(false)) != 0)
        {
            if (stream.Length + count > MaxBodyBytes)
                throw new HttpError(413, "Requête trop volumineuse.");
            stream.Write(buffer, 0, count);
        }
        return stream.ToArray();
    }

    private static void ValidateGracenoteXmltv(byte[] content)
    {
        try
        {
            using var stream = new MemoryStream(content);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Ignore,
                XmlResolver = null,
                MaxCharactersInDocument = MaxGracenoteImportChars
            });
            bool rootFound = false, channelFound = false, programmeFound = false;
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element) continue;
                if (reader.Depth == 0)
                {
                    if (reader.LocalName != "tv") throw new HttpError(400, "Le fichier importé n’est pas un XMLTV.");
                    rootFound = true;
                }
                else if (reader.Depth == 1 && reader.LocalName == "channel") channelFound = true;
                else if (reader.Depth == 1 && reader.LocalName == "programme") programmeFound = true;
            }
            if (!rootFound || !channelFound || !programmeFound)
                throw new HttpError(400, "Le fichier XMLTV doit contenir au moins une chaîne et une émission.");
        }
        catch (XmlException)
        {
            throw new HttpError(400, "Fichier XMLTV invalide ou non sécurisé.");
        }
    }

    private static async Task JsonAsync(HttpContext ctx, object payload)
    {
        ctx.Response.StatusCode = 200;
        ctx.Response.ContentType = "application/json; charset=utf-8";
        ctx.Response.Headers.CacheControl = "no-store";
        await JsonSerializer.SerializeAsync(ctx.Response.Body, payload, cancellationToken: ctx.RequestAborted).ConfigureAwait(false);
    }
}
