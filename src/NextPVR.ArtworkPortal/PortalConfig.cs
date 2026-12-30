using System.Globalization;
using System.Reflection;

namespace NextPVR.ArtworkPortal;

public static class PortalInfo
{
    public const string Version = "2.5.10";
    public const string ModuleAssemblyName = "NextPVR.ArtworkPortal";
    public const string ModuleDependencyVersion = "2.5.10";
    public const string BasePath = "/artwork-portal";
}

public sealed class PortalConfig
{
    public const int TinyBytes = 2048;

    public string UserDataDir { get; }
    public string ShowsDir { get; }
    public string ThumbsDir { get; }
    public string BackupDir { get; }
    public string CacheDir { get; }
    public string ContainerShows { get; }
    public string NextPvrUrl { get; }
    public long MaxUploadBytes { get; }
    public int BackupKeep { get; }
    public bool ThemeEnabled { get; }
    public bool ReadOnly { get; }
    public int TinyBytesLimit => TinyBytes;

    private PortalConfig(
        string userDataDir,
        string showsDir,
        string thumbsDir,
        string backupDir,
        string cacheDir,
        string containerShows,
        string nextPvrUrl,
        long maxUploadBytes,
        int backupKeep,
        bool themeEnabled,
        bool readOnly)
    {
        UserDataDir = userDataDir;
        ShowsDir = showsDir;
        ThumbsDir = thumbsDir;
        BackupDir = backupDir;
        CacheDir = cacheDir;
        ContainerShows = containerShows;
        NextPvrUrl = nextPvrUrl;
        MaxUploadBytes = maxUploadBytes;
        BackupKeep = backupKeep;
        ThemeEnabled = themeEnabled;
        ReadOnly = readOnly;
    }

    public static PortalConfig Resolve(Func<string, string?>? env = null, bool allowReflection = true)
    {
        env ??= Environment.GetEnvironmentVariable;

        var userDataDir = ResolveUserDataDirectory(env, allowReflection);
        var showsDir = Path.Combine(userDataDir, "media", "shows");
        var thumbsDir = Path.Combine(userDataDir, "thumbs");
        var backupDir = Path.Combine(userDataDir, "artwork-portal-backups");
        var cacheDir = Path.Combine(userDataDir, "artwork-portal-cache");

        var containerShowsRaw = env("NPVR_CONTAINER_SHOWS")?.Trim();
        var containerShows = string.IsNullOrEmpty(containerShowsRaw)
            ? TrimEndSeparators(showsDir)
            : TrimEndSeparators(containerShowsRaw);

        var nextPvrRaw = env("NPVR_PUBLIC_URL")?.Trim();
        var nextPvrUrl = string.IsNullOrEmpty(nextPvrRaw)
            ? "../index.html"
            : TrimEndSlashes(nextPvrRaw);
        if (string.IsNullOrEmpty(nextPvrUrl)) nextPvrUrl = "../index.html";

        var mbRaw = env("MAX_UPLOAD_MB");
        var mb = double.TryParse(mbRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedMb) && parsedMb != 0
            ? parsedMb
            : 25.0;
        mb = Math.Max(1.0, mb);
        var maxUploadBytes = (long)Math.Round(mb * 1024.0 * 1024.0);

        var keepRaw = env("BACKUP_KEEP");
        var keep = int.TryParse(keepRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedKeep) && parsedKeep != 0
            ? parsedKeep
            : 80;
        keep = Math.Max(5, keep);

        var themeEnabled = !IsThemeDisabled(env("NPVR_THEME"));
        var readOnly = IsTruthy(env("PORTAL_READ_ONLY"));

        return new PortalConfig(
            userDataDir, showsDir, thumbsDir, backupDir, cacheDir,
            containerShows, nextPvrUrl, maxUploadBytes, keep, themeEnabled, readOnly);
    }

    private static bool IsTruthy(string? value)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return false;
        return v.Equals("1", StringComparison.OrdinalIgnoreCase)
            || v.Equals("true", StringComparison.OrdinalIgnoreCase)
            || v.Equals("yes", StringComparison.OrdinalIgnoreCase)
            || v.Equals("on", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsThemeDisabled(string? value)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return false;
        return v.Equals("off", StringComparison.OrdinalIgnoreCase)
            || v.Equals("none", StringComparison.OrdinalIgnoreCase)
            || v.Equals("classic", StringComparison.OrdinalIgnoreCase)
            || v.Equals("false", StringComparison.OrdinalIgnoreCase)
            || v == "0";
    }

