// Artwork Portal 2.5.0 / feature/tvtv-epg — offline TVTV HTML fragment adapter.
// .NET 10, standard library only. Does not contact TVTV.ca or alter NextPVR.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace NextPVR.ArtworkPortal;

public static class TvtvHtmlXmltv
{
    public const string DefaultChannelId = "tvtv.ca.73120";
    private static readonly Regex Div = new(@"<div\b[^>]*>|</div\s*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Attribute = new(@"(?<name>[\w:-]+)\s*=\s*(?:""(?<double>[^""]*)""|'(?<single>[^']*)')", RegexOptions.Compiled);
    private static readonly Regex Tags = new(@"<[^>]*>", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex Subtitle = new(@"<span\b(?=[^>]*\bclass\s*=\s*['""][^'""]*\bgridSubtitle\b)[^>]*>(?<value>.*?)</span\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex FilmInfo = new(@"^\(\s*(?<year>\d{4})(?:\s*,\s*(?<category>[^)]+))?\s*\)$", RegexOptions.Compiled);
    private static readonly Regex Space = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex LooseApostrophe = new(@"(?<=\p{L})\s+(['’])(?=\p{L})", RegexOptions.Compiled);

    private sealed record Frame(string Tag, int ContentStart);
    private sealed record Airing(string Id, long Time, int Runtime, string Title,
        string? Subtitle, string? Year, string? Category, string[] Qualifiers);

    // Timestamp and duration are from the HTML data-* fields, NOT the site's displayed detail panel.
    // The markup may have duplicate airings across sliding grid rows; deduplicate by ID + start.
    public static XDocument Convert(string html, string channelName = "17.1 Télé-Québec", string channelId = DefaultChannelId,
        string sourceId = "73120", string timeZoneId = "America/Toronto")
    {
        if (string.IsNullOrWhiteSpace(html) || html.Length > 32 * 1024 * 1024)
            throw new FormatException("HTML absent ou supérieur à 32 Mio.");
        if (string.IsNullOrWhiteSpace(channelName) || string.IsNullOrWhiteSpace(channelId) ||
            string.IsNullOrWhiteSpace(sourceId))
            throw new FormatException("Chaîne et identifiant de source requis.");
        var timezone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        var frames = new Stack<Frame>();
        var unique = new Dictionary<(string, long), Airing>();

        foreach (Match token in Div.Matches(html))
        {
            var tag = token.Value;
            if (!tag.StartsWith("</", StringComparison.Ordinal))
            {
                frames.Push(new Frame(tag, token.Index + token.Length));
                continue;
            }
            if (frames.Count == 0) continue; // HTML fragments may begin inside another row.
            var node = frames.Pop();
            if (!HasClass(node.Tag, "gridAiring")) continue;
            // Only accept a programme inside a grid-row for the explicitly selected source.
            var row = frames.FirstOrDefault(f => HasClass(f.Tag, "grid-row"));
            if (row is null) continue;
            var rowSource = GetAttribute(row.Tag, "data-source");
            if (rowSource != sourceId) continue;
            var content = html.Substring(node.ContentStart, token.Index - node.ContentStart);
            var airing = Parse(node.Tag, content);
            if (airing is null) continue; // A decorative/placeholder grid element.
            var key = (airing.Id, airing.Time);
            if (unique.TryGetValue(key, out var previous))
            {
                if (previous != airing && !Equivalent(previous, airing))
                    throw new FormatException($"Différentes valeurs pour la diffusion {airing.Id} @ {airing.Time}.");
            }
            else unique.Add(key, airing);
        }

        if (unique.Count == 0)
            throw new FormatException($"Aucune diffusion complète trouvée pour data-source={sourceId}.");

        var programElements = new List<XElement>();
        DateTimeOffset? priorStop = null;
        foreach (var entry in unique.Values.OrderBy(a => a.Time).ThenBy(a => a.Id, StringComparer.Ordinal))
        {
            DateTimeOffset start;
            try { start = DateTimeOffset.FromUnixTimeMilliseconds(entry.Time); }
            catch (ArgumentOutOfRangeException e) { throw new FormatException("Horodatage hors limites.", e); }
            var stop = start.AddMinutes(entry.Runtime);
            if (priorStop is not null && start < priorStop)
                throw new FormatException($"Chevauchement de diffusions à {entry.Time} : vérifier les fragments.");
            priorStop = stop;

            var programme = new XElement("programme",
                new XAttribute("start", XmltvTime(start, timezone)),
                new XAttribute("stop", XmltvTime(stop, timezone)),
                new XAttribute("channel", channelId),
                new XElement("title", new XAttribute(XNamespace.Xml + "lang", "fr"), entry.Title),
                new XElement("episode-num", new XAttribute("system", "tvtv.ca"), entry.Id));
            if (!string.IsNullOrWhiteSpace(entry.Subtitle))
                programme.Add(new XElement("sub-title", new XAttribute(XNamespace.Xml + "lang", "fr"), entry.Subtitle));
            if (entry.Year is not null) programme.Add(new XElement("date", entry.Year));
            if (entry.Category is not null) programme.Add(new XElement("category", entry.Category));
            if (entry.Qualifiers.Contains("CC", StringComparer.OrdinalIgnoreCase))
                programme.Add(new XElement("subtitles")); // Mode de sous-titrage non précisé.
            // DVS is observed in TVTV data, but no equivalent XMLTV audio-description
            // element is assumed; do not emit a non-standard XMLTV element.
            if (entry.Qualifiers.Contains("New", StringComparer.OrdinalIgnoreCase))
                programme.Add(new XElement("new"));
            if (entry.Qualifiers.Any(q => q.StartsWith("HD", StringComparison.OrdinalIgnoreCase)))
                programme.Add(new XElement("video", new XElement("quality", "HDTV")));
            programElements.Add(programme);
        }
        return new XDocument(new XDeclaration("1.0", "utf-8", null),
            new XElement("tv", new XAttribute("generator-info-name", "Artwork Portal 2.5.0 TVTV offline"),
                new XElement("channel", new XAttribute("id", channelId),
                    new XElement("display-name", channelName)), programElements));
    }

    private static Airing? Parse(string tag, string inner)
    {
        var id = GetAttribute(tag, "data-id");
        var time = GetAttribute(tag, "data-time");
        var duration = GetAttribute(tag, "data-runtime");
        if (id is null && time is null && duration is null) return null;
        if (id is null || time is null || duration is null ||
            !Regex.IsMatch(id, @"^[A-Za-z0-9_-]{1,64}$") ||
            !long.TryParse(time, NumberStyles.None, CultureInfo.InvariantCulture, out var epoch) ||
            !int.TryParse(duration, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) ||
            minutes < 1 || minutes > 1440)
            throw new FormatException("Diffusion avec ID, timestamp ou durée invalides.");
        var subtitle = Subtitle.Match(inner);
        // Long cells sometimes repeat the title as an abbreviated label inside
        // a second <div>; use its first div as the actual programme title.
        var mainHtml = subtitle.Success ? inner[..subtitle.Index] : inner;
        // A paired inner div is the title; for single text-only cells retain all.
        var firstEnd = mainHtml.IndexOf("</div", StringComparison.OrdinalIgnoreCase);
        if (firstEnd >= 0) mainHtml = mainHtml[..firstEnd];
        var title = Clean(mainHtml);
        if (title.Length == 0) throw new FormatException($"Titre vide pour {id}.");
        var subtitleText = subtitle.Success ? Clean(subtitle.Groups["value"].Value) : null;
        string? year = null, category = null;
        if (subtitleText is not null)
        {
            var film = FilmInfo.Match(subtitleText);
            if (film.Success)
            {
                year = film.Groups["year"].Value;
                category = film.Groups["category"].Success ? film.Groups["category"].Value.Trim() : null;
                subtitleText = null;
            }
        }
        var qualifiers = (GetAttribute(tag, "data-qualifiers") ?? "").Split(',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new Airing(id, epoch, minutes, title, subtitleText, year, category, qualifiers);
    }

    private static bool Equivalent(Airing a, Airing b) =>
        a.Id == b.Id && a.Time == b.Time && a.Runtime == b.Runtime &&
        a.Title == b.Title && a.Subtitle == b.Subtitle && a.Year == b.Year &&
        a.Category == b.Category && a.Qualifiers.SequenceEqual(b.Qualifiers);

    private static bool HasClass(string tag, string name) =>
        (GetAttribute(tag, "class") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(name, StringComparer.Ordinal);

    private static string? GetAttribute(string tag, string key)
    {
        foreach (Match match in Attribute.Matches(tag))
            if (string.Equals(match.Groups["name"].Value, key, StringComparison.OrdinalIgnoreCase))
                return WebUtility.HtmlDecode(match.Groups["double"].Success ? match.Groups["double"].Value : match.Groups["single"].Value);
        return null;
    }

    private static string Clean(string markup)
    {
        var decoded = WebUtility.HtmlDecode(Tags.Replace(markup, " "));
        decoded = decoded.Replace('\u00a0', ' ');
        decoded = Space.Replace(decoded, " ").Trim();
        return LooseApostrophe.Replace(decoded, "$1");
    }

    private static string XmltvTime(DateTimeOffset instant, TimeZoneInfo timezone)
    {
        var local = TimeZoneInfo.ConvertTime(instant, timezone);
        return local.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + " " +
            local.ToString("zzz", CultureInfo.InvariantCulture).Replace(":", "");
    }
}
