// Artwork Portal 2.5.0 / feature/tvtv-epg — isolated offline XMLTV metadata enrichment.
// No HTTP calls. The only admitted TVTV programme is explicitly listed below.
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;

namespace NextPVR.ArtworkPortal;

public static class TvtvOfflineEnrichment
{
    private const string Id = "MV004992140000";
    private const string Title = "Les Schtroumpfs 2";
    private const string Synopsis = "Les Schtroumpfs se réunissent avec leurs amis humains pour sauver la Schtroumpfette des griffes du machiavélique sorcier Gargamel.";

    public static bool IsRequest(string payload)
    {
        if (!payload.TrimStart().StartsWith('{')) return false;
        using var json = JsonDocument.Parse(payload);
        return json.RootElement.ValueKind == JsonValueKind.Object &&
            json.RootElement.TryGetProperty("operation", out var operation) &&
            operation.ValueKind == JsonValueKind.String && operation.GetString() == "enrich-offline";
    }

    // Defense in depth: the pre-existing adapter also requires TVTV_TEST_ONLY=1.
    public static bool IsTestRequest(HostString host) =>
        Environment.GetEnvironmentVariable("TVTV_TEST_ONLY") == "1" &&
        Environment.GetEnvironmentVariable("TVTV_OFFLINE_ENRICHMENT") == "1" &&
        host.Port == 18867 &&
        (host.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.Host == "127.0.0.1");

    public static XDocument EnrichFile(string request, string target)
    {
        using var json = JsonDocument.Parse(request);
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 2 ||
            !root.TryGetProperty("operation", out var operation) || operation.ValueKind != JsonValueKind.String ||
            operation.GetString() != "enrich-offline" ||
            !root.TryGetProperty("programId", out var id) || id.ValueKind != JsonValueKind.String ||
            id.GetString() != Id)
            throw new FormatException("Requête attendue : {\"operation\":\"enrich-offline\",\"programId\":\"MV004992140000\"}.");
        if (!Path.GetFileName(target).Equals("tvtv.xml", StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(Path.GetDirectoryName(target) ?? "").Equals("artwork-portal", StringComparison.OrdinalIgnoreCase))
            throw new FormatException("La sortie doit être le tvtv.xml indépendant du portail de test.");
        if (!File.Exists(target)) throw new FormatException("tvtv.xml de test absent : importer d'abord le guide local.");
        if (new FileInfo(target).LinkTarget is not null) throw new FormatException("Lien symbolique tvtv.xml interdit.");
        var content = File.ReadAllText(target);
        return EnrichXml(content, Id, out _);
    }

    public static XDocument EnrichXml(string source, string programId, out int enriched)
    {
        enriched = 0;
        if (programId != Id || string.IsNullOrWhiteSpace(source) || source.Length > 32 * 1024 * 1024)
            throw new FormatException("Identifiant non autorisé ou XMLTV absent/trop volumineux.");
        using var reader = XmlReader.Create(new StringReader(source), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = 32 * 1024 * 1024,
            MaxCharactersFromEntities = 0
        });
        var doc = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        if (doc.Root?.Name != "tv") throw new FormatException("Racine XMLTV <tv> requise.");
        var matches = doc.Root.Elements("programme").Where(p => p.Elements("episode-num")
            .Any(e => (string?)e.Attribute("system") == "tvtv.ca" && e.Value.Trim() == Id)).ToList();
        if (matches.Count == 0)
            throw new FormatException("Aucun programme avec episode-num system=tvtv.ca et identifiant exact ; aucune association par titre seul.");
        // Fail the entire operation before the original file can be replaced.
        foreach (var programme in matches)
        {
            var title = programme.Elements("title").Select(e => e.Value.Trim()).FirstOrDefault();
            if (title != Title) throw new FormatException("Identifiant TVTV lié à un titre inattendu ; opération annulée.");
            if (programme.Attribute("channel") is null || programme.Attribute("start") is null || programme.Attribute("stop") is null)
                throw new FormatException("Programme XMLTV incomplet ; opération annulée.");
            var desc = programme.Elements("desc").Where(e => (string?)e.Attribute(XNamespace.Xml + "lang") == "fr").ToList();
            if (desc.Count > 1 || (desc.Count == 1 && desc[0].Value.Trim() != Synopsis))
                throw new FormatException("Synopsis français existant différent ; pas d'écrasement automatique.");
            var lengths = programme.Elements("length").ToList();
            if (lengths.Count > 1 || (lengths.Count == 1 &&
                ((string?)lengths[0].Attribute("units") != "minutes" || lengths[0].Value.Trim() != "113")))
                throw new FormatException("Durée existante différente ; pas d'écrasement automatique.");
            var ratings = programme.Elements("rating").Where(e => (string?)e.Attribute("system") == "MPA").ToList();
            if (ratings.Count > 1 || (ratings.Count == 1 && (ratings[0].Element("value")?.Value.Trim() != "PG")))
                throw new FormatException("Classification MPA existante différente ; pas d'écrasement automatique.");
        }
        foreach (var programme in matches)
        {
            if (!programme.Elements("desc").Any(e => (string?)e.Attribute(XNamespace.Xml + "lang") == "fr"))
                InsertInXmltvOrder(programme, new XElement("desc", new XAttribute(XNamespace.Xml + "lang", "fr"), Synopsis));
            if (!programme.Elements("length").Any())
                InsertInXmltvOrder(programme, new XElement("length", new XAttribute("units", "minutes"), "113"));
            if (!programme.Elements("rating").Any(e => (string?)e.Attribute("system") == "MPA"))
                InsertInXmltvOrder(programme, new XElement("rating", new XAttribute("system", "MPA"), new XElement("value", "PG")));
            enriched++;
        }
        return doc;
    }

    private static void InsertInXmltvOrder(XElement programme, XElement item)
    {
        // The ordered XMLTV vocabulary; unknown extensions stay untouched.
        string[] names = { "title", "sub-title", "desc", "credits", "date", "category", "keyword",
            "language", "length", "icon", "url", "country", "episode-num", "video", "audio",
            "previously-shown", "premiere", "last-chance", "new", "subtitles", "rating", "star-rating" };
        var actualRank = Array.IndexOf(names, item.Name.LocalName);
        var following = programme.Elements().FirstOrDefault(e =>
        {
            var n = Array.IndexOf(names, e.Name.LocalName);
            return n >= 0 && n > actualRank;
        });
        if (following is not null) following.AddBeforeSelf(item);
        else programme.Add(item);
    }
}
