using System.Net;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Automatic TVTV.ca guide acquisition. Resolves providers from a Canadian
/// postal code and reception type, downloads multi-day Gracenote/TVTV grids
/// (6-hour windows, as required by the endpoint) and writes tvtv.xml atomically.
/// XMLTV channel ids remain tvtv.ca.{sourceId} so they keep matching channels
/// already associated in NextPVR (Settings → Channels).
/// </summary>
public sealed class TvtvNativeEpg
{
    private const string ProvidersBase = "https://tvlistings.gracenote.com/gapzap_webapi/api/Providers/getPostalCodeProviders/CAN/";
    private const string GridBase = "https://tvlistings.gracenote.com/api/grid";
    private const string UserAgent = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    private const int MaxChunkBytes = 24 * 1024 * 1024;
    private const int MaxProviderBytes = 512 * 1024;
    private const int MaxXmlBytes = 192 * 1024 * 1024;
    private const int ChunkHours = 6;
    private const int ParallelChunks = 4;
    private static readonly TimeSpan Freshness = TimeSpan.FromHours(12);

    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AutomaticDecompression = DecompressionMethods.All,
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    })
    { Timeout = Timeout.InfiniteTimeSpan };

    public sealed record ProviderOption(
        string LineupId, string HeadendId, string Device, string Type,
        string Name, string Location, bool Recommended);

    public sealed record ProviderLookup(
        string PostalCode, string Reception, IReadOnlyList<ProviderOption> Providers, string? Notice);

    private sealed class PersistedState
    {
        public DateTimeOffset? UpdatedUtc { get; set; }
        public string LineupId { get; set; } = "";
        public string HeadendId { get; set; } = "";
        public string LineupName { get; set; } = "";
        public string Provider { get; set; } = "";
        public string PostalCode { get; set; } = "";
        public string Reception { get; set; } = "";
        public int Channels { get; set; }
        public int Programmes { get; set; }
        public DateTimeOffset? CoverageStart { get; set; }
        public DateTimeOffset? CoverageEnd { get; set; }
        public DateTimeOffset? LastAutoAttemptUtc { get; set; }
    }

    private readonly string _directory;
    private readonly string _target;
    private readonly string _statePath;
    private readonly object _gate = new();
    private PersistedState _state;
    private bool _running;
    private string _phase = "";
    private int _completed;
    private int _total;
    private string? _error;
    private long _runId;
    private CancellationTokenSource? _cts;

    public TvtvNativeEpg(string userDataDir)
    {
        _directory = Path.Combine(userDataDir, "artwork-portal");
        _target = Path.Combine(_directory, "tvtv.xml");
        _statePath = Path.Combine(_directory, "tvtv-status.json");
        _state = LoadState();
    }

    public string XmltvPath => _target;

    // ---------- Provider lookup ----------

    public async Task<ProviderLookup> LookupProvidersAsync(string postal, string reception, CancellationToken token)
    {
        var normalized = EpgSettings.NormalizePostal(postal)
            ?? throw new HttpError(400, "Code postal canadien invalide (ex. J0J 1R0).");
        var mode = EpgSettings.NormalizeReception(reception);
        if (mode.Length == 0) throw new HttpError(400, "Choisissez un type de réception.");
        var compact = EpgSettings.CompactPostal(normalized);
        if (mode == "antenna")
        {
            var ota = new ProviderOption($"CAN-OTA{compact}-DEFAULT", "lineupId", "-", "OTA",
                "Antenne locale (OTA)", "", true);
            return new ProviderLookup(normalized, mode, new[] { ota }, null);
        }
        var url = ProvidersBase + Uri.EscapeDataString(compact) + "/orbebb/fr";
        var payload = await GetBoundedAsync(url, MaxProviderBytes, token, TimeSpan.FromSeconds(25)).ConfigureAwait(false);
        return ParseProviders(payload, normalized, mode);
    }

    public static ProviderLookup ParseProviders(string payload, string normalizedPostal, string reception)
    {
        var compact = EpgSettings.CompactPostal(normalizedPostal);
        var list = new List<ProviderOption>();
        try
        {
            using var doc = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 16 });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !TryProperty(root, "Providers", out var providers) ||
                providers.ValueKind != JsonValueKind.Array)
                throw new FormatException("Liste des fournisseurs TVTV invalide.");
            var wanted = reception switch
            {
                "cable" or "iptv" => "CABLE",
                "satellite" => "SATELLITE",
                "antenna" => "OTA",
                _ => ""
            };
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var provider in providers.EnumerateArray())
            {
                if (provider.ValueKind != JsonValueKind.Object) continue;
                var type = Scalar(provider, "type").ToUpperInvariant();
                if (type != wanted) continue;
                var lineupId = Scalar(provider, "lineupId").Trim();
                var name = CleanScalar(provider, "name", 120);
                var location = CleanScalar(provider, "location", 120);
                if (type == "OTA" || lineupId.Contains("lineupId", StringComparison.OrdinalIgnoreCase) ||
                    lineupId.Length == 0)
                {
                    if (reception == "antenna" && list.Count == 0)
                        list.Add(new ProviderOption($"CAN-OTA{compact}-DEFAULT", "lineupId", "-", "OTA",
                            "Antenne locale (OTA)", "", true));
                    continue;
                }
                if (lineupId.Length > 80 || !lineupId.StartsWith("CAN-", StringComparison.Ordinal) ||
                    !lineupId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')) continue;
                var parts = lineupId.Split('-');
                var headend = Scalar(provider, "headendId").Trim();
                if (headend.Length == 0 && parts.Length >= 3) headend = parts[1];
                if (headend.Length == 0 || headend.Length > 40 ||
                    !headend.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')) continue;
                var device = Scalar(provider, "device").Trim();
                if (device.Length == 0) device = "-";
                if (device.Length > 16 || !device.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')) continue;
                if (name.Length == 0) name = lineupId;
                var key = lineupId + "|" + headend + "|" + device;
                if (!seen.Add(key)) continue;
                list.Add(new ProviderOption(lineupId, headend, device, type, name, location, list.Count == 0));
                if (list.Count >= 100) break;
            }
        }
        catch (JsonException)
        {
            throw new FormatException("Liste des fournisseurs TVTV illisible.");
        }
        if (reception == "antenna" && list.Count == 0)
            list.Add(new ProviderOption($"CAN-OTA{compact}-DEFAULT", "lineupId", "-", "OTA",
                "Antenne locale (OTA)", "", true));
        var notice = list.Count == 0
            ? "Aucun fournisseur TVTV trouvé pour ce code postal et ce type de réception."
            : null;
        return new ProviderLookup(normalizedPostal, reception, list, notice);
    }

    // ---------- Background acquisition ----------

    public bool StartRefresh(EpgOptions options)
    {
        if (!options.Enabled || options.Source != EpgSettings.TvtvSource ||
            options.PostalCode.Length == 0 || options.Reception.Length == 0 ||
            options.LineupId.Length == 0 || options.HeadendId.Length == 0)
            return false;
        CancellationTokenSource cts;
        long runId;
        lock (_gate)
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = new CancellationTokenSource();
            cts = _cts;
            runId = ++_runId;
            _running = true;
            _phase = "Préparation du guide TVTV…";
            _completed = 0;
            _total = 0;
            _error = null;
        }
        _ = Task.Run(() => RunRefreshAsync(options, runId, cts.Token));
        return true;
    }

    public void Cancel()
    {
        lock (_gate)
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
            if (_running)
            {
                _running = false;
                _phase = "Téléchargement annulé";
            }
        }
    }

    /// <summary>
    /// Starts the configured daily refresh once per day at the chosen wall-clock time.
    /// Called by <see cref="TvtvAutoUpdateService"/> even when no UI is open.
    /// </summary>
    public bool RunScheduledIfDue(EpgOptions options, DateTimeOffset nowUtc)
    {
        if (!options.Enabled || options.Source != EpgSettings.TvtvSource ||
            options.LineupId.Length == 0 || options.HeadendId.Length == 0 ||
            options.AutoUpdateTime.Length == 0)
            return false;
        lock (_gate)
        {
            if (_running) return false;
            if (!TvtvSchedule.IsDue(nowUtc, options.AutoUpdateTime, options.AutoUpdateTimeZone,
                    _state.UpdatedUtc, _state.LastAutoAttemptUtc))
                return false;
            _state.LastAutoAttemptUtc = nowUtc.ToUniversalTime();
            SaveState(_state);
        }
        PortalLog.Info("[tvtv] scheduled auto-update " + options.AutoUpdateTime +
            (options.AutoUpdateTimeZone.Length > 0 ? " (" + options.AutoUpdateTimeZone + ")" : ""));
        return StartRefresh(options);
    }

    /// <summary>Triggers an automatic refresh when the configured guide is missing or stale.</summary>
    public void EnsureFresh(EpgOptions options)
    {
        if (!options.Enabled || options.Source != EpgSettings.TvtvSource ||
            options.LineupId.Length == 0 || options.HeadendId.Length == 0) return;
        lock (_gate)
        {
            if (_running) return;
            var exists = File.Exists(_target);
            var updated = _state.UpdatedUtc ??
                (exists ? new DateTimeOffset(File.GetLastWriteTimeUtc(_target), TimeSpan.Zero) : (DateTimeOffset?)null);
            var sameLineup = string.Equals(_state.LineupId, options.LineupId, StringComparison.OrdinalIgnoreCase) &&
                             string.Equals(_state.HeadendId, options.HeadendId, StringComparison.OrdinalIgnoreCase);
            if (exists && sameLineup && updated.HasValue && DateTimeOffset.UtcNow - updated.Value < Freshness)
                return;
        }
        StartRefresh(options);
    }

    private async Task RunRefreshAsync(EpgOptions options, long runId, CancellationToken token)
    {
        try
        {
            var days = Math.Clamp(options.Days, 1, EpgSettings.MaxDays);
            var now = DateTimeOffset.UtcNow;
            var start = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero).AddHours(-1);
            var total = (int)Math.Ceiling((days * 24 + 1) / (double)ChunkHours);
            Update(runId, () =>
            {
                _total = total;
                _completed = 0;
                _phase = "Téléchargement du guide TVTV…";
            });
            var builder = new TvtvGridXmltv.Builder();
            var done = 0;
            await Parallel.ForEachAsync(Enumerable.Range(0, total),
                new ParallelOptions { MaxDegreeOfParallelism = ParallelChunks, CancellationToken = token },
                async (index, ct) =>
                {
                    var time = start.AddHours(index * ChunkHours).ToUnixTimeSeconds();
                    var payload = await GetBoundedAsync(BuildGridUrl(options, time), MaxChunkBytes, ct,
                        TimeSpan.FromSeconds(75)).ConfigureAwait(false);
                    lock (builder) { builder.AddGridJson(payload); }
                    var count = Interlocked.Increment(ref done);
                    Update(runId, () => _completed = count);
                }).ConfigureAwait(false);

            Update(runId, () => _phase = "Conversion du guide XMLTV…");
            TvtvGridXmltv.BuildResult built;
            lock (builder) { built = builder.Build(); }
            var xml = built.Document.ToString(SaveOptions.DisableFormatting);
            var bytes = Encoding.UTF8.GetBytes(xml);
            if (bytes.Length > MaxXmlBytes) throw new InvalidOperationException("Guide TVTV trop volumineux (limite 192 Mo).");
            token.ThrowIfCancellationRequested();
            Directory.CreateDirectory(_directory);
            var tmp = Path.Combine(_directory, ".tvtv-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                await File.WriteAllBytesAsync(tmp, bytes, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                File.Move(tmp, _target, overwrite: true);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }

            DateTimeOffset? lastAttempt;
            lock (_gate) { lastAttempt = _state.LastAutoAttemptUtc; }
            var meta = new PersistedState
            {
                UpdatedUtc = DateTimeOffset.UtcNow,
                LastAutoAttemptUtc = lastAttempt,
                LineupId = options.LineupId,
                HeadendId = options.HeadendId,
                LineupName = options.LineupName,
                Provider = options.Provider,
                PostalCode = options.PostalCode,
                Reception = options.Reception,
                Channels = built.Channels,
                Programmes = built.Programmes,
                CoverageStart = built.CoverageStart,
                CoverageEnd = built.CoverageEnd
            };
            SaveState(meta);
            lock (_gate)
            {
                if (_runId != runId) return;
                _state = meta;
                _running = false;
                _completed = total;
                _total = total;
                _phase = "Guide à jour";
                _error = null;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Update(runId, () =>
            {
                _running = false;
                _phase = "Téléchargement annulé";
            });
        }
        catch (Exception ex)
        {
            var message = FriendlyError(ex);
            Update(runId, () =>
            {
                _running = false;
                _phase = "Erreur d’acquisition";
                _error = message;
            });
            PortalLog.Warn("[tvtv] guide acquisition failed: " + message);
        }
    }

    internal static string BuildGridUrl(EpgOptions options, long epochSeconds)
    {
        var ota = options.Reception == "antenna" || options.LineupType == "OTA";
        var headend = ota ? "lineupId" : options.HeadendId;
        var device = ota ? "-" : (options.Device.Length == 0 ? "-" : options.Device);
        return GridBase +
               "?aid=orbebb&country=CAN&postalCode=" + Uri.EscapeDataString(EpgSettings.CompactPostal(options.PostalCode)) +
               "&time=" + epochSeconds +
               "&timespan=" + ChunkHours +
               "&isOverride=true&userId=-&pref=-" +
               "&lineupId=" + Uri.EscapeDataString(options.LineupId) +
               "&headendId=" + Uri.EscapeDataString(headend) +
               "&device=" + Uri.EscapeDataString(device);
    }

    private static async Task<string> GetBoundedAsync(string url, int maxBytes, CancellationToken token, TimeSpan timeout)
    {
        Exception? last = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            token.ThrowIfCancellationRequested();
            if (attempt > 0)
                await Task.Delay(TimeSpan.FromMilliseconds(750 * (1 << (attempt - 1))), token).ConfigureAwait(false);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
            linked.CancelAfter(timeout);
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
                request.Headers.TryAddWithoutValidation("Accept", "application/json,text/plain,*/*");
                request.Headers.TryAddWithoutValidation("Accept-Language", "fr-CA,fr;q=0.9,en;q=0.8");
                using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token)
                    .ConfigureAwait(false);
                var status = (int)response.StatusCode;
                if (status is 429 or >= 500)
                {
                    last = new HttpRequestException($"TVTV a répondu HTTP {status}.");
                    if (attempt < 2) continue;
                    throw last;
                }
                if (status != 200)
                    throw new HttpRequestException($"TVTV a répondu HTTP {status}.");
                if (response.Content.Headers.ContentLength is long declaredLength && declaredLength > maxBytes)
                    throw new FormatException("Réponse TVTV trop volumineuse.");
                await using var stream = await response.Content.ReadAsStreamAsync(linked.Token).ConfigureAwait(false);
                using var buffer = new MemoryStream();
                var block = new byte[16 * 1024];
                while (true)
                {
                    var read = await stream.ReadAsync(block, linked.Token).ConfigureAwait(false);
                    if (read == 0) break;
                    if (buffer.Length + read > maxBytes)
                        throw new FormatException("Réponse TVTV trop volumineuse.");
                    buffer.Write(block, 0, read);
                }
                return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                last = new TimeoutException("TVTV n’a pas répondu à temps.");
                if (attempt == 2) throw last;
            }
            catch (HttpRequestException ex)
            {
                last = ex;
                if (attempt == 2) throw;
            }
            catch (IOException ex)
            {
                last = ex;
                if (attempt == 2) throw;
            }
        }
        throw last ?? new HttpRequestException("TVTV indisponible.");
    }

    private static string FriendlyError(Exception ex) => ex switch
    {
        TimeoutException => "TVTV.ca n’a pas répondu à temps.",
        HttpRequestException http => "Impossible de joindre TVTV.ca (" + http.Message + ").",
        FormatException format => format.Message,
        InvalidOperationException invalid => invalid.Message,
        IOException => "Impossible d’écrire le guide TVTV sur le disque.",
        _ => "Échec de l’acquisition du guide TVTV.ca."
    };

    // ---------- Status ----------

    public object Status(EpgSettings settings)
    {
        PersistedState state;
        bool running;
        string phase;
        int completed, total;
        string? error;
        lock (_gate)
        {
            state = _state;
            running = _running;
            phase = _phase;
            completed = _completed;
            total = _total;
            error = _error;
        }
        var options = settings.Current;
        var file = new FileInfo(_target);
        var available = file.Exists;
        var updated = state.UpdatedUtc ??
            (available ? new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero) : (DateTimeOffset?)null);
        var percent = total > 0 ? (int)Math.Round(100.0 * Math.Min(completed, total) / total) : 0;
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["running"] = running,
            ["phase"] = running ? phase : (available ? "Guide disponible" : "Aucun guide téléchargé"),
            ["detail"] = running ? phase : null,
            ["completed"] = completed,
            ["total"] = total,
            ["percent"] = running ? percent : (available ? 100 : 0),
            ["updatedUtc"] = updated,
            ["available"] = available,
            ["bytes"] = available ? file.Length : 0,
            ["channels"] = state.Channels,
            ["programmes"] = state.Programmes,
            ["coverageStart"] = state.CoverageStart,
            ["coverageEnd"] = state.CoverageEnd,
            ["lineupId"] = state.LineupId,
            ["lineupName"] = state.LineupName,
            ["provider"] = state.Provider,
            ["postalCode"] = state.PostalCode,
            ["reception"] = state.Reception,
            ["configuredLineupId"] = options.LineupId,
            ["error"] = error
        };
    }

    private void Update(long runId, Action action)
    {
        lock (_gate)
        {
            if (_runId != runId) return;
            action();
        }
    }

    private PersistedState LoadState()
    {
        try
        {
            if (!File.Exists(_statePath)) return new PersistedState();
            var info = new FileInfo(_statePath);
            if (info.Length > 256 * 1024) return new PersistedState();
            return JsonSerializer.Deserialize<PersistedState>(File.ReadAllText(_statePath)) ?? new PersistedState();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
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
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            PortalLog.Warn("[tvtv] unable to persist guide status: " + e.Message);
        }
    }

    // ---------- Parsing helpers ----------

    private static bool TryProperty(JsonElement obj, string name, out JsonElement value)
    {
        if (obj.TryGetProperty(name, out value)) return true;
        foreach (var property in obj.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    private static string Scalar(JsonElement obj, string key)
    {
        if (!TryProperty(obj, key, out var value)) return "";
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? "",
            JsonValueKind.Number => value.GetRawText(),
            _ => ""
        };
    }

    private static string CleanScalar(JsonElement obj, string key, int maxLength)
    {
        var raw = Scalar(obj, key);
        var chars = raw.Where(c => !char.IsControl(c)).ToArray();
        var clean = new string(chars).Trim();
        return clean.Length > maxLength ? clean[..maxLength] : clean;
    }
}
