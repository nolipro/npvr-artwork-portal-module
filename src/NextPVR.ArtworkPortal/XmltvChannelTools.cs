using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace NextPVR.ArtworkPortal;

public sealed record XmltvChannelOption(string Id, string Name, string? Logo = null);

/// <summary>
/// Streaming helpers for XMLTV channel lists and optional channel filtering.
/// Guides are capped at 192 MB and 2,000 channels to bound memory use.
/// </summary>
public static class XmltvChannelTools
{
    private const long MaxXmlBytes = 192 * 1024 * 1024;
    private const int MaxChannels = 2000;
    private static readonly Regex NumberedNamePattern = new(
        @"^\d+(?:\.\d+)?\s+\S", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex LogoUrlPattern = new(
        @"^https://zpmc\.tmsimg\.com/(?:h3/NowShowing|assets)/[A-Za-z0-9][A-Za-z0-9._/-]*\.(?:jpg|jpeg|png|webp)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static IReadOnlyList<XmltvChannelOption> ReadChannels(string path)
    {
        if (new FileInfo(path).Length > MaxXmlBytes)
            throw new InvalidOperationException("Le guide XMLTV dépasse la limite de 192 Mo.");

        var channels = new List<XmltvChannelOption>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var rootFound = false;
        using var reader = XmlReader.Create(path, ReaderSettings());
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element) continue;
            if (reader.Depth == 0)
            {
                rootFound = reader.LocalName == "tv";
                if (!rootFound) throw new FormatException("Le fichier XMLTV doit avoir une racine <tv>.");
                continue;
            }
            if (reader.Depth != 1 || reader.LocalName != "channel") continue;

            var id = reader.GetAttribute("id") ?? "";
            if (id.Length == 0 || id.Length > 256 || !ids.Add(id))
            {
                SkipSubtree(reader);
                continue;
            }

            var names = new List<string>();
            string? logo = null;
            using (var subtree = reader.ReadSubtree())
            {
                var advance = true;
                while (!subtree.EOF)
                {
                    if (advance && !subtree.Read()) break;
                    advance = true;
                    if (subtree.NodeType != XmlNodeType.Element) continue;
                    if (subtree.LocalName == "display-name")
                    {
                        var name = subtree.ReadElementContentAsString().Trim();
                        if (name.Length > 0) names.Add(name);
                        advance = false;
                    }
                    else if (subtree.LocalName == "icon" && logo == null)
                    {
                        var src = (subtree.GetAttribute("src") ?? "").Trim();
                        logo = NormalizeLogoUrl(src);
                    }
                }
            }
            var channelName = names.FirstOrDefault(IsNumberedChannelName) ?? names.LastOrDefault() ?? id;
            channels.Add(new XmltvChannelOption(id, channelName, logo));
            if (channels.Count > MaxChannels)
                throw new InvalidOperationException("La liste dépasse 2 000 chaînes.");
        }
        if (!rootFound) throw new FormatException("Le fichier XMLTV est vide.");
        return channels;
    }

    private static void SkipSubtree(XmlReader reader)
    {
        using var ignored = reader.ReadSubtree();
        while (ignored.Read())
        {
        }
    }

    private static bool IsNumberedChannelName(string name) => NumberedNamePattern.IsMatch(name);

    /// <summary>Normalizes an allow-listed TMS station/channel logo URL (https, no query).</summary>
    public static string? NormalizeLogoUrl(string? raw)
    {
        var value = (raw ?? "").Trim();
        if (value.Length == 0 || value.Length > 400) return null;
        if (value.StartsWith("//", StringComparison.Ordinal)) value = "https:" + value;
        if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            value = "https://" + value["http://".Length..];
        var query = value.IndexOfAny(new[] { '?', '#' });
        if (query >= 0) value = value[..query];
        if (value.Contains("..", StringComparison.Ordinal)) return null;
        if (!LogoUrlPattern.IsMatch(value)) return null;
        return Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
               string.Equals(uri.Host, "zpmc.tmsimg.com", StringComparison.OrdinalIgnoreCase) &&
               uri.Port == 443 && uri.UserInfo.Length == 0
            ? value
            : null;
    }

    public static bool TryValidateLogoUrl(string? raw, out Uri uri)
    {
        uri = null!;
        var normalized = NormalizeLogoUrl(raw);
        if (normalized == null || !Uri.TryCreate(normalized, UriKind.Absolute, out var parsed)) return false;
        uri = parsed;
        return true;
    }

