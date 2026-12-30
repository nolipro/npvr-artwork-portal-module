using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Gracenote guide acquisition through the zap2xml hybrid pipeline. Launches
/// zap2xml_hybrid.sh --download-only, validates the produced XMLTV and publishes
/// gracenote.xml atomically. Status and credentials are stored beside the guide.
/// </summary>
public sealed class GracenoteEpg
{
    private const long MaxXmlBytes = 192 * 1024 * 1024;
    private const long MaxStateBytes = 256 * 1024;
    private const long MaxCredentialsBytes = 16 * 1024;
    private static readonly TimeSpan Freshness = TimeSpan.FromHours(12);
    private static readonly TimeSpan RetryCooldown = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan RunTimeout = TimeSpan.FromMinutes(90);

    private sealed class PersistedState
    {
        public DateTimeOffset? UpdatedUtc { get; set; }
        public DateTimeOffset? LastAutoAttemptUtc { get; set; }
        public DateTimeOffset? LastAttemptUtc { get; set; }
        public int Channels { get; set; }
        public int Programmes { get; set; }
        public long DownloadSeconds { get; set; }
    }

    private sealed class StoredCredentials
    {
        public string Username { get; set; } = "";
        public string Password { get; set; } = "";
    }

    private readonly string _userDataDir;
    private readonly string _directory;
    private readonly string _target;
    private readonly string _statePath;
    private readonly string _credentialsPath;
    private readonly string _scriptDirectory;
    private readonly object _gate = new();
    private PersistedState _state;
    private bool _running;
    private string _phaseKey = "";
    private LocalizedError? _error;

    private sealed record LocalizedError(string Key, string? Arg = null);

    private sealed class LocalizedFailureException : Exception
    {
        public LocalizedError Error { get; }
        public LocalizedFailureException(LocalizedError error) : base(error.Key) => Error = error;
    }

    private static string? LocalizeError(LocalizedError? error)
    {
        if (error == null) return null;
        return error.Arg == null
            ? PortalI18n.T(error.Key)
            : PortalI18n.T(error.Key, PortalI18n.Vars(("reason", error.Arg), ("detail", error.Arg), ("code", error.Arg), ("file", error.Arg)));
    }
    private long _runId;
    private DateTimeOffset? _runStartedUtc;
    private CancellationTokenSource? _cts;

    private string ProgressPath => Path.Combine(_directory, "gracenote", "logs", "zap2xml_progress.txt");

    public GracenoteEpg(string userDataDir)
    {
        _userDataDir = Path.GetFullPath(userDataDir);
        _directory = Path.Combine(_userDataDir, "artwork-portal");
        _target = Path.Combine(_directory, "gracenote.xml");
        _statePath = Path.Combine(_directory, "gracenote-status.json");
        _credentialsPath = Path.Combine(_directory, "gracenote-credentials.json");
        var configuredDirectory = Environment.GetEnvironmentVariable("GRACENOTE_SCRIPT_DIR") ?? "";
        _scriptDirectory = Path.GetFullPath(string.IsNullOrWhiteSpace(configuredDirectory)
            ? Path.Combine(_directory, "gracenote")
            : configuredDirectory.Trim());
        _state = LoadState();
    }

