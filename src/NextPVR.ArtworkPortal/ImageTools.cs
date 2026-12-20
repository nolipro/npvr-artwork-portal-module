using System.Collections.Concurrent;
using SkiaSharp;

namespace NextPVR.ArtworkPortal;

public sealed record ImageDimensions(int Width, int Height);

public sealed record DetectedImage(string Mime, string Ext, bool Jpeg);

/// <summary>
/// Image signature detection, dimensions, JPEG conversion and thumbnails using SkiaSharp
/// (bundled with NextPVR; no external command-line tools).
/// </summary>
public static class ImageTools
{
    private const int ThumbMaxSize = 480;
    private const int JpegQuality = 92;
    private const int ThumbQuality = 72;

    private static readonly ConcurrentDictionary<string, ImageDimensions> InfoCache = new(StringComparer.Ordinal);

    public static DetectedImage? DetectImage(byte[]? buf)
    {
        if (buf == null || buf.Length < 12) return null;
        if (buf[0] == 0xFF && buf[1] == 0xD8 && buf[2] == 0xFF)
            return new DetectedImage("image/jpeg", "jpg", true);
        if (buf[0] == 0x89 && buf[1] == 0x50 && buf[2] == 0x4E && buf[3] == 0x47)
            return new DetectedImage("image/png", "png", false);
        if (buf[0] == 'G' && buf[1] == 'I' && buf[2] == 'F' && buf[3] == '8')
            return new DetectedImage("image/gif", "gif", false);
        if (buf[0] == 'R' && buf[1] == 'I' && buf[2] == 'F' && buf[3] == 'F'
            && buf[8] == 'W' && buf[9] == 'E' && buf[10] == 'B' && buf[11] == 'P')
            return new DetectedImage("image/webp", "webp", false);
        return null;
    }

    /// <summary>Reads image dimensions without fully decoding pixels. Returns null when unreadable.</summary>
    public static ImageDimensions? ImageInfo(string file, long? knownSize = null, long? knownMtimeMs = null)
    {
        long size;
        long mtimeMs;
        try
        {
            var fi = new FileInfo(file);
            if (!fi.Exists) return null;
            size = knownSize ?? fi.Length;
            mtimeMs = knownMtimeMs ?? PortalUtil.FileMtimeMs(fi);
        }
        catch
        {
            return null;
        }

        var key = $"{file}|{size}|{mtimeMs}";
        if (InfoCache.TryGetValue(key, out var cached)) return cached;

        try
        {
            using var stream = File.OpenRead(file);
            using var codec = SKCodec.Create(stream);
            if (codec == null) return null;
            var info = codec.Info;
            if (info.Width <= 0 || info.Height <= 0) return null;
            var origin = codec.EncodedOrigin;
            var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
                or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
            var dims = swap ? new ImageDimensions(info.Height, info.Width) : new ImageDimensions(info.Width, info.Height);
            if (InfoCache.Count > 4000) InfoCache.Clear();
            InfoCache[key] = dims;
            return dims;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Converts any supported image (JPEG, PNG, WebP, GIF) to an opaque baseline JPEG.</summary>
    public static void ConvertToJpeg(string src, string dest)
    {
        try
        {
            using var source = DecodeOriented(src, out var w, out var h);
            if (source == null || w <= 0 || h <= 0)
                throw new HttpError(415, PortalI18n.T("util.convertFailed"));

            using var target = Render(source, w, h);
            var bytes = EncodeJpeg(target, JpegQuality);
            if (bytes == null || bytes.Length == 0)
                throw new HttpError(415, PortalI18n.T("util.convertFailed"));
            File.WriteAllBytes(dest, bytes);
        }
        catch (HttpError)
        {
            throw;
        }
        catch (Exception)
        {
            throw new HttpError(415, PortalI18n.T("util.convertFailed"));
        }
    }

    /// <summary>Creates a JPEG thumbnail fitting inside 480x480 (never upscaled). Returns false on failure.</summary>
    public static bool CreateThumbnail(string src, string dest)
    {
        try
        {
            using var source = DecodeOriented(src, out var w, out var h);
            if (source == null || w <= 0 || h <= 0) return false;

            var scale = Math.Min(1.0, (double)ThumbMaxSize / Math.Max(w, h));
            var dw = Math.Max(1, (int)Math.Round(w * scale));
            var dh = Math.Max(1, (int)Math.Round(h * scale));

            using var target = new SKBitmap(new SKImageInfo(dw, dh, SKColorType.Rgba8888, SKAlphaType.Premul));
            using (var canvas = new SKCanvas(target))
            {
                canvas.Clear(SKColors.White);
                if (dw == w && dh == h)
                {
                    canvas.DrawBitmap(source, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None), null);
                }
                else
                {
                    var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
                    canvas.DrawBitmap(source, new SKRect(0, 0, dw, dh), new SKRect(0, 0, w, h), sampling, null);
                }
            }

            var bytes = EncodeJpeg(target, ThumbQuality);
            if (bytes == null || bytes.Length < 100) return false;
            File.WriteAllBytes(dest, bytes);
            return true;
        }
        catch
        {
            try { File.Delete(dest); } catch { /* ignore */ }
            return false;
        }
    }

    private static SKBitmap Render(SKBitmap source, int width, int height)
    {
        var target = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        try
        {
            using var canvas = new SKCanvas(target);
            canvas.Clear(SKColors.White);
            canvas.DrawBitmap(source, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None), null);
            return target;
        }
        catch
        {
            target.Dispose();
            throw;
        }
    }

