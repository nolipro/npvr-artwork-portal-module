using System.Runtime.InteropServices;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Builds a sanitized, human-readable diagnostics report: version, runtime, configuration
/// flags, storage paths, library statistics, TMDB boolean flags and TV guide availability.
/// It never includes tokens, passwords, admin keys or environment variables.
/// </summary>
internal static class DiagnosticsService
{
    internal static async Task<Dictionary<string, object?>> BuildAsync(PortalRuntime runtime, CancellationToken ct = default)
    {
        var config = runtime.Config;
        var result = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["version"] = PortalInfo.Version,
            ["moduleDependencyVersion"] = PortalInfo.ModuleDependencyVersion,
            ["runtime"] = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["framework"] = RuntimeInformation.FrameworkDescription,
                ["dotnetVersion"] = Environment.Version.ToString(),
                ["os"] = RuntimeInformation.OSDescription,
                ["architecture"] = RuntimeInformation.ProcessArchitecture.ToString(),
            },
            ["config"] = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["readOnly"] = config.ReadOnly,
                ["themeEnabled"] = runtime.IsThemeEnabled,
                ["themeEnvForced"] = runtime.ThemeEnvForced,
                ["theme"] = runtime.ThemePreference.Current,
                ["maxUploadBytes"] = config.MaxUploadBytes,
                ["backupKeep"] = config.BackupKeep,
                ["lang"] = PortalI18n.CurrentLang,
                ["basePath"] = PortalInfo.BasePath,
            },
            ["storage"] = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["userDataDir"] = config.UserDataDir,
                ["showsDir"] = config.ShowsDir,
                ["thumbsDir"] = config.ThumbsDir,
                ["backupDir"] = config.BackupDir,
                ["cacheDir"] = config.CacheDir,
                ["containerShows"] = config.ContainerShows,
                ["showsDirExists"] = DirExists(config.ShowsDir),
                ["npvrDatabasePresent"] = FileExists(Path.Combine(config.UserDataDir, "npvr.db3")),
            },
            ["tmdb"] = TmdbSettings.DiagnosticsState(config.UserDataDir),
        };

        try
        {
            result["grid"] = await runtime.Grid.GetDiagnosticsAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            result["grid"] = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["available"] = false,
                ["databasePresent"] = false,
                ["events"] = 0,
                ["assets"] = 0,
            };
        }

        try
        {
            var scan = await runtime.Library.GetScanAsync(false).ConfigureAwait(false);
            result["stats"] = scan.Stats.ToJson();
            result["scannedAt"] = scan.ScannedAt;
        }
        catch
        {
            result["stats"] = null;
            result["statsError"] = "unavailable";
        }

        try
        {
            result["backups"] = await runtime.Mutations.BackupStatsAsync().ConfigureAwait(false);
        }
        catch
        {
            result["backups"] = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["count"] = 0,
                ["bytes"] = 0L,
            };
        }

        return result;
    }

    private static bool DirExists(string path)
    {
        try { return Directory.Exists(path); }
        catch { return false; }
    }

    private static bool FileExists(string path)
    {
        try { return File.Exists(path); }
        catch { return false; }
    }
}
