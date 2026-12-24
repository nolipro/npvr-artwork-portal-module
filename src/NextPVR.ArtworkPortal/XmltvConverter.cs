using System.Globalization;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace NextPVR.ArtworkPortal;

/// <summary>Converts an authorized, local JSON guide fixture to XMLTV without network calls.
/// Format: {channels:[{id,name}], programmes:[{channel,start,stop,title,description?,category?,language?}]}
/// Timestamps must include a timezone offset or Z. No programme data is invented.</summary>
public static class XmltvConverter
{
    public const int MaxInputBytes = 2 * 1024 * 1024;
    private const int MaxChannels = 5000;
    private const int MaxProgrammes = 30000;

    public static string Convert(ReadOnlySpan<byte> json)
    {
        if (json.Length == 0 || json.Length > MaxInputBytes)
            throw new HttpError(413, "Invalid guide size.");
        try
        {
            using var doc = JsonDocument.Parse(json.ToArray(), new JsonDocumentOptions { MaxDepth = 16 });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("channels", out var channels) || channels.ValueKind != JsonValueKind.Array ||
                !root.TryGetProperty("programmes", out var programmes) || programmes.ValueKind != JsonValueKind.Array)
                throw new HttpError(400, "Guide requires channels and programmes arrays.");
            if (channels.GetArrayLength() is < 1 or > MaxChannels || programmes.GetArrayLength() > MaxProgrammes)
                throw new HttpError(400, "Invalid channel or programme count.");

            var ids = new HashSet<string>(StringComparer.Ordinal);
            var tv = new XElement("tv", new XAttribute("generator-info-name", "NextPVR Artwork Portal XMLTV converter (offline)"));
            foreach (var ch in channels.EnumerateArray())
            {
                var id = Required(ch, "id", 128);
                var name = Required(ch, "name", 200);
                if (!ids.Add(id)) throw new HttpError(400, "Duplicate channel ID.");
                tv.Add(new XElement("channel", new XAttribute("id", id),
                    new XElement("display-name", name)));
            }
            foreach (var p in programmes.EnumerateArray())
            {
                var id = Required(p, "channel", 128);
                if (!ids.Contains(id)) throw new HttpError(400, "Programme references an unknown channel.");
                var start = ParseTimestamp(Required(p, "start", 40));
                var stop = ParseTimestamp(Required(p, "stop", 40));
                if (stop <= start) throw new HttpError(400, "Programme stop must follow start.");
                var title = Required(p, "title", 300);
                var entry = new XElement("programme",
                    new XAttribute("start", Format(start)), new XAttribute("stop", Format(stop)),
                    new XAttribute("channel", id));
                var lang = Optional(p, "language", 12);
                if (lang.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(lang, @"^[a-zA-Z]{2,3}(-[a-zA-Z]{2,4})?$"))
                    throw new HttpError(400, "Invalid language code.");
                var titleNode = new XElement("title", title);
                if (lang.Length > 0) titleNode.Add(new XAttribute("lang", lang));
                entry.Add(titleNode);
                var desc = Optional(p, "description", 4000);
                if (desc.Length > 0) entry.Add(new XElement("desc", desc));
                var category = Optional(p, "category", 150);
                if (category.Length > 0) entry.Add(new XElement("category", category));
                tv.Add(entry);
            }
            return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                new XDocument(tv).ToString(SaveOptions.DisableFormatting) + "\n";
        }
        catch (JsonException) { throw new HttpError(400, "Invalid guide JSON."); }
        catch (ArgumentException) { throw new HttpError(400, "Invalid guide value."); }
    }

    private static string Required(JsonElement element, string field, int max)
    {
        var value = Optional(element, field, max);
        if (value.Length == 0) throw new HttpError(400, $"Missing {field}.");
        return value;
    }

    private static string Optional(JsonElement element, string field, int max)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new HttpError(400, "Invalid guide record.");
        if (!element.TryGetProperty(field, out var fieldValue)) return "";
        if (fieldValue.ValueKind != JsonValueKind.String) throw new HttpError(400, $"Invalid {field}.");
        var text = (fieldValue.GetString() ?? "").Trim();
        if (text.Length > max || text.Any(c => char.IsControl(c) && c != '\n' && c != '\r' && c != '\t') ||
            !HasValidXmlCharacters(text))
            throw new HttpError(400, $"Invalid {field}.");
        return text;
    }

    private static bool HasValidXmlCharacters(string value)
    {
        try { XmlConvert.VerifyXmlChars(value); return true; }
        catch (XmlException) { return false; }
    }

    private static DateTimeOffset ParseTimestamp(string value)
    {
        // Require ISO-8601 with an explicit UTC indicator or numeric timezone.
        if (!System.Text.RegularExpressions.Regex.IsMatch(value, @"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d+)?(?:Z|[+-]\d\d:\d\d)$"))
            throw new HttpError(400, "Timestamp must include a timezone.");
        if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var result))
            throw new HttpError(400, "Invalid timestamp.");
        return result;
    }

    private static string Format(DateTimeOffset time)
        => time.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + " " +
            (time.Offset < TimeSpan.Zero ? "-" : "+") +
            ((int)time.Offset.Duration().TotalHours).ToString("00", CultureInfo.InvariantCulture) +
            time.Offset.Duration().Minutes.ToString("00", CultureInfo.InvariantCulture);
}
