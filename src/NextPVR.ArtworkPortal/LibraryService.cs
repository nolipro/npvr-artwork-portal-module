using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace NextPVR.ArtworkPortal;

public sealed class ArtFileInfo
{
    public required string File { get; init; }
    public long Size { get; init; }
    public long MtimeMs { get; init; }
}

public sealed class CatalogFileInfo
{
    public required string File { get; init; }
    public long Size { get; init; }
    public long MtimeMs { get; init; }
}

public sealed class ShowEntry
{
    public required string Base { get; init; }
    public required string Title { get; init; }
    public Dictionary<string, ArtFileInfo> Arts { get; init; } = new(StringComparer.Ordinal);
    public CatalogFileInfo? Catalog { get; set; }
    public string[] Missing { get; set; } = [];
    public string[] Suspect { get; set; } = [];
    public bool Incomplete { get; set; }
    public long UpdatedAt { get; set; }
    public string Search { get; set; } = "";
}

public sealed class LibraryStats
{
    public int Shows { get; set; }
    public int Images { get; set; }
    public int Incomplete { get; set; }
    public int MissingPoster { get; set; }
    public int MissingFanart { get; set; }
    public int MissingLandscape { get; set; }
    public int MissingBanner { get; set; }
    public int SuspectShows { get; set; }
    public int SuspectImages { get; set; }
    public int NoCatalog { get; set; }
    public long TotalBytes { get; set; }

    public Dictionary<string, object?> ToJson() => new(StringComparer.Ordinal)
    {
        ["shows"] = Shows,
        ["images"] = Images,
        ["incomplete"] = Incomplete,
        ["missingPoster"] = MissingPoster,
        ["missingFanart"] = MissingFanart,
        ["missingLandscape"] = MissingLandscape,
        ["missingBanner"] = MissingBanner,
        ["suspectShows"] = SuspectShows,
        ["suspectImages"] = SuspectImages,
        ["noCatalog"] = NoCatalog,
        ["totalBytes"] = TotalBytes,
    };
}

public sealed class ScanResult
{
    public required List<ShowEntry> List { get; init; }
    public required Dictionary<string, ShowEntry> ByBase { get; init; }
    public required LibraryStats Stats { get; init; }
    public long ScannedAt { get; init; }
}

public sealed class ClearDirResult
{
    public int Files { get; init; }
    public long Bytes { get; init; }
}

public sealed class ArtDetail
{
    public bool Exists { get; init; }
    public string File { get; init; } = "";
    public long Size { get; init; }
    public long MtimeMs { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    public bool Suspect { get; init; }

    public Dictionary<string, object?> ToJson()
    {
        if (!Exists)
        {
            return new Dictionary<string, object?>(StringComparer.Ordinal) { ["exists"] = false };
        }
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["exists"] = true,
            ["file"] = File,
            ["size"] = Size,
            ["mtimeMs"] = MtimeMs,
            ["width"] = Width,
            ["height"] = Height,
            ["suspect"] = Suspect,
        };
    }
}

public sealed class CatalogDetail
{
    public bool Exists { get; init; }
    public string File { get; init; } = "";
    public long Size { get; init; }
    public long MtimeMs { get; init; }
    public bool Valid { get; set; }
    public CatalogInfo? Info { get; set; }
    public string? Error { get; set; }

    public Dictionary<string, object?> ToJson()
    {
        var d = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["exists"] = Exists,
            ["file"] = File,
            ["size"] = Size,
            ["mtimeMs"] = MtimeMs,
            ["valid"] = Valid,
            ["info"] = Info == null ? null : new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["version"] = Info.Version,
                ["poster"] = Info.Poster,
                ["landscape"] = Info.Landscape,
                ["fanart"] = Info.Fanart,
                ["banner"] = Info.Banner,
                ["description"] = Info.Description,
                ["genre"] = Info.Genre,
                ["type"] = Info.Type,
                ["year"] = Info.Year,
                ["episodeCount"] = Info.EpisodeCount,
            },
        };
        if (Error != null) d["error"] = Error;
        return d;
    }
}

public sealed class ShowDetail
{
    public required string Base { get; init; }
    public required string Title { get; init; }
    public required Dictionary<string, ArtDetail> Arts { get; init; }
    public required string[] Missing { get; init; }
    public required string[] Suspect { get; init; }
    public required bool Incomplete { get; init; }
    public required CatalogDetail Catalog { get; init; }
    public required PortalConfig Config { get; init; }

