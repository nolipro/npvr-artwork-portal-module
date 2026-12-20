using System.Security.Cryptography;
using System.Text;

namespace NextPVR.ArtworkPortal;

public static class PortalUtil
{
    public static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public static string RandomHex(int bytes)
    {
        var data = RandomNumberGenerator.GetBytes(bytes);
        return Convert.ToHexString(data).ToLowerInvariant();
    }

    public static string Sha1Hex(string input)
    {
        var hash = SHA1.HashData(Utf8NoBom.GetBytes(input));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static long UnixMs(DateTime utc)
        => new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeMilliseconds();

    public static long FileMtimeMs(FileInfo info) => UnixMs(info.LastWriteTimeUtc);

    public static string NormalizeSearch(string s)
    {
        var decomposed = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.NonSpacingMark)
                continue;
            sb.Append(ch);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    public static string TitleOf(string baseName)
    {
        var t = System.Text.RegularExpressions.Regex.Replace(baseName, "_(?:MV)?\\d{5,}$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
        return t.Length > 0 ? t : baseName;
    }

    public static async Task WriteBytesAtomicAsync(string target, byte[] data, CancellationToken ct = default)
    {
        var dir = Path.GetDirectoryName(target) ?? ".";
        var tmp = Path.Combine(dir, $".portal-{RandomHex(6)}.tmp");
        try
        {
            await File.WriteAllBytesAsync(tmp, data, ct);
            File.Move(tmp, target, overwrite: true);
        }
        catch
        {
            try { File.Delete(tmp); } catch { /* ignore */ }
            throw;
        }
    }

    public static Task WriteTextAtomicAsync(string target, string text, CancellationToken ct = default)
        => WriteBytesAtomicAsync(target, Utf8NoBom.GetBytes(text), ct);

    public static string PathStart(string containerShows, string fileName)
        => Path.Combine(containerShows, fileName);
}
