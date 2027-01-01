using System.Text.Json;
using System.Text.RegularExpressions;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// EPG configuration for one source. Three sources are supported: TVTV.ca
/// (postal code + reception + lineup), Gracenote (zap2xml) and the historical
/// local JSON guide. Stored outside NextPVR's config.xml; OFF unless enabled.
/// </summary>
public sealed record EpgOptions(
    bool Enabled,
    string PostalCode,
    string Reception,
    string Provider,
    string Source = "tvtv",
    string LineupId = "",
    string HeadendId = "",
    string Device = "",
    string LineupType = "",
    string LineupName = "",
    int Days = 14,
    string AutoUpdateTime = "",
    string AutoUpdateTimeZone = "",
    string Country = "CA",
    string ChannelMode = "all",
    string[]? SelectedChannels = null,
    int DetailDays = 0,
    string LocalImportMode = "",
    string LocalImportLocation = "",
    string LocalGuideFileName = "")
{
    public static EpgOptions Default => new(false, "", "", "", ChannelMode: "all");
}

/// <summary>
/// Multi-source EPG settings persisted as one JSON file per source so that
/// enabling Gracenote does not disable TVTV.ca (and vice versa). The legacy
/// epg-settings.json file is imported once when no per-source file exists.
/// </summary>
public sealed class EpgSettings
{
    private const string FileName = "epg-settings.json";
    private const string TvtvFileName = "epg-tvtv-settings.json";
    private const string GracenoteFileName = "epg-gracenote-settings.json";
    private const string LocalFileName = "epg-local-settings.json";
    public const string TvtvSource = "tvtv";
    public const string LocalSource = "local";
    public const string GracenoteSource = "gracenote";
    public const int DefaultDays = 14;
    public const int MaxDays = 15;
    public const int DefaultDetailDays = 7;
    public const int MaxDetailDays = 14;
    public const string DefaultLocalGuideFileName = "epg.xml";
    private const int MaxLocalGuideFileNameLength = 100;
    private static readonly HashSet<string> ReservedLocalGuideFileNames = new(StringComparer.OrdinalIgnoreCase)
    { "tvtv.xml", "gracenote.xml" };

