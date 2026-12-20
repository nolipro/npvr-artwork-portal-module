using System.Globalization;
using System.Text.RegularExpressions;

namespace NextPVR.ArtworkPortal;

public sealed class CatalogInfo
{
    public string Version { get; init; } = "";
    public string? Poster { get; init; }
    public string? Landscape { get; init; }
    public string? Fanart { get; init; }
    public string? Banner { get; init; }
    public string? Description { get; init; }
    public string? Genre { get; init; }
    public string? Type { get; init; }
    public string? Year { get; init; }
    public int EpisodeCount { get; init; }
}

public sealed class CatalogParseResult
{
    public bool Valid { get; init; }
    public CatalogInfo? Info { get; init; }
    public string? Error { get; init; }
    public string? Xml { get; init; }
}

/// <summary>
/// Regex-based helpers matching NextPVR's simple catalog.xml format and the existing portal behaviour.
/// </summary>
public static class XmlCatalog
{
    private static readonly Regex EntityRegex = new(@"&(#x[0-9a-fA-F]+|#\d+|amp|lt|gt|quot|apos);", RegexOptions.Compiled);
    private static readonly Regex EscapeCharsRegex = new(@"[<>&]", RegexOptions.Compiled);
    private static readonly Regex ControlCharsRegex = new(@"[\u0000-\u0008\u000B\u000C\u000E-\u001F]", RegexOptions.Compiled);

    public static string Decode(string s)
    {
        return EntityRegex.Replace(s, m =>
        {
            var e = m.Groups[1].Value;
            switch (e)
            {
                case "amp": return "&";
                case "lt": return "<";
                case "gt": return ">";
                case "quot": return "\"";
                case "apos": return "'";
            }
            try
            {
                int code;
                if (e.Length > 1 && (e[1] == 'x' || e[1] == 'X'))
                    code = int.Parse(e.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                else
                    code = int.Parse(e.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture);
                return char.ConvertFromUtf32(code);
            }
            catch
            {
                return m.Value;
            }
        });
    }

    public static string Escape(string s)
    {
        var escaped = EscapeCharsRegex.Replace(s, m => m.Value switch
        {
            "<" => "&lt;",
            ">" => "&gt;",
            "&" => "&amp;",
            _ => m.Value,
        });
        return ControlCharsRegex.Replace(escaped, "");
    }

    public static string? ExtractElement(string xml, string tag)
    {
        var m = Regex.Match(xml, $"<{tag}>([\\s\\S]*?)</{tag}>");
        return m.Success ? m.Groups[1].Value : null;
    }

    public static string SetElement(string xml, string tag, string value)
    {
        var v = Escape(value);
        var pair = new Regex($"<{tag}>[\\s\\S]*?</{tag}>");
        var m = pair.Match(xml);
        if (m.Success)
        {
            return xml[..m.Index] + $"<{tag}>{v}</{tag}>" + xml[(m.Index + m.Length)..];
        }

        var selfClosing = new Regex($"<{tag}\\s*/>");
        var sc = selfClosing.Match(xml);
        if (sc.Success)
        {
            return xml[..sc.Index] + $"<{tag}>{v}</{tag}>" + xml[(sc.Index + sc.Length)..];
        }

        var block = $"  <{tag}>{v}</{tag}>";
        var afterVersion = new Regex("<Version>[\\s\\S]*?</Version>[ \\t]*\\r?\\n?");
        var av = afterVersion.Match(xml);
        if (av.Success)
        {
            return xml[..(av.Index + av.Length)] + block + "\n" + xml[(av.Index + av.Length)..];
        }

        var openCatalog = new Regex("<Catalog([^>]*)>[ \\t]*\\r?\\n?");
        var oc = openCatalog.Match(xml);
        if (oc.Success)
        {
            return xml[..(oc.Index + oc.Length)] + block + "\n" + xml[(oc.Index + oc.Length)..];
        }

        return xml;
    }

    public static string RemoveElement(string xml, string tag)
    {
        var re = new Regex($"[ \\t]*<{tag}>[\\s\\S]*?</{tag}>[ \\t]*\\r?\\n?");
        return re.Replace(xml, "", 1);
    }

    public static CatalogParseResult ParseCatalog(string raw)
    {
        var xml = raw.TrimStart('\uFEFF').Trim();
        if (xml.Length == 0)
            return new CatalogParseResult { Valid = false, Error = PortalI18n.T("util.catalogEmpty") };

        if (!Regex.IsMatch(xml, "^<Catalog(\\s[^>]*)?>") || !Regex.IsMatch(xml, "</Catalog>$"))
            return new CatalogParseResult { Valid = false, Error = PortalI18n.T("util.catalogBadTags") };

        string? Get(string tag)
        {
            var m = Regex.Match(xml, $"<{tag}>([\\s\\S]*?)</{tag}>");
            return m.Success ? Decode(m.Groups[1].Value).Trim() : null;
        }

        var version = Get("Version");
        if (string.IsNullOrEmpty(version))
            return new CatalogParseResult { Valid = false, Error = PortalI18n.T("util.catalogNoVersion") };

        var info = new CatalogInfo
        {
            Version = version,
            Poster = Get("Poster"),
            Landscape = Get("Landscape"),
            Fanart = Get("FanArt"),
            Banner = Get("Banner"),
            Description = Get("Description"),
            Genre = Get("Genre"),
            Type = Get("Type"),
            Year = Get("Year"),
            EpisodeCount = Regex.Matches(xml, "<Episode>").Count,
        };

        return new CatalogParseResult { Valid = true, Info = info, Xml = xml };
    }
}
