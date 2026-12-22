namespace NextPVR.ArtworkPortal;

/// <summary>Theme identifiers accepted by the Settings theme switch and the environment toggle.</summary>
public static class PortalTheme
{
    public const string Artwork = "artwork";
    public const string Original = "original";

    /// <summary>Returns the canonical theme name, or null when the value is not a known theme.</summary>
    public static string? Normalize(string? value)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return null;
        if (v.Equals(Artwork, StringComparison.OrdinalIgnoreCase)) return Artwork;
        if (v.Equals(Original, StringComparison.OrdinalIgnoreCase)) return Original;
        return null;
    }
}

/// <summary>
/// Persistent Artwork Portal vs NextPVR original theme choice, stored next to the module's
/// other data (never inside NextPVR's config.xml or web files). Defaults to Artwork.
/// </summary>
public sealed class ThemePreference
{
    public const string FileName = "artwork-portal-theme.txt";

    private readonly string _path;
    private readonly object _sync = new();
    private string _current;

    public ThemePreference(string userDataDir)
    {
        _path = Path.Combine(userDataDir, FileName);
        _current = Load();
    }

    public string Current
    {
        get { lock (_sync) return _current; }
    }

    public void Set(string theme)
    {
        var normalized = PortalTheme.Normalize(theme)
            ?? throw new ArgumentException("Unknown theme", nameof(theme));
        lock (_sync)
        {
            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, normalized + "\n", PortalUtil.Utf8NoBom);
            File.Move(tmp, _path, overwrite: true);
            _current = normalized;
        }
    }

    private string Load()
    {
        try
        {
            if (!File.Exists(_path)) return PortalTheme.Artwork;
            return PortalTheme.Normalize(File.ReadAllText(_path)) ?? PortalTheme.Artwork;
        }
        catch
        {
            return PortalTheme.Artwork;
        }
    }
}
