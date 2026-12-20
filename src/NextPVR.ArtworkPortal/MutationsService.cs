using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NextPVR.ArtworkPortal;

public sealed class BackupResult
{
    public required string Dir { get; init; }
    public required List<string> Saved { get; init; }
}

public sealed class MutationsService
{
    private const int MaxUrlLength = 4096;
    private const int MaxRedirects = 5;
    private const int FetchTimeoutMs = 25000;

    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly Regex SlugUnsafe = new(@"[^\p{L}\p{N}_-]+", RegexOptions.Compiled);

    private readonly PortalConfig _config;
    private readonly LibraryService _lib;
    private readonly string _tmpDir;
    private readonly HttpClient _http;

    public MutationsService(PortalConfig config, LibraryService lib)
        : this(config, lib, null)
    {
    }

    internal MutationsService(PortalConfig config, LibraryService lib, HttpMessageHandler? handler)
    {
        _config = config;
        _lib = lib;
        _tmpDir = Path.Combine(config.CacheDir, "tmp");
        handler ??= new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(25),
        };
        _http = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
    }

    private int MaxUploadMb => (int)Math.Floor((double)_config.MaxUploadBytes / 1048576.0 + 0.5);

    private static string T(string key, IReadOnlyDictionary<string, object?>? vars = null)
        => PortalI18n.T(key, vars);

    private static string TimestampSlug(DateTime? when = null)
    {
        var d = when ?? DateTime.Now;
        return d.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { /* ignore */ }
    }

    private static string BodyString(IReadOnlyDictionary<string, string?> body, string key)
        => body.TryGetValue(key, out var v) && v != null ? v : "";

    // ---------- backups ----------

    internal async Task<BackupResult> CreateBackupAsync(
        string action,
        string baseName,
        IEnumerable<string?> files,
        Dictionary<string, object?> meta)
    {
        Directory.CreateDirectory(_config.BackupDir);
        var slug = SlugUnsafe.Replace(baseName, "_");
        if (slug.Length > 48) slug = slug[..48];
        if (slug.Length == 0) slug = "show";
        var dirName = $"{TimestampSlug()}-{action}-{slug}-{PortalUtil.RandomHex(2)}";
        var dir = Path.Combine(_config.BackupDir, dirName);
        Directory.CreateDirectory(dir);

        var saved = new List<string>();
        foreach (var f in files)
        {
            if (string.IsNullOrEmpty(f)) continue;
            try
            {
                File.Copy(Path.Combine(_config.ShowsDir, f), Path.Combine(dir, f));
                saved.Add(f);
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
            {
                // file did not exist before the mutation: nothing to back up
            }
        }

        var manifest = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["time"] = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
            ["action"] = action,
            ["base"] = baseName,
            ["files"] = saved,
        };
        foreach (var kv in meta) manifest[kv.Key] = kv.Value;
        var manifestJson = JsonSerializer.Serialize(manifest, ManifestJsonOptions);
        await PortalUtil.WriteTextAtomicAsync(Path.Combine(dir, "manifest.json"), manifestJson).ConfigureAwait(false);

        try { await PruneBackupsAsync().ConfigureAwait(false); } catch { /* ignore pruning errors */ }
        return new BackupResult { Dir = dir, Saved = saved };
    }

    private Task PruneBackupsAsync()
    {
        string[] dirs;
        try
        {
            dirs = Directory.GetDirectories(_config.BackupDir)
                .Select(Path.GetFileName)
                .Where(n => !string.IsNullOrEmpty(n))
                .Select(n => n!)
                .OrderByDescending(n => n, StringComparer.Ordinal)
                .ToArray();
        }
        catch
        {
            return Task.CompletedTask;
        }

        foreach (var name in dirs.Skip(_config.BackupKeep))
        {
            try { Directory.Delete(Path.Combine(_config.BackupDir, name), recursive: true); } catch { /* ignore */ }
        }
        return Task.CompletedTask;
    }

    private static (int Files, long Bytes) DirStats(string dir)
    {
        int files = 0;
        long bytes = 0;
        string[] entries;
        try { entries = Directory.GetFileSystemEntries(dir); }
        catch { return (0, 0); }
        foreach (var entry in entries)
        {
            try
            {
                var attr = File.GetAttributes(entry);
                var isDir = (attr & FileAttributes.Directory) != 0;
                var isLink = (attr & FileAttributes.ReparsePoint) != 0;
                if (isDir && !isLink)
                {
                    var sub = DirStats(entry);
                    files += sub.Files;
                    bytes += sub.Bytes;
                }
                else
                {
                    var fi = new FileInfo(entry);
                    files++;
                    bytes += fi.Length;
                }
            }
            catch
            {
                // ignore entry errors
            }
        }
        return (files, bytes);
    }

    public Task<Dictionary<string, object?>> BackupStatsAsync()
    {
        int count = 0;
        long bytes = 0;
        try
        {
            foreach (var dir in Directory.GetDirectories(_config.BackupDir))
            {
                count++;
                bytes += DirStats(dir).Bytes;
            }
        }
        catch
        {
            count = 0;
            bytes = 0;
        }
        return Task.FromResult(new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["count"] = count,
            ["bytes"] = bytes,
        });
    }

    // ---------- helpers ----------

    private async Task<ShowDetail> FreshShowAsync(string? baseName)
    {
        await _lib.GetScanAsync(force: true).ConfigureAwait(false);
        return await _lib.GetShowDetailModelAsync(baseName ?? "").ConfigureAwait(false);
    }

    private async Task<Dictionary<string, object?>?> DetailOrNullJsonAsync(string baseName)
    {
        try
        {
            var detail = await _lib.GetShowDetailModelAsync(baseName).ConfigureAwait(false);
            return detail.ToJson();
        }
        catch (HttpError e) when (e.Status == 404)
        {
            return null;
        }
    }

    // ---------- upload / URL import ----------

    internal async Task<Dictionary<string, object?>> ImportImageBufferAsync(string? baseName, string? kind, byte[] buf, string source)
    {
        if (kind == null || !LibraryService.Kinds.Contains(kind, StringComparer.Ordinal))
            throw new HttpError(400, T("mut.invalidKind"));
        if (buf.LongLength > _config.MaxUploadBytes)
            throw new HttpError(413, T("mut.fileTooLarge", PortalI18n.Vars(("mb", MaxUploadMb))));
        if (buf.Length < 100)
            throw new HttpError(400, T("mut.fileEmptyInvalid"));
        var det = ImageTools.DetectImage(buf);
        if (det == null)
            throw new HttpError(415, T("mut.formatUnrecognized"));

        var show = await FreshShowAsync(baseName).ConfigureAwait(false);
        Directory.CreateDirectory(_tmpDir);
        var tmpId = PortalUtil.RandomHex(8);
        var tmpSrc = Path.Combine(_tmpDir, $"{tmpId}.{det.Ext}");
        var tmpOut = Path.Combine(_tmpDir, $"{tmpId}.out.jpg");
        string? stage = null;

        try
        {
            await File.WriteAllBytesAsync(tmpSrc, buf).ConfigureAwait(false);
            string finalTmp;
            if (det.Jpeg)
            {
                var fi = new FileInfo(tmpSrc);
                if (!fi.Exists || ImageTools.ImageInfo(tmpSrc, fi.Length, PortalUtil.FileMtimeMs(fi)) == null)
                    throw new HttpError(415, T("mut.jpegUnreadable"));
                finalTmp = tmpSrc;
            }
            else
            {
                ImageTools.ConvertToJpeg(tmpSrc, tmpOut);
                finalTmp = tmpOut;
            }

            var previous = show.Arts[kind];
            var existingFile = previous.Exists ? previous.File : null;
            var targetFile = existingFile ?? $"{show.Base}{LibraryService.KindSuffix[kind]}";
            var catalogFile = show.Catalog.Exists ? show.Catalog.File : null;
            var containerPath = PortalUtil.PathStart(_config.ContainerShows, targetFile);

            var catalogChanged = false;
            string? catalogXml = null;
            string? warning = null;
            if (catalogFile != null && show.Catalog.Valid)
            {
                var raw = await File.ReadAllTextAsync(Path.Combine(_config.ShowsDir, catalogFile)).ConfigureAwait(false);
                var next = XmlCatalog.SetElement(raw, LibraryService.KindElement[kind], containerPath);
                if (next != raw)
                {
                    catalogChanged = true;
                    catalogXml = next;
                }
            }
            else if (catalogFile != null && !show.Catalog.Valid)
            {
                warning = T("mut.catalogUnreadableWarning");
            }

            var newSize = new FileInfo(finalTmp).Length;
            var backup = await CreateBackupAsync(
                source == "url" ? "import-url" : "upload",
                show.Base,
                new[] { existingFile, catalogChanged ? catalogFile : null },
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["kind"] = kind,
                    ["source"] = string.IsNullOrEmpty(source) ? "upload" : source,
                    ["previousFile"] = existingFile,
                    ["newFile"] = targetFile,
                    ["previousSize"] = previous.Exists ? previous.Size : 0L,
                    ["newSize"] = newSize,
                }).ConfigureAwait(false);

            stage = Path.Combine(_config.ShowsDir, $".portal-upload-{tmpId}.tmp");
            await using (var src = new FileStream(finalTmp, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.Asynchronous))
            await using (var dst = new FileStream(stage, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.Asynchronous))
            {
                await src.CopyToAsync(dst).ConfigureAwait(false);
            }
            if (!OperatingSystem.IsWindows())
            {
                try
                {
                    File.SetUnixFileMode(stage,
                        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
                }
                catch { /* best effort */ }
            }
            File.Move(stage, Path.Combine(_config.ShowsDir, targetFile), overwrite: true);
            stage = null;

            if (catalogChanged && catalogXml != null)
                await PortalUtil.WriteTextAtomicAsync(Path.Combine(_config.ShowsDir, catalogFile!), catalogXml).ConfigureAwait(false);

            if (previous.Exists)
            {
                TryDelete(_lib.ThumbPathFor(previous.File, previous.Size, previous.MtimeMs));
            }

            _lib.InvalidateScan();
            var updated = await _lib.GetShowDetailModelAsync(show.Base).ConfigureAwait(false);

            var messageKey = source == "url"
                ? (previous.Exists ? "mut.msgReplacedUrl" : "mut.msgAddedUrl")
                : (previous.Exists ? "mut.msgReplaced" : "mut.msgAdded");
            return new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["ok"] = true,
                ["show"] = updated.ToJson(),
                ["message"] = T(messageKey),
                ["messageKey"] = messageKey,
                ["catalogUpdated"] = catalogChanged,
                ["warning"] = warning,
                ["backup"] = backup.Saved.Count > 0 ? Path.GetFileName(backup.Dir) : null,
            };
        }
        finally
        {
            TryDelete(tmpSrc);
            TryDelete(tmpOut);
            if (stage != null) TryDelete(stage);
        }
    }

    public Task<Dictionary<string, object?>> HandleUploadAsync(string? baseName, string? kind, byte[] buf)
        => ImportImageBufferAsync(baseName, kind, buf, "upload");

    public async Task<Dictionary<string, object?>> HandleImportUrlAsync(IReadOnlyDictionary<string, string?> body)
    {
        var baseName = BodyString(body, "base");
        var kind = BodyString(body, "kind");
        var url = BodyString(body, "url").Trim();
        if (!LibraryService.Kinds.Contains(kind, StringComparer.Ordinal))
            throw new HttpError(400, T("mut.invalidKind"));
        if (url.Length == 0)
            throw new HttpError(400, T("mut.urlMissing"));

        // Make sure the show exists before starting the remote download.
        await FreshShowAsync(baseName).ConfigureAwait(false);
        var buf = await FetchRemoteImageAsync(url).ConfigureAwait(false);
        if (buf.Length == 0)
            throw new HttpError(400, T("mut.downloadedEmpty"));
        if (ImageTools.DetectImage(buf) == null)
            throw new HttpError(415, T("mut.notImage"));
        if (buf.Length < 100)
            throw new HttpError(400, T("mut.downloadedTooSmall"));
        return await ImportImageBufferAsync(baseName, kind, buf, "url").ConfigureAwait(false);
    }

    private static bool IsHttp(Uri uri)
        => string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
           || string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<Exception> Flatten(Exception e)
    {
        var queue = new Queue<Exception>();
        queue.Enqueue(e);
        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            yield return cur;
            if (cur is AggregateException agg)
            {
                foreach (var inner in agg.InnerExceptions) queue.Enqueue(inner);
            }
            else if (cur.InnerException != null)
            {
                queue.Enqueue(cur.InnerException);
            }
        }
    }

    internal string NetworkReason(Exception e)
    {
        foreach (var cur in Flatten(e))
        {
            if (cur is OperationCanceledException) return T("net.timeout25");
            if (cur is TimeoutException) return T("net.timeout25");
            if (cur is SocketException se) return T(SocketReasonKey(se.SocketErrorCode));
            if (cur is AuthenticationException ae) return T(AuthReasonKey(ae.Message));
            if (cur is HttpRequestException hre)
            {
                if (hre.HttpRequestError == HttpRequestError.NameResolutionError) return T("net.notFound");
                if (hre.HttpRequestError == HttpRequestError.ConnectionError && hre.InnerException == null) return T("net.refused");
            }
        }
        return T("net.generic");
    }

    private static string SocketReasonKey(SocketError code) => code switch
    {
        SocketError.ConnectionRefused => "net.refused",
        SocketError.HostNotFound or SocketError.NoData => "net.notFound",
        SocketError.TimedOut => "net.timeout",
        SocketError.ConnectionReset or SocketError.ConnectionAborted or SocketError.NotConnected or SocketError.Shutdown => "net.reset",
        SocketError.TryAgain => "net.dnsTemp",
        SocketError.HostUnreachable => "net.hostUnreachable",
        SocketError.NetworkUnreachable or SocketError.NetworkDown => "net.netUnreachable",
        _ => "net.generic",
    };

    private static string AuthReasonKey(string? message)
    {
        var m = (message ?? "").ToLowerInvariant();
        if (m.Contains("expired")) return "net.certExpired";
        if (m.Contains("self-signed") || m.Contains("self signed")) return "net.certSelfSigned";
        if (m.Contains("name") && (m.Contains("mismatch") || m.Contains("match") || m.Contains("differ"))) return "net.certAltName";
        return "net.certInvalid";
    }

    internal async Task<byte[]> FetchRemoteImageAsync(string rawUrl)
    {
        var input = (rawUrl ?? "").Trim();
        if (input.Length == 0) throw new HttpError(400, T("mut.urlMissing"));
        if (input.Length > MaxUrlLength) throw new HttpError(400, T("mut.urlTooLong"));
        if (!Uri.TryCreate(input, UriKind.Absolute, out var current))
            throw new HttpError(400, T("mut.urlInvalid"));
        if (!IsHttp(current)) throw new HttpError(400, T("mut.urlProtocol"));

        var maxBytes = _config.MaxUploadBytes;
        var maxMb = MaxUploadMb;
        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(FetchTimeoutMs));

        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            HttpResponseMessage res;
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, current);
                req.Headers.TryAddWithoutValidation("User-Agent", "NPVR-Artwork-Portal/2.0");
                req.Headers.TryAddWithoutValidation("Accept", "image/*,*/*;q=0.8");
                res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested)
            {
                throw new HttpError(502, T("mut.downloadFailed", PortalI18n.Vars(("reason", T("net.timeout25")))));
            }
            catch (Exception e)
            {
                throw new HttpError(502, T("mut.downloadFailed", PortalI18n.Vars(("reason", NetworkReason(e)))));
            }

            using (res)
            {
                var status = (int)res.StatusCode;
                if (status is 301 or 302 or 303 or 307 or 308)
                {
                    string? loc = null;
                    if (res.Headers.TryGetValues("Location", out var values)) loc = values.FirstOrDefault();
                    if (string.IsNullOrEmpty(loc))
                        throw new HttpError(502, T("mut.redirectNoTarget"));
                    if (hop == MaxRedirects)
                        throw new HttpError(502, T("mut.tooManyRedirects"));
                    Uri next;
                    try { next = new Uri(current, loc); }
                    catch (UriFormatException) { throw new HttpError(502, T("mut.redirectInvalid")); }
                    if (!IsHttp(next)) throw new HttpError(400, T("mut.redirectProtocol"));
                    current = next;
                    continue;
                }

                if (!res.IsSuccessStatusCode)
                {
                    var statusText = $"{status}{(string.IsNullOrWhiteSpace(res.ReasonPhrase) ? "" : " " + res.ReasonPhrase)}";
                    throw new HttpError(502, T("mut.remoteStatus", PortalI18n.Vars(("status", statusText))));
                }

                var declared = res.Content.Headers.ContentLength;
                if (declared is long dl && dl > maxBytes)
                    throw new HttpError(413, T("mut.remoteTooLarge", PortalI18n.Vars(("mb", maxMb))));

                using var ms = new MemoryStream();
                long total = 0;
                try
                {
                    await using var stream = await res.Content.ReadAsStreamAsync(timeoutCts.Token).ConfigureAwait(false);
                    var buffer = new byte[64 * 1024];
                    int read;
                    while ((read = await stream.ReadAsync(buffer, timeoutCts.Token).ConfigureAwait(false)) > 0)
                    {
                        total += read;
                        if (total > maxBytes)
                            throw new HttpError(413, T("mut.remoteTooLarge", PortalI18n.Vars(("mb", maxMb))));
                        ms.Write(buffer, 0, read);
                    }
                }
                catch (HttpError)
                {
                    throw;
                }
                catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested)
                {
                    throw new HttpError(502, T("mut.downloadInterrupted", PortalI18n.Vars(("reason", T("net.timeout25")))));
                }
                catch (Exception e)
                {
                    throw new HttpError(502, T("mut.downloadInterrupted", PortalI18n.Vars(("reason", NetworkReason(e)))));
                }
                return ms.ToArray();
            }
        }
        throw new HttpError(502, T("mut.tooManyRedirects"));
    }

    // ---------- delete artwork ----------

    public async Task<Dictionary<string, object?>> HandleDeleteArtAsync(IReadOnlyDictionary<string, string?> body)
    {
        var baseName = BodyString(body, "base");
        var kind = BodyString(body, "kind");
        if (!LibraryService.Kinds.Contains(kind, StringComparer.Ordinal))
            throw new HttpError(400, T("mut.invalidKind"));

        var show = await FreshShowAsync(baseName).ConfigureAwait(false);
        var art = show.Arts[kind];
        if (!art.Exists)
            throw new HttpError(404, T("mut.noImageToDelete"));

        var catalogFile = show.Catalog.Exists ? show.Catalog.File : null;
        var catalogChanged = false;
        string? catalogXml = null;
        if (catalogFile != null && show.Catalog.Valid)
        {
            var raw = await File.ReadAllTextAsync(Path.Combine(_config.ShowsDir, catalogFile)).ConfigureAwait(false);
            var next = XmlCatalog.RemoveElement(raw, LibraryService.KindElement[kind]);
            if (next != raw)
            {
                catalogChanged = true;
                catalogXml = next;
            }
        }

        await CreateBackupAsync(
            "delete-art", show.Base,
            new[] { art.File, catalogChanged ? catalogFile : null },
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["kind"] = kind,
                ["deleted"] = art.File,
            }).ConfigureAwait(false);

        File.Delete(Path.Combine(_config.ShowsDir, art.File));
        if (catalogChanged && catalogXml != null)
            await PortalUtil.WriteTextAtomicAsync(Path.Combine(_config.ShowsDir, catalogFile!), catalogXml).ConfigureAwait(false);

        TryDelete(_lib.ThumbPathFor(art.File, art.Size, art.MtimeMs));
        _lib.InvalidateScan();

        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["ok"] = true,
            ["show"] = await DetailOrNullJsonAsync(show.Base).ConfigureAwait(false),
            ["message"] = T("mut.imageDeleted"),
            ["messageKey"] = "mut.imageDeleted",
        };
    }

    // ---------- catalog.xml ----------

    public async Task<Dictionary<string, object?>> HandleCatalogAsync(IReadOnlyDictionary<string, string?> body)
    {
        var baseName = BodyString(body, "base");
        var action = BodyString(body, "action");
        if (action is not ("fix" or "delete" or "create"))
            throw new HttpError(400, T("mut.invalidAction"));

        var show = await FreshShowAsync(baseName).ConfigureAwait(false);
        var cat = show.Catalog;
        var catPath = Path.Combine(_config.ShowsDir, cat.File);

        if (action == "delete")
        {
            if (!cat.Exists) throw new HttpError(404, T("mut.noCatalogToDelete"));
            await CreateBackupAsync("delete-catalog", show.Base, new[] { cat.File },
                new Dictionary<string, object?>(StringComparer.Ordinal)).ConfigureAwait(false);
            File.Delete(catPath);
            _lib.InvalidateScan();
            return new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["ok"] = true,
                ["show"] = await DetailOrNullJsonAsync(show.Base).ConfigureAwait(false),
                ["message"] = T("mut.catalogDeleted"),
                ["messageKey"] = "mut.catalogDeleted",
            };
        }

        if (action == "create")
        {
            if (cat.Exists) throw new HttpError(409, T("mut.catalogExists"));
            var lines = new List<string> { "<Catalog>", "  <Version>1.2</Version>" };
            foreach (var k in new[] { "poster", "landscape", "fanart", "banner" })
            {
                var a = show.Arts[k];
                if (!a.Exists) continue;
                var tag = LibraryService.KindElement[k];
                var value = XmlCatalog.Escape(PortalUtil.PathStart(_config.ContainerShows, a.File));
                lines.Add($"  <{tag}>{value}</{tag}>");
            }
            lines.Add("</Catalog>");
            lines.Add("");
            await PortalUtil.WriteTextAtomicAsync(catPath, string.Join("\n", lines)).ConfigureAwait(false);
            _lib.InvalidateScan();
            return new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["ok"] = true,
                ["show"] = await _lib.GetShowDetailAsync(show.Base).ConfigureAwait(false),
                ["message"] = T("mut.catalogCreated"),
                ["messageKey"] = "mut.catalogCreated",
            };
        }

        // fix
        if (!cat.Exists) throw new HttpError(404, T("mut.noCatalogToFix"));
        if (!cat.Valid) throw new HttpError(409, T("mut.catalogUnreadable"));
        var rawXml = await File.ReadAllTextAsync(catPath).ConfigureAwait(false);
        var xml = rawXml;
        var changes = new List<string>();
        foreach (var k in LibraryService.Kinds)
        {
            var tag = LibraryService.KindElement[k];
            var a = show.Arts[k];
            if (a.Exists)
            {
                var want = PortalUtil.PathStart(_config.ContainerShows, a.File);
                var cur = XmlCatalog.ExtractElement(xml, tag);
                if (cur == null)
                {
                    xml = XmlCatalog.SetElement(xml, tag, want);
                    changes.Add($"+ {tag}");
                }
                else if (XmlCatalog.Decode(cur).Trim() != want)
                {
                    xml = XmlCatalog.SetElement(xml, tag, want);
                    changes.Add($"~ {tag}");
                }
            }
            else
            {
                var cur = XmlCatalog.ExtractElement(xml, tag);
                if (cur != null)
                {
                    var v = XmlCatalog.Decode(cur).Trim();
                    if (v.StartsWith("/", StringComparison.Ordinal))
                    {
                        xml = XmlCatalog.RemoveElement(xml, tag);
                        changes.Add($"- {tag}");
                    }
                }
            }
        }

        if (xml != rawXml)
        {
            await CreateBackupAsync("fix-catalog", show.Base, new[] { cat.File },
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["changes"] = changes }).ConfigureAwait(false);
            await PortalUtil.WriteTextAtomicAsync(catPath, xml).ConfigureAwait(false);
            _lib.InvalidateScan();
        }

        var messageKey = changes.Count > 0 ? "mut.catalogFixed" : "mut.catalogAlreadyOk";
        Dictionary<string, object?>? messageVars = changes.Count > 0
            ? PortalI18n.Vars(("count", changes.Count), ("s", changes.Count > 1 ? "s" : ""))
            : null;
        var message = messageVars != null ? T(messageKey, messageVars) : T(messageKey);
        var result = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["ok"] = true,
            ["show"] = await _lib.GetShowDetailAsync(show.Base).ConfigureAwait(false),
            ["changes"] = changes,
            ["message"] = message,
            ["messageKey"] = messageKey,
        };
        if (messageVars != null) result["messageVars"] = messageVars;
        return result;
    }
}