    private static LocalizedError MapFailure(Exception ex)
    {
        var message = ex.Message ?? "";
        if (message.Contains("Aucune chaîne Gracenote sélectionnée", StringComparison.OrdinalIgnoreCase))
            return new LocalizedError("epg.error.gracenote.noChannel");
        if (message.Contains("Base NextPVR introuvable pour le filtrage Gracenote", StringComparison.OrdinalIgnoreCase))
            return new LocalizedError("epg.error.gracenote.databaseMissing");
        if (message.Contains("Aucune chaîne active associée à Gracenote", StringComparison.OrdinalIgnoreCase))
            return new LocalizedError("epg.error.gracenote.noActiveChannel");
        if (message.Contains("Identifiant Gracenote invalide", StringComparison.OrdinalIgnoreCase))
            return new LocalizedError("epg.error.gracenote.invalidId", message);
        if (message.Contains("identifiants Gracenote", StringComparison.OrdinalIgnoreCase))
            return new LocalizedError("epg.error.gracenote.credentials");
        if (message.Contains("dépasse la limite de 192 Mo", StringComparison.OrdinalIgnoreCase))
            return new LocalizedError("epg.error.gracenote.tooLarge");
        if (message.Contains("document XMLTV", StringComparison.OrdinalIgnoreCase) ||
            message.Contains("au moins une chaîne et une émission", StringComparison.OrdinalIgnoreCase))
            return new LocalizedError("epg.error.gracenote.invalidXml");
        return new LocalizedError("epg.error.gracenote.failed", message);
    }

    public bool HasCredentialOverride => File.Exists(_credentialsPath);

