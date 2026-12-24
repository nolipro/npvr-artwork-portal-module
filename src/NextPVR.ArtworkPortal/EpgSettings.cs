using System.Text.Json;
using System.Text.RegularExpressions;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Optional, offline XMLTV source configuration. No TV Media credentials or web scraper.
/// Stored outside NextPVR's config.xml; OFF unless explicitly enabled.
/// </summary>
public sealed record EpgOptions(bool Enabled, string PostalCode, string Reception, string Provider)
{
    public static EpgOptions Default => new(false, "", "", "");
}

public sealed class EpgSettings
{
    private const string FileName = "epg-settings.json";
    private static readonly Regex Postal = new(
        @"^[ABCEGHJ-NPRSTVXY]\d[ABCEGHJ-NPRSTVXYZ] \d[ABCEGHJ-NPRSTVXYZ]\d$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly HashSet<string> Receptions = new(StringComparer.Ordinal)
    { "cable", "satellite", "antenna", "iptv" };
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

    public static string? NormalizePostal(string? postal)
    {
        var compact = (postal ?? "").Trim().Replace(" ", "", StringComparison.Ordinal)
            .ToUpperInvariant();
        if (compact.Length != 6) return null;
        var formatted = compact[..3] + " " + compact[3..];
        return Postal.IsMatch(formatted) ? formatted : null;
    }

    public static EpgOptions Validate(EpgOptions proposed)
    {
        var postal = string.IsNullOrWhiteSpace(proposed.PostalCode)
            ? "" : NormalizePostal(proposed.PostalCode)
                ?? throw new HttpError(400, "Invalid Canadian postal code (e.g., J2G 1A1).");
        var reception = (proposed.Reception ?? "").Trim().ToLowerInvariant();
        if (reception.Length != 0 && !Receptions.Contains(reception))
            throw new HttpError(400, "Invalid reception type.");
        var provider = (proposed.Provider ?? "").Trim();
        if (provider.Length > 100 || provider.Any(char.IsControl))
            throw new HttpError(400, "Invalid provider name.");
        if (proposed.Enabled)
        {
            if (postal.Length == 0) throw new HttpError(400, "Postal code is required when EPG is enabled.");
            if (reception.Length == 0) throw new HttpError(400, "Reception type is required when EPG is enabled.");
            if (reception != "antenna" && provider.Length == 0)
                throw new HttpError(400, "Provider is required for cable, satellite and IPTV.");
        }
        return new EpgOptions(proposed.Enabled, postal, reception, provider);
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
            return data == null ? EpgOptions.Default : Validate(data);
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
            if (!_current.Enabled) throw new HttpError(409, "Enable the EPG source before importing guide data.");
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
