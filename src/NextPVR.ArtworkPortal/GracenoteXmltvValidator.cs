using System.Xml;

namespace NextPVR.ArtworkPortal;

internal static class GracenoteXmltvValidator
{
    private const double MinimumProgrammeRatio = 0.80;
    private const long MaximumXmlBytes = 192L * 1024 * 1024;

    internal static (int Channels, int Programmes) Validate(
        string candidatePath,
        string? previousPath = null,
        bool compareProgrammeCount = true)
    {
        var candidate = Count(candidatePath);

        if (compareProgrammeCount &&
            !string.IsNullOrWhiteSpace(previousPath) &&
            File.Exists(previousPath))
        {
            var previous = Count(previousPath);

            var minimum = (int)Math.Floor(
                previous.Programmes * MinimumProgrammeRatio);

            if (candidate.Programmes < minimum)
            {
                throw new InvalidOperationException(
                    $"Guide Gracenote incomplet : " +
                    $"{candidate.Programmes} programmes, " +
                    $"minimum requis {minimum}.");
            }
        }

        return candidate;
    }

    private static (int Channels, int Programmes) Count(string path)
    {
        var file = new FileInfo(path);

        if (!file.Exists || file.Length == 0)
            throw new InvalidOperationException(
                "Guide Gracenote absent ou vide.");

        if (file.Length > MaximumXmlBytes)
            throw new InvalidOperationException(
                "Le guide Gracenote dépasse 192 Mo.");

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaximumXmlBytes
        };

        var channels = 0;
        var programmes = 0;
        var rootFound = false;

        try
        {
            using var reader = XmlReader.Create(path, settings);

            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element)
                    continue;

                if (reader.Depth == 0)
                {
                    if (rootFound || reader.LocalName != "tv")
                        throw new InvalidOperationException(
                            "Le document n'est pas un guide XMLTV.");

                    rootFound = true;
                }
                else if (reader.Depth == 1)
                {
                    if (reader.LocalName == "channel")
                        channels++;

                    if (reader.LocalName == "programme")
                        programmes++;
                }
            }
        }
        catch (XmlException ex)
        {
            throw new InvalidOperationException(
                "Guide XMLTV invalide.", ex);
        }

        if (!rootFound || channels == 0 || programmes == 0)
            throw new InvalidOperationException(
                "Le guide doit contenir des chaînes et des programmes.");

        return (channels, programmes);
    }
}
