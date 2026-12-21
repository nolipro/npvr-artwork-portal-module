using System.Text.Json;
using SkiaSharp;

namespace NextPVR.ArtworkPortal.Tests;

public static class TestEnv
{
    public static string Root { get; set; } = "";

    public static string PathOf(params string[] parts)
        => Path.Combine(new[] { Root }.Concat(parts).ToArray());
}

public sealed class CheckFailed : Exception
{
    public CheckFailed(string message) : base(message) { }
}

public static class Check
{
    public static void True(bool condition, string message)
    {
        if (!condition) throw new CheckFailed(message);
    }

    public static void False(bool condition, string message) => True(!condition, message);

    public static void Equal<T>(T expected, T actual, string? what = null)
    {
        if (EqualityComparer<T>.Default.Equals(expected, actual)) return;
        throw new CheckFailed($"{what ?? "value"}: expected <{expected}> but got <{actual}>");
    }

    public static void Contains(string needle, string haystack, string? what = null)
    {
        if (haystack != null && haystack.Contains(needle, StringComparison.Ordinal)) return;
        throw new CheckFailed($"{what ?? "text"}: expected to contain <{needle}> but got <{haystack}>");
    }

    public static async Task<HttpError> ThrowsHttpAsync(Func<Task> action, int status, string? messagePart = null)
    {
        try
        {
            await action();
        }
        catch (HttpError e)
        {
            if (e.Status != status)
                throw new CheckFailed($"expected HttpError {status} but got {e.Status}: {e.Message}");
            if (messagePart != null && !e.Message.Contains(messagePart, StringComparison.Ordinal))
                throw new CheckFailed($"expected error message containing <{messagePart}> but got <{e.Message}>");
            return e;
        }
        catch (Exception e)
        {
            throw new CheckFailed($"expected HttpError {status} but got {e.GetType().Name}: {e.Message}");
        }
        throw new CheckFailed($"expected HttpError {status} but no exception was thrown");
    }
}

public static class TestImages
{
    public static byte[] Noise(SKEncodedImageFormat format, int width, int height, int seed = 1, int quality = 90, bool transparentHalf = false)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        var rnd = new Random(seed);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (transparentHalf && x < width / 2)
                {
                    bitmap.SetPixel(x, y, SKColors.Transparent);
                }
                else
                {
                    bitmap.SetPixel(x, y, new SKColor((byte)rnd.Next(256), (byte)rnd.Next(256), (byte)rnd.Next(256), 255));
                }
            }
        }
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, quality);
        if (data == null) throw new InvalidOperationException($"SkiaSharp could not encode {format}");
        return data.ToArray();
    }

    public static byte[] Png(int width = 60, int height = 40, bool transparentHalf = false)
        => Noise(SKEncodedImageFormat.Png, width, height, seed: 11, transparentHalf: transparentHalf);

    public static byte[] Jpg(int width = 64, int height = 48, int seed = 21, int quality = 90)
        => Noise(SKEncodedImageFormat.Jpeg, width, height, seed, quality);

    public static byte[] Webp(int width = 60, int height = 40)
        => Noise(SKEncodedImageFormat.Webp, width, height, seed: 31, quality: 85);

    /// <summary>Valid 1x1 GIF89a with an added comment extension so the file exceeds 100 bytes.</summary>
    public static byte[] Gif()
    {
        var baseGif = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");
        var comment = new List<byte> { 0x21, 0xFE, 80 };
        comment.AddRange(System.Text.Encoding.ASCII.GetBytes(new string('x', 80)));
        comment.Add(0);
        var bytes = new List<byte>();
        bytes.AddRange(baseGif[..^1]);
        bytes.AddRange(comment);
        bytes.Add(0x3B);
        return bytes.ToArray();
    }

    /// <summary>A large, valid-looking JPEG (> 2 KiB) suitable for non-suspect artwork.</summary>
    public static byte[] LargeJpg(int width = 320, int height = 480, int seed = 41)
    {
        var bytes = Noise(SKEncodedImageFormat.Jpeg, width, height, seed, quality: 90);
        if (bytes.Length < PortalConfig.TinyBytes)
            throw new InvalidOperationException("test JPEG unexpectedly small");
        return bytes;
    }

    /// <summary>Portrait JPEG with four solid quadrants: red/blue on top, green/yellow below.</summary>
    public static byte[] FourQuadrantsJpg(int width = 400, int height = 600)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bitmap);
        var hw = width / 2;
        var hh = height / 2;
        using var paint = new SKPaint { Style = SKPaintStyle.Fill };
        paint.Color = SKColors.Red;
        canvas.DrawRect(0, 0, hw, hh, paint);
        paint.Color = SKColors.Blue;
        canvas.DrawRect(hw, 0, width - hw, hh, paint);
        paint.Color = SKColors.Green;
        canvas.DrawRect(0, hh, hw, height - hh, paint);
        paint.Color = SKColors.Yellow;
        canvas.DrawRect(hw, hh, width - hw, height - hh, paint);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 95);
        if (data == null) throw new InvalidOperationException("SkiaSharp could not encode quadrants");
        return data.ToArray();
    }

    public static byte[] TinyJpg()
    {
        var bytes = Noise(SKEncodedImageFormat.Jpeg, 8, 8, seed: 51, quality: 10);
        if (bytes.Length >= PortalConfig.TinyBytes)
            throw new InvalidOperationException("test tiny JPEG unexpectedly large");
        return bytes;
    }
}

public static class TestJson
{
    public static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();

    public static Dictionary<string, JsonElement> Object(JsonElement el)
        => el.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());

    public static string? Str(Dictionary<string, object?> dict, string key)
        => dict.TryGetValue(key, out var v) ? v as string : null;
}
