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
        tests.Add(("epg.local-guide-file-names", GuideFileNames));
        tests.Add(("epg.local-source-remove-preserves-data", RemovePreservesData));
        tests.Add(("epg.local-source-rejects-stale-refresh", RejectStaleRefresh));
        tests.Add(("epg.local-source-remove-during-import", RemoveDuringImport));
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


    private static Task GuideFileNames()
    {
        Check.Equal("epg.xml", EpgSettings.NormalizeLocalGuideFileName(""), "default local guide name");
        Check.Equal("guide.xml", EpgSettings.NormalizeLocalGuideFileName("guide.xml"), "safe name kept");
        Check.Equal("mon guide été.xml", EpgSettings.NormalizeLocalGuideFileName("mon guide été.xml"), "accented name kept");
        Check.Equal("guide.xml", EpgSettings.NormalizeLocalGuideFileName("../../guide.xml"), "directories stripped");
        Check.Equal("epg.xml", EpgSettings.NormalizeLocalGuideFileName("evil.aspx"), "unsupported extension rejected");
        Check.Equal("epg.xml", EpgSettings.NormalizeLocalGuideFileName("a\r\nb.xml"), "control characters rejected");
        Check.Equal("local-tvtv.xml", EpgSettings.NormalizeLocalGuideFileName("TVTV.xml"), "TVTV output name reserved");
        Check.Equal("local-gracenote.xml", EpgSettings.NormalizeLocalGuideFileName("gracenote.xml"), "Gracenote output name reserved");
        Check.Equal("guide.xml", EpgSettings.ImportedLocalGuideFileName("C:\\fakepath\\guide.json"), "JSON upload gets XML extension");
        Check.Equal("guide.xmltv", EpgSettings.ImportedLocalGuideFileName("guide.xmltv"), "XMLTV extension kept");
        Check.Equal("feed.xml", EpgSettings.DeriveLocalGuideFileName("file", "/allowed/feed.xml"), "file basename derived");
        Check.Equal("feed.xml", EpgSettings.DeriveLocalGuideFileName("https",
            "https://epg.example.org/private/feed.xml?token=secret#fragment"), "HTTPS basename derived without query");

        var root = TestEnv.PathOf("guide-name-source");
        Directory.CreateDirectory(root);
        var sourceFile = Path.Combine(root, "source-feed.xml");
        File.WriteAllText(sourceFile, Feed);
        var previousAllowed = Environment.GetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS");
        Environment.SetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS", root);
        try
        {
            var settings = new EpgSettings(TestEnv.PathOf("guide-name-state"));
            settings.Save(new EpgOptions(true, "", "", "", "local",
                LocalImportMode: "file", LocalImportLocation: sourceFile));
            Check.Equal("source-feed.xml", new EpgSettings(TestEnv.PathOf("guide-name-state")).Get("local").LocalGuideFileName,
                "automatic source derives safe guide filename");
            Check.True(settings.XmltvPath.EndsWith(Path.Combine("artwork-portal", "source-feed.xml"), StringComparison.Ordinal),
                "generated path uses derived filename");

            settings.Save(settings.Get("local") with { LocalImportMode = "", LocalImportLocation = "" });
            settings.WriteLocalXmltvBytes(Encoding.UTF8.GetBytes(Feed), "mon guide.xml");
            var reloaded = new EpgSettings(TestEnv.PathOf("guide-name-state"));
            Check.Equal("mon guide.xml", reloaded.Get("local").LocalGuideFileName, "imported filename persisted");
            Check.True(reloaded.XmltvPath.EndsWith(Path.Combine("artwork-portal", "mon guide.xml"), StringComparison.Ordinal),
                "generated path uses imported filename");
            Check.Equal(Feed, File.ReadAllText(reloaded.XmltvPath), "imported content written to imported filename");

            reloaded.WriteLocalXmltvBytes(Encoding.UTF8.GetBytes(Feed), "../tvtv.xml");
            Check.Equal("local-tvtv.xml", reloaded.Get("local").LocalGuideFileName, "reserved colliding filename neutralized");
            Check.False(string.Equals(reloaded.XmltvPath, reloaded.TvtvXmltvPath, StringComparison.Ordinal),
                "local guide never overwrites TVTV output");
        }
        finally { Environment.SetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS", previousAllowed); }
        return Task.CompletedTask;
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

    private static Task RemovePreservesData()
    {
        var directory = TestEnv.PathOf("remove-local");
        var settings = new EpgSettings(directory);

        var sourceRoot = TestEnv.PathOf("remove-source");
        Directory.CreateDirectory(sourceRoot);
        var sourceFile = Path.Combine(sourceRoot, "feed.xml");
        File.WriteAllText(sourceFile, Feed);

        var previousAllowed = Environment.GetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS");
        Environment.SetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS", sourceRoot);

        try
        {
        settings.Save(new EpgOptions(
            true, "", "", "", "local",
            AutoUpdateTime: "02:30",
            AutoUpdateTimeZone: "America/Toronto",
            LocalImportMode: "file",
            LocalImportLocation: sourceFile));

        settings.WriteXmltv(Feed);

        var originalTvtv = settings.Get("tvtv");
        var originalGracenote = settings.Get("gracenote");

        settings.RemoveLocalSource();

        var reloaded = new EpgSettings(directory);
        var local = reloaded.Get("local");

        Check.False(local.Enabled, "local source disabled");
        Check.Equal("", local.LocalImportMode, "local import mode cleared");
        Check.Equal("", local.LocalImportLocation, "local import location cleared");
        Check.Equal("", local.AutoUpdateTime, "local schedule cleared");
        Check.Equal("", local.AutoUpdateTimeZone, "local timezone cleared");

        Check.True(File.Exists(sourceFile), "original XMLTV source preserved");
        Check.True(File.Exists(reloaded.XmltvPath), "generated XMLTV preserved");
        Check.Equal(Feed, File.ReadAllText(reloaded.XmltvPath), "XMLTV content preserved");

        Check.Equal(originalTvtv, reloaded.Get("tvtv"), "TVTV settings unchanged");
        Check.Equal(originalGracenote, reloaded.Get("gracenote"), "Gracenote settings unchanged");

        return Task.CompletedTask;
        }
        finally
        {
            Environment.SetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS", previousAllowed);
        }
    }


    private static Task RejectStaleRefresh()
    {
        var root = TestEnv.PathOf("stale-source");
        Directory.CreateDirectory(root);

        var sourceFile = Path.Combine(root, "feed.xml");
        File.WriteAllText(sourceFile, Feed);

        var previousAllowed = Environment.GetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS");

        try
        {
            Environment.SetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS", root);

            var settings = new EpgSettings(TestEnv.PathOf("stale-config"));
            settings.Save(new EpgOptions(
                true, "", "", "", "local",
                LocalImportMode: "file",
                LocalImportLocation: sourceFile));

            var service = new LocalXmltvSource(settings);
            var staleOptions = settings.Get("local");

            Check.True(service.TryRemoveSource(), "source removed");

            Check.False(
                service.StartRefresh(staleOptions),
                "stale configuration cannot restart import");

            Check.False(service.IsRunning, "import remains stopped");
            Check.False(settings.Get("local").Enabled, "local source remains disabled");
        }
        finally
        {
            Environment.SetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS", previousAllowed);
        }

        return Task.CompletedTask;
    }


    private static async Task RemoveDuringImport()
    {
        var root = TestEnv.PathOf("concurrent-source");
        Directory.CreateDirectory(root);

        var sourceFile = Path.Combine(root, "feed.xml");
        File.WriteAllText(sourceFile, Feed);

        var previousAllowed = Environment.GetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS");

        try
        {
            Environment.SetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS", root);

            var settings = new EpgSettings(TestEnv.PathOf("concurrent-config"));
            settings.Save(new EpgOptions(
                true, "", "", "", "local",
                LocalImportMode: "file",
                LocalImportLocation: sourceFile));

            var service = new LocalXmltvSource(settings);

            var entered = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            service.BeforeReadForTests = async _ =>
            {
                entered.TrySetResult(true);
                await release.Task.ConfigureAwait(false);
            };

            Check.True(service.StartRefresh(settings.Get("local")), "import started");

            try
            {
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

                Check.True(service.IsRunning, "import active");
                Check.False(service.TryRemoveSource(), "removal refused during import");
                Check.True(settings.Get("local").Enabled, "configuration preserved");
            }
            finally
            {
                release.TrySetResult(true);
            }

            for (var i = 0; i < 100 && service.IsRunning; i++)
                await Task.Delay(20);

            Check.False(service.IsRunning, "import completed");
            Check.True(service.TryRemoveSource(), "removal allowed after import");
            Check.False(settings.Get("local").Enabled, "source disabled");
        }
        finally
        {
            Environment.SetEnvironmentVariable("PORTAL_XMLTV_ALLOWED_DIRS", previousAllowed);
        }
    }

}