    private static readonly Regex AutoTimeZoneChars = new(
        @"^[A-Za-z0-9_+./ -]*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex Postal = new(
        @"^[ABCEGHJ-NPRSTVXY]\d[ABCEGHJ-NPRSTVXYZ] \d[ABCEGHJ-NPRSTVXYZ]\d$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex UsZip = new(
        @"^\d{5}(?:-\d{4})?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex SafeToken = new(
        @"^[A-Za-z0-9._-]*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> Receptions = new(StringComparer.Ordinal)
    { "cable", "satellite", "antenna", "iptv" };

    private static readonly HashSet<string> LineupTypes = new(StringComparer.Ordinal)
    { "", "OTA", "CABLE", "SATELLITE", "IPTV" };

    private readonly object _gate = new();
    private readonly string _directory;
    private readonly string _legacyPath;
    private EpgOptions _tvtv = EpgOptions.Default with { Source = TvtvSource };
    private EpgOptions _gracenote = EpgOptions.Default with { Source = GracenoteSource };
    private EpgOptions _local = EpgOptions.Default with { Source = LocalSource };
    private string _lastSource = TvtvSource;

    public EpgSettings(string userDataDir)
    {
        _directory = Path.Combine(userDataDir, "artwork-portal");
        _legacyPath = Path.Combine(_directory, FileName);
        Load();
    }

    public EpgOptions Current => Get(DefaultSource);

    public string DefaultSource
    {
        get
        {
            lock (_gate)
            {
                if (_lastSource == LocalSource && _local.Enabled) return LocalSource;
                if (_lastSource == GracenoteSource && _gracenote.Enabled) return GracenoteSource;
                if (_lastSource == TvtvSource && _tvtv.Enabled) return TvtvSource;
                if (_tvtv.Enabled) return TvtvSource;
                if (_gracenote.Enabled) return GracenoteSource;
                if (_local.Enabled) return LocalSource;
                return _lastSource;
            }
        }
    }

    public string XmltvPath => Path.Combine(_directory, NormalizeLocalGuideFileName(_local.LocalGuideFileName));
    public string LocalXmltvPath => XmltvPath;
    public string TvtvXmltvPath => Path.Combine(_directory, "tvtv.xml");
    public string GracenoteXmltvPath => Path.Combine(_directory, "gracenote.xml");

    // The location is deliberately never returned through epg/config. An empty
    // location on save keeps the existing location for the same import mode.
    public bool LocalImportConfigured => LocalXmltvSource.IsConfigured(Get(LocalSource));

    public EpgOptions Get(string source)
    {
        var normalized = NormalizeSource(source);
        lock (_gate)
        {
            return normalized switch
            {
                TvtvSource => _tvtv,
                GracenoteSource => _gracenote,
                LocalSource => _local,
                _ => throw new HttpError(400, "Source EPG inconnue.")
            };
        }
    }

    public string GuidePathFor(string source) => NormalizeSource(source) switch
    {
        TvtvSource => TvtvXmltvPath,
        GracenoteSource => GracenoteXmltvPath,
        _ => XmltvPath
    };

    public static string NormalizeSource(string? source)
    {
        var value = (source ?? "").Trim().ToLowerInvariant();
        if (value.Length == 0) return TvtvSource;
        if (value is TvtvSource or LocalSource or GracenoteSource) return value;
        throw new HttpError(400, "Source EPG inconnue (tvtv, gracenote ou local).");
    }

    public static string NormalizeReception(string? reception)
    {
        var value = (reception ?? "").Trim().ToLowerInvariant();
        if (value.Length != 0 && !Receptions.Contains(value))
            throw new HttpError(400, "Type de réception invalide.");
        return value;
    }

    public static string? NormalizePostal(string? postal)
    {
        var compact = (postal ?? "").Trim().Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
        if (compact.Length != 6) return null;
        var formatted = compact[..3] + " " + compact[3..];
        return Postal.IsMatch(formatted) ? formatted : null;
    }

    public static string NormalizeCountry(string? country)
    {
        var value = (country ?? "").Trim().ToUpperInvariant();
        if (value.Length == 0) return "CA";
        if (value is not ("CA" or "US"))
            throw new HttpError(400, "Pays Gracenote invalide (CA ou US).");
        return value;
    }

    private static string NormalizeGracenotePostal(string? postal, string country)
    {
        var value = (postal ?? "").Trim().ToUpperInvariant();
        if (country == "CA")
            return NormalizePostal(value) ?? throw new HttpError(400, "Saisissez un code postal canadien valide (ex. J2G 1A1).");
        value = value.Replace(" ", "", StringComparison.Ordinal);
        if (!UsZip.IsMatch(value))
            throw new HttpError(400, "Saisissez un ZIP code américain valide (5 chiffres ou ZIP+4).");
        return value;
    }

    public static string CompactPostal(string postal) =>
        (postal ?? "").Trim().Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();

    public static int ResolveDetailDays(int days, int detailDays)
    {
        var totalDays = Math.Clamp(days <= 0 ? DefaultDays : days, 1, MaxDays);
        var requested = detailDays <= 0 ? Math.Min(totalDays, DefaultDetailDays) : detailDays;
        return Math.Clamp(requested, 1, Math.Min(totalDays, MaxDetailDays));
    }

    private static string CleanToken(string? value, string label, int maxLength)
    {
        var text = (value ?? "").Trim();
        if (text.Length > maxLength || !SafeToken.IsMatch(text))
            throw new HttpError(400, $"Paramètre {label} invalide.");
        return text;
    }

    // Store only a safe basename for the generated local guide. Imported names are
    // preserved when possible so they do not collide with the historical epg.xml;
    // path traversal and other extensions are rejected; reserved TVTV/Gracenote names are prefixed.
    public static string NormalizeLocalGuideFileName(string? raw)
    {
        var value = (raw ?? "").Trim();
        var cut = value.LastIndexOfAny(new[] { '/', '\\' });
        if (cut >= 0) value = value[(cut + 1)..].Trim();
        if (value.Length == 0) return DefaultLocalGuideFileName;
        var ext = Path.GetExtension(value);
        if (!ext.Equals(".xml", StringComparison.OrdinalIgnoreCase) &&
            !ext.Equals(".xmltv", StringComparison.OrdinalIgnoreCase))
            return DefaultLocalGuideFileName;
        if (value.Any(c => char.IsControl(c) ||
                !(char.IsLetterOrDigit(c) || c is '.' or '_' or '-' or ' ')))
            return DefaultLocalGuideFileName;
        if (ReservedLocalGuideFileNames.Contains(value))
            value = "local-" + value.ToLowerInvariant();
        if (value.Length > MaxLocalGuideFileNameLength)
        {
            var stem = Path.GetFileNameWithoutExtension(value);
            var maxBase = Math.Max(1, MaxLocalGuideFileNameLength - ext.Length);
            value = stem[..Math.Min(stem.Length, maxBase)] + ext;
        }
        return value;
    }

    public static string ImportedLocalGuideFileName(string? uploadedName)
    {
        var value = (uploadedName ?? "").Trim();
        var cut = value.LastIndexOfAny(new[] { '/', '\\' });
        if (cut >= 0) value = value[(cut + 1)..].Trim();
        if (value.Length == 0) return DefaultLocalGuideFileName;
        var ext = Path.GetExtension(value);
        if (ext.Equals(".xml", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".xmltv", StringComparison.OrdinalIgnoreCase))
            return NormalizeLocalGuideFileName(value);
        var stem = ext.Length > 0 ? value[..^ext.Length] : value;
        return NormalizeLocalGuideFileName(stem + ".xml");
    }

    // Derive a safe generated-guide basename from an automatic local file path or
    // HTTPS URL without persisting or disclosing the location itself. Query strings,
    // fragments, user info and directories are discarded.
    public static string DeriveLocalGuideFileName(string mode, string location)
    {
        try
        {
            var name = "";
            if (mode == "file")
            {
                name = Path.GetFileName(location);
            }
            else if (mode == "https" && Uri.TryCreate(location, UriKind.Absolute, out var uri))
            {
                name = Path.GetFileName(Uri.UnescapeDataString(uri.AbsolutePath));
            }
            return string.IsNullOrWhiteSpace(name) ? "" : ImportedLocalGuideFileName(name);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException or UriFormatException)
        {
            return "";
        }
    }

    private static string CleanText(string? value, string label, int maxLength)
    {
        var text = (value ?? "").Trim();
        if (text.Length > maxLength || text.Any(char.IsControl))
            throw new HttpError(400, $"Paramètre {label} invalide.");
        return text;
    }

    public static EpgOptions Validate(EpgOptions proposed)
    {
        var source = NormalizeSource(proposed.Source);
        var country = NormalizeCountry(proposed.Country);
        var postal = "";
        if (!string.IsNullOrWhiteSpace(proposed.PostalCode))
        {
            postal = source == GracenoteSource
                ? NormalizeGracenotePostal(proposed.PostalCode, country)
                : NormalizePostal(proposed.PostalCode) ?? throw new HttpError(400, "Code postal canadien invalide (ex. J2G 1A1).");
        }
        var reception = NormalizeReception(proposed.Reception);
        var provider = CleanText(proposed.Provider, "fournisseur", 120);
        var tvtv = source == TvtvSource;
        var lineupId = tvtv ? CleanToken(proposed.LineupId, "lineup", 80) : "";
        var headendId = tvtv ? CleanToken(proposed.HeadendId, "headend", 40) : "";
        var device = tvtv ? CleanToken(proposed.Device, "device", 16) : "";
        var lineupType = tvtv ? (proposed.LineupType ?? "").Trim().ToUpperInvariant() : "";
        if (!LineupTypes.Contains(lineupType))
            throw new HttpError(400, "Type de lineup invalide.");
        var lineupName = tvtv ? CleanText(proposed.LineupName, "nom du lineup", 160) : "";
        var channelMode = (proposed.ChannelMode ?? "active").Trim().ToLowerInvariant();
        if (channelMode is not ("active" or "all" or "selected"))
            throw new HttpError(400, "Mode de sélection des chaînes invalide.");
        var selectedChannels = (proposed.SelectedChannels ?? Array.Empty<string>())
            .Select(id => CleanToken(id, "chaîne", 160))
            .Where(id => id.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (channelMode == "selected" && proposed.Enabled && selectedChannels.Count == 0)
            throw new HttpError(400, PortalI18n.T("epg.needSelectedChannels"));
        var days = proposed.Days == 0 ? DefaultDays : proposed.Days;
        if (days < 1 || days > MaxDays)
            throw new HttpError(400, "Nombre de jours du guide invalide (1 à 15).");
        var detailDays = ResolveDetailDays(days, proposed.DetailDays);
        var autoTime = TvtvSchedule.NormalizeTime(proposed.AutoUpdateTime);
        var autoZone = "";
        if (autoTime.Length > 0)
        {
            var zone = (proposed.AutoUpdateTimeZone ?? "").Trim();
            if (zone.Length > 64 || !AutoTimeZoneChars.IsMatch(zone))
                throw new HttpError(400, "Fuseau horaire de mise à jour automatique invalide.");
            if (source == LocalSource && zone.Length > 0)
            {
                try { _ = TimeZoneInfo.FindSystemTimeZoneById(zone); }
                catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
                { throw new HttpError(400, "Fuseau horaire XMLTV inconnu."); }
            }
            autoZone = zone;
        }
        if (proposed.Enabled && tvtv)
        {
            country = "CA";
            if (postal.Length == 0) throw new HttpError(400, "Code postal requis pour le guide TVTV.ca.");
            if (reception.Length == 0) throw new HttpError(400, "Type de réception requis pour le guide TVTV.ca.");
            if (reception == "antenna")
            {
                var otaLineup = "CAN-OTA" + CompactPostal(postal) + "-DEFAULT";
                if (lineupId.Length == 0) lineupId = otaLineup;
                if (headendId.Length == 0 && lineupId == otaLineup)
                {
                    headendId = "lineupId";
                    device = "-";
                    lineupType = "OTA";
                    if (lineupName.Length == 0) lineupName = "Antenne locale (OTA)";
                }
            }
            if (lineupId.Length == 0 || headendId.Length == 0)
                throw new HttpError(400, "Sélectionnez un fournisseur / lineup TVTV.ca.");
            if (provider.Length == 0 && lineupName.Length > 0) provider = lineupName;
        }
        if (proposed.Enabled && source == GracenoteSource && postal.Length == 0)
            throw new HttpError(400, "Saisissez un code postal ou ZIP pour Gracenote.");
        var localMode = source == LocalSource ? (proposed.LocalImportMode ?? "").Trim().ToLowerInvariant() : "";
        if (localMode is not ("" or "file" or "https"))
            throw new HttpError(400, "Mode d’import XMLTV invalide.");
        var localLocation = source == LocalSource ? (proposed.LocalImportLocation ?? "").Trim() : "";
        if (localLocation.Length > 2048 || localLocation.Any(char.IsControl))
            throw new HttpError(400, "Emplacement XMLTV invalide.");
        if (localMode.Length == 0) localLocation = "";
        else if (localLocation.Length > 0) LocalXmltvSource.ValidateLocation(localMode, localLocation);
        if (localMode.Length > 0 && proposed.Enabled && localLocation.Length == 0)
            throw new HttpError(400, "Un emplacement XMLTV autorisé est requis.");
        var localGuideFileName = source == LocalSource
            ? NormalizeLocalGuideFileName(proposed.LocalGuideFileName)
            : "";
        if (tvtv) country = "CA";
        return new EpgOptions(proposed.Enabled, postal, reception, provider, source,
            lineupId, headendId, device, lineupType, lineupName, days, autoTime, autoZone,
            country, channelMode, selectedChannels.ToArray(), detailDays, localMode, localLocation,
            localGuideFileName);
    }

    public void RemoveLocalSource()
    {
        lock (_gate)
        {
            var removed = _local with
            {
                Enabled = false,
                LocalImportMode = "",
                LocalImportLocation = "",
                AutoUpdateTime = "",
                AutoUpdateTimeZone = ""
            };

            var path = SettingsPath(LocalSource);
            Directory.CreateDirectory(_directory);
            var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";

            try
            {
                File.WriteAllText(
                    tmp,
                    JsonSerializer.Serialize(removed),
                    PortalUtil.Utf8NoBom);

                File.Move(tmp, path, overwrite: true);
                _local = removed;
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }
    }

    public void Save(EpgOptions proposed)
    {
        lock (_gate)
        {
            if (NormalizeSource(proposed.Source) == LocalSource)
            {
                if (proposed.LocalImportMode == _local.LocalImportMode &&
                    string.IsNullOrWhiteSpace(proposed.LocalImportLocation))
                    proposed = proposed with { LocalImportLocation = _local.LocalImportLocation };
                if (string.IsNullOrWhiteSpace(proposed.LocalGuideFileName))
                {
                    var sameSource = _local.LocalImportMode == proposed.LocalImportMode &&
                        _local.LocalImportLocation == proposed.LocalImportLocation;
                    var existing = NormalizeLocalGuideFileName(_local.LocalGuideFileName);
                    var derived = DeriveLocalGuideFileName(
                        proposed.LocalImportMode, proposed.LocalImportLocation);
                    // A manually imported or explicitly renamed guide keeps its name;
                    // automatic sources inherit the safe basename of their configured
                    // file/URL (falling back to the previous name when unknown).
                    var keepExisting = sameSource && !string.Equals(existing,
                        DefaultLocalGuideFileName, StringComparison.OrdinalIgnoreCase);
                    proposed = proposed with
                    {
                        LocalGuideFileName = !keepExisting && derived.Length > 0
                            ? derived
                            : existing
                    };
                }
            }
            var validated = Validate(proposed);
            Persist(validated);
            _lastSource = validated.Source;
        }
    }

    private void Persist(EpgOptions validated)
    {
        var path = SettingsPath(validated.Source);
        WriteFileAtomic(path, tmp => File.WriteAllText(
            tmp, JsonSerializer.Serialize(validated), PortalUtil.Utf8NoBom));
        switch (validated.Source)
        {
            case TvtvSource: _tvtv = validated; break;
            case GracenoteSource: _gracenote = validated; break;
            case LocalSource: _local = validated; break;
        }
    }

    private void Load()
    {
        var legacy = ReadOptions(_legacyPath);
        _tvtv = LoadSource(TvtvSource, legacy);
        _gracenote = LoadSource(GracenoteSource, legacy);
        _local = LoadSource(LocalSource, legacy);
        if (legacy != null) _lastSource = legacy.Source;
        else if (_tvtv.Enabled) _lastSource = TvtvSource;
        else if (_gracenote.Enabled) _lastSource = GracenoteSource;
        else if (_local.Enabled) _lastSource = LocalSource;
        else _lastSource = TvtvSource;
    }

    private EpgOptions LoadSource(string source, EpgOptions? legacy)
    {
        var saved = ReadOptions(SettingsPath(source));
        if (saved != null && saved.Source == source) return saved;
        if (legacy != null && legacy.Source == source) return legacy;
        return Validate(EpgOptions.Default with { Source = source });
    }

    private static EpgOptions? ReadOptions(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var options = JsonSerializer.Deserialize<EpgOptions>(File.ReadAllText(path));
            if (options == null) return null;
            if (string.IsNullOrWhiteSpace(options.Source)) options = options with { Source = TvtvSource };
            return Validate(options);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or HttpError)
        {
            PortalLog.Warn($"Unable to load EPG settings from {Path.GetFileName(path)}: {e.Message}");
            return null;
        }
    }

    private string SettingsPath(string source) => source switch
    {
        TvtvSource => Path.Combine(_directory, TvtvFileName),
        GracenoteSource => Path.Combine(_directory, GracenoteFileName),
        LocalSource => Path.Combine(_directory, LocalFileName),
        _ => throw new HttpError(400, "Source EPG inconnue.")
    };

    public void WriteXmltv(string xml, string? fileName = null)
    {
        lock (_gate)
        {
            if (!_local.Enabled)
                throw new HttpError(409, "Activez le guide avant d’importer des données.");
            var target = LocalGuideTarget(fileName);
            WriteFileAtomic(target, tmp => File.WriteAllText(tmp, xml, PortalUtil.Utf8NoBom));
            AdoptLocalGuideFileName(target);
        }
    }

    public void WriteLocalXmltvBytes(byte[] xml, string? fileName = null)
    {
        lock (_gate)
        {
            if (!_local.Enabled)
                throw new HttpError(409, "Activez le guide local avant d’importer des données.");
            var target = LocalGuideTarget(fileName);
            WriteFileAtomic(target, tmp => File.WriteAllBytes(tmp, xml));
            AdoptLocalGuideFileName(target);
        }
    }

    private string LocalGuideTarget(string? fileName)
    {
        var name = string.IsNullOrWhiteSpace(fileName)
            ? NormalizeLocalGuideFileName(_local.LocalGuideFileName)
            : ImportedLocalGuideFileName(fileName);
        return Path.Combine(_directory, name);
    }

    private void AdoptLocalGuideFileName(string target)
    {
        var name = NormalizeLocalGuideFileName(Path.GetFileName(target));
        if (string.Equals(NormalizeLocalGuideFileName(_local.LocalGuideFileName), name, StringComparison.Ordinal))
            return;
        Persist(_local with { LocalGuideFileName = name });
    }

    public void WriteGracenoteXmltv(byte[] xml)
    {
        lock (_gate)
        {
            if (!_gracenote.Enabled)
                throw new HttpError(409, "Activez la source Gracenote avant d’importer un fichier XMLTV.");
            WriteFileAtomic(GracenoteXmltvPath, tmp => File.WriteAllBytes(tmp, xml));
        }
    }

    private void WriteFileAtomic(string target, Action<string> write)
    {
        Directory.CreateDirectory(_directory);
        var tmp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            write(tmp);
            File.Move(tmp, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }
}
