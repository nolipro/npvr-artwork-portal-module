namespace NextPVR.ArtworkPortal.Tests;

public static class TestRunner
{
    public static async Task<int> RunAsync(IEnumerable<(string Name, Func<Task> Fn)> tests)
    {
        var passed = 0;
        var failed = 0;
        foreach (var (name, fn) in tests)
        {
            var root = Path.Combine(Path.GetTempPath(), "npvr-portal-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            TestEnv.Root = root;
            var started = Environment.TickCount64;
            try
            {
                await fn();
                passed++;
                Console.WriteLine($"PASS {name} ({Environment.TickCount64 - started} ms)");
            }
            catch (Exception e)
            {
                failed++;
                Console.WriteLine($"FAIL {name}: {e.Message}");
                if (e is not CheckFailed) Console.WriteLine(e.StackTrace);
            }
            finally
            {
                try { Directory.Delete(root, recursive: true); } catch { /* best effort */ }
            }
        }
        Console.WriteLine($"{passed} passed, {failed} failed, {passed + failed} total");
        return failed == 0 ? 0 : 1;
    }
}

public static class TestConfig
{
    public static PortalConfig Make(string root, Dictionary<string, string?>? overrides = null)
    {
        var env = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["NEXTPVR_DATADIR_USERDATA"] = Path.Combine(root, "config"),
            ["NPVR_CONTAINER_SHOWS"] = "/config/media/shows",
            ["MAX_UPLOAD_MB"] = "25",
            ["BACKUP_KEEP"] = "80",
        };
        if (overrides != null)
        {
            foreach (var kv in overrides) env[kv.Key] = kv.Value;
        }
        var config = PortalConfig.Resolve(key => env.TryGetValue(key, out var v) ? v : null, allowReflection: false);
        Directory.CreateDirectory(config.UserDataDir);
        Directory.CreateDirectory(config.ShowsDir);
        Directory.CreateDirectory(config.ThumbsDir);
        return config;
    }

    public static string WriteArt(PortalConfig config, string baseName, string kind, byte[] bytes)
    {
        var suffix = LibraryService.KindSuffix[kind];
        var file = baseName + suffix;
        File.WriteAllBytes(Path.Combine(config.ShowsDir, file), bytes);
        return file;
    }

    public static string WriteCatalog(PortalConfig config, string baseName, string xml)
    {
        var file = baseName + "-catalog.xml";
        File.WriteAllText(Path.Combine(config.ShowsDir, file), xml, PortalUtil.Utf8NoBom);
        return file;
    }

    public static string MinimalCatalog(PortalConfig config, string baseName, params string[] kinds)
    {
        var lines = new List<string> { "<Catalog>", "  <Version>1.2</Version>" };
        var order = new[] { "poster", "landscape", "fanart", "banner" };
        foreach (var kind in order.Where(kinds.Contains))
        {
            var file = baseName + LibraryService.KindSuffix[kind];
            var tag = LibraryService.KindElement[kind];
            var path = XmlCatalog.Escape(PortalUtil.PathStart(config.ContainerShows, file));
            lines.Add($"  <{tag}>{path}</{tag}>");
        }
        lines.Add("  <Description>Test show</Description>");
        lines.Add("  <Genre>Drama</Genre>");
        lines.Add("  <Year>2024</Year>");
        lines.Add("  <Episode>1</Episode>");
        lines.Add("  <Episode>2</Episode>");
        lines.Add("</Catalog>");
        return string.Join("\n", lines) + "\n";
    }
}
