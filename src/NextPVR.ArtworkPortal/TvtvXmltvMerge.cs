using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Merges ONLY manually uploaded, locally converted TVTV HTML into the existing XMLTV.
/// ImportAsync remains responsible for ensuring this code is called only on the isolated test UI.
/// Never reads the network and never updates NextPVR's epg.xml.
/// </summary>
public static class TvtvXmltvMerge
{
    private static readonly Regex Stamp = new(
        @"^(\d{4})(\d{2})(\d{2})(\d{2})(\d{2})(\d{2})\s+([+-])(\d{2})(\d{2})$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public sealed record MergeResult(
        XDocument Document, int Added, int Duplicates, int Enriched, bool Changed,
        string? BackupFile = null);

    public sealed class ConcurrentMergeException : IOException
    {
        public ConcurrentMergeException(string message) : base(message) { }
    }

    private readonly record struct Slot(string Channel, DateTimeOffset Start, DateTimeOffset Stop, string Title);
    private sealed record Entry(XElement Element, Slot Slot);
    private sealed class EntryStartComparer : IComparer<Entry>
    {
        internal static readonly EntryStartComparer Instance = new();
        public int Compare(Entry? x, Entry? y) => x!.Slot.Start.CompareTo(y!.Slot.Start);
    }

    public static XDocument ReadXmltv(Stream stream)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = 32 * 1024 * 1024
        };
        using var reader = XmlReader.Create(stream, settings);
        return XDocument.Load(reader, LoadOptions.None);
    }

    public static MergeResult Merge(XDocument? current, XDocument imported)
    {
        // Do not alter the caller's documents on failure or success.
        Validate(imported, allowExactDuplicates: true);
        if (current != null) Validate(current);
        var output = current != null ? new XDocument(current) : new XDocument(imported);
        if (current == null)
        {
            // Even an entirely new guide must not have conflicting or duplicate programmes.
            output.Root!.Elements("programme").Remove();
            output.Root.Elements("channel").Remove();
        }

        var root = output.Root!;
        var knownChannels = new HashSet<string>(root.Elements("channel")
            .Select(x => (string)x.Attribute("id")!), StringComparer.Ordinal);
        bool changed = current == null;
        foreach (var channel in imported.Root!.Elements("channel"))
        {
            var id = (string)channel.Attribute("id")!;
            if (knownChannels.Add(id)) { root.Add(new XElement(channel)); changed = true; }
            // Retain original channel names and metadata on an existing id.
        }

        var entries = root.Elements("programme")
            .Select(x => new Entry(x, GetSlot(x))).ToList();
        int added = 0, duplicates = 0, enriched = 0;
        var perChannel = entries.GroupBy(x => x.Slot.Channel)
            .ToDictionary(x => x.Key, x => x.OrderBy(y => y.Slot.Start).ToList(), StringComparer.Ordinal);
        foreach (var incoming in imported.Root.Elements("programme"))
        {
            var slot = GetSlot(incoming);
            if (!perChannel.TryGetValue(slot.Channel, out var schedule))
            {
                schedule = new List<Entry>();
                perChannel.Add(slot.Channel, schedule);
            }
            var index = schedule.BinarySearch(new Entry(incoming, slot), EntryStartComparer.Instance);
            if (index < 0) index = ~index;
            // Only adjacent programmes can overlap when the current schedule is valid.
            Entry? overlap = null;
            if (index > 0 && schedule[index - 1].Slot.Stop > slot.Start)
                overlap = schedule[index - 1];
            if (index < schedule.Count && schedule[index].Slot.Start < slot.Stop)
                overlap = schedule[index];
            if (overlap != null)
            {
                if (overlap.Slot.Start == slot.Start && overlap.Slot.Stop == slot.Stop &&
                    string.Equals(overlap.Slot.Title, slot.Title, StringComparison.OrdinalIgnoreCase))
                {
                    duplicates++;
                    if (EnrichMissing(overlap.Element, incoming)) { enriched++; changed = true; }
                    continue;
                }
                throw new FormatException("Conflicting overlapping XMLTV programmes on channel '" + slot.Channel +
                    "' at " + slot.Start.ToString("O", CultureInfo.InvariantCulture) + ".");
            }
            var copy = new XElement(incoming);
            root.Add(copy);
            var entry = new Entry(copy, slot);
            schedule.Insert(index, entry);
            entries.Add(entry);
            added++;
            changed = true;
        }

        // Canonical ordering lets the same input have a stable logical outcome.
        if (changed)
        {
            foreach (var programme in root.Elements("programme").ToList()) programme.Remove();
            foreach (var entry in entries.OrderBy(x => x.Slot.Start)
                .ThenBy(x => x.Slot.Channel, StringComparer.Ordinal)
                .ThenBy(x => x.Slot.Title, StringComparer.Ordinal))
                root.Add(entry.Element);
        }
        return new MergeResult(output, added, duplicates, enriched, changed);
    }

    /// <summary>
    /// Rejects changes to files outside an explicit test-host guarded call. All file paths
    /// here are supplied internally by the existing TvtvNativeEpg instance, never by the caller.
    /// A lock file serializes writers using this method and an optimistic check catches writes
    /// made by other, legacy writers while the merge is in progress.
    /// </summary>
    internal static async Task<MergeResult> MergeAndSaveAsync(XDocument imported, string target,
        int maxBytes, CancellationToken token = default)
    {
        if (Path.GetFileName(target) != "tvtv.xml")
            throw new FormatException("Manual XMLTV merge may only write tvtv.xml.");
        var directory = Path.GetDirectoryName(Path.GetFullPath(target))!;
        if (Path.GetFileName(directory) != "artwork-portal")
            throw new FormatException("Manual merge requires the artwork-portal test directory.");
        // Never follow a link from the target file to a different destination.
        if (File.Exists(target) && (File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
            throw new FormatException("Symbolic-link XMLTV targets are forbidden.");
        // A symlink in the target's immediate directory must not redirect the write.
        if (Directory.Exists(directory) && (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new FormatException("Symbolic-link XMLTV directory is forbidden.");
        Directory.CreateDirectory(directory);

        var lockPath = Path.Combine(directory, ".tvtv-manual-merge.lock");
        // The lock itself must not be an existing link either.
        if (File.Exists(lockPath) && (File.GetAttributes(lockPath) & FileAttributes.ReparsePoint) != 0)
            throw new FormatException("Symbolic-link lock is forbidden.");
        using var fileLock = new FileStream(lockPath, FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        byte[]? original = null;
        XDocument? current = null;
        if (File.Exists(target))
        {
            await using var input = new FileStream(target, FileMode.Open,
                FileAccess.Read, FileShare.Read);
            if (input.Length > maxBytes) throw new FormatException("Existing XMLTV exceeds size limit.");
            using var memory = new MemoryStream();
            await input.CopyToAsync(memory, token).ConfigureAwait(false);
            original = memory.ToArray();
            if (original.Length > maxBytes) throw new FormatException("Existing XMLTV exceeds size limit.");
            using var old = new MemoryStream(original, writable: false);
            current = ReadXmltv(old);
        }
        var merged = Merge(current, imported);
        if (!merged.Changed) return merged;

        var data = Encoding.UTF8.GetBytes(merged.Document.ToString(SaveOptions.DisableFormatting));
        if (data.Length > maxBytes) throw new FormatException("Merged XMLTV exceeds size limit.");
        string? backup = null;
        var temp = Path.Combine(directory, ".tvtv-merge-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            token.ThrowIfCancellationRequested();
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await output.WriteAsync(data, token).ConfigureAwait(false);
                output.Flush(flushToDisk: true);
            }
            if (original != null)
            {
                // Fail closed rather than discard a concurrent update made by another importer.
                if (!File.Exists(target) || !File.ReadAllBytes(target).AsSpan().SequenceEqual(original))
                    throw new ConcurrentMergeException("Existing XMLTV was changed during merge.");
                backup = Path.Combine(directory, "tvtv-before-manual-merge-" +
                    DateTimeOffset.UtcNow.ToString("yyyyMMddTHHmmssfffffffZ", CultureInfo.InvariantCulture) +
                    "-" + Guid.NewGuid().ToString("N") + ".xml");
            }
            token.ThrowIfCancellationRequested();
            if (original != null)
                File.Replace(temp, target, backup!); // atomically replace AND back up old guide
            else
                File.Move(temp, target); // never overwrite if created concurrently
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
        return merged with { BackupFile = backup };
    }

    private static bool EnrichMissing(XElement existing, XElement incoming)
    {
        bool changed = false;
        // Add metadata that does not already exist. Never replace descriptions, ratings,
        // categories, credits, or unknown extensions from the original guide.
        foreach (var element in incoming.Elements())
        {
            if (element.Name.LocalName == "title" || element.Name.LocalName == "sub-title")
            {
                if (element.Name.LocalName == "title") continue;
            }
            var candidates = existing.Elements(element.Name).ToList();
            if (element.Name.LocalName == "category")
            {
                if (!candidates.Any(x => XNode.DeepEquals(x, element)))
                {
                    existing.Add(new XElement(element));
                    changed = true;
                }
            }
            else if (candidates.Count == 0 || candidates.All(x => string.IsNullOrWhiteSpace(x.Value)))
            {
                foreach (var empty in candidates) empty.Remove();
                existing.Add(new XElement(element));
                changed = true;
            }
        }
        return changed;
    }

    private static void Validate(XDocument xml, bool allowExactDuplicates = false)
    {
        if (xml.DocumentType != null || xml.Root?.Name != "tv")
            throw new FormatException("Invalid XMLTV root or DTD.");
        var channels = new HashSet<string>(StringComparer.Ordinal);
        foreach (var channel in xml.Root.Elements("channel"))
        {
            var id = ((string?)channel.Attribute("id"))?.Trim();
            if (string.IsNullOrWhiteSpace(id) || !channels.Add(id))
                throw new FormatException("Invalid or duplicate XMLTV channel.");
        }
        var schedules = new Dictionary<string, List<Slot>>(StringComparer.Ordinal);
        if (xml.Root.Elements().Any(x => x.Name != "channel" && x.Name != "programme"))
            throw new FormatException("Unsupported XMLTV root element.");
        foreach (var programme in xml.Root.Elements("programme"))
        {
            var slot = GetSlot(programme);
            if (!channels.Contains(slot.Channel))
                throw new FormatException("XMLTV programme references an unknown channel.");
            if (!schedules.TryGetValue(slot.Channel, out var slots))
                schedules.Add(slot.Channel, slots = new List<Slot>());
            slots.Add(slot);
        }
        foreach (var schedule in schedules.Values)
        {
            schedule.Sort((a, b) => a.Start.CompareTo(b.Start));
            for (var i = 1; i < schedule.Count; i++)
                if (schedule[i].Start < schedule[i - 1].Stop &&
                    !(allowExactDuplicates && schedule[i].Start == schedule[i - 1].Start &&
                        schedule[i].Stop == schedule[i - 1].Stop &&
                        string.Equals(schedule[i].Title, schedule[i - 1].Title, StringComparison.OrdinalIgnoreCase)))
                    throw new FormatException("Source XMLTV contains overlapping programmes.");
        }
    }

    private static Slot GetSlot(XElement programme)
    {
        var channel = ((string?)programme.Attribute("channel"))?.Trim();
        var title = programme.Elements("title").FirstOrDefault()?.Value.Trim();
        if (string.IsNullOrWhiteSpace(channel) || string.IsNullOrWhiteSpace(title))
            throw new FormatException("Missing programme channel or title.");
        var start = ReadTime((string?)programme.Attribute("start"));
        var stop = ReadTime((string?)programme.Attribute("stop"));
        if (stop <= start) throw new FormatException("Invalid XMLTV programme time interval.");
        return new Slot(channel, start, stop, title);
    }

    private static DateTimeOffset ReadTime(string? value)
    {
        var m = Stamp.Match(value ?? "");
        if (!m.Success) throw new FormatException("XMLTV timestamps require YYYYMMDDhhmmss ±hhmm.");
        try
        {
            int Part(int index) => int.Parse(m.Groups[index].Value, CultureInfo.InvariantCulture);
            var offset = new TimeSpan(Part(8), Part(9), 0);
            if (Part(8) > 14 || Part(9) > 59 || (Part(8) == 14 && Part(9) != 0))
                throw new FormatException("Invalid XMLTV time zone offset.");
            if (m.Groups[7].Value == "-") offset = -offset;
            return new DateTimeOffset(Part(1), Part(2), Part(3), Part(4), Part(5), Part(6), offset)
                .ToUniversalTime();
        }
        catch (ArgumentOutOfRangeException ex) { throw new FormatException("Invalid XMLTV timestamp.", ex); }
    }
}
