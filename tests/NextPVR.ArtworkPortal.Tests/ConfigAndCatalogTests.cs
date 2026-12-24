namespace NextPVR.ArtworkPortal.Tests;

public static class ConfigAndCatalogTests
{
    public static void Register(List<(string Name, Func<Task> Fn)> tests)
    {
        tests.Add(("config.resolution", ConfigResolution));
        tests.Add(("config.overrides-and-fallbacks", ConfigOverrides));
        tests.Add(("config.read-only", ConfigReadOnly));
        tests.Add(("theme.preference", ThemePreferenceTests));
        tests.Add(("catalog.parse", CatalogParse));
        tests.Add(("catalog.set-remove-escape", CatalogMutations));
    }

    private static Task ConfigResolution()
    {
        var userData = Path.Combine(TestEnv.Root, "npvr-data");
        var env = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["NEXTPVR_DATADIR_USERDATA"] = userData + Path.DirectorySeparatorChar,
        };
        var c = PortalConfig.Resolve(k => env.TryGetValue(k, out var v) ? v : null, allowReflection: false);
        var expectedUserData = Path.TrimEndingDirectorySeparator(Path.GetFullPath(userData));
        Check.Equal(expectedUserData, c.UserDataDir, "UserDataDir");
        Check.Equal(Path.Combine(expectedUserData, "media", "shows"), c.ShowsDir, "ShowsDir");
        Check.Equal(Path.Combine(expectedUserData, "thumbs"), c.ThumbsDir, "ThumbsDir");
        Check.Equal(Path.Combine(expectedUserData, "artwork-portal-backups"), c.BackupDir, "BackupDir");
        Check.Equal(Path.Combine(expectedUserData, "artwork-portal-cache"), c.CacheDir, "CacheDir");
        Check.Equal(c.ShowsDir, c.ContainerShows, "ContainerShows default");
        Check.Equal("../index.html", c.NextPvrUrl, "NextPvrUrl default");
        Check.Equal(25L * 1024 * 1024, c.MaxUploadBytes, "MaxUploadBytes default");
        Check.Equal(80, c.BackupKeep, "BackupKeep default");
        Check.True(c.ThemeEnabled, "ThemeEnabled default");
        Check.Equal(2048, PortalConfig.TinyBytes, "TinyBytes");
        return Task.CompletedTask;
    }

    private static Task ConfigOverrides()
    {
        var root = TestEnv.Root;
        var env = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["NEXTPVR_DATADIR_USERDATA"] = Path.Combine(root, "data"),
            ["NPVR_CONTAINER_SHOWS"] = "/config/media/shows///",
            ["NPVR_PUBLIC_URL"] = "  https://example.test/npvr///  ",
            ["MAX_UPLOAD_MB"] = "10",
            ["BACKUP_KEEP"] = "2",
        };
        var c = PortalConfig.Resolve(k => env.TryGetValue(k, out var v) ? v : null, allowReflection: false);
        Check.Equal("/config/media/shows", c.ContainerShows, "ContainerShows override");
        Check.Equal("https://example.test/npvr", c.NextPvrUrl, "NextPvrUrl override");
        Check.Equal(10L * 1024 * 1024, c.MaxUploadBytes, "MaxUploadBytes override");
        Check.Equal(5, c.BackupKeep, "BackupKeep min clamp");

        env["MAX_UPLOAD_MB"] = "1.5";
        env["BACKUP_KEEP"] = "120";
        env["NPVR_CONTAINER_SHOWS"] = "";
        env["NPVR_PUBLIC_URL"] = "";
        var c2 = PortalConfig.Resolve(k => env.TryGetValue(k, out var v) ? v : null, allowReflection: false);
        Check.Equal((long)Math.Round(1.5 * 1024 * 1024), c2.MaxUploadBytes, "MaxUploadBytes fractional");
        Check.Equal(120, c2.BackupKeep, "BackupKeep custom");
        Check.Equal(c2.ShowsDir, c2.ContainerShows, "ContainerShows blank falls back to showsDir");
        Check.Equal("../index.html", c2.NextPvrUrl, "NextPvrUrl blank falls back");

        // Legacy NPVR_CONFIG fallback (when NEXTPVR_DATADIR_USERDATA is absent).
        var legacy = Path.Combine(root, "legacy-config");
        var env2 = new Dictionary<string, string?>(StringComparer.Ordinal) { ["NPVR_CONFIG"] = legacy };
        var c3 = PortalConfig.Resolve(k => env2.TryGetValue(k, out var v) ? v : null, allowReflection: false);
        Check.Equal(Path.TrimEndingDirectorySeparator(Path.GetFullPath(legacy)), c3.UserDataDir, "NPVR_CONFIG fallback");
        Check.Equal(Path.Combine(c3.UserDataDir, "media", "shows"), c3.ShowsDir, "NPVR_CONFIG showsDir");

        // Theme toggle: enabled by default, disabled by the documented env values.
        foreach (var enabledValue in new[] { "portal", "on", "artwork", "1", "" })
        {
            env2["NPVR_THEME"] = enabledValue;
            var ct = PortalConfig.Resolve(k => env2.TryGetValue(k, out var v) ? v : null, allowReflection: false);
            Check.True(ct.ThemeEnabled, $"NPVR_THEME={enabledValue} keeps theme enabled");
        }
        foreach (var disabledValue in new[] { "off", "OFF", " none ", "classic", "false", "False", "0" })
        {
            env2["NPVR_THEME"] = disabledValue;
            var ct = PortalConfig.Resolve(k => env2.TryGetValue(k, out var v) ? v : null, allowReflection: false);
            Check.False(ct.ThemeEnabled, $"NPVR_THEME={disabledValue} disables theme");
        }
        return Task.CompletedTask;
    }

    private static Task ConfigReadOnly()
    {
        var env = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["NEXTPVR_DATADIR_USERDATA"] = Path.Combine(TestEnv.Root, "ro-data"),
        };
        var def = PortalConfig.Resolve(k => env.TryGetValue(k, out var v) ? v : null, allowReflection: false);
        Check.False(def.ReadOnly, "read-only disabled by default");

        foreach (var truthy in new[] { "1", "true", "TRUE", "True", "yes", "YES", "on", "ON", " 1 ", " true " })
        {
            env["PORTAL_READ_ONLY"] = truthy;
            var c = PortalConfig.Resolve(k => env.TryGetValue(k, out var v) ? v : null, allowReflection: false);
            Check.True(c.ReadOnly, $"PORTAL_READ_ONLY={truthy} enables read-only");
        }
        foreach (var falsy in new[] { "0", "false", "FALSE", "no", "off", "2", "enabled", "", "   " })
        {
            env["PORTAL_READ_ONLY"] = falsy;
            var c = PortalConfig.Resolve(k => env.TryGetValue(k, out var v) ? v : null, allowReflection: false);
            Check.False(c.ReadOnly, $"PORTAL_READ_ONLY={falsy} does not enable read-only");
        }
        env.Remove("PORTAL_READ_ONLY");
        Check.False(PortalConfig.Resolve(k => env.TryGetValue(k, out var v) ? v : null, allowReflection: false).ReadOnly, "unset keeps writes enabled");
        return Task.CompletedTask;
    }

    private static Task ThemePreferenceTests()
    {
        var root = TestEnv.PathOf("theme-pref");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        var config = TestConfig.Make(root);
        var pref = new ThemePreference(config.UserDataDir);
        Check.Equal(PortalTheme.Artwork, pref.Current, "theme choice defaults to artwork");

        pref.Set(PortalTheme.Original);
        Check.Equal(PortalTheme.Original, pref.Current, "theme choice updated");
        Check.Equal(PortalTheme.Original, new ThemePreference(config.UserDataDir).Current, "theme choice persisted across reloads");
        Check.True(File.Exists(Path.Combine(config.UserDataDir, ThemePreference.FileName)), "theme choice stored in user data");
        Check.False(File.Exists(Path.Combine(config.UserDataDir, ThemePreference.FileName + ".tmp")), "no temp file left behind");

        var runtime = new PortalRuntime(config);
        Check.True(runtime.Config.ThemeEnabled, "env still allows the theme");
        Check.False(runtime.ThemeEnvForced, "not env forced");
        Check.False(runtime.IsThemeEnabled, "saved original choice disables theme injection");

        runtime.ThemePreference.Set(PortalTheme.Artwork);
        Check.Equal(PortalTheme.Artwork, new ThemePreference(config.UserDataDir).Current, "choice can be switched back");
        Check.True(runtime.IsThemeEnabled, "artwork choice enables theme injection");

        // Unknown file content falls back to the Artwork default.
        File.WriteAllText(Path.Combine(config.UserDataDir, ThemePreference.FileName), "garbage");
        Check.Equal(PortalTheme.Artwork, new ThemePreference(config.UserDataDir).Current, "unknown stored value falls back to artwork");
        Check.Equal(null, PortalTheme.Normalize("bogus"), "unknown theme rejected");

        // NPVR_THEME=off forces the original theme even when the saved choice is Artwork.
        var forcedRoot = TestEnv.PathOf("theme-pref-env");
        if (Directory.Exists(forcedRoot)) Directory.Delete(forcedRoot, true);
        var forcedConfig = TestConfig.Make(forcedRoot, new Dictionary<string, string?> { ["NPVR_THEME"] = "off" });
        var forcedRuntime = new PortalRuntime(forcedConfig);
        Check.True(forcedRuntime.ThemeEnvForced, "NPVR_THEME=off reports env forced");
        Check.False(forcedRuntime.IsThemeEnabled, "NPVR_THEME=off disables theme regardless of saved choice");
        return Task.CompletedTask;
    }

    private const string SampleCatalog = """
<Catalog>
  <Version>1.2</Version>
  <Poster>/config/media/shows/My Show_12345.jpg</Poster>
  <Landscape>/config/media/shows/My Show_12345.landscape.jpg</Landscape>
  <FanArt>/config/media/shows/My Show_12345.fanart.jpg</FanArt>
  <Banner>/config/media/shows/My Show_12345.banner.jpg</Banner>
  <Description>Tom &amp; Jerry &lt;3 &#233;t&#xE9;</Description>
  <Genre>Animation</Genre>
  <Type>Series</Type>
  <Year>1999</Year>
  <Episode>
    <Title>One</Title>
  </Episode>
  <Episode>
    <Title>Two</Title>
  </Episode>
</Catalog>
""";

    private static Task CatalogParse()
    {
        using var _ = PortalI18n.UseLanguage("en");
        var parsed = XmlCatalog.ParseCatalog("\uFEFF  " + SampleCatalog + "\n");
        Check.True(parsed.Valid, "valid catalog should parse: " + parsed.Error);
        Check.True(parsed.Info != null, "info");
        var info = parsed.Info!;
        Check.Equal("1.2", info.Version);
        Check.Equal("/config/media/shows/My Show_12345.jpg", info.Poster);
        Check.Equal("/config/media/shows/My Show_12345.landscape.jpg", info.Landscape);
        Check.Equal("/config/media/shows/My Show_12345.fanart.jpg", info.Fanart);
        Check.Equal("/config/media/shows/My Show_12345.banner.jpg", info.Banner);
        Check.Equal("Tom & Jerry <3 été", info.Description);
        Check.Equal("Animation", info.Genre);
        Check.Equal("Series", info.Type);
        Check.Equal("1999", info.Year);
        Check.Equal(2, info.EpisodeCount);

        var empty = XmlCatalog.ParseCatalog("   \n");
        Check.False(empty.Valid, "empty invalid");
        Check.Equal(PortalI18n.T("util.catalogEmpty"), empty.Error);

        var bad = XmlCatalog.ParseCatalog("<Catalog><Version>1.2</Version>");
        Check.False(bad.Valid, "truncated invalid");
        Check.Equal(PortalI18n.T("util.catalogBadTags"), bad.Error);

        var noVersion = XmlCatalog.ParseCatalog("<Catalog>\n  <Poster>/x.jpg</Poster>\n</Catalog>");
        Check.False(noVersion.Valid, "no version invalid");
        Check.Equal(PortalI18n.T("util.catalogNoVersion"), noVersion.Error);

        Check.Equal("é", XmlCatalog.Decode("&#233;"));
        Check.Equal("é", XmlCatalog.Decode("&#xE9;"));
        Check.Equal("&<>\"'", XmlCatalog.Decode("&amp;&lt;&gt;&quot;&apos;"));
        Check.Equal("&bogus;", XmlCatalog.Decode("&bogus;"));
        Check.Equal("a & b < c > d", XmlCatalog.Decode(XmlCatalog.Escape("a & b < c > d")));
        Check.Equal("clean", XmlCatalog.Escape("clean\u0000\u0007"));
        return Task.CompletedTask;
    }

    private static Task CatalogMutations()
    {
        var xml = SampleCatalog;

        // Replace an existing element.
        var replaced = XmlCatalog.SetElement(xml, "Poster", "/config/media/shows/new & <poster>.jpg");
        Check.True(replaced != xml, "SetElement should change xml");
        Check.Equal("/config/media/shows/new & <poster>.jpg", XmlCatalog.Decode(XmlCatalog.ExtractElement(replaced, "Poster")!));
        Check.Contains("<Poster>/config/media/shows/new &amp; &lt;poster&gt;.jpg</Poster>", replaced);
        Check.Contains("<Landscape>/config/media/shows/My Show_12345.landscape.jpg</Landscape>", replaced);

        // Remove an element and its line.
        var removed = XmlCatalog.RemoveElement(xml, "Banner");
        Check.False(removed.Contains("<Banner>", StringComparison.Ordinal), "Banner removed");
        Check.False(removed.Contains("Banner", StringComparison.Ordinal), "Banner line removed");
        Check.True(removed.Contains("<FanArt>", StringComparison.Ordinal), "other elements remain");
        Check.Equal(removed, XmlCatalog.RemoveElement(removed, "Banner"), "removing absent element is a no-op");
        Check.True(XmlCatalog.ParseCatalog(removed).Valid, "removed catalog still parses");

        // Self-closing element is replaced in place.
        var selfClosing = "<Catalog>\n  <Version>1.2</Version>\n  <Banner />\n</Catalog>\n";
        var sc = XmlCatalog.SetElement(selfClosing, "Banner", "/config/media/shows/x.banner.jpg");
        Check.Contains("<Banner>/config/media/shows/x.banner.jpg</Banner>", sc);
        Check.False(sc.Contains("/>", StringComparison.Ordinal), "self-closing tag replaced");
        Check.True(XmlCatalog.ParseCatalog(sc).Valid, "self-closing replacement parses");

        // Missing element inserted after Version.
        var minimal = "<Catalog>\n  <Version>1.2</Version>\n</Catalog>\n";
        var inserted = XmlCatalog.SetElement(minimal, "FanArt", "/config/media/shows/x.fanart.jpg");
        Check.Contains("  <Version>1.2</Version>\n  <FanArt>/config/media/shows/x.fanart.jpg</FanArt>\n</Catalog>", inserted);
        var parsed = XmlCatalog.ParseCatalog(inserted);
        Check.True(parsed.Valid, "inserted catalog parses");
        Check.Equal("/config/media/shows/x.fanart.jpg", parsed.Info!.Fanart);

        // Insert after opening tag when there is no Version (SetElement fallback).
        var noVersion = "<Catalog>\n  <Poster>/x.jpg</Poster>\n</Catalog>";
        var inserted2 = XmlCatalog.SetElement(noVersion, "FanArt", "/x.fanart.jpg");
        Check.Contains("<Catalog>\n  <FanArt>/x.fanart.jpg</FanArt>\n  <Poster>", inserted2);
        return Task.CompletedTask;
    }
}