    public bool StartRefresh(EpgOptions options)
    {
        if (!options.Enabled || options.Source != EpgSettings.GracenoteSource) return false;
        if (!IsConfigured(out var missingFile))
        {
            lock (_gate)
            {
                _error = new LocalizedError("epg.error.gracenote.missingFile", missingFile);
                _phaseKey = "epg.phase.gracenote.configIncomplete";
            }
            return false;
        }
        CancellationTokenSource cts;
        long runId;
        lock (_gate)
        {
            if (_running) return false;
            _cts = new CancellationTokenSource();
            cts = _cts;
            runId = ++_runId;
            _running = true;
            _phaseKey = "epg.phase.gracenote.starting";
            _error = null;
            _runStartedUtc = DateTimeOffset.UtcNow;
            _state.LastAttemptUtc = DateTimeOffset.UtcNow;
            SaveState(_state);
        }
        try
        {
            if (File.Exists(ProgressPath)) File.Delete(ProgressPath);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        _ = Task.Run(() => RunRefreshAsync(options, runId, cts));
        return true;
    }

    public void Cancel()
    {
        lock (_gate)
        {
            _cts?.Cancel();
            _cts = null;
            _runId++;
            _running = false;
            _phaseKey = "epg.phase.gracenote.cancelled";
        }
    }

    public void SaveCredentials(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || username.Length > 320 || username.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(password) || password.Length > 1024 || password.Any(char.IsControl))
            throw new HttpError(400, "Identifiants Gracenote invalides.");
        Directory.CreateDirectory(_directory);
        var tmp = _credentialsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                if (!OperatingSystem.IsWindows())
                    File.SetUnixFileMode(tmp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                JsonSerializer.Serialize(stream, new StoredCredentials { Username = username.Trim(), Password = password });
            }
            File.Move(tmp, _credentialsPath, overwrite: true);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(_credentialsPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    public bool RunScheduledIfDue(EpgOptions options, DateTimeOffset nowUtc)
    {
        if (!options.Enabled || options.Source != EpgSettings.GracenoteSource || options.AutoUpdateTime.Length == 0)
            return false;
        lock (_gate)
        {
            var updated = _state.UpdatedUtc;
            if (!updated.HasValue && File.Exists(_target))
                updated = new DateTimeOffset(File.GetLastWriteTimeUtc(_target), TimeSpan.Zero);
            var lastAttempt = _state.LastAutoAttemptUtc;
            if (_state.LastAttemptUtc.HasValue && (!lastAttempt.HasValue || _state.LastAttemptUtc.Value > lastAttempt.Value))
                lastAttempt = _state.LastAttemptUtc;
            if (_running || !TvtvSchedule.IsDue(nowUtc, options.AutoUpdateTime, options.AutoUpdateTimeZone, updated, lastAttempt))
                return false;
            _state.LastAutoAttemptUtc = nowUtc.ToUniversalTime();
            SaveState(_state);
        }
        PortalLog.Info("[gracenote] scheduled auto-update " + options.AutoUpdateTime +
            (options.AutoUpdateTimeZone.Length > 0 ? " (" + options.AutoUpdateTimeZone + ")" : ""));
        return StartRefresh(options);
    }

    public void EnsureFresh(EpgOptions options)
    {
        if (!options.Enabled || options.Source != EpgSettings.GracenoteSource || !IsConfigured(out _)) return;
        lock (_gate)
        {
            if (_running) return;
            var file = new FileInfo(_target);
            var updated = _state.UpdatedUtc ??
                (file.Exists ? new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero) : (DateTimeOffset?)null);
            var now = DateTimeOffset.UtcNow;
            if ((updated.HasValue && now - updated.Value < Freshness) ||
                (_state.LastAttemptUtc.HasValue && now - _state.LastAttemptUtc.Value < RetryCooldown))
                return;
        }
        StartRefresh(options);
    }

    public object Status(EpgOptions? options = null)
    {
        bool running;
        string phaseKey;
        LocalizedError? error;
        PersistedState state;
        DateTimeOffset? runStarted;
        lock (_gate)
        {
            running = _running;
            phaseKey = _phaseKey;
            error = _error;
            state = _state;
            runStarted = _runStartedUtc;
        }
        long downloadedBytes = 0;
        long requests = 0;
        if (running)
        {
            try
            {
                if (File.Exists(ProgressPath))
                {
                    foreach (var line in File.ReadLines(ProgressPath))
                    {
                        var index = line.IndexOf('=');
                        if (index <= 0) continue;
                        var key = line[..index].Trim();
                        var value = line[(index + 1)..].Trim();
                        if (key == "bytes" &&
                            long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedBytes))
                            downloadedBytes = parsedBytes;
                        else if (key == "requests" &&
                            long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedRequests))
                            requests = parsedRequests;
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        var elapsedSeconds = running && runStarted.HasValue
            ? (long)Math.Max(0, (DateTimeOffset.UtcNow - runStarted.Value).TotalSeconds)
            : 0;
        var guideDays = options != null ? Math.Clamp(options.Days, 1, EpgSettings.MaxDays) : 0;
        var detailDays = options != null
            ? EpgSettings.ResolveDetailDays(options.Days, options.DetailDays)
            : 0;
        var file = new FileInfo(_target);
        var exists = file.Exists;
        var configured = IsConfigured(out var missingFile);
        var updated = state.UpdatedUtc ?? (exists ? new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero) : (DateTimeOffset?)null);
        var errorText = LocalizeError(error);
        var runningText = PortalI18n.T(string.IsNullOrEmpty(phaseKey) ? "epg.phase.gracenote.starting" : phaseKey);
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["running"] = running,
            ["phase"] = running
                ? runningText
                : (errorText ?? PortalI18n.T(exists ? "epg.phase.gracenote.available" : "epg.phase.gracenote.none")),
            ["detail"] = running ? runningText : errorText,
            ["completed"] = running ? 0 : (exists ? 1 : 0),
            ["total"] = running ? 0 : (exists ? 1 : 0),
            ["percent"] = running ? 0 : (exists ? 100 : 0),
            ["updatedUtc"] = updated,
            ["lastAutoAttemptUtc"] = state.LastAutoAttemptUtc,
            ["available"] = exists,
            ["bytes"] = exists ? file.Length : 0,
            ["downloadedBytes"] = running ? downloadedBytes : 0,
            ["requests"] = running ? requests : 0,
            ["elapsedSeconds"] = elapsedSeconds,
            ["downloadSeconds"] = running ? elapsedSeconds : state.DownloadSeconds,
            ["guideDays"] = guideDays,
            ["detailDays"] = detailDays,
            ["channels"] = state.Channels,
            ["programmes"] = state.Programmes,
            ["configured"] = configured,
            ["configurationError"] = configured ? null : PortalI18n.T("epg.error.gracenote.missingFile", PortalI18n.Vars(("file", missingFile))),
            ["error"] = errorText
        };
    }

    private async Task RunRefreshAsync(EpgOptions options, long runId, CancellationTokenSource runCts)
    {
        var workPath = Path.Combine(_directory, ".gracenote-" + runId.ToString(CultureInfo.InvariantCulture) + ".xml");
        try
        {
            Directory.CreateDirectory(_directory);
            Directory.CreateDirectory(Path.Combine(_directory, "gracenote"));
            var startInfo = new ProcessStartInfo("/bin/bash")
            {
                WorkingDirectory = Path.Combine(_directory, "gracenote"),
                UseShellExecute = false
            };
            startInfo.ArgumentList.Add(Path.Combine(_scriptDirectory, "zap2xml_hybrid.sh"));
            startInfo.ArgumentList.Add("--download-only");
            SetScriptEnvironment(startInfo, workPath, options);
            using var process = Process.Start(startInfo)
                ?? throw new LocalizedFailureException(new LocalizedError("epg.error.gracenote.launch"));
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(runCts.Token);
            timeoutCts.CancelAfter(RunTimeout);
            using var killRegistration = timeoutCts.Token.Register(() =>
            {
                try
                {
                    if (!process.HasExited) process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            });
            try
            {
                await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!runCts.IsCancellationRequested)
            {
                throw new LocalizedFailureException(new LocalizedError("epg.error.gracenote.timeout"));
            }
            runCts.Token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0)
            {
                var error = process.ExitCode switch
                {
                    75 => new LocalizedError("epg.error.gracenote.rateLimit"),
                    76 => new LocalizedError("epg.error.gracenote.incomplete"),
                    _ => new LocalizedError("epg.error.gracenote.pipeline",
                        process.ExitCode.ToString(CultureInfo.InvariantCulture))
                };
                throw new LocalizedFailureException(error);
            }
            if (!File.Exists(workPath))
                throw new LocalizedFailureException(new LocalizedError("epg.error.gracenote.noXml"));

            try
            {
                await ValidateWithPerlAsync(
                    workPath, options, timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!runCts.IsCancellationRequested)
            {
                throw new LocalizedFailureException(new LocalizedError("epg.error.gracenote.validationTimeout"));
            }

            var (channels, programmes) = GracenoteXmltvValidator.Validate(
                workPath, _target, compareProgrammeCount: false);
            var tmp = _target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(workPath, tmp, overwrite: true);
                File.Move(tmp, _target, overwrite: true);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
            var catalog = GracenoteChannelCatalog.RefreshFromCache(
                Path.Combine(_directory, "gracenote"));
            PortalLog.Info("[gracenote] channel catalog: " +
                (catalog?.Count ?? 0).ToString(CultureInfo.InvariantCulture) +
                " channels.");
            var finishedUtc = DateTimeOffset.UtcNow;
            var state = new PersistedState
            {
                UpdatedUtc = finishedUtc,
                Channels = channels,
                Programmes = programmes
            };
            lock (_gate)
            {
                if (_runId != runId) return;
                state.DownloadSeconds = _runStartedUtc.HasValue
                    ? (long)Math.Max(1, Math.Round((finishedUtc - _runStartedUtc.Value).TotalSeconds))
                    : 0;
                state.LastAutoAttemptUtc = _state.LastAutoAttemptUtc;
                state.LastAttemptUtc = _state.LastAttemptUtc;
                _state = state;
                _running = false;
                _phaseKey = "epg.phase.gracenote.upToDate";
                _error = null;
                SaveState(state);
            }
            PortalLog.Info("[gracenote] guide generated: " + channels.ToString(CultureInfo.InvariantCulture) +
                " channels, " + programmes.ToString(CultureInfo.InvariantCulture) + " programmes.");
        }
        catch (OperationCanceledException) when (runCts.IsCancellationRequested)
        {
            SetFailure(runId, new LocalizedError("epg.error.gracenote.cancelled"));
        }
        catch (LocalizedFailureException ex)
        {
            PortalLog.Error("[gracenote] acquisition failed: " + (LocalizeError(ex.Error) ?? ex.Error.Key), ex);
            SetFailure(runId, ex.Error);
        }
        catch (Exception ex)
        {
            PortalLog.Error("[gracenote] acquisition failed: " + ex.Message, ex);
            SetFailure(runId, MapFailure(ex));
        }
        finally
        {
            try
            {
                if (File.Exists(workPath)) File.Delete(workPath);
            }
            catch (IOException ex)
            {
                PortalLog.Warn("[gracenote] unable to remove temporary guide: " + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                PortalLog.Warn("[gracenote] unable to remove temporary guide: " + ex.Message);
            }
            lock (_gate)
            {
                if (_runId == runId) _cts = null;
            }
            runCts.Dispose();
        }
    }



    private async Task ValidateWithPerlAsync(
        string candidatePath,
        EpgOptions options,
        CancellationToken cancellationToken)
    {
        var validator = Path.Combine(_scriptDirectory, "validate_xmltv.pl");

        if (!File.Exists(validator))
            throw new LocalizedFailureException(new LocalizedError("epg.error.gracenote.missingFile", "validate_xmltv.pl"));

        var startInfo = new ProcessStartInfo("perl")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        // Le validateur XMLTV n'a besoin d'aucun secret Gracenote.
        startInfo.Environment.Remove("ZAP2XML_USER");
        startInfo.Environment.Remove("ZAP2XML_PASSWORD");
        startInfo.Environment.Remove("GRACENOTE_PASSWORD");
        startInfo.Environment.Remove("GRACENOTE_TOKEN");

        startInfo.ArgumentList.Add(validator);
        startInfo.ArgumentList.Add(
            "--guide-days=" +
            Math.Clamp(options.Days, 1, 15)
                .ToString(CultureInfo.InvariantCulture));

        if (options.ChannelMode is "active" or "selected")
            startInfo.ArgumentList.Add("--allow-channel-change");

        startInfo.ArgumentList.Add(candidatePath);

        if (File.Exists(_target))
            startInfo.ArgumentList.Add(_target);

        using var process = Process.Start(startInfo)
            ?? throw new LocalizedFailureException(new LocalizedError("epg.error.gracenote.launch"));

        using var registration = cancellationToken.Register(() =>
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        });

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();

        await process.WaitForExitAsync(cancellationToken)
            .ConfigureAwait(false);

        var stdout = await stdoutTask.ConfigureAwait(false);
        var stderr = await stderrTask.ConfigureAwait(false);

        if (process.ExitCode != 0)
            throw new LocalizedFailureException(new LocalizedError("epg.error.gracenote.validation",
                string.IsNullOrWhiteSpace(stderr) ? stdout.Trim() : stderr.Trim()));

        PortalLog.Info("[gracenote] validation Perl XMLTV réussie.");
    }

    private string ResolveGracenoteChannelIds(EpgOptions options)
    {
        if (options.ChannelMode == "selected")
        {
            var ids = (options.SelectedChannels ?? Array.Empty<string>())
                .Select(ExtractGracenoteChannelId)
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            if (ids.Length == 0)
                throw new InvalidOperationException("Aucune chaîne Gracenote sélectionnée.");

            return string.Join(",", ids);
        }

        var databasePath = Path.Combine(_userDataDir, "npvr.db3");

        if (!File.Exists(databasePath))
            throw new InvalidOperationException("Base NextPVR introuvable pour le filtrage Gracenote.");

        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
            DefaultTimeout = 5
        };

        using var connection = new SqliteConnection(builder.ToString());
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT DISTINCT c.epg_mapping
            FROM CHANNEL c
            WHERE EXISTS (
                SELECT 1
                FROM CHANNEL_MAPPING cm
                WHERE cm.channel_oid = c.oid
                  AND cm.enabled != 0
            )
            AND trim(coalesce(c.epg_mapping, '')) != ''
            """;

        var selected = new HashSet<string>(StringComparer.Ordinal);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var mapping = reader.GetString(0);
            var match = Regex.Match(
                mapping,
                @"<mapping_id>\s*([^<]+)\s*</mapping_id>",
                RegexOptions.IgnoreCase);

            if (!match.Success)
                continue;

            var value = match.Groups[1].Value.Trim();

            if (!Regex.IsMatch(value, @"^I\d+(?:\.\d+)*\.(\d+)\.gracenote\.com$", RegexOptions.IgnoreCase))
                continue;

            selected.Add(ExtractGracenoteChannelId(value));
        }

        if (selected.Count == 0)
            throw new InvalidOperationException(
                "Aucune chaîne active associée à Gracenote. Acquisition annulée.");

        return string.Join(",", selected.OrderBy(x => long.Parse(x, CultureInfo.InvariantCulture)));
    }

    private static string ExtractGracenoteChannelId(string value)
    {
        var match = Regex.Match(
            value,
            @"^I\d+(?:\.\d+)*\.(\d+)\.gracenote\.com$",
            RegexOptions.IgnoreCase);

        if (!match.Success)
            throw new InvalidOperationException("Identifiant Gracenote invalide : " + value);

        return match.Groups[1].Value;
    }

    private void SetScriptEnvironment(ProcessStartInfo startInfo, string workPath, EpgOptions options)
    {
        var scriptPath = Path.Combine(_scriptDirectory, "zap2xml_hybrid.pl");
        var postprocessPath = Path.Combine(_scriptDirectory, "epg_postprocess_v2.pl");
        var configPath = Path.Combine(_directory, "gracenote", "zap2xmlrc_v2");
        var logDirectory = Path.Combine(_directory, "gracenote", "logs");
        Directory.CreateDirectory(logDirectory);
        startInfo.Environment["BASE_DIR"] = Path.Combine(_directory, "gracenote");
        startInfo.Environment["CACHE_DIR"] = Path.Combine(_directory, "gracenote", "cache");
        startInfo.Environment["CONFIG_FILE"] = configPath;
        startInfo.Environment["ZAP2XML"] = scriptPath;
        startInfo.Environment["POSTPROC"] = postprocessPath;
        startInfo.Environment["WORK_XML"] = workPath;
        startInfo.Environment["EPG_DIR"] = _directory;
        startInfo.Environment["EPG_NAME"] = "gracenote.xml";
        startInfo.Environment["NEXTPVR_CONFIG"] = Path.Combine(_userDataDir, "config.xml");
        startInfo.Environment["NPVR_DB"] = Path.Combine(_userDataDir, "npvr.db3");
        startInfo.Environment["LOG_DIR"] = logDirectory;
        startInfo.Environment["LOG_FILE"] = Path.Combine(logDirectory, "zap2xml_hybrid.log");
        startInfo.Environment["GRACENOTE_PROGRESS_FILE"] = ProgressPath;
        startInfo.Environment["LOCK_DIR"] = Path.Combine(_directory, "gracenote", ".zap2xml_hybrid.lock");
        startInfo.Environment["GUIDE_DAYS"] = Math.Clamp(options.Days, 1, 15).ToString(CultureInfo.InvariantCulture);
        startInfo.Environment["GRACENOTE_COUNTRY"] = options.Country == "US" ? "USA" : "CAN";
        startInfo.Environment["GRACENOTE_POSTAL_CODE"] = EpgSettings.CompactPostal(options.PostalCode);
        if (options.ChannelMode != "all")
            startInfo.Environment["GRACENOTE_SELECTED_CHANNEL_IDS"] =
                ResolveGracenoteChannelIds(options);
        else
            startInfo.Environment.Remove("GRACENOTE_SELECTED_CHANNEL_IDS");

        startInfo.Environment["INCLUDE_DETAILS"] = "1";
        var detailDays = EpgSettings.ResolveDetailDays(options.Days, options.DetailDays);
        startInfo.Environment["DETAILS_HOURS"] =
            (detailDays * 24).ToString(CultureInfo.InvariantCulture);
        var credentials = LoadCredentials();
        if (credentials != null)
        {
            startInfo.Environment["ZAP2XML_USER"] = credentials.Username;
            startInfo.Environment["ZAP2XML_PASSWORD"] = credentials.Password;
        }
        startInfo.Environment["LIVE_SIGNIFICANCE"] = "0";
    }

    private StoredCredentials? LoadCredentials()
    {
        if (!File.Exists(_credentialsPath)) return null;
        if (new FileInfo(_credentialsPath).Length > MaxCredentialsBytes)
            throw new InvalidOperationException("Le fichier d’identifiants Gracenote est trop volumineux.");
        using var stream = File.OpenRead(_credentialsPath);
        var credentials = JsonSerializer.Deserialize<StoredCredentials>(stream)
            ?? throw new InvalidOperationException("Le fichier d’identifiants Gracenote est invalide.");
        if (string.IsNullOrWhiteSpace(credentials.Username) || string.IsNullOrWhiteSpace(credentials.Password))
            throw new InvalidOperationException("Le fichier d’identifiants Gracenote est incomplet.");
        return credentials;
    }

    private bool IsConfigured(out string missingFile)
    {
        string[] required =
        {
            Path.Combine(_scriptDirectory, "zap2xml_hybrid.sh"),
            Path.Combine(_scriptDirectory, "zap2xml_hybrid.pl"),
            Path.Combine(_scriptDirectory, "epg_postprocess_v2.pl"),
            Path.Combine(_userDataDir, "config.xml"),
            Path.Combine(_userDataDir, "npvr.db3")
        };
        foreach (var path in required)
        {
            if (File.Exists(path)) continue;
            missingFile = Path.GetFileName(path);
            return false;
        }
        missingFile = "";
        return true;
    }

    private static (int Channels, int Programmes) ValidateXmltv(string path)
    {
        if (new FileInfo(path).Length > MaxXmlBytes)
            throw new InvalidOperationException("Le guide Gracenote dépasse la limite de 192 Mo.");
        var channels = 0;
        var programmes = 0;
        var rootFound = false;
        using var reader = XmlReader.Create(path, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            MaxCharactersInDocument = MaxXmlBytes
        });
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element) continue;
            if (reader.Depth == 0)
            {
                rootFound = reader.LocalName == "tv";
                if (!rootFound)
                    throw new InvalidOperationException("Le pipeline zap2xml n’a pas produit un document XMLTV.");
            }
            else if (reader.Depth == 1 && reader.LocalName == "channel") channels++;
            else if (reader.Depth == 1 && reader.LocalName == "programme") programmes++;
        }
        if (!rootFound || channels == 0 || programmes == 0)
            throw new InvalidOperationException("Le guide Gracenote doit contenir au moins une chaîne et une émission.");
        return (channels, programmes);
    }

    private PersistedState LoadState()
    {
        try
        {
            if (!File.Exists(_statePath) || new FileInfo(_statePath).Length > MaxStateBytes)
                return new PersistedState();
            return JsonSerializer.Deserialize<PersistedState>(File.ReadAllText(_statePath)) ?? new PersistedState();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new PersistedState();
        }
    }

    private void SaveState(PersistedState state)
    {
        try
        {
            Directory.CreateDirectory(_directory);
            var tmp = _statePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, JsonSerializer.Serialize(state), PortalUtil.Utf8NoBom);
                File.Move(tmp, _statePath, overwrite: true);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            PortalLog.Warn("[gracenote] unable to persist guide status: " + ex.Message);
        }
    }

    private void SetFailure(long runId, LocalizedError error)
    {
        lock (_gate)
        {
            if (_runId != runId) return;
            _running = false;
            _phaseKey = "epg.phase.gracenote.failed";
            _error = error;
        }
    }
}
