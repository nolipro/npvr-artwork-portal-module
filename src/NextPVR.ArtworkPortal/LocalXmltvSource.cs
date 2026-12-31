using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace NextPVR.ArtworkPortal;

/// <summary>Generic, opt-in, read-only acquisition of local XMLTV from an operator-allowed path or HTTPS host.</summary>
public sealed class LocalXmltvSource
{
    public const int MaxBytes = 64 * 1024 * 1024;
    private readonly EpgSettings _settings;
    private readonly string _statePath;
    private readonly object _gate = new();
    private LocalImportState _state;
    private bool _running;
    // Optional synchronization hook used by the test assembly only.
    internal Func<CancellationToken, Task>? BeforeReadForTests { get; set; }


    private sealed record LocalImportState(DateTimeOffset? LastAttemptUtc = null,
        DateTimeOffset? LastSuccessUtc = null, string? LastError = null);

    public LocalXmltvSource(EpgSettings settings)
    {
        _settings = settings;
        _statePath = Path.Combine(Path.GetDirectoryName(settings.XmltvPath)!, "epg-local-run.json");
        try { _state = JsonSerializer.Deserialize<LocalImportState>(File.ReadAllText(_statePath)) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { _state = new(); }
    }

    public static bool IsConfigured(EpgOptions options) =>
        options.Enabled && options.Source == EpgSettings.LocalSource &&
        (options.LocalImportMode is "file" or "https") &&
        !string.IsNullOrWhiteSpace(options.LocalImportLocation);

    /// <summary>Validate that the destination belongs to an explicit server-operator allowlist.
    /// No paths, URLs or allowlist entries are echoed in HTTP results or logs.</summary>
    public static void ValidateLocation(string mode, string location)
    {
        if (mode == "file")
        {
            if (!Path.IsPathFullyQualified(location) || location.IndexOfAny(new[] { '\0', '\r', '\n' }) >= 0)
                throw new HttpError(400, "Un chemin de fichier absolu est requis.");
            string file;
            try { file = Path.GetFullPath(location); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
            { throw new HttpError(400, "Chemin XMLTV invalide."); }
            var roots = (Environment.GetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS") ?? "")
                .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (!roots.Any(root => IsAllowedRoot(file, root)))
                throw new HttpError(400, "Fichier hors des répertoires XMLTV autorisés par le serveur.");
            // Reject symlinks in the entire path, not just its final component.
            try
            {
                for (var current = file; current != null; current = Path.GetDirectoryName(current))
                {
                    if ((File.Exists(current) || Directory.Exists(current)) &&
                        (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                        throw new HttpError(400, "Les liens symboliques ne sont pas autorisés.");
                    if (Path.GetDirectoryName(current) == current) break;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            { throw new HttpError(400, "Chemin XMLTV inaccessible."); }
            return;
        }
        if (mode != "https" || !Uri.TryCreate(location, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length > 0 || uri.Fragment.Length > 0 ||
            uri.HostNameType != UriHostNameType.Dns || uri.Port != 443)
            throw new HttpError(400, "Une URL HTTPS standard est requise.");
        var hosts = (Environment.GetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_HOSTS") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (!hosts.Contains(uri.IdnHost, StringComparer.OrdinalIgnoreCase))
            throw new HttpError(400, "Hôte HTTPS non autorisé par le serveur.");
    }

    private static bool IsAllowedRoot(string file, string root)
    {
        try
        {
            if (!Path.IsPathFullyQualified(root)) return false;
            var fullRoot = Path.GetFullPath(root);
            var prefix = Path.EndsInDirectorySeparator(fullRoot) ? fullRoot : fullRoot + Path.DirectorySeparatorChar;
            return file.StartsWith(prefix, OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        { return false; }
    }

    public object Status(EpgOptions options)
    {
        lock (_gate)
        {
            DateTimeOffset? next = null;
            if (IsConfigured(options) && TvtvSchedule.TryParseTime(options.AutoUpdateTime, out _))
                next = TvtvSchedule.NextOccurrence(DateTimeOffset.UtcNow, options.AutoUpdateTime, options.AutoUpdateTimeZone,
                    _state.LastAttemptUtc, _state.LastSuccessUtc);
            return new
            {
                configured = IsConfigured(options),
                mode = options.LocalImportMode,
                running = _running,
                lastAttemptUtc = _state.LastAttemptUtc,
                lastSuccessUtc = _state.LastSuccessUtc,
                nextRunUtc = next,
                error = _state.LastError
            };
        }
    }

    public bool IsRunning
    {
        get
        {
            lock (_gate) return _running;
        }
    }

    public bool TryRemoveSource()
    {
        lock (_gate)
        {
            if (_running) return false;

            _settings.RemoveLocalSource();
            return true;
        }
    }

    public bool StartRefresh(EpgOptions options, CancellationToken token = default)
    {
        if (!IsConfigured(options)) return false;
        // Revalidate when starting: an administrator may have changed the allowlist.
        ValidateLocation(options.LocalImportMode, options.LocalImportLocation);
        lock (_gate)
        {
            if (_running) return false;

            // Reject stale options after a local source has been removed or changed.
            var current = _settings.Get(EpgSettings.LocalSource);
            if (!IsConfigured(current) ||
                current.LocalImportMode != options.LocalImportMode ||
                current.LocalImportLocation != options.LocalImportLocation)
                return false;

            _running = true;
            _state = _state with { LastAttemptUtc = DateTimeOffset.UtcNow, LastError = null };
            SaveState();
        }
        _ = Task.Run(async () =>
        {
            try
            {
                if (BeforeReadForTests is { } beforeRead)
                    await beforeRead(token).ConfigureAwait(false);

                var bytes = options.LocalImportMode == "file"
                    ? await ReadLocalAsync(options.LocalImportLocation, token).ConfigureAwait(false)
                    : await ReadHttpsAsync(options.LocalImportLocation, token).ConfigureAwait(false);
                EpgApi.ValidateGracenoteXmltv(bytes);
                // Only replace after the entire feed has been received and validated.
                var current = _settings.Get(EpgSettings.LocalSource);
                if (current.Enabled && current.LocalImportMode == options.LocalImportMode &&
                    current.LocalImportLocation == options.LocalImportLocation)
                    _settings.WriteLocalXmltvBytes(bytes);
                else throw new HttpError(409, "Configuration XMLTV modifiée pendant l’import.");
                lock (_gate)
                {
                    _state = _state with { LastSuccessUtc = DateTimeOffset.UtcNow, LastError = null };
                    SaveState();
                }
            }
            catch (Exception e)
            {
                lock (_gate)
                {
                    // Avoid publishing source paths, URL query tokens, or personal information.
                    _state = _state with { LastError = e is HttpError he && he.Status == 413
                        ? "size" : "failed" };
                    SaveState();
                }
                PortalLog.Warn("[local-xmltv] acquisition failed (details withheld)");
            }
            finally { lock (_gate) _running = false; }
        });
        return true;
    }

    public void RunScheduledIfDue(EpgOptions options, DateTimeOffset now)
    {
        if (!IsConfigured(options)) return;
        DateTimeOffset? attempted, success;
        lock (_gate) { if (_running) return; attempted = _state.LastAttemptUtc; success = _state.LastSuccessUtc; }
        if (TvtvSchedule.IsDue(now, options.AutoUpdateTime, options.AutoUpdateTimeZone,
            success, attempted)) StartRefresh(options);
    }

    private void SaveState()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_statePath)!);
            var tmp = _statePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try { File.WriteAllText(tmp, JsonSerializer.Serialize(_state)); File.Move(tmp, _statePath, true); }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
        catch (IOException) { /* The importer remains usable even if status persistence fails. */ }
        catch (UnauthorizedAccessException) { /* State is advisory only. */ }
    }

    private static async Task<byte[]> ReadLocalAsync(string path, CancellationToken token)
    {
        ValidateLocation("file", path);
        var info = new FileInfo(path);
        if (!info.Exists || info.Length > MaxBytes) throw new HttpError(info.Exists ? 413 : 404, "Fichier XMLTV inaccessible.");
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            8192, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return await ReadBoundedAsync(stream, token);
    }

    private static async Task<byte[]> ReadHttpsAsync(string url, CancellationToken token)
    {
        ValidateLocation("https", url);
        using var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseProxy = false, UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            ConnectCallback = async (context, ct) =>
            {
                var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct);
                var selected = addresses.FirstOrDefault(IsPublicAddress);
                if (selected == null || addresses.Any(address => !IsPublicAddress(address)))
                    throw new HttpRequestException("DNS address is not permitted.");
                var socket = new Socket(selected.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    await socket.ConnectAsync(selected, 443, ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch { socket.Dispose(); throw; }
            }
        };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(45) };
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
        if (response.StatusCode != HttpStatusCode.OK) throw new HttpError(502, "HTTPS XMLTV indisponible.");
        if (response.Content.Headers.ContentLength > MaxBytes) throw new HttpError(413, "XMLTV trop volumineux.");
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        return await ReadBoundedAsync(stream, token);
    }

    private static bool IsPublicAddress(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)) return false;
        var a = ip.GetAddressBytes();
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            return (a[0] & 0xE0) == 0x20 && !(a[0] == 0x20 && a[1] == 0x01 && a[2] == 0x0d && a[3] == 0xb8) &&
                !(a[0] == 0x20 && a[1] == 0x01 && a[2] == 0x00 && (a[3] & 0xf0) == 0x10);
        return a.Length == 4 && a[0] is > 0 and < 224 &&
            a[0] != 10 && a[0] != 127 &&
            !(a[0] == 100 && a[1] is >= 64 and <= 127) &&
            !(a[0] == 169 && a[1] == 254) &&
            !(a[0] == 172 && a[1] is >= 16 and <= 31) &&
            !(a[0] == 192 && (a[1] == 168 || a[1] == 0 || a[1] == 2 || a[1] == 88)) &&
            !(a[0] == 198 && (a[1] == 18 || a[1] == 19 || a[1] == 51 && a[2] == 100)) &&
            !(a[0] == 203 && a[1] == 0 && a[2] == 113);
    }

    private static async Task<byte[]> ReadBoundedAsync(Stream stream, CancellationToken token)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int count;
        while ((count = await stream.ReadAsync(chunk, token)) > 0)
        {
            if (buffer.Length + count > MaxBytes) throw new HttpError(413, "XMLTV trop volumineux.");
            buffer.Write(chunk, 0, count);
        }
        return buffer.ToArray();
    }
}
