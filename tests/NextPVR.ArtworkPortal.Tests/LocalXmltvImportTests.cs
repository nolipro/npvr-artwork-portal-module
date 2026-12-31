using System.Text;
using System.Text.Json;

namespace NextPVR.ArtworkPortal.Tests;

public static class LocalXmltvImportTests
{
    private const string Feed = """
        <?xml version="1.0" encoding="utf-8"?>
        <tv><channel id="test"><display-name>Test</display-name><icon src="https://images.example.invalid/icon.jpg"/></channel>
        <programme channel="test" start="20261231200000 -0500" stop="20261231210000 -0500">
        <title lang="fr">Titre</title><desc lang="fr">Métadonnées préservées</desc><episode-num system="xmltv_ns">1.2.</episode-num>
        </programme></tv>
        """;

    public static void Register(List<(string Name, Func<Task> Fn)> tests)
    {
        tests.Add(("epg.local-xmltv-allowlist-and-config", ConfigAndSecurity));
        tests.Add(("epg.local-xmltv-scheduled-import", ScheduledImport));
        tests.Add(("epg.local-xmltv-atomic-and-metadata", AtomicAndMetadata));
    }

    private static async Task ConfigAndSecurity()
    {
        var root = TestEnv.PathOf("allowed");
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "feed.xml");
        File.WriteAllText(path, Feed);
        var previous = Environment.GetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS");
        var previousHosts = Environment.GetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_HOSTS");
        try
        {
            Environment.SetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS", root);
            Environment.SetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_HOSTS", "epg.example.org");
            LocalXmltvSource.ValidateLocation("file", path);
            LocalXmltvSource.ValidateLocation("https", "https://epg.example.org/feed.xml");
            foreach (var url in new[] { "http://epg.example.org/feed.xml", "https://127.0.0.1/feed.xml",
                "https://epg.example.org:8443/feed.xml", "https://epg.example.org@evil.example.org/feed.xml",
                "https://evil.example.org/feed.xml", "https://epg.example.org/feed.xml#fragment" })
            {
                await Check.ThrowsHttpAsync(() => { LocalXmltvSource.ValidateLocation("https", url); return Task.CompletedTask; }, 400);
            }
            await Check.ThrowsHttpAsync(() => { LocalXmltvSource.ValidateLocation("file", Path.Combine(root, "..", "outside.xml")); return Task.CompletedTask; }, 400);
            var settings = new EpgSettings(TestEnv.PathOf("config"));
            settings.Save(new EpgOptions(true, "", "", "", "local", AutoUpdateTime: "11:30",
                AutoUpdateTimeZone: "America/Toronto", LocalImportMode: "file", LocalImportLocation: path));
            var loaded = new EpgSettings(TestEnv.PathOf("config"));
            Check.Equal(path, loaded.Get("local").LocalImportLocation, "source persisted");
            loaded.Save(loaded.Get("local") with { LocalImportLocation = "" });
            Check.Equal(path, new EpgSettings(TestEnv.PathOf("config")).Get("local").LocalImportLocation, "redacted edit preserves source");
            var bad = loaded.Get("local") with { LocalImportMode = "https", LocalImportLocation = "" };
            await Check.ThrowsHttpAsync(() => { loaded.Save(bad); return Task.CompletedTask; }, 400);
            Check.True(TvtvSchedule.NextOccurrence(new DateTimeOffset(2026, 12, 31, 15, 0, 0, TimeSpan.Zero),
                "11:30", "America/Toronto") != null, "next scheduled run available");
        }
        finally
        {
            Environment.SetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS", previous);
            Environment.SetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_HOSTS", previousHosts);
        }
    }

    private static async Task ScheduledImport()
    {
        var root = TestEnv.PathOf("feeds");
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "epg.xml");
        File.WriteAllText(path, Feed);
        var previous = Environment.GetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS");
        try
        {
            Environment.SetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS", root);
            var settings = new EpgSettings(TestEnv.PathOf("state"));
            var options = new EpgOptions(true, "", "", "", "local", AutoUpdateTime: "00:00",
                AutoUpdateTimeZone: "UTC", LocalImportMode: "file", LocalImportLocation: path);
            settings.Save(options);
            var service = new LocalXmltvSource(settings);
            service.RunScheduledIfDue(settings.Get("local"), DateTimeOffset.UtcNow);
            for (var i = 0; i < 100 &&
                (!File.Exists(settings.XmltvPath) || JsonSerializer.Serialize(service.Status(settings.Get("local"))).Contains("\"lastSuccessUtc\":null")); i++)
                await Task.Delay(30);
            Check.True(File.Exists(settings.XmltvPath), "scheduled import was written");
            Check.Equal(Feed, File.ReadAllText(settings.XmltvPath), "XMLTV bytes retained");
            service.RunScheduledIfDue(settings.Get("local"), DateTimeOffset.UtcNow);
            var serialized = JsonSerializer.Serialize(service.Status(settings.Get("local")));
            Check.False(serialized.Contains(root, StringComparison.Ordinal), "status does not reveal path");
            Check.False(serialized.Contains(path, StringComparison.Ordinal), "status does not reveal filename");
            Check.Contains("lastSuccessUtc", serialized, "success timestamp returned");
            Check.False(serialized.Contains("\"lastSuccessUtc\":null", StringComparison.Ordinal), "success timestamp set");
        }
        finally { Environment.SetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS", previous); }
    }

    private static async Task AtomicAndMetadata()
    {
        var root = TestEnv.PathOf("feeds"); Directory.CreateDirectory(root);
        var path = Path.Combine(root, "source.xml"); File.WriteAllText(path, Feed);
        var previous = Environment.GetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS");
        try
        {
            Environment.SetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS", root);
            var settings = new EpgSettings(TestEnv.PathOf("state"));
            settings.Save(new EpgOptions(true, "", "", "", "local", LocalImportMode: "file", LocalImportLocation: path));
            settings.WriteXmltv("<tv>PREVIOUS</tv>");
            File.WriteAllText(path, "<tv>broken");
            var service = new LocalXmltvSource(settings);
            Check.True(service.StartRefresh(settings.Get("local")), "starts on demand");
            for (var i = 0; i < 100 && JsonSerializer.Serialize(service.Status(settings.Get("local"))).Contains("\"running\":true"); i++)
                await Task.Delay(30);
            Check.Equal("<tv>PREVIOUS</tv>", File.ReadAllText(settings.XmltvPath), "failed import keeps old guide");
            File.WriteAllText(path, Feed);
            Check.True(service.StartRefresh(settings.Get("local")), "retry starts");
            for (var i = 0; i < 100 && File.ReadAllText(settings.XmltvPath) != Feed; i++)
                await Task.Delay(30);
            Check.Contains("<icon", File.ReadAllText(settings.XmltvPath), "artwork reference retained");
            Check.Contains("<episode-num", File.ReadAllText(settings.XmltvPath), "episode metadata retained");
            Check.Contains("<desc", File.ReadAllText(settings.XmltvPath), "description retained");
        }
        finally { Environment.SetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS", previous); }
    }
}
