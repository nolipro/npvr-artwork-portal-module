// Artwork Portal 2.5.0: offline, test-only, multi-programme XMLTV enrichment.
// Does not fetch TVTV.ca content. The HTTP adapter enforces authentication,
// authorization, TVTV_TEST_ONLY, TVTV_OFFLINE_ENRICHMENT and localhost:18867.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace NextPVR.ArtworkPortal;

internal static class TvtvBatchEnrichment
{
    private const long MaxBytes = 32L * 1024 * 1024;
    private const int MaxCards = 1000;
    private static readonly XNamespace Xml = XNamespace.Xml;
    private sealed record Card(string Id, string Title, string? Channel, string? DescriptionFr,
        int? LengthMinutes, string? RatingMpa);

    // Only dispatches this operation. The existing single-programme operation
    // and HTML/XMLTV import remain under their original code paths.
    internal static bool IsRequest(string payload)
    {
        if (string.IsNullOrWhiteSpace(payload) || payload.Length > MaxBytes) return false;
        try
        {
            using var doc = JsonDocument.Parse(payload);
            return doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("operation", out var op) &&
                op.ValueKind == JsonValueKind.String &&
                op.GetString() == "enrich-offline-batch";
        }
        catch (JsonException) { return false; }
    }

    // Returns an in-memory XDocument. The caller's existing bounded and atomic
    // temp-file/rename logic remains responsible for persisting tvtv.xml.
    internal static XDocument EnrichFile(string payload, string target)
    {
        var cards = ReadCards(payload);
        if (!File.Exists(target)) throw new FormatException("Test tvtv.xml does not exist.");
        if (new FileInfo(target).Length > MaxBytes)
            throw new FormatException("Existing XMLTV file exceeds 32 MiB.");
        XDocument guide;
        using (var stream = File.OpenRead(target))
        using (var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxBytes,
            MaxCharactersFromEntities = 0
        }))
        {
            try { guide = XDocument.Load(reader, LoadOptions.PreserveWhitespace); }
            catch (XmlException e) { throw new FormatException("Invalid or unsafe XMLTV document.", e); }
        }
        var tv = guide.Root;
        if (tv == null || tv.Name != "tv" || tv.Name.Namespace != XNamespace.None)
            throw new FormatException("Not an XMLTV <tv> document.");
        if (guide.DocumentType != null) throw new FormatException("XMLTV DTD forbidden.");
        var programmes = tv.Elements("programme").ToArray();
        if (programmes.Length == 0) throw new FormatException("No XMLTV programme entries.");
        foreach (var card in cards)
        {
            var byId = programmes.Where(p => p.Elements("episode-num").Any(e =>
                (string?)e.Attribute("system") == "tvtv.ca" &&
                e.Value == card.Id)).ToArray();
            if (byId.Length == 0)
                throw new FormatException($"Exact TVTV ID missing: {card.Id}.");
            // An ID/title disagreement is never resolved by matching on title.
            var matches = byId.Where(p => card.Channel == null ||
                (string?)p.Attribute("channel") == card.Channel).ToArray();
            if (matches.Length == 0)
                throw new FormatException($"Exact channel not found for {card.Id}.");
            if (matches.Any(p => !p.Elements("title").Any(t => t.Value == card.Title)))
                throw new FormatException($"Title differs for TVTV ID {card.Id}.");
            foreach (var p in matches)
            {
                if (string.IsNullOrWhiteSpace((string?)p.Attribute("channel")) ||
                    string.IsNullOrWhiteSpace((string?)p.Attribute("start")) ||
                    string.IsNullOrWhiteSpace((string?)p.Attribute("stop")))
                    throw new FormatException($"Missing broadcast coordinates for {card.Id}.");
                EnrichProgramme(p, card);
            }
        }
        // Any conflict aborts the whole batch before the adapter can write.
        return guide;
    }

    private static IReadOnlyList<Card> ReadCards(string payload)
    {
        if (string.IsNullOrWhiteSpace(payload) || payload.Length > MaxBytes)
            throw new FormatException("Empty or oversized JSON batch.");
        JsonDocument json;
        try { json = JsonDocument.Parse(payload); }
        catch (JsonException e) { throw new FormatException("Invalid JSON batch.", e); }
        using (json)
        {
            var root = json.RootElement;
            RequireObject(root, "batch");
            ValidateKeys(root, "operation", "programs");
            if (GetString(root, "operation", true) != "enrich-offline-batch")
                throw new FormatException("Wrong batch operation.");
            if (!root.TryGetProperty("programs", out var items) || items.ValueKind != JsonValueKind.Array)
                throw new FormatException("programs must be a JSON array.");
            if (items.GetArrayLength() == 0 || items.GetArrayLength() > MaxCards)
                throw new FormatException("Batch must contain 1 to 1000 cards.");
            var result = new List<Card>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in items.EnumerateArray())
            {
                RequireObject(item, "card");
                ValidateKeys(item, "programId", "title", "channel", "descriptionFr", "lengthMinutes", "ratingMpa");
                var id = GetString(item, "programId", true)!;
                // TVTV identifiers are case-sensitive; no spaces or partial IDs.
                if (id.Length < 4 || id.Length > 32 ||
                    !id.All(c => char.IsAsciiLetterOrDigit(c)))
                    throw new FormatException("Invalid exact TVTV programme ID.");
                if (!ids.Add(id)) throw new FormatException($"Duplicate metadata card for {id}.");
                var title = GetString(item, "title", true)!;
                if (title.Length > 512) throw new FormatException("Title too long.");
                var channel = GetString(item, "channel", false);
                if (channel?.Length > 256) throw new FormatException("Channel too long.");
                var desc = GetString(item, "descriptionFr", false);
                if (desc?.Length > 10000) throw new FormatException("Description too long.");
                var rating = GetString(item, "ratingMpa", false);
                if (rating?.Length > 32) throw new FormatException("Rating too long.");
                int? length = null;
                if (item.TryGetProperty("lengthMinutes", out var len) && len.ValueKind != JsonValueKind.Null)
                {
                    if (len.ValueKind != JsonValueKind.Number || !len.TryGetInt32(out var minutes) ||
                        minutes < 1 || minutes > 10000)
                        throw new FormatException("lengthMinutes must be an integer from 1 to 10000.");
                    length = minutes;
                }
                if (desc == null && length == null && rating == null)
                    throw new FormatException($"No metadata provided for {id}.");
                result.Add(new Card(id, title, channel, desc, length, rating));
            }
            return result;
        }
    }

    private static void EnrichProgramme(XElement p, Card card)
    {
        if (card.DescriptionFr != null)
        {
            // An existing unlabelled description must never be silently replaced
            // or augmented with a potentially contradictory second synopsis.
            var descs = p.Elements("desc").Where(d =>
                (string?)d.Attribute(Xml + "lang") == "fr" ||
                d.Attribute(Xml + "lang") == null).ToArray();
            if (descs.Any(d => d.Value != card.DescriptionFr))
                throw new FormatException($"French synopsis conflict for {card.Id}.");
            if (descs.Length == 0)
                InsertInXmltvOrder(p, new XElement("desc",
                    new XAttribute(Xml + "lang", "fr"), card.DescriptionFr));
        }
        if (card.LengthMinutes is int minutes)
        {
            var lengths = p.Elements("length").ToArray();
            if (lengths.Any(l => (string?)l.Attribute("units") != "minutes" ||
                !int.TryParse(l.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ||
                n != minutes))
                throw new FormatException($"Runtime conflict for {card.Id}.");
            if (lengths.Length == 0)
                InsertInXmltvOrder(p, new XElement("length", new XAttribute("units", "minutes"),
                    minutes.ToString(CultureInfo.InvariantCulture)));
        }
        if (card.RatingMpa != null)
        {
            var ratings = p.Elements("rating").Where(r =>
                (string?)r.Attribute("system") == "MPA").ToArray();
            if (ratings.Any(r => r.Element("value")?.Value != card.RatingMpa))
                throw new FormatException($"MPA rating conflict for {card.Id}.");
            if (ratings.Length == 0)
                InsertInXmltvOrder(p, new XElement("rating", new XAttribute("system", "MPA"),
                    new XElement("value", card.RatingMpa)));
        }
    }

    // XMLTV's schema has an ordered content model. Preserve the relative order
    // and values of all existing elements, inserting only absent metadata.
    private static readonly string[] Order = {
        "title", "sub-title", "desc", "credits", "date", "category", "keyword",
        "language", "orig-language", "length", "icon", "url", "country",
        "episode-num", "video", "audio", "previously-shown", "premiere",
        "last-chance", "new", "subtitles", "rating", "star-rating", "review"
    };

    private static void InsertInXmltvOrder(XElement programme, XElement element)
    {
        var rank = Array.IndexOf(Order, element.Name.LocalName);
        var before = programme.Elements().FirstOrDefault(e =>
            e.Name.Namespace == XNamespace.None &&
            Array.IndexOf(Order, e.Name.LocalName) > rank);
        if (before != null) { before.AddBeforeSelf(element); return; }
        var after = programme.Elements().LastOrDefault(e =>
            e.Name.Namespace == XNamespace.None &&
            Array.IndexOf(Order, e.Name.LocalName) >= 0 &&
            Array.IndexOf(Order, e.Name.LocalName) <= rank);
        if (after != null) after.AddAfterSelf(element);
        else programme.Add(element);
    }

    private static void RequireObject(JsonElement item, string label)
    {
        if (item.ValueKind != JsonValueKind.Object)
            throw new FormatException($"{label} must be a JSON object.");
    }

    private static void ValidateKeys(JsonElement item, params string[] allowed)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in item.EnumerateObject())
        {
            if (!seen.Add(property.Name) || !allowed.Contains(property.Name, StringComparer.Ordinal))
                throw new FormatException($"Unknown or duplicate JSON key: {property.Name}.");
        }
    }

    private static string? GetString(JsonElement item, string name, bool required)
    {
        if (!item.TryGetProperty(name, out var property) || property.ValueKind == JsonValueKind.Null)
        {
            if (required) throw new FormatException($"Missing {name}.");
            return null;
        }
        if (property.ValueKind != JsonValueKind.String)
            throw new FormatException($"{name} must be a string.");
        var text = property.GetString();
        if (string.IsNullOrWhiteSpace(text))
            throw new FormatException($"{name} cannot be blank.");
        return text;
    }
}