    /// <summary>Reads channel logos from an existing XMLTV guide, cached by file version.</summary>
    public static IReadOnlyDictionary<string, string> ReadChannelLogos(string path)
    {
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > MaxXmlBytes)
                return new Dictionary<string, string>(StringComparer.Ordinal);
        }
        catch (IOException) { return new Dictionary<string, string>(StringComparer.Ordinal); }
        catch (UnauthorizedAccessException) { return new Dictionary<string, string>(StringComparer.Ordinal); }

        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            using var reader = XmlReader.Create(path, ReaderSettings());
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element || reader.Depth != 1 || reader.LocalName != "channel") continue;
                var id = reader.GetAttribute("id") ?? "";
                if (id.Length == 0 || id.Length > 256) continue;
                using var subtree = reader.ReadSubtree();
                while (subtree.Read())
                {
                    if (subtree.NodeType != XmlNodeType.Element || subtree.LocalName != "icon") continue;
                    var logo = NormalizeLogoUrl(subtree.GetAttribute("src"));
                    if (logo != null) { map[id] = logo; break; }
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException or FormatException or InvalidOperationException)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
        return map;
    }

    public static (int Channels, int Programmes) FilterFile(
        string sourcePath,
        string destinationPath,
        IReadOnlyCollection<string> selectedIds)
    {
        if (new FileInfo(sourcePath).Length > MaxXmlBytes)
            throw new InvalidOperationException("Le guide XMLTV dépasse la limite de 192 Mo.");
        var selected = new HashSet<string>(selectedIds, StringComparer.Ordinal);
        if (selected.Count == 0)
            throw new InvalidOperationException("Aucune chaîne n’a été sélectionnée.");

        var channels = 0;
        var programmes = 0;
        var rootFound = false;
        var advance = true;
        using var reader = XmlReader.Create(sourcePath, ReaderSettings());
        using var output = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var writer = XmlWriter.Create(output, new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = false,
            CloseOutput = false,
        });
        writer.WriteStartDocument();
        while (!reader.EOF)
        {
            if (advance && !reader.Read()) break;
            advance = true;
            if (reader.NodeType == XmlNodeType.Element && reader.Depth == 0)
            {
                rootFound = reader.LocalName == "tv";
                if (!rootFound) throw new FormatException("Le fichier XMLTV doit avoir une racine <tv>.");
            }
            if (reader.NodeType == XmlNodeType.Element && reader.Depth == 1)
            {
                if (reader.LocalName == "channel")
                {
                    if (!selected.Contains(reader.GetAttribute("id") ?? ""))
                    {
                        reader.Skip();
                        advance = false;
                        continue;
                    }
                    channels++;
                }
                else if (reader.LocalName == "programme")
                {
                    if (!selected.Contains(reader.GetAttribute("channel") ?? ""))
                    {
                        reader.Skip();
                        advance = false;
                        continue;
                    }
                    programmes++;
                }
            }
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    writer.WriteStartElement(reader.Prefix, reader.LocalName, reader.NamespaceURI);
                    if (reader.HasAttributes) writer.WriteAttributes(reader, defattr: true);
                    if (reader.IsEmptyElement) writer.WriteEndElement();
                    break;
                case XmlNodeType.EndElement:
                    writer.WriteFullEndElement();
                    break;
                case XmlNodeType.Text:
                    writer.WriteString(reader.Value);
                    break;
                case XmlNodeType.CDATA:
                    writer.WriteCData(reader.Value);
                    break;
                case XmlNodeType.Comment:
                    writer.WriteComment(reader.Value);
                    break;
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    writer.WriteWhitespace(reader.Value);
                    break;
                case XmlNodeType.ProcessingInstruction:
                    writer.WriteProcessingInstruction(reader.Name, reader.Value);
                    break;
            }
        }
        writer.WriteEndDocument();
        writer.Flush();
        if (!rootFound || channels == 0 || programmes == 0)
            throw new InvalidOperationException("La sélection doit contenir au moins une chaîne et une émission.");
        return (channels, programmes);
    }

    public static (int Channels, int Programmes) FilterDocument(XDocument document, IReadOnlyCollection<string> selectedIds)
    {
        var selected = new HashSet<string>(selectedIds, StringComparer.Ordinal);
        var root = document.Root ?? throw new FormatException("Le document XMLTV est vide.");
        if (root.Name.LocalName != "tv")
            throw new FormatException("Le document XMLTV doit avoir une racine <tv>.");
        root.Elements().Where(e => e.Name.LocalName == "channel" && !selected.Contains((string?)e.Attribute("id") ?? "")).Remove();
        root.Elements().Where(e => e.Name.LocalName == "programme" && !selected.Contains((string?)e.Attribute("channel") ?? "")).Remove();
        var channels = root.Elements().Count(e => e.Name.LocalName == "channel");
        var programmes = root.Elements().Count(e => e.Name.LocalName == "programme");
        if (channels == 0 || programmes == 0)
            throw new InvalidOperationException("La sélection doit contenir au moins une chaîne et une émission.");
        return (channels, programmes);
    }

    private static XmlReaderSettings ReaderSettings() => new()
    {
        DtdProcessing = DtdProcessing.Ignore,
        XmlResolver = null,
        MaxCharactersInDocument = MaxXmlBytes,
    };
}