    public void LogResolved(bool? effectiveTheme = null)
    {
        PortalLog.Info(PortalLog.LogT("log.moduleLoaded", PortalI18n.Vars(("version", PortalInfo.Version))));
        PortalLog.Info(PortalLog.LogT("log.userDataDir", PortalI18n.Vars(("dir", UserDataDir))));
        PortalLog.Info(PortalLog.LogT("log.showsDir", PortalI18n.Vars(("dir", ShowsDir))));
        PortalLog.Info(PortalLog.LogT("log.thumbsDir", PortalI18n.Vars(("dir", ThumbsDir))));
        PortalLog.Info(PortalLog.LogT("log.backupDir", PortalI18n.Vars(("dir", BackupDir))));
        PortalLog.Info(PortalLog.LogT("log.cacheDir", PortalI18n.Vars(("dir", CacheDir))));
        PortalLog.Info(PortalLog.LogT("log.containerShows", PortalI18n.Vars(("dir", ContainerShows))));
        PortalLog.Info(PortalLog.LogT("log.nextpvrUrl", PortalI18n.Vars(("url", NextPvrUrl))));
        var enabled = effectiveTheme ?? ThemeEnabled;
        PortalLog.Info(PortalLog.LogT(enabled ? "log.themeEnabled" : "log.themeDisabled"));
        PortalLog.Info(PortalLog.LogT(ReadOnly ? "log.readOnlyEnabled" : "log.readOnlyDisabled"));
    }

    private static string ResolveUserDataDirectory(Func<string, string?> env, bool allowReflection)
    {
        // 1. Explicit NextPVR user-data directory (set by the official Docker image and most installs).
        var fromEnv = env("NEXTPVR_DATADIR_USERDATA");
        if (!string.IsNullOrWhiteSpace(fromEnv)) return NormalizeDir(fromEnv);

        // 2. Ask NextPVR itself through reflection when running in-process.
        if (allowReflection)
        {
            var reflected = TryReadNextPvrUserDataDirectory();
            if (!string.IsNullOrWhiteSpace(reflected)) return NormalizeDir(reflected);
        }

        // 3. Configuration override / well-known defaults.
        var legacy = env("NPVR_CONFIG");
        if (!string.IsNullOrWhiteSpace(legacy)) return NormalizeDir(legacy);

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(home))
        {
            var dotNpvrData = Path.Combine(home, ".NPVR-data");
            if (Directory.Exists(dotNpvrData)) return NormalizeDir(dotNpvrData);
        }

        if (Directory.Exists("/config")) return NormalizeDir("/config");

        if (!string.IsNullOrWhiteSpace(home)) return NormalizeDir(Path.Combine(home, ".NPVR-data"));
        return NormalizeDir(Directory.GetCurrentDirectory());
    }

    private static string? TryReadNextPvrUserDataDirectory()
    {
        try
        {
            Type? type = null;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                type = asm.GetType("NUtility.SettingsHelper", throwOnError: false);
                if (type != null) break;
            }
            type ??= Type.GetType("NUtility.SettingsHelper, NUtility", throwOnError: false);
            if (type == null) return null;

            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

            var staticDirMethod = type.GetMethod("GetUserDataDirectory", flags | BindingFlags.Static, null, Type.EmptyTypes, null);
            if (staticDirMethod != null && staticDirMethod.ReturnType == typeof(string))
            {
                return staticDirMethod.Invoke(null, null) as string;
            }

            var getInstance = type.GetMethod("GetInstance", flags | BindingFlags.Static, null, Type.EmptyTypes, null);
            var instance = getInstance != null ? getInstance.Invoke(null, null) : null;
            if (instance == null) return null;
            var dirMethod = type.GetMethod("GetUserDataDirectory", flags | BindingFlags.Instance, null, Type.EmptyTypes, null);
            return dirMethod != null ? dirMethod.Invoke(instance, null) as string : null;
        }
        catch
        {
            return null;
        }
    }

    private static string NormalizeDir(string dir)
    {
        var full = Path.GetFullPath(dir.Trim());
        return Path.TrimEndingDirectorySeparator(full);
    }

    private static string TrimEndSeparators(string path)
    {
        var trimmed = path.TrimEnd('/', '\\');
        if (trimmed.Length == 0) return path.StartsWith('/') ? "/" : path;
        if (trimmed.Length == 2 && trimmed[1] == ':') return trimmed + Path.DirectorySeparatorChar;
        return trimmed;
    }

    private static string TrimEndSlashes(string value) => value.TrimEnd('/');
}