    private static byte[]? EncodeJpeg(SKBitmap bitmap, int quality)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, quality);
        return data?.ToArray();
    }

    /// <summary>Decodes an image and applies its EXIF orientation, returning a bitmap with display dimensions.</summary>
    private static SKBitmap? DecodeOriented(string path, out int width, out int height)
    {
        width = 0;
        height = 0;
        using var stream = File.OpenRead(path);
        using var codec = SKCodec.Create(stream);
        if (codec == null) return null;
        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0) return null;
        var origin = codec.EncodedOrigin;
        var raw = SKBitmap.Decode(codec);
        if (raw == null) return null;

        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        width = swap ? raw.Height : raw.Width;
        height = swap ? raw.Width : raw.Height;
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default)
        {
            return raw;
        }

        try
        {
            var target = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
            using (var canvas = new SKCanvas(target))
            {
                float sw = raw.Width, sh = raw.Height;
                canvas.Clear(SKColors.White);
                float scaleX, skewX, transX, skewY, scaleY, transY;
                switch (origin)
                {
                    case SKEncodedOrigin.TopRight: // mirror horizontally
                        scaleX = -1; skewX = 0; transX = sw;
                        skewY = 0; scaleY = 1; transY = 0;
                        break;
                    case SKEncodedOrigin.BottomRight: // rotate 180
                        scaleX = -1; skewX = 0; transX = sw;
                        skewY = 0; scaleY = -1; transY = sh;
                        break;
                    case SKEncodedOrigin.BottomLeft: // mirror vertically
                        scaleX = 1; skewX = 0; transX = 0;
                        skewY = 0; scaleY = -1; transY = sh;
                        break;
                    case SKEncodedOrigin.LeftTop: // transpose: x'=y, y'=x
                        scaleX = 0; skewX = 1; transX = 0;
                        skewY = 1; scaleY = 0; transY = 0;
                        break;
                    case SKEncodedOrigin.RightTop: // rotate 90 CW: x'=sh-y, y'=x
                        scaleX = 0; skewX = -1; transX = sh;
                        skewY = 1; scaleY = 0; transY = 0;
                        break;
                    case SKEncodedOrigin.RightBottom: // transverse: x'=sh-y, y'=sw-x
                        scaleX = 0; skewX = -1; transX = sh;
                        skewY = -1; scaleY = 0; transY = sw;
                        break;
                    case SKEncodedOrigin.LeftBottom: // rotate 270 CW: x'=y, y'=sw-x
                        scaleX = 0; skewX = 1; transX = 0;
                        skewY = -1; scaleY = 0; transY = sw;
                        break;
                    default:
                        return raw;
                }
                canvas.SetMatrix(new SKMatrix
                {
                    ScaleX = scaleX, SkewX = skewX, TransX = transX,
                    SkewY = skewY, ScaleY = scaleY, TransY = transY,
                    Persp0 = 0, Persp1 = 0, Persp2 = 1,
                });
                canvas.DrawBitmap(raw, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None), null);
            }
            raw.Dispose();
            return target;
        }
        catch
        {
            raw.Dispose();
            throw;
        }
    }
}
