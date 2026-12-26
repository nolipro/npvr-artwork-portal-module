using System.Text.Json;
using System.Text.RegularExpressions;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// EPG configuration. Two sources are supported: the automatic TVTV.ca guide
/// (postal code + reception + lineup) and the historical local JSON guide.
/// Stored outside NextPVR's config.xml; OFF unless explicitly enabled.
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
    string AutoUpdateTimeZone = "")
{
    public static EpgOptions Default => new(false, "", "", "");
}

public sealed class EpgSettings
{
    private const string FileName = "epg-settings.json";
    public const string TvtvSource = "tvtv";
    public const string LocalSource = "local";
    public const int DefaultDays = 14;
    public const int MaxDays = 15;

    private static readonly Regex AutoTimeZoneChars = new(
        @"^[A-Za-z0-9_+./ -]*$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex Postal = new(
        @"^[ABCEGHJ-NPRSTVXY]\d[ABCEGHJ-NPRSTVXYZ] \d[ABCEGHJ-NPRSTVXYZ]\d$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SafeToken = new(
        @"^[A-Za-z0-9._-]*$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly HashSet<string> Receptions = new(StringComparer.Ordinal)
    { "cable", "satellite", "antenna", "iptv" };
    private static readonly HashSet<string> LineupTypes = new(StringComparer.Ordinal)
    { "", "OTA", "CABLE", "SATELLITE", "IPTV" };
    private readonly object _gate = new();
    private readonly string _path;
    private EpgOptions _current;

    public EpgSettings(string userDataDir)
    {
        _path = Path.Combine(userDataDir, "artwork-portal", FileName);
        _current = Load();
    }

    public EpgOptions Current { get { lock (_gate) return _current; } }
    public string XmltvPath => Path.Combine(Path.GetDirectoryName(_path)!, "epg.xml");
    public string TvtvXmltvPath => Path.Combine(Path.GetDirectoryName(_path)!, "tvtv.xml");
    public string GuidePathFor(string source) =>
        NormalizeSource(source) == TvtvSource ? TvtvXmltvPath : XmltvPath;

    public static string NormalizeSource(string? source)
    {
        var value = (source ?? "").Trim().ToLowerInvariant();
        if (value.Length == 0) return TvtvSource;
        if (value is TvtvSource or LocalSource) return value;
        throw new HttpError(400, "Source EPG inconnue (tvtv ou local).");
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
        var compact = (postal ?? "").Trim().Replace(" ", "", StringComparison.Ordinal)
            .ToUpperInvariant();
        if (compact.Length != 6) return null;
        var formatted = compact[..3] + " " + compact[3..];
        return Postal.IsMatch(formatted) ? formatted : null;
    }

    public static string CompactPostal(string postal) => (postal ?? "").Trim().Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();

    private static string CleanToken(string? value, string label, int maxLength)
    {
        var text = (value ?? "").Trim();
        if (text.Length > maxLength || !SafeToken.IsMatch(text))
            throw new HttpError(400, $"Paramètre {label} invalide.");
        return text;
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
        var postal = string.IsNullOrWhiteSpace(proposed.PostalCode)
            ? "" : NormalizePostal(proposed.PostalCode)
                ?? throw new HttpError(400, "Code postal canadien invalide (ex. J2G 1A1).");
        var reception = NormalizeReception(proposed.Reception);
        var provider = CleanText(proposed.Provider, "fournisseur", 120);
        var lineups = source == TvtvSource;
        var lineupId = lineups ? CleanToken(proposed.LineupId, "lineup", 80) : "";
        var headendId = lineups ? CleanToken(proposed.HeadendId, "headend", 40) : "";
        var device = lineups ? CleanToken(proposed.Device, "device", 16) : "";
        var lineupType = lineups ? (proposed.LineupType ?? "").Trim().ToUpperInvariant() : "";
        if (!LineupTypes.Contains(lineupType))
            throw new HttpError(400, "Type de lineup invalide.");
        var lineupName = lineups ? CleanText(proposed.LineupName, "nom du lineup", 160) : "";
        var days = proposed.Days == 0 ? DefaultDays : proposed.Days;
        if (days < 1 || days > MaxDays)
            throw new HttpError(400, "Nombre de jours du guide invalide (1 à 15).");
        var autoUpdateTime = TvtvSchedule.NormalizeTime(proposed.AutoUpdateTime);
        var autoUpdateTimeZone = "";
        if (autoUpdateTime.Length > 0)
        {
            var zone = (proposed.AutoUpdateTimeZone ?? "").Trim();
            if (zone.Length > 64 || !AutoTimeZoneChars.IsMatch(zone))
                throw new HttpError(400, "Fuseau horaire de mise à jour automatique invalide.");
            autoUpdateTimeZone = zone;
        }

        if (proposed.Enabled && source == TvtvSource)
        {
            if (postal.Length == 0) throw new HttpError(400, "Code postal requis pour le guide TVTV.ca.");
            if (reception.Length == 0) throw new HttpError(400, "Type de réception requis pour le guide TVTV.ca.");
            if (reception == "antenna")
            {
                // The OTA lineup is fully determined by the postal code.
                var ota = $"CAN-OTA{CompactPostal(postal)}-DEFAULT";
                if (lineupId.Length == 0) lineupId = ota;
                if (headendId.Length == 0 && lineupId == ota)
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
        else if (source == LocalSource && proposed.Enabled && postal.Length == 0 && reception.Length == 0)
        {
            // Local guides do not require postal code or reception.
        }
        return new EpgOptions(proposed.Enabled, postal, reception, provider, source,
            lineupId, headendId, device, lineupType, lineupName, days, autoUpdateTime, autoUpdateTimeZone);
    }

    public void Save(EpgOptions proposed)
    {
        var valid = Validate(proposed);
        lock (_gate)
        {
            var dir = Path.GetDirectoryName(_path)!;
            Directory.CreateDirectory(dir);
            var tmp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, JsonSerializer.Serialize(valid), PortalUtil.Utf8NoBom);
                File.Move(tmp, _path, overwrite: true);
                _current = valid;
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
    }

    private EpgOptions Load()
    {
        try
        {
            if (!File.Exists(_path)) return EpgOptions.Default;
            var data = JsonSerializer.Deserialize<EpgOptions>(File.ReadAllText(_path));
            if (data == null) return EpgOptions.Default;
            // Older configurations did not carry a source field: migrate them to
            // the automatic TVTV.ca source (antenna lineups are derived on load).
            if (string.IsNullOrWhiteSpace(data.Source))
                data = data with { Source = TvtvSource };
            return Validate(data);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or HttpError)
        {
            // Never activate a malformed or inaccessible persisted configuration.
            return EpgOptions.Default;
        }
    }

    public void WriteXmltv(string xml)
    {
        lock (_gate)
        {
            if (!_current.Enabled) throw new HttpError(409, "Activez le guide avant d’importer des données.");
            if (_current.Source != LocalSource)
                throw new HttpError(409, "L’import JSON local est réservé à la source « fichier local ».");
            var dir = Path.GetDirectoryName(XmltvPath)!;
            Directory.CreateDirectory(dir);
            var tmp = XmltvPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, xml, PortalUtil.Utf8NoBom);
                File.Move(tmp, XmltvPath, overwrite: true);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
    }
}