    public Dictionary<string, object?> ToJson()
    {
        var arts = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var k in LibraryService.Kinds) arts[k] = Arts[k].ToJson();
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["base"] = Base,
            ["title"] = Title,
            ["arts"] = arts,
            ["missing"] = Missing,
            ["suspect"] = Suspect,
            ["containerShows"] = Config.ContainerShows,
            ["limits"] = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["maxUploadBytes"] = Config.MaxUploadBytes,
                ["tinyBytes"] = PortalConfig.TinyBytes,
            },
            ["nextpvrUrl"] = Config.NextPvrUrl,
            ["catalog"] = Catalog.ToJson(),
            ["incomplete"] = Incomplete,
        };
    }
}

public sealed class LibraryService
{
    public static readonly string[] Kinds = ["poster", "fanart", "landscape", "banner"];
    public static readonly IReadOnlyDictionary<string, string> KindSuffix = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["poster"] = ".jpg",
        ["fanart"] = ".fanart.jpg",
        ["landscape"] = ".landscape.jpg",
        ["banner"] = ".banner.jpg",
    };
    public static readonly IReadOnlyDictionary<string, string> KindElement = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["poster"] = "Poster",
        ["fanart"] = "FanArt",
        ["landscape"] = "Landscape",
        ["banner"] = "Banner",
    };

    private const long ScanTtlMs = 1200;
    private const int MaxPerPage = 96;
    private const int MinPerPage = 12;
    private const int DefaultPerPage = 48;

    private readonly PortalConfig _config;
    private readonly string _thumbsCacheDir;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _scanLock = new(1, 1);
    private readonly SemaphoreSlim _thumbSem = new(4, 4);
    private ScanResult? _data;
    private long _dataAt;

    public LibraryService(PortalConfig config)
    {
        _config = config;
        _thumbsCacheDir = Path.Combine(config.CacheDir, "thumbs");
    }

    public PortalConfig Config => _config;

    public static string? QueryValue(IQueryCollection query, string key)
    {
        if (!query.TryGetValue(key, out StringValues values) || values.Count == 0) return null;
        return values[0];
    }

    public void InvalidateScan()
    {
        lock (_gate) { _dataAt = 0; }
    }

    public async Task<ScanResult> GetScanAsync(bool force = false)
    {
        var now = Environment.TickCount64;
        lock (_gate)
        {
            if (!force && _data != null && now - _dataAt < ScanTtlMs) return _data;
        }

        await _scanLock.WaitAsync().ConfigureAwait(false);
        try
        {
            now = Environment.TickCount64;
            lock (_gate)
            {
                if (!force && _data != null && now - _dataAt < ScanTtlMs) return _data;
            }

            var data = await DoScanAsync().ConfigureAwait(false);
            lock (_gate)
            {
                _data = data;
                _dataAt = Environment.TickCount64;
            }
            return data;
        }
        finally
        {
            _scanLock.Release();
        }
    }

    private Task<ScanResult> DoScanAsync()
    {
        string[] fullPaths;
        try
        {
            fullPaths = Directory.GetFiles(_config.ShowsDir, "*", SearchOption.TopDirectoryOnly);
        }
        catch (Exception e) when (e is DirectoryNotFoundException or UnauthorizedAccessException or IOException)
        {
            var code = e switch
            {
                DirectoryNotFoundException => "ENOENT",
                UnauthorizedAccessException => "EACCES",
                _ => "EIO",
            };
            throw new HttpError(503, PortalI18n.T("library.showsInaccessible",
                PortalI18n.Vars(("dir", _config.ShowsDir), ("code", code))));
        }

        var map = new Dictionary<string, ShowEntry>(StringComparer.Ordinal);
        ShowEntry GetRecord(string baseName, string title)
        {
            if (!map.TryGetValue(baseName, out var rec))
            {
                rec = new ShowEntry { Base = baseName, Title = title };
                map[baseName] = rec;
            }
            return rec;
        }

        foreach (var full in fullPaths)
        {
            var name = Path.GetFileName(full);
            if (string.IsNullOrEmpty(name)) continue;
            string baseName;
            string? kind = null;
            var isCatalog = false;
            if (name.EndsWith("-catalog.xml", StringComparison.Ordinal))
            {
                baseName = name[..^12];
                isCatalog = true;
            }
            else if (name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
            {
                var low = name.ToLowerInvariant();
                if (low.EndsWith(".fanart.jpg", StringComparison.Ordinal)) { kind = "fanart"; baseName = name[..^11]; }
                else if (low.EndsWith(".landscape.jpg", StringComparison.Ordinal)) { kind = "landscape"; baseName = name[..^14]; }
                else if (low.EndsWith(".banner.jpg", StringComparison.Ordinal)) { kind = "banner"; baseName = name[..^11]; }
                else { kind = "poster"; baseName = name[..^4]; }
            }
            else
            {
                continue;
            }
            if (baseName.Length == 0) continue;

            FileInfo fi;
            try
            {
                fi = new FileInfo(full);
                if (!fi.Exists) continue;
                _ = fi.Length;
            }
            catch
            {
                continue;
            }

            var rec = GetRecord(baseName, PortalUtil.TitleOf(baseName));
            if (isCatalog)
            {
                rec.Catalog = new CatalogFileInfo { File = name, Size = fi.Length, MtimeMs = PortalUtil.FileMtimeMs(fi) };
            }
            else if (kind != null)
            {
                rec.Arts[kind] = new ArtFileInfo { File = name, Size = fi.Length, MtimeMs = PortalUtil.FileMtimeMs(fi) };
            }
        }

        var stats = new LibraryStats { Shows = map.Count };
        var list = new List<ShowEntry>(map.Count);
        var byBase = new Dictionary<string, ShowEntry>(map.Count, StringComparer.Ordinal);
        foreach (var r in map.Values)
        {
            var missing = Kinds.Where(k => !r.Arts.ContainsKey(k)).ToArray();
            var suspect = Kinds.Where(k => r.Arts.TryGetValue(k, out var a) && a.Size < PortalConfig.TinyBytes).ToArray();
            var incomplete = new[] { "poster", "fanart", "landscape" }.Any(k => missing.Contains(k, StringComparer.Ordinal));
            long updatedAt = 0;
            foreach (var a in r.Arts.Values) updatedAt = Math.Max(updatedAt, a.MtimeMs);
            if (r.Catalog != null) updatedAt = Math.Max(updatedAt, r.Catalog.MtimeMs);

            r.Missing = missing;
            r.Suspect = suspect;
            r.Incomplete = incomplete;
            r.UpdatedAt = updatedAt;
            r.Search = PortalUtil.NormalizeSearch(r.Title + " " + r.Base);
            list.Add(r);
            byBase[r.Base] = r;

            foreach (var k in Kinds)
            {
                if (r.Arts.TryGetValue(k, out var a))
                {
                    stats.Images++;
                    stats.TotalBytes += a.Size;
                }
            }
            if (!r.Arts.ContainsKey("poster")) stats.MissingPoster++;
            if (!r.Arts.ContainsKey("fanart")) stats.MissingFanart++;
            if (!r.Arts.ContainsKey("landscape")) stats.MissingLandscape++;
            if (!r.Arts.ContainsKey("banner")) stats.MissingBanner++;
            if (incomplete) stats.Incomplete++;
            if (suspect.Length > 0)
            {
                stats.SuspectShows++;
                stats.SuspectImages += suspect.Length;
            }
            if (r.Catalog == null) stats.NoCatalog++;
        }

        list.Sort((a, b) => CompareTitles(a.Title, b.Title));
        return Task.FromResult(new ScanResult
        {
            List = list,
            ByBase = byBase,
            Stats = stats,
            ScannedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        });
    }

    private static int CompareTitles(string a, string b)
    {
        var culture = CultureInfo.GetCultureInfo(PortalI18n.CurrentLang == "en" ? "en" : "fr");
        return culture.CompareInfo.Compare(a, b, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.NumericOrdering);
    }

    private static int CompareTitlesNoCulture(string a, string b)
    {
        var culture = CultureInfo.GetCultureInfo(PortalI18n.CurrentLang == "en" ? "en" : "fr");
        return culture.CompareInfo.Compare(a, b, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);
    }

    private Dictionary<string, object?> ListItemJson(ShowEntry s)
    {
        var arts = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var k in Kinds)
        {
            if (s.Arts.TryGetValue(k, out var a))
            {
                arts[k] = new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["size"] = a.Size,
                    ["mtimeMs"] = a.MtimeMs,
                    ["suspect"] = a.Size < PortalConfig.TinyBytes,
                };
            }
        }
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["base"] = s.Base,
            ["title"] = s.Title,
            ["arts"] = arts,
            ["hasCatalog"] = s.Catalog != null,
            ["missing"] = s.Missing,
            ["suspect"] = s.Suspect,
            ["incomplete"] = s.Incomplete,
            ["updatedAt"] = s.UpdatedAt,
        };
    }

    public async Task<Dictionary<string, object?>> HandleShowsAsync(IQueryCollection query)
    {
        var scan = await GetScanAsync(QueryValue(query, "refresh") == "1").ConfigureAwait(false);
        IEnumerable<ShowEntry> items = scan.List;

        var qRaw = QueryValue(query, "q") ?? "";
        var q = PortalUtil.NormalizeSearch(qRaw.Trim());
        if (q.Length > 0)
        {
            items = items.Where(s => s.Search.Contains(q, StringComparison.Ordinal));
        }

        var filter = QueryValue(query, "filter") ?? "all";
        Func<ShowEntry, bool> filterFn = filter switch
        {
            "all" => _ => true,
            "incomplete" => s => s.Incomplete,
            "no-poster" => s => !s.Arts.ContainsKey("poster"),
            "suspect" => s => s.Suspect.Length > 0,
            "no-catalog" => s => s.Catalog == null,
            "complete" => s => !s.Incomplete && s.Suspect.Length == 0 && s.Catalog != null,
            _ => throw new HttpError(400, PortalI18n.T("library.unknownFilter")),
        };
        items = items.Where(filterFn);

        var sort = QueryValue(query, "sort") ?? "title";
        static int Weight(ShowEntry s) => s.Missing.Length + s.Suspect.Length * 2 + (s.Catalog == null ? 1 : 0);
        items = sort switch
        {
            "title" => items,
            "updated" => items.OrderByDescending(s => s.UpdatedAt),
            "issues" => items.OrderByDescending(Weight).ThenBy(s => s.Title, Comparer<string>.Create(CompareTitlesNoCulture)),
            _ => throw new HttpError(400, PortalI18n.T("library.unknownSort")),
        };

        var list = items.ToList();
        var total = list.Count;

        var perPage = DefaultPerPage;
        if (int.TryParse(QueryValue(query, "perPage"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var pp) && pp != 0)
        {
            perPage = Math.Min(MaxPerPage, Math.Max(MinPerPage, pp));
        }
        else
        {
            perPage = Math.Min(MaxPerPage, Math.Max(MinPerPage, DefaultPerPage));
        }

        var pages = Math.Max(1, (int)Math.Ceiling((double)total / perPage));
        var page = 1;
        if (int.TryParse(QueryValue(query, "page"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var pg) && pg != 0)
        {
            page = Math.Min(pages, Math.Max(1, pg));
        }

        var slice = list.Skip((page - 1) * perPage).Take(perPage).Select(ListItemJson).ToList();

        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["items"] = slice,
            ["total"] = total,
            ["page"] = page,
            ["pages"] = pages,
            ["perPage"] = perPage,
            ["filter"] = filter,
            ["sort"] = sort,
            ["q"] = qRaw,
            ["stats"] = scan.Stats.ToJson(),
        };
    }

    public async Task<ShowDetail> GetShowDetailModelAsync(string baseName)
    {
        var scan = await GetScanAsync().ConfigureAwait(false);
        if (!scan.ByBase.TryGetValue(baseName ?? "", out var s))
            throw new HttpError(404, PortalI18n.T("library.showNotFound"));

        var arts = new Dictionary<string, ArtDetail>(StringComparer.Ordinal);
        var missing = new List<string>();
        var suspect = new List<string>();
        foreach (var k in Kinds)
        {
            if (!s.Arts.TryGetValue(k, out var a))
            {
                arts[k] = new ArtDetail { Exists = false };
                missing.Add(k);
                continue;
            }
            var full = Path.Combine(_config.ShowsDir, a.File);
            FileInfo fi;
            try
            {
                fi = new FileInfo(full);
                if (!fi.Exists)
                {
                    arts[k] = new ArtDetail { Exists = false };
                    missing.Add(k);
                    continue;
                }
            }
            catch
            {
                arts[k] = new ArtDetail { Exists = false };
                missing.Add(k);
                continue;
            }

            var size = fi.Length;
            var mtimeMs = PortalUtil.FileMtimeMs(fi);
            var info = ImageTools.ImageInfo(full, size, mtimeMs);
            var isSuspect = size < PortalConfig.TinyBytes;
            if (isSuspect) suspect.Add(k);
            arts[k] = new ArtDetail
            {
                Exists = true,
                File = a.File,
                Size = size,
                MtimeMs = mtimeMs,
                Width = info?.Width,
                Height = info?.Height,
                Suspect = isSuspect,
            };
        }

        var catalogExists = s.Catalog != null;
        var catalog = new CatalogDetail
        {
            Exists = catalogExists,
            File = catalogExists ? s.Catalog!.File : $"{s.Base}-catalog.xml",
            Size = catalogExists ? s.Catalog!.Size : 0,
            MtimeMs = catalogExists ? s.Catalog!.MtimeMs : 0,
        };
        if (catalogExists)
        {
            try
            {
                var raw = await File.ReadAllTextAsync(Path.Combine(_config.ShowsDir, s.Catalog!.File)).ConfigureAwait(false);
                var parsed = XmlCatalog.ParseCatalog(raw);
                catalog.Valid = parsed.Valid;
                if (parsed.Valid) catalog.Info = parsed.Info;
                else catalog.Error = parsed.Error;
            }
            catch
            {
                catalog.Error = PortalI18n.T("library.catalogReadError");
            }
        }

        var incomplete = missing.Contains("poster", StringComparer.Ordinal)
            || missing.Contains("fanart", StringComparer.Ordinal)
            || missing.Contains("landscape", StringComparer.Ordinal);

        return new ShowDetail
        {
            Base = s.Base,
            Title = s.Title,
            Arts = arts,
            Missing = missing.ToArray(),
            Suspect = suspect.ToArray(),
            Incomplete = incomplete,
            Catalog = catalog,
            Config = _config,
        };
    }

    public async Task<Dictionary<string, object?>> GetShowDetailAsync(string baseName)
    {
        var detail = await GetShowDetailModelAsync(baseName).ConfigureAwait(false);
        return detail.ToJson();
    }

    public async Task<Dictionary<string, object?>> HandleShowAsync(IQueryCollection query)
    {
        var baseName = QueryValue(query, "base") ?? "";
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["show"] = await GetShowDetailAsync(baseName).ConfigureAwait(false),
        };
    }

    // ---------- thumbnails & artwork serving ----------

    public string ThumbPathFor(string fileName, long size, long mtimeMs)
    {
        var key = PortalUtil.Sha1Hex($"{fileName}|{size}|{mtimeMs}");
        return Path.Combine(_thumbsCacheDir, key[..2], key + ".jpg");
    }

    private static bool NonEmptyFile(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            return fi.Exists && fi.Length > 0;
        }
        catch
        {
            return false;
        }
    }

    public async Task<string?> EnsureThumbAsync(string absPath, string fileName, long size, long mtimeMs)
    {
        var tp = ThumbPathFor(fileName, size, mtimeMs);
        if (NonEmptyFile(tp)) return tp;

        await _thumbSem.WaitAsync().ConfigureAwait(false);
        try
        {
            if (NonEmptyFile(tp)) return tp;
            Directory.CreateDirectory(Path.GetDirectoryName(tp)!);
            var tmp = $"{tp}.{Environment.ProcessId}.{PortalUtil.RandomHex(3)}.tmp.jpg";
            try
            {
                if (!ImageTools.CreateThumbnail(absPath, tmp))
                {
                    try { File.Delete(tmp); } catch { /* ignore */ }
                    return null;
                }
                File.Move(tmp, tp, overwrite: true);
                return tp;
            }
            catch
            {
                try { File.Delete(tmp); } catch { /* ignore */ }
                return null;
            }
        }
        finally
        {
            _thumbSem.Release();
        }
    }

    public async Task ServeArtAsync(HttpContext ctx, string baseName, string kind, bool wantThumb, bool hasV)
    {
        if (!Kinds.Contains(kind, StringComparer.Ordinal))
            throw new HttpError(400, PortalI18n.T("library.invalidArtKind"));

        var scan = await GetScanAsync().ConfigureAwait(false);
        if (!scan.ByBase.TryGetValue(baseName ?? "", out var s)
            || !s.Arts.TryGetValue(kind, out var art))
        {
            throw new HttpError(404, PortalI18n.T("library.imageNotFound"));
        }

        var abs = Path.Combine(_config.ShowsDir, art.File);
        FileInfo st;
        try
        {
            st = new FileInfo(abs);
            if (!st.Exists) throw new HttpError(404, PortalI18n.T("library.imageNotFound"));
            _ = st.Length;
        }
        catch (HttpError)
        {
            throw;
        }
        catch
        {
            throw new HttpError(404, PortalI18n.T("library.imageNotFound"));
        }

        var serveFile = abs;
        var serveSize = st.Length;
        if (wantThumb)
        {
            var tp = await EnsureThumbAsync(abs, art.File, art.Size, art.MtimeMs).ConfigureAwait(false);
            if (tp != null)
            {
                try
                {
                    var tpInfo = new FileInfo(tp);
                    if (tpInfo.Exists && tpInfo.Length > 0)
                    {
                        serveFile = tp;
                        serveSize = tpInfo.Length;
                    }
                }
                catch
                {
                    serveFile = abs;
                    try { serveSize = new FileInfo(abs).Length; } catch { serveSize = 0; }
                }
            }
        }

        var tagFull = PortalUtil.Sha1Hex($"{art.File}|{art.Size}|{Math.Round((double)art.MtimeMs)}|{(wantThumb ? "t" : "o")}");
        var etag = $"\"{tagFull[..20]}\"";
        var cacheControl = hasV
            ? "private, max-age=31536000, immutable"
            : "private, no-cache";

        ctx.Response.Headers["Content-Type"] = "image/jpeg";
        ctx.Response.Headers["Cache-Control"] = cacheControl;
        ctx.Response.Headers["ETag"] = etag;
        ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";

        if (ctx.Request.Headers["If-None-Match"].ToString() == etag)
        {
            ctx.Response.StatusCode = StatusCodes.Status304NotModified;
            return;
        }

        ctx.Response.StatusCode = StatusCodes.Status200OK;
        ctx.Response.ContentLength = serveSize;
        if (HttpMethods.IsHead(ctx.Request.Method)) return;

        try
        {
            await using var fs = new FileStream(serveFile, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete, 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await fs.CopyToAsync(ctx.Response.Body, ctx.RequestAborted).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // client disconnected
        }
        catch (Exception)
        {
            ctx.Abort();
        }
    }

    // ---------- cache clearing ----------

    public async Task<ClearDirResult> ClearDirContentsAsync(string dir)
    {
        var files = 0;
        long bytes = 0;
        string[] entries;
        try
        {
            entries = Directory.GetFileSystemEntries(dir);
        }
        catch
        {
            return new ClearDirResult { Files = 0, Bytes = 0 };
        }

        foreach (var entry in entries)
        {
            try
            {
                var attr = File.GetAttributes(entry);
                var isDir = (attr & FileAttributes.Directory) != 0;
                var isLink = (attr & FileAttributes.ReparsePoint) != 0;
                if (isDir && !isLink)
                {
                    var sub = await ClearDirContentsAsync(entry).ConfigureAwait(false);
                    files += sub.Files;
                    bytes += sub.Bytes;
                    try { Directory.Delete(entry, false); } catch { /* ignore */ }
                }
                else
                {
                    long size = 0;
                    try { size = new FileInfo(entry).Length; } catch { /* ignore */ }
                    files++;
                    bytes += size;
                    try
                    {
                        if (isDir) Directory.Delete(entry, false);
                        else File.Delete(entry);
                    }
                    catch
                    {
                        try { Directory.Delete(entry, false); } catch { /* ignore */ }
                    }
                }
            }
            catch
            {
                // ignore entry errors like the original portal
            }
        }
        return new ClearDirResult { Files = files, Bytes = bytes };
    }

    public async Task<Dictionary<string, object?>> HandleClearCacheAsync()
    {
        var a = await ClearDirContentsAsync(_config.ThumbsDir).ConfigureAwait(false);
        var b = await ClearDirContentsAsync(_thumbsCacheDir).ConfigureAwait(false);
        var files = a.Files + b.Files;
        var bytes = a.Bytes + b.Bytes;
        var messageKey = files > 0 ? "library.cacheCleared" : "library.cacheEmpty";
        Dictionary<string, object?>? messageVars = files > 0
            ? PortalI18n.Vars(("files", files), ("s", files > 1 ? "s" : ""))
            : null;
        var message = messageVars != null
            ? PortalI18n.T(messageKey, messageVars)
            : PortalI18n.T(messageKey);

        var result = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["ok"] = true,
            ["removedFiles"] = files,
            ["removedBytes"] = bytes,
            ["message"] = message,
            ["messageKey"] = messageKey,
        };
        if (messageVars != null) result["messageVars"] = messageVars;
        return result;
    }
}
