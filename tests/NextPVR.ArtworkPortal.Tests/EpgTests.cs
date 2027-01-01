using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace NextPVR.ArtworkPortal.Tests;

public static class EpgTests
{
    private const string Fixture = """
        {
          "channels": [
            { "id": "fictive.1", "name": "Chaîne exemple & locale" },
            { "id": "fictive.2", "name": "Chaîne de test" }
          ],
          "programmes": [
            { "channel": "fictive.1", "start": "2026-12-25T19:30:00-05:00", "stop": "2026-12-25T20:00:00-05:00", "title": "Nouvelles & météo", "description": "Fiction <uniquement>", "category": "Actualités", "language": "fr" },
            { "channel": "fictive.2", "start": "2026-12-26T00:00:00Z", "stop": "2026-12-26T01:00:00Z", "title": "Film fictif", "language": "en" }
          ]
        }
        """;

    public static void Register(List<(string Name, Func<Task> Fn)> tests)
    {
        tests.Add(("epg.postal-validation", PostalValidation));
        tests.Add(("epg.off-by-default-and-persist", SettingsPersistence));
        tests.Add(("epg.xmltv-fictitious-conversion", Conversion));
        tests.Add(("epg.xmltv-reject-invalid-input", ConversionRejects));
        tests.Add(("epg.api-auth-csrf-readonly-import", ApiSafety));
        tests.Add(("epg.api-local-import-filename-channels", LocalImportFileNameAndChannels));
        tests.Add(("epg.tvtv-config-validation", TvtvConfigValidation));
        tests.Add(("epg.tvtv-providers-parse", TvtvProvidersParse));
        tests.Add(("epg.tvtv-grid-xmltv", TvtvGridXmltvConversion));
        tests.Add(("epg.tvtv-metadata-enrichment", TvtvMetadataEnrichment));
        tests.Add(("epg.tvtv-live-airing-flags", TvtvLiveAiringFlags));
        tests.Add(("epg.auto-update-schedule", AutoUpdateSchedule));
        tests.Add(("epg.api-auto-update-config", ApiAutoUpdateConfig));
        tests.Add(("epg.gracenote-manual-refresh-safety", GracenoteManualRefreshSafety));
        tests.Add(("epg.gracenote-save-no-refresh", GracenoteSaveNoRefresh));
        tests.Add(("epg.tvtv-save-no-refresh", TvtvSaveNoRefresh));
        tests.Add(("epg.gracenote-disabled-download", GracenoteDisabledDownload));
        tests.Add(("epg.gracenote-channel-catalog", GracenoteChannelCatalogPicker));
        tests.Add(("epg.gracenote-duration-split", GracenoteDurationSplit));
        tests.Add(("epg.channel-logos", ChannelLogos));
        tests.Add(("epg.progress-language", ProgressLanguage));
    }

    private static Task GracenoteDurationSplit()
    {
        var legacy = EpgSettings.Validate(new EpgOptions(true, "J0J 1R0", "", "", "gracenote", Days: 14));
        Check.Equal(7, legacy.DetailDays, "legacy guide defaults to 7 days of details");
        var clamped = EpgSettings.Validate(new EpgOptions(true, "J0J 1R0", "", "", "gracenote", Days: 10, DetailDays: 14));
        Check.Equal(10, clamped.DetailDays, "details cannot exceed total duration");
        var max = EpgSettings.Validate(new EpgOptions(true, "J0J 1R0", "", "", "gracenote", Days: 14, DetailDays: 14));
        Check.Equal(14, max.DetailDays, "14 days of details allowed");
        var shortGuide = EpgSettings.Validate(new EpgOptions(true, "J0J 1R0", "", "", "gracenote", Days: 7, DetailDays: 14));
        Check.Equal(7, shortGuide.DetailDays, "7-day guide clamps details to 7 days");
        Check.Equal(7, EpgSettings.ResolveDetailDays(0, 0), "default total/detail fallback");
        Check.Equal(14, EpgSettings.ResolveDetailDays(15, 14), "guide capped to 15 days with 14 detail days");
        return Task.CompletedTask;
    }

    private static Task PostalValidation()
    {
        Check.Equal("J2G 1A1", EpgSettings.NormalizePostal(" j2g1a1 "), "Granby postal");
        Check.Equal("H2X 1Y4", EpgSettings.NormalizePostal("h2x 1y4"), "Montreal postal");
        foreach (var bad in new[] { "12345", "D2G 1A1", "J2I 1A1", "J2G 1O1", "J2W 1A1", "J2G 1A!", "J2G 1A1 extra", "Z2G 1A1" })
            Check.Equal(null, EpgSettings.NormalizePostal(bad), "invalid postal " + bad);
        var good = EpgSettings.Validate(new EpgOptions(true, "j2g1a1", "cable", "Fournisseur fictif", "local"));
        Check.Equal("J2G 1A1", good.PostalCode, "normalized postal");
        foreach (var mode in new[] { "cable", "satellite", "antenna", "iptv" })
        {
            var lineup = mode == "antenna" ? "" : "CAN-0001234-DEFAULT";
            var headend = mode == "antenna" ? "" : "0001234";
            var device = mode == "antenna" ? "" : "X";
            var type = mode == "antenna" ? "" : mode == "satellite" ? "SATELLITE" : "CABLE";
            Check.Equal(mode, EpgSettings.Validate(new EpgOptions(true, "J2G 1A1", mode,
                mode == "antenna" ? "" : "Test provider", "tvtv", lineup, headend, device, type)).Reception, "reception " + mode);
        }
        foreach (var proposed in new[] {
            new EpgOptions(true, "", "antenna", ""), new EpgOptions(true, "J2G 1A1", "", ""),
            new EpgOptions(true, "J2G 1A1", "cable", ""), new EpgOptions(true, "J2G 1A1", "fm", "Test"),
            new EpgOptions(true, "J2G 1A1", "iptv", new string('x', 101)),
        })
        {
            try { EpgSettings.Validate(proposed); throw new CheckFailed("Expected config error"); }
            catch (HttpError e) { Check.Equal(400, e.Status, "invalid configuration rejected"); }
        }
        return Task.CompletedTask;
    }

    private static Task SettingsPersistence()
    {
        var root = TestEnv.PathOf("epg-settings");
        var settings = new EpgSettings(root);
        Check.False(settings.Current.Enabled, "default OFF");
        Check.False(File.Exists(settings.XmltvPath), "no guide generated by default");
        try { settings.WriteXmltv("<tv/>"); throw new CheckFailed("disabled write should fail"); }
        catch (HttpError e) { Check.Equal(409, e.Status, "disabled blocks import"); }
        settings.Save(new EpgOptions(true, "j2g1a1", "antenna", "", "local"));
        Check.Equal("J2G 1A1", new EpgSettings(root).Current.PostalCode, "persisted normalized code");
        settings.WriteXmltv(XmltvConverter.Convert(Encoding.UTF8.GetBytes(Fixture)));
        Check.True(File.Exists(settings.XmltvPath), "guide is persisted under module directory");
        settings.Save(new EpgOptions(false, "", "", "", "local"));
        Check.False(new EpgSettings(root).Current.Enabled, "disabled persists");
        Check.True(File.Exists(settings.XmltvPath), "disable does not delete user's fixture");
        Check.False(new EpgSettings(root).Get("tvtv").Enabled, "disabling local leaves TVTV disabled");
        // Per-source settings are isolated and fail closed if corrupted.
        settings.Save(new EpgOptions(false, "", "", "", "local"));
        File.WriteAllText(Path.Combine(root, "artwork-portal", "epg-local-settings.json"), "{invalid");
        Check.False(new EpgSettings(root).Get("local").Enabled, "corrupt per-source config fail-closed");
        // Legacy single-file config is still imported when no per-source file exists.
        var legacyRoot = TestEnv.PathOf("epg-legacy-import");
        Directory.CreateDirectory(Path.Combine(legacyRoot, "artwork-portal"));
        File.WriteAllText(Path.Combine(legacyRoot, "artwork-portal", "epg-settings.json"),
            "{\"Enabled\":true,\"PostalCode\":\"J2G 1A1\",\"Reception\":\"antenna\",\"Provider\":\"\",\"Source\":\"local\"}");
        Check.True(new EpgSettings(legacyRoot).Get("local").Enabled, "legacy config imported");
        return Task.CompletedTask;
    }

    private static Task Conversion()
    {
        var result = XmltvConverter.Convert(Encoding.UTF8.GetBytes(Fixture));
        var xml = XDocument.Parse(result);
        var channels = xml.Root!.Elements("channel").ToArray();
        var programmes = xml.Root.Elements("programme").ToArray();
        Check.Equal("tv", xml.Root.Name.LocalName, "XMLTV root");
        Check.Equal(2, channels.Length, "channel count");
        Check.Equal("Chaîne exemple & locale", channels[0].Element("display-name")!.Value, "safe name encoding");
        Check.Equal(2, programmes.Length, "programme count");
        Check.Equal("20261225193000 -0500", programmes[0].Attribute("start")!.Value, "offset preserved");
        Check.Equal("20261226010000 +0000", programmes[1].Attribute("stop")!.Value, "UTC preserved");
        Check.Equal("Nouvelles & météo", programmes[0].Element("title")!.Value, "escaped title");
        Check.Equal("Fiction <uniquement>", programmes[0].Element("desc")!.Value, "escaped description");
        Check.Equal("fr", programmes[0].Element("title")!.Attribute("lang")!.Value, "programme language");
        return Task.CompletedTask;
    }

    private static Task ConversionRejects()
    {
        var cases = new[]
        {
            "{}", "not json", "{\"channels\": [], \"programmes\": []}",
            "{\"channels\":[{\"id\":\"a\",\"name\":\"One\"},{\"id\":\"a\",\"name\":\"Two\"}],\"programmes\":[]}",
            "{\"channels\":[{\"id\":\"x\",\"name\":\"X\"}],\"programmes\":[{\"channel\":\"no\",\"start\":\"2026-12-25T10:00:00Z\",\"stop\":\"2026-12-25T11:00:00Z\",\"title\":\"X\"}]}",
            "{\"channels\":[{\"id\":\"x\",\"name\":\"X\"}],\"programmes\":[{\"channel\":\"x\",\"start\":\"2026-12-25T10:00:00\",\"stop\":\"2026-12-25T11:00:00Z\",\"title\":\"X\"}]}",
            "{\"channels\":[{\"id\":\"x\",\"name\":\"X\"}],\"programmes\":[{\"channel\":\"x\",\"start\":\"2026-12-25T11:00:00Z\",\"stop\":\"2026-12-25T10:00:00Z\",\"title\":\"X\"}]}",
        };
        foreach (var invalid in cases)
        {
            try { XmltvConverter.Convert(Encoding.UTF8.GetBytes(invalid)); throw new CheckFailed("Invalid fixture accepted: " + invalid); }
            catch (HttpError e) { Check.True(e.Status >= 400, "invalid fixture rejected"); }
        }
        try { XmltvConverter.Convert(new byte[XmltvConverter.MaxInputBytes + 1]); throw new CheckFailed("size limit missing"); }
        catch (HttpError e) { Check.Equal(413, e.Status, "oversized rejected"); }
        return Task.CompletedTask;
    }

    private sealed class FakeSession : ISession
    {
        private readonly Dictionary<string, byte[]> _store = new();
        public bool IsAvailable => true;
        public string Id => "epg-fixture";
        public IEnumerable<string> Keys => _store.Keys;
        public void Set(string key, byte[] value) => _store[key] = value;
        public void Clear() => _store.Clear();
        public void Remove(string key) => _store.Remove(key);
        public bool TryGetValue(string key, out byte[] value) => _store.TryGetValue(key, out value!);
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
    private sealed class FakeSessionFeature(ISession session) : ISessionFeature { public ISession Session { get; set; } = session; }

    private static async Task<(int status, string body)> Send(PortalRuntime runtime, string route, string method = "GET", string? json = null,
        bool authenticated = true, bool csrf = true)
    {
        var ctx = new DefaultHttpContext();
        var queryIndex = route.IndexOf('?');
        if (queryIndex >= 0)
        {
            ctx.Request.QueryString = new QueryString(route[queryIndex..]);
            route = route[..queryIndex];
        }
        ctx.Request.Path = "/artwork-portal/api/" + route;
        ctx.Request.Method = method;
        ctx.Request.Host = new HostString("test.local");
        ctx.Response.Body = new MemoryStream();
        var session = new FakeSession();
        if (authenticated) session.Set("session_authkey", Encoding.UTF8.GetBytes("ok"));
        ctx.Features.Set<ISessionFeature>(new FakeSessionFeature(session));
        if (csrf) ctx.Request.Headers["X-Portal-Action"] = "1";
        if (json != null)
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            ctx.Request.Body = new MemoryStream(bytes);
            ctx.Request.ContentLength = bytes.Length;
        }
        await PortalMiddleware.HandleAsync(ctx, runtime);
        return (ctx.Response.StatusCode, Encoding.UTF8.GetString(((MemoryStream)ctx.Response.Body).ToArray()));
    }


    private static async Task LocalImportFileNameAndChannels()
    {
        var runtime = new PortalRuntime(TestConfig.Make(TestEnv.PathOf("epg-local-filename")));
        var enabled = await Send(runtime, "epg/config", "POST",
            "{\"enabled\":true,\"source\":\"local\",\"postalCode\":\"\",\"reception\":\"\",\"channelMode\":\"all\",\"selectedChannels\":[]}");
        Check.Equal(200, enabled.status, "local source enabled");
        var imported = await Send(runtime, "epg/import?source=local&filename=" + Uri.EscapeDataString("Mon guide été.json"), "POST", Fixture);
        Check.Equal(200, imported.status, "named local import accepted");
        var importedJson = TestJson.Parse(imported.body);
        Check.Equal("Mon guide été.xml", importedJson.GetProperty("guideFile").GetString(), "import response returns imported filename");
        var status = TestJson.Parse((await Send(runtime, "epg/config?source=local")).body);
        Check.Equal("Mon guide été.xml", status.GetProperty("guideFile").GetString(), "status exposes imported filename");
        Check.True(status.GetProperty("localXmltvPath").GetString()!.EndsWith(Path.Combine("artwork-portal", "Mon guide été.xml"), StringComparison.Ordinal),
            "status exposes safe generated guide path");
        Check.False(status.TryGetProperty("localImportLocation", out _), "status does not expose stored location field");
        Check.True(File.Exists(runtime.Epg.XmltvPath), "guide written under imported filename");
        Check.False(File.Exists(Path.Combine(Path.GetDirectoryName(runtime.Epg.XmltvPath)!, "epg.xml")),
            "imported guide is not forced to epg.xml");

        var channels = TestJson.Parse((await Send(runtime, "epg/channels?source=local")).body);
        Check.True(channels.GetProperty("available").GetBoolean(), "local guide channels available");
        Check.Equal(2, channels.GetProperty("channels").GetArrayLength(), "local guide channels listed");
        Check.Equal("Chaîne exemple & locale", channels.GetProperty("channels")[0].GetProperty("name").GetString(), "local channel name");

        var headerCtx = new DefaultHttpContext();
        headerCtx.Request.Method = "HEAD";
        headerCtx.Request.QueryString = new QueryString("?source=local");
        headerCtx.Response.Body = new MemoryStream();
        await EpgApi.DownloadAsync(headerCtx, runtime.Epg);
        Check.Equal("200", headerCtx.Response.StatusCode.ToString(), "local download available");
        Check.Equal("attachment; filename=\"Mon guide été.xml\"", headerCtx.Response.Headers.ContentDisposition.ToString(),
            "download keeps imported filename");

        // A reserved name from another provider is neutralized instead of overwriting tvtv.xml.
        var reserved = await Send(runtime, "epg/import?source=local&filename=tvtv.xml", "POST", Fixture);
        Check.Equal(200, reserved.status, "reserved-name import accepted");
        Check.Equal("local-tvtv.xml", TestJson.Parse(reserved.body).GetProperty("guideFile").GetString(), "reserved filename sanitized");
        Check.False(File.Exists(runtime.Epg.TvtvXmltvPath), "TVTV guide file is untouched");
    }

    private static Task TvtvConfigValidation()
    {
        var ota = EpgSettings.Validate(new EpgOptions(true, "j0j1r0", "antenna", ""));
        Check.Equal("tvtv", ota.Source, "default source is TVTV");
        Check.Equal("J0J 1R0", ota.PostalCode, "postal normalized");
        Check.Equal("CAN-OTAJ0J1R0-DEFAULT", ota.LineupId, "OTA lineup derived");
        Check.Equal("lineupId", ota.HeadendId, "OTA headend");
        Check.Equal("-", ota.Device, "OTA device");
        Check.Equal("OTA", ota.LineupType, "OTA type");
        var cable = EpgSettings.Validate(new EpgOptions(true, "J0J1R0", "cable", "Vidéotron", "tvtv",
            "CAN-0004268-DEFAULT", "0004268", "X", "CABLE", "Vidéotron Ltée - Digital", 14));
        Check.Equal("CAN-0004268-DEFAULT", cable.LineupId, "cable lineup kept");
        Check.Equal(14, cable.Days, "14 days default");
        foreach (var bad in new[] {
            new EpgOptions(true, "J0J1R0", "cable", "", "tvtv", "", "", "", "CABLE"),
            new EpgOptions(true, "J0J1R0", "cable", "", "tvtv", "CAN-0004268-DEFAULT", "", "X", "CABLE"),
            new EpgOptions(true, "J0J1R0", "antenna", "", "tvtv", "bad id", "", "", "OTA"),
            new EpgOptions(true, "J0J1R0", "antenna", "", "tvtv", "", "", "", "OTA", "", 99),
            new EpgOptions(true, "J0J1R0", "antenna", "", "movie"),
        })
        {
            try { EpgSettings.Validate(bad); throw new CheckFailed("Expected TVTV config error"); }
            catch (HttpError e) { Check.Equal(400, e.Status, "invalid TVTV config rejected"); }
        }
        var local = EpgSettings.Validate(new EpgOptions(true, "", "", "", "local"));
        Check.Equal("local", local.Source, "local source needs no postal");
        return Task.CompletedTask;
    }

    private static Task TvtvProvidersParse()
    {
        const string payload = """
            {
              "StdUTCOffset": "-300",
              "Providers": [
                { "type": "CABLE", "device": "X", "lineupId": "CAN-0004268-DEFAULT", "name": "Vidéotron Ltée - Digital", "location": "Montréal Metro", "headendId": "0004268" },
                { "type": "CABLE", "device": "-", "lineupId": "CAN-0004268-DEFAULT", "name": "Vidéotron Ltée - Cable", "location": "Montréal Metro", "headendId": "0004268" },
                { "type": "OTA", "device": "", "lineupId": "CAN-lineupId-DEFAULT", "name": "Local Over the Air Broadcast", "headendId": "lineupId" },
                { "type": "SATELLITE", "device": "X", "lineupId": "CAN-0005993-DEFAULT", "name": "Bell TV - Satellite", "headendId": "0005993" }
              ]
            }
            """;
        var cable = TvtvNativeEpg.ParseProviders(payload, "J0J 1R0", "cable");
        Check.Equal(2, cable.Providers.Count, "cable providers deduplicated by device");
        Check.Equal("0004268", cable.Providers[0].HeadendId, "headend id");
        Check.Equal("X", cable.Providers[0].Device, "digital device");
        Check.True(cable.Providers[0].Recommended, "first provider recommended");
        var satellite = TvtvNativeEpg.ParseProviders(payload, "J0J 1R0", "satellite");
        Check.Equal(1, satellite.Providers.Count, "satellite provider");
        Check.Equal("CAN-0005993-DEFAULT", satellite.Providers[0].LineupId, "satellite lineup");
        return Task.CompletedTask;
    }

    private static Task TvtvGridXmltvConversion()
    {
        const string grid = """
            {
              "channels": [
                {
                  "channelNo": "17.1", "callSign": "CIVMDT", "channelId": "63040",
                  "thumbnail": "//zpmc.tmsimg.com/h3/NowShowing/63040/s17382_ll_h15_aa.png?w=55",
                  "events": [
                    { "startTime": "2026-12-25T19:00:00Z", "endTime": "2026-12-25T20:00:00Z",
                      "thumbnail": "p12345_b_v1_aa",
                      "program": { "title": "Émission locale", "shortDesc": "Description & test", "rating": "G", "episodeTitle": "Spécial" } },
                    { "startTime": "2026-12-25T20:00:00Z", "endTime": "2026-12-25T21:00:00Z",
                      "program": { "title": "Film", "season": "3", "episode": "6" } }
                  ]
                },
                {
                  "channelNo": "24.1", "callSign": "CIVSDT", "channelId": "73120",
                  "events": [
                    { "startTime": "2026-12-25T19:00:00Z", "endTime": "2026-12-25T20:30:00Z",
                      "program": { "title": "Les Schtroumpfs", "shortDesc": "Aventure" } }
                  ]
                }
              ]
            }
            """;
        var builder = new TvtvGridXmltv.Builder();
        builder.AddGridJson(grid);
        builder.AddGridJson(grid); // overlapping chunk must be deduplicated
        var built = builder.Build();
        var xml = built.Document;
        Check.Equal("tv", xml.Root!.Name.LocalName, "XMLTV root");
        Check.Equal(2, built.Channels, "grid channels");
        Check.Equal(3, built.Programmes, "deduplicated programmes");
        var channels = xml.Root.Elements("channel").ToArray();
        Check.Equal("tvtv.ca.63040", (string?)channels[0].Attribute("id"), "TVTV source id preserved");
        Check.Equal("17.1 CIVMDT", channels[0].Element("display-name")!.Value, "display name");
        Check.Equal("https://zpmc.tmsimg.com/h3/NowShowing/63040/s17382_ll_h15_aa.png",
            (string?)channels[0].Element("icon")?.Attribute("src"), "channel logo written to XMLTV");
        var programme = xml.Root.Elements("programme").First(p => (string?)p.Attribute("channel") == "tvtv.ca.63040");
        Check.Equal("20261225190000 +0000", (string?)programme.Attribute("start"), "UTC time");
        Check.Equal("Émission locale", programme.Element("title")!.Value, "title");
        Check.Equal("Spécial", programme.Element("sub-title")!.Value, "episode title");
        Check.Equal("Description & test", programme.Element("desc")!.Value, "description");
        Check.Equal("G", programme.Element("rating")?.Element("value")?.Value, "rating");
        Check.Equal("https://zpmc.tmsimg.com/assets/p12345_b_v1_aa.jpg", (string?)programme.Element("icon")?.Attribute("src"), "artwork icon");
        var film = xml.Root.Elements("programme").First(p => p.Element("title")!.Value == "Film");
        Check.Equal("2.5.", film.Elements("episode-num").First(e => (string?)e.Attribute("system") == "xmltv_ns").Value, "season/episode zero-based");
        Check.True(film.Element("icon") == null, "programme without thumbnail has no icon");
        Check.True(xml.Root.Elements("programme").Any(p => (string?)p.Attribute("channel") == "tvtv.ca.73120"), "second channel id");
        return Task.CompletedTask;
    }

    private static Task TvtvMetadataEnrichment()
    {
        const string grid = """
            {
              "channels": [
                {
                  "channelNo": "2.1", "callSign": "CBFTDT", "channelId": "45867",
                  "events": [
                    { "startTime": "2026-12-26T16:00:00Z", "endTime": "2026-12-26T16:30:00Z",
                      "thumbnail": "p34325816_e_v10_aa", "filter": ["filter-news"], "seriesId": "SH04850946",
                      "rating": null, "flag": [], "tags": ["CC"],
                      "program": { "title": "La cuisine d'Isabelle et Ricardo", "id": "EP048509460358",
                        "tmsId": "EP048509460358", "shortDesc": "Description de la grille",
                        "season": "4", "episode": "40", "releaseYear": null,
                        "episodeTitle": "Boulettes de dinde à la sauge; Salade de betteraves",
                        "seriesId": "SH04850946", "isGeneric": "0" } },
                    { "startTime": "2026-12-27T16:00:00Z", "endTime": "2026-12-27T16:30:00Z",
                      "thumbnail": "", "filter": ["filter-news"], "seriesId": "SH04850946",
                      "rating": "G", "flag": ["New", "Live"], "tags": ["Stereo", "CC", "DVS"],
                      "program": { "title": "La cuisine d'Isabelle et Ricardo", "id": "EP048509460359",
                        "tmsId": "EP048509460359", "shortDesc": "",
                        "season": "4", "episode": "41", "episodeTitle": "Épisode spécial",
                        "seriesId": "SH04850946", "isGeneric": "0" } }
                  ]
                },
                {
                  "channelNo": "11.1", "callSign": "CIVMDT", "channelId": "63040",
                  "events": [
                    { "startTime": "2026-12-26T18:00:00Z", "endTime": "2026-12-26T20:00:00Z",
                      "thumbnail": "", "filter": ["filter-movie"], "seriesId": "MV00108795",
                      "rating": "TV-G", "flag": [], "tags": ["CC"],
                      "program": { "title": "Sherlock Holmes in Dressed to Kill", "id": "MV001087950000",
                        "tmsId": "MV001087950000", "shortDesc": "Court synopsis",
                        "season": null, "episode": null, "releaseYear": "1946",
                        "seriesId": "MV00108795", "isGeneric": "0" } }
                  ]
                }
              ]
            }
            """;
        const string seriesOverview = """
            {
              "seriesTitle": "La cuisine d'Isabelle et Ricardo",
              "seriesDescription": "Description de la série",
              "seriesImage": "p25499586_b_h9_ae", "releaseYear": "0",
              "seriesGenres": "Cooking|Newsmagazine",
              "overviewTab": {
                "cast": [
                  { "role": "Host", "name": "Isabelle Deschamps", "characterName": "" },
                  { "role": "Actor", "name": "Ricardo Larrivée", "characterName": "Ricardo" },
                  { "role": "Guest", "name": "Invité Test", "characterName": "" }
                ],
                "crew": [
                  { "role": "Director", "name": "Réalisateur Test" },
                  { "role": "Producer", "name": "Producteur Test" },
                  { "role": "Writer", "name": "Auteur Test" }
                ]
              },
              "upcomingEpisodeTab": [
                { "tmsID": "ep048509460359", "originalAirDate": "2026-12-28T00:00Z",
                  "programGenres": "Cooking|Newsmagazine", "seasonNumber": "4", "episodeNumber": "41",
                  "episodeTitle": "Épisode spécial", "synopsis": "Synopsis aperçu",
                  "isNew": false, "isLive": false, "isPremier": false, "isFinale": false, "tags": "CC" }
              ]
            }
            """;
        const string movieOverview = """
            {
              "seriesTitle": "Sherlock Holmes in Dressed to Kill",
              "seriesDescription": "Longue description du film",
              "seriesImage": "p836_b_h2_al", "releaseYear": "1946", "seriesGenres": "Mystery",
              "overviewTab": {
                "cast": [ { "role": "Actor", "name": "Basil Rathbone", "characterName": "Sherlock Holmes" } ],
                "crew": [
                  { "role": "Director", "name": "Roy Neill" },
                  { "role": "Producer", "name": "Roy Neill" },
                  { "role": "Writer", "name": "Frank Gruber" }
                ]
              }
            }
            """;
        const string episodeGuide = """
            {
              "episodeGuideTab": {
                "season": {
                  "number": "4",
                  "episodes": [
                    { "tmsID": "ep048509460358", "originalAirDate": "2026-11-06T00:00Z",
                      "programGenres": "Cooking|Newsmagazine", "seasonNumber": "4", "episodeNumber": "40",
                      "episodeTitle": "Boulettes de dinde à la sauge; Salade de betteraves",
                      "synopsis": "Synopsis épisode 40", "releaseYear": "",
                      "isNew": false, "isLive": false, "isPremier": false, "isFinale": false, "tags": "CC" },
                    { "tmsID": "ep048509460359", "originalAirDate": "2026-12-27T00:00Z",
                      "programGenres": "Cooking|Newsmagazine", "seasonNumber": "4", "episodeNumber": "41",
                      "episodeTitle": "Épisode spécial", "synopsis": "Synopsis épisode 41", "releaseYear": "",
                      "isNew": true, "isLive": true, "isPremier": true, "isFinale": true, "tags": "Stereo|DVS" }
                  ]
                },
                "seasons": ["4"]
              }
            }
            """;

        var builder = new TvtvGridXmltv.Builder();
        builder.AddGridJson(grid);
        var seriesIds = builder.GetSeriesIds();
        Check.Equal("2", seriesIds.Count.ToString(), "series ids collected");
        Check.Equal("MV00108795", seriesIds[0], "movie series id");
        Check.Equal("SH04850946", seriesIds[1], "show series id");
        var targets = builder.GetEpisodeGuideTargets();
        Check.Equal(1, targets.Count, "one season target");
        Check.Equal("SH04850946", targets[0].SeriesId, "episode target series");
        Check.Equal("4", targets[0].Season, "episode target season");
        Check.Equal(2, targets[0].TmsIds.Count, "episode target ids");
        Check.Equal("EP048509460358", targets[0].TmsIds[0], "episode target tms id");

        builder.AddOverviewDetails("SH04850946", seriesOverview);
        builder.AddOverviewDetails("MV00108795", movieOverview);
        builder.AddEpisodeGuide(episodeGuide);
        var built = builder.Build();
        var xml = built.Document;
        Check.Equal(3, built.Programmes, "enriched programme count");

        XElement Prog(string ddProgId) => xml.Root!.Elements("programme")
            .First(p => p.Elements("episode-num")
                .Any(e => (string?)e.Attribute("system") == "dd_progid" && e.Value == ddProgId));

        var show = Prog("EP04850946.0358");
        Check.Equal("Boulettes de dinde à la sauge; Salade de betteraves", show.Element("sub-title")!.Value, "grid episode title");
        Check.Equal("Synopsis épisode 40", show.Element("desc")!.Value, "episode guide synopsis");
        Check.Equal("20261106", show.Element("date")!.Value, "original air date from episode guide");
        var showCategories = show.Elements("category").Select(c => c.Value).ToList();
        Check.Equal("Cooking,Newsmagazine,Series", string.Join(",", showCategories), "rich genres replace grid filter");
        Check.Equal("https://zpmc.tmsimg.com/assets/p34325816_e_v10_aa.jpg", (string?)show.Element("icon")?.Attribute("src"), "grid artwork kept");
        Check.Equal("3.39.", show.Elements("episode-num").First(e => (string?)e.Attribute("system") == "xmltv_ns").Value, "xmltv_ns");
        Check.Equal("S04E40", show.Elements("episode-num").First(e => (string?)e.Attribute("system") == "onscreen").Value, "onscreen");
        var credits = show.Element("credits")!.Elements().ToList();
        Check.Equal("Isabelle Deschamps", credits.First(c => c.Name == "presenter").Value, "host mapped to presenter");
        var actor = credits.First(c => c.Name == "actor");
        Check.Equal("Ricardo Larrivée", actor.Value, "actor credit");
        Check.Equal("Ricardo", (string?)actor.Attribute("role"), "actor character role");
        Check.Equal("Invité Test", credits.First(c => c.Name == "guest").Value, "guest credit");
        Check.Equal("Réalisateur Test", credits.First(c => c.Name == "director").Value, "director credit");
        Check.Equal("Producteur Test", credits.First(c => c.Name == "producer").Value, "producer credit");
        Check.Equal("Auteur Test", credits.First(c => c.Name == "writer").Value, "writer credit");
        // EpisodeGuide says isNew=false for 0358, so it is marked previously shown with date.
        // (The grid flag list is empty for this airing.)
        Check.Equal("20261106000000", (string?)show.Element("previously-shown")?.Attribute("start"), "previously shown start");
        Check.True(show.Element("new") == null, "rerun is not new");
        Check.Equal("teletext", (string?)show.Element("subtitles")?.Attribute("type"), "CC mapped to subtitles");
        Check.True(show.Element("audio") == null, "no audio tags on first airing");

        var fresh = Prog("EP04850946.0359");
        Check.Equal("20261227", fresh.Element("date")!.Value, "episode guide overrides overview date");
        Check.Equal("Synopsis épisode 41", fresh.Element("desc")!.Value, "episode guide overrides overview synopsis");
        var freshCategories = fresh.Elements("category").Select(c => c.Value).ToList();
        Check.Equal("Cooking,Newsmagazine,Series,Live,Season Premiere,Season Finale",
            string.Join(",", freshCategories), "flags become categories");
        Check.True(fresh.Element("new") != null, "new episode tagged new");
        Check.True(fresh.Element("previously-shown") == null, "new episode is not previously shown");
        Check.Equal("Season Premiere", fresh.Element("premiere")?.Value, "premiere tag");
        Check.Equal("Season Finale", fresh.Element("last-chance")?.Value, "finale tag");
        Check.Equal("https://zpmc.tmsimg.com/assets/p25499586_b_h9_ae.jpg",
            (string?)fresh.Element("icon")?.Attribute("src"), "series image fallback");
        Check.Equal("stereo", fresh.Element("audio")?.Element("stereo")?.Value, "stereo tag mapped");
        Check.Equal("DVS", fresh.Element("audio")?.Element("description")?.Value, "DVS tag mapped");
        Check.True(fresh.Element("subtitles") != null, "CC from grid tags kept");
        Check.Equal("G", fresh.Element("rating")?.Element("value")?.Value, "grid rating");

        var movie = Prog("MV00108795.0000");
        Check.Equal("1946", movie.Element("date")!.Value, "movie release year as date");
        Check.Equal("Mystery,Movie", string.Join(",", movie.Elements("category").Select(c => c.Value)), "movie genres");
        Check.Equal("Longue description du film", movie.Element("desc")!.Value, "longer overview description for movie");
        Check.Equal("https://zpmc.tmsimg.com/assets/p836_b_h2_al.jpg", (string?)movie.Element("icon")?.Attribute("src"), "movie series image fallback");
        var movieCredits = movie.Element("credits")!.Elements().ToList();
        Check.Equal("Sherlock Holmes", (string?)movieCredits.First(c => c.Name == "actor").Attribute("role"), "movie actor role");
        Check.Equal("Roy Neill", movieCredits.First(c => c.Name == "director").Value, "movie director");
        Check.Equal("Frank Gruber", movieCredits.First(c => c.Name == "writer").Value, "movie writer");
        Check.True(movie.Element("previously-shown") == null, "movies are not previously-shown");
        Check.True(movie.Element("new") == null, "movies are not new");
        Check.Equal("TV-G", movie.Element("rating")?.Element("value")?.Value, "movie rating");
        Check.True(movie.Elements("episode-num").All(e => (string?)e.Attribute("system") != "xmltv_ns"), "movie has no season numbering");

        var ota = new EpgOptions(true, "J0J 1R0", "antenna", "", "tvtv", "CAN-OTAJ0J1R0-DEFAULT",
            "lineupId", "-", "OTA", "Antenne locale (OTA)");
        var overviewForm = TvtvNativeEpg.BuildMetadataForm(ota, "SH04850946", null);
        Check.Contains("programSeriesID=SH04850946", overviewForm, "overview form includes series id");
        Check.Contains("clickstream%5BFromPage%5D=TV%20Grid", overviewForm, "overview form includes clickstream");
        Check.Contains("headendId=lineupId", overviewForm, "OTA metadata headend");
        var guideForm = TvtvNativeEpg.BuildMetadataForm(ota, "SH04850946", "4");
        Check.Contains("season=4", guideForm, "episode guide form includes season");
        Check.False(guideForm.Contains("clickstream", StringComparison.Ordinal), "episode guide form has no clickstream");
        return Task.CompletedTask;
    }


    private static Task TvtvLiveAiringFlags()
    {
        const string grid = """
            {
              "channels": [{
                "channelNo": "2.1",
                "callSign": "TEST",
                "channelId": "99999",
                "events": [
                  {
                    "startTime": "2027-01-01T14:00:00Z",
                    "endTime": "2027-01-01T15:00:00Z",
                    "flag": [],
                    "seriesId": "SH99999999",
                    "program": {
                      "title": "Episode historique LIVE",
                      "tmsId": "EP999999990001",
                      "season": "1",
                      "episode": "1"
                    }
                  },
                  {
                    "startTime": "2027-01-02T14:00:00Z",
                    "endTime": "2027-01-02T15:00:00Z",
                    "flag": ["Live"],
                    "seriesId": "SH99999999",
                    "program": {
                      "title": "Diffusion LIVE explicite",
                      "tmsId": "EP999999990002",
                      "season": "1",
                      "episode": "2"
                    }
                  }
                ]
              }]
            }
            """;

        const string episodeGuide = """
            {
              "episodeGuideTab": {
                "season": {
                  "number": "1",
                  "episodes": [
                    {
                      "tmsID": "EP999999990001",
                      "isLive": true,
                      "isNew": false
                    },
                    {
                      "tmsID": "EP999999990002",
                      "isLive": false,
                      "isNew": true
                    }
                  ]
                }
              }
            }
            """;

        var builder = new TvtvGridXmltv.Builder();
        builder.AddGridJson(grid);
        builder.AddEpisodeGuide(episodeGuide);

        var programmes = builder.Build().Document.Root!
            .Elements("programme").ToList();

        Check.Equal(2, programmes.Count, "two test programmes");

        var historical = programmes.First(p =>
            p.Element("title")?.Value == "Episode historique LIVE");

        var explicitLive = programmes.First(p =>
            p.Element("title")?.Value == "Diffusion LIVE explicite");

        bool HasLive(XElement p) =>
            p.Elements("category").Any(c => c.Value == "Live");

        Check.False(HasLive(historical),
            "historical episode flag must not force LIVE");

        Check.True(HasLive(explicitLive),
            "airing Live flag must be preserved");

        return Task.CompletedTask;
    }

    private static Task AutoUpdateSchedule()
    {
        // Time normalization (HTML time input sends HH:mm).
        Check.Equal("03:30", TvtvSchedule.NormalizeTime(" 03:30 "), "time normalized");
        Check.Equal("", TvtvSchedule.NormalizeTime(null), "empty time allowed");
        Check.Equal("00:00", TvtvSchedule.NormalizeTime("00:00"), "midnight allowed");
        Check.Equal("23:59", TvtvSchedule.NormalizeTime("23:59"), "last minute allowed");
        foreach (var bad in new[] { "24:00", "3:30", "03:60", "03:30:00", "tomorrow", "03h30" })
        {
            try { TvtvSchedule.NormalizeTime(bad); throw new CheckFailed("Invalid time accepted: " + bad); }
            catch (HttpError e) { Check.Equal(400, e.Status, "invalid auto-update time rejected"); }
        }

        // Timezone resolution: IANA browser id when known, server local timezone as safe fallback.
        Check.Equal("America/Toronto", TvtvSchedule.ResolveTimeZone("America/Toronto").Id, "IANA timezone resolved");
        Check.Equal(TimeZoneInfo.Local.Id, TvtvSchedule.ResolveTimeZone("").Id, "empty timezone falls back to server local");
        Check.Equal(TimeZoneInfo.Local.Id, TvtvSchedule.ResolveTimeZone("Not/AZone").Id, "unknown timezone falls back to server local");

        // Daily schedule in the browser's timezone (Toronto: EST = UTC-5 in December, EDT = UTC-4 in July).
        var decDay = new DateTimeOffset(2026, 12, 25, 8, 29, 59, TimeSpan.Zero);
        Check.False(TvtvSchedule.IsDue(decDay, "03:30", "America/Toronto", null, null), "one second before 03:30 EST");
        var decDue = new DateTimeOffset(2026, 12, 25, 8, 30, 0, TimeSpan.Zero);
        Check.True(TvtvSchedule.IsDue(decDue, "03:30", "America/Toronto", null, null), "due at 03:30 EST without guide");
        Check.False(TvtvSchedule.IsDue(decDue, "", "America/Toronto", null, null), "disabled when no time chosen");
        Check.False(TvtvSchedule.IsDue(decDue, "03:30", "America/Toronto",
            new DateTimeOffset(2026, 12, 25, 8, 30, 5, TimeSpan.Zero), null), "not due after today's update");
        Check.False(TvtvSchedule.IsDue(decDue, "03:30", "America/Toronto", null,
            new DateTimeOffset(2026, 12, 25, 8, 31, 0, TimeSpan.Zero)), "one scheduled attempt per day");
        Check.True(TvtvSchedule.IsDue(decDue, "03:30", "America/Toronto",
            new DateTimeOffset(2026, 12, 25, 7, 0, 0, TimeSpan.Zero), null), "manual refresh before the time does not skip today's download");
        Check.True(TvtvSchedule.IsDue(new DateTimeOffset(2026, 12, 26, 8, 30, 0, TimeSpan.Zero),
            "03:30", "America/Toronto",
            new DateTimeOffset(2026, 12, 25, 8, 30, 5, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 25, 8, 30, 0, TimeSpan.Zero)), "due again next day");
        var sumDue = new DateTimeOffset(2026, 7, 1, 7, 30, 0, TimeSpan.Zero);
        Check.False(TvtvSchedule.IsDue(sumDue.AddSeconds(-1), "03:30", "America/Toronto", null, null), "summer DST one second before");
        Check.True(TvtvSchedule.IsDue(sumDue, "03:30", "America/Toronto", null, null), "summer DST follows the clock change");
        // Server-side guard: no schedule configured or wrong source never triggers.
        var tvtv = new TvtvNativeEpg(TestEnv.PathOf("epg-schedule"));
        var dueOta = new EpgOptions(true, "J0J 1R0", "antenna", "", "tvtv", "CAN-OTAJ0J1R0-DEFAULT",
            "lineupId", "-", "OTA", "Antenne locale (OTA)", 14, "03:30", "America/Toronto");
        Check.False(tvtv.RunScheduledIfDue(dueOta with { AutoUpdateTime = "" }, decDue), "no time configured");
        Check.False(tvtv.RunScheduledIfDue(dueOta with { Enabled = false }, decDue), "disabled guide");
        Check.False(tvtv.RunScheduledIfDue(dueOta with { Source = "local" }, decDue), "local source");
        Check.False(tvtv.RunScheduledIfDue(dueOta, decDay), "not due yet");

        // Settings validation and persistence of the chosen time and browser timezone.
        var full = EpgSettings.Validate(dueOta);
        Check.Equal("03:30", full.AutoUpdateTime, "auto-update time kept");
        Check.Equal("America/Toronto", full.AutoUpdateTimeZone, "browser timezone kept");
        var cleared = EpgSettings.Validate(dueOta with { AutoUpdateTime = "", AutoUpdateTimeZone = "America/Toronto" });
        Check.Equal("", cleared.AutoUpdateTimeZone, "timezone cleared with empty time");
        foreach (var bad in new[] {
            dueOta with { AutoUpdateTime = "25:00" },
            dueOta with { AutoUpdateTimeZone = "America/Toronto!" },
            dueOta with { AutoUpdateTimeZone = new string('A', 65) },
        })
        {
            try { EpgSettings.Validate(bad); throw new CheckFailed("Invalid schedule accepted"); }
            catch (HttpError e) { Check.Equal(400, e.Status, "invalid schedule rejected"); }
        }
        var root = TestEnv.PathOf("epg-schedule-persist");
        var settings = new EpgSettings(root);
        settings.Save(full);
        var reloaded = new EpgSettings(root).Current;
        Check.Equal("03:30", reloaded.AutoUpdateTime, "auto-update time persisted");
        Check.Equal("America/Toronto", reloaded.AutoUpdateTimeZone, "timezone persisted");
        // Legacy epg-settings.json written before this version (no auto-update fields) still loads.
        var legacyRoot = TestEnv.PathOf("epg-schedule-legacy");
        Directory.CreateDirectory(Path.Combine(legacyRoot, "artwork-portal"));
        File.WriteAllText(Path.Combine(legacyRoot, "artwork-portal", "epg-settings.json"),
            "{\"Enabled\":true,\"PostalCode\":\"J0E 2A0\",\"Reception\":\"antenna\",\"Provider\":\"Antenne locale (OTA)\",\"Source\":\"tvtv\",\"LineupId\":\"CAN-OTAJ0E2A0-DEFAULT\",\"HeadendId\":\"lineupId\",\"Device\":\"-\",\"LineupType\":\"OTA\",\"LineupName\":\"Antenne locale (OTA)\",\"Days\":14}");
        var legacy = new EpgSettings(legacyRoot).Current;
        Check.True(legacy.Enabled, "legacy config still enabled");
        Check.Equal("", legacy.AutoUpdateTime, "legacy config defaults to no daily time");
        Check.Equal("", legacy.AutoUpdateTimeZone, "legacy config defaults to no timezone");
        return Task.CompletedTask;
    }

    private static async Task ApiAutoUpdateConfig()
    {
        var runtime = new PortalRuntime(TestConfig.Make(TestEnv.PathOf("epg-api-auto")));
        var initial = TestJson.Parse((await Send(runtime, "epg/config")).body);
        Check.Equal("", initial.GetProperty("autoUpdateTime").GetString(), "status exposes empty auto-update time by default");
        Check.Equal("", initial.GetProperty("autoUpdateTimeZone").GetString(), "status exposes empty timezone by default");
        Check.Equal(runtime.Epg.TvtvXmltvPath, initial.GetProperty("tvtvXmltvPath").GetString(), "status exposes the TVTV XMLTV path for NextPVR source registration");
        Check.True(runtime.Epg.TvtvXmltvPath.EndsWith(Path.Combine("artwork-portal", "tvtv.xml"), StringComparison.Ordinal), "TVTV path points to artwork-portal/tvtv.xml");

        var saved = await Send(runtime, "epg/config", "POST",
            "{\"enabled\":true,\"source\":\"local\",\"postalCode\":\"J2G1A1\",\"reception\":\"iptv\",\"provider\":\"Fictif\",\"autoUpdateTime\":\"03:30\",\"autoUpdateTimeZone\":\"America/Toronto\"}");
        Check.Equal(200, saved.status, "schedule saved through API");
        var savedJson = TestJson.Parse(saved.body);
        Check.Equal("03:30", savedJson.GetProperty("autoUpdateTime").GetString(), "API response has chosen time");
        Check.Equal("America/Toronto", savedJson.GetProperty("autoUpdateTimeZone").GetString(), "API response has timezone");

        var status = TestJson.Parse((await Send(runtime, "epg/config")).body);
        Check.Equal("03:30", status.GetProperty("autoUpdateTime").GetString(), "status reads saved time");
        Check.Equal("America/Toronto", status.GetProperty("autoUpdateTimeZone").GetString(), "status reads saved timezone");
        Check.Equal("03:30", runtime.Epg.Current.AutoUpdateTime, "runtime sees saved time");
        Check.Equal("America/Toronto", runtime.Epg.Current.AutoUpdateTimeZone, "runtime sees saved timezone");

        Check.Equal(400, (await Send(runtime, "epg/config", "POST",
            "{\"enabled\":true,\"source\":\"local\",\"autoUpdateTime\":\"25:00\"}")).status, "invalid time rejected by API");
        Check.Equal(400, (await Send(runtime, "epg/config", "POST",
            "{\"enabled\":true,\"source\":\"local\",\"autoUpdateTime\":\"03:30\",\"autoUpdateTimeZone\":\"Bad Zone!\"}")).status, "invalid timezone rejected by API");
        Check.Equal(400, (await Send(runtime, "epg/config", "POST",
            "{\"enabled\":true,\"source\":\"local\",\"autoUpdateTime\":123}")).status, "non-string time rejected by API");
        Check.Equal("03:30", runtime.Epg.Current.AutoUpdateTime, "rejected writes keep previous schedule");
    }

    private static async Task GracenoteDisabledDownload()
    {
        var root = TestEnv.PathOf("epg-gracenote-disabled-download");
        var runtime = new PortalRuntime(TestConfig.Make(root));

        var options = runtime.Epg.Get(EpgSettings.GracenoteSource);
        Check.False(options.Enabled, "Gracenote disabled by default");

        var missing = await Send(runtime, "epg/xmltv?source=gracenote");
        Check.Equal(404, missing.status, "missing guide returns 404");

        var path = runtime.Epg.GracenoteXmltvPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <tv>
              <channel id="test.gracenote">
                <display-name>Test Gracenote</display-name>
              </channel>
            </tv>
            """;

        File.WriteAllText(path, xml, Encoding.UTF8);

        var status = TestJson.Parse(
            (await Send(runtime, "epg/config?source=gracenote")).body);

        Check.False(status.GetProperty("enabled").GetBoolean(),
            "Gracenote remains disabled");

        Check.True(status.GetProperty("xmltvAvailable").GetBoolean(),
            "existing guide available while disabled");

        var download = await Send(runtime, "epg/xmltv?source=gracenote");

        Check.Equal(200, download.status,
            "existing guide downloadable while disabled");

        Check.Contains("test.gracenote", download.body,
            "download contains expected XMLTV channel");

        Check.False(runtime.Epg.Get(EpgSettings.GracenoteSource).Enabled,
            "download does not enable Gracenote");
    }

    private static async Task GracenoteChannelCatalogPicker()
    {
        var root = TestEnv.PathOf("epg-gracenote-channel-catalog");
        var runtime = new PortalRuntime(TestConfig.Make(root));
        var artworkDirectory = Path.GetDirectoryName(runtime.Epg.GracenoteXmltvPath)!;
        var gracenoteDirectory = Path.Combine(artworkDirectory, "gracenote");
        var cacheDirectory = Path.Combine(gracenoteDirectory, "cache");
        Directory.CreateDirectory(cacheDirectory);

        // Grid responses contain the complete lineup, including channels absent
        // from the filtered XMLTV guide (active/selected channel modes).
        var grid = """
            {
              "channels": [
                { "channelId": "999", "channelNo": "10.1", "callSign": "CFHDDT" },
                { "channelId": "45867", "channelNo": "2.1", "callSign": "CBFTDT" },
                { "channelId": "53498", "channelNo": "03.2", "callSign": "WCAXDT2" },
                { "channelId": "45867", "channelNo": "2.1", "callSign": "DUPLICATE" },
                { "channelId": "102444", "channelNo": "3.3", "callSign": "" },
                { "channelNo": "4.1", "callSign": "MISSING" }
              ]
            }
            """;
        WriteGzip(Path.Combine(cacheDirectory, "1798329600000.js.gz"), grid);
        WriteGzip(Path.Combine(cacheDirectory, "1799614800000.js.gz"), "{ invalid grid json");
        File.WriteAllText(
            GracenoteChannelCatalog.PathFor(gracenoteDirectory),
            "{\"source\":\"other\"}",
            Encoding.UTF8);

        // The guide itself only contains one of the lineup channels.
        File.WriteAllText(runtime.Epg.GracenoteXmltvPath, """
            <?xml version="1.0" encoding="utf-8"?>
            <tv>
              <channel id="I2.1.45867.gracenote.com">
                <display-name>2.1 CBFTDT</display-name>
              </channel>
            </tv>
            """, Encoding.UTF8);

        var response = await Send(runtime, "epg/channels?source=gracenote");
        Check.Equal(200, response.status, "Gracenote channel list status");
        var json = TestJson.Parse(response.body);
        Check.True(json.GetProperty("available").GetBoolean(), "Gracenote guide marked available");
        var listed = json.GetProperty("channels").EnumerateArray().ToArray();
        Check.Equal(3, listed.Length, "catalog lists all lineup channels");
        Check.Equal("I2.1.45867.gracenote.com", listed[0].GetProperty("id").GetString(), "natural sort 2.1 first");
        Check.Equal("2.1 CBFTDT", listed[0].GetProperty("name").GetString(), "first channel name");
        Check.Equal("I3.2.53498.gracenote.com", listed[1].GetProperty("id").GetString(), "natural sort 3.2 second");
        Check.Equal("3.2 WCAXDT2", listed[1].GetProperty("name").GetString(), "leading zero channel number normalized");
        Check.Equal("I10.1.999.gracenote.com", listed[2].GetProperty("id").GetString(), "natural sort 10.1 last");
        Check.Equal("10.1 CFHDDT", listed[2].GetProperty("name").GetString(), "third channel name");

        var catalogPath = GracenoteChannelCatalog.PathFor(gracenoteDirectory);
        Check.True(File.Exists(catalogPath), "channel catalog persisted beside the cache");
        using (var catalog = JsonDocument.Parse(File.ReadAllText(catalogPath, Encoding.UTF8)))
        {
            Check.Equal("gracenote", catalog.RootElement.GetProperty("source").GetString(), "catalog source");
            Check.Equal(3, catalog.RootElement.GetProperty("channels").GetArrayLength(), "persisted catalog channel count");
        }

        // Once persisted, the catalog keeps working even if the grid cache is cleared.
        Directory.Delete(cacheDirectory, recursive: true);
        var persisted = TestJson.Parse(
            (await Send(runtime, "epg/channels?source=gracenote")).body);
        Check.Equal(3, persisted.GetProperty("channels").GetArrayLength(),
            "persisted catalog reused without cache");
    }

    private static async Task ChannelLogos()
    {
        var root = TestEnv.PathOf("epg-channel-logos");
        var runtime = new PortalRuntime(TestConfig.Make(root));
        var artworkDirectory = Path.GetDirectoryName(runtime.Epg.GracenoteXmltvPath)!;
        var cacheDirectory = Path.Combine(artworkDirectory, "gracenote", "cache");
        Directory.CreateDirectory(cacheDirectory);
        const string grid = """
            {
              "channels": [
                { "channelId": "45867", "channelNo": "2.1", "callSign": "CBFTDT",
                  "thumbnail": "//zpmc.tmsimg.com/h3/NowShowing/45867/s16371_ll_h15_ae.png?w=55" },
                { "channelId": "999", "channelNo": "10.1", "callSign": "CFHDDT" }
              ]
            }
            """;
        WriteGzip(Path.Combine(cacheDirectory, "1798329600000.js.gz"), grid);
        const string gracenoteIcon = "https://zpmc.tmsimg.com/h3/NowShowing/45867/s16371_ll_h15_ae.png";
        File.WriteAllText(runtime.Epg.GracenoteXmltvPath, """
            <?xml version="1.0" encoding="utf-8"?>
            <tv>
              <channel id="I2.1.45867.gracenote.com">
                <display-name>2.1 CBFTDT</display-name>
                <icon src="https://zpmc.tmsimg.com/h3/NowShowing/45867/s16371_ll_h15_ae.png" />
              </channel>
            </tv>
            """, Encoding.UTF8);
        var response = await Send(runtime, "epg/channels?source=gracenote");
        Check.Equal(200, response.status, "channel list status");
        var listed = TestJson.Parse(response.body).GetProperty("channels").EnumerateArray().ToArray();
        Check.Equal(2, listed.Length, "catalog channels listed");
        Check.Equal("45867", listed[0].GetProperty("channelId").GetString(), "numeric channel id");
        Check.Equal("api/epg/logo?url=" + Uri.EscapeDataString(gracenoteIcon), listed[0].GetProperty("logo").GetString(), "logo proxy URL");
        Check.Equal(JsonValueKind.Null, listed[1].GetProperty("logo").ValueKind, "channel without icon has no logo");

        // Older TVTV guides without channel icons borrow matching Gracenote logos by TMS id.
        File.WriteAllText(runtime.Epg.TvtvXmltvPath, """
            <?xml version="1.0" encoding="utf-8"?>
            <tv>
              <channel id="tvtv.ca.45867"><display-name>2.1 CBFTDT</display-name></channel>
              <channel id="tvtv.ca.999"><display-name>10.1 CFHDDT</display-name></channel>
            </tv>
            """, Encoding.UTF8);
        var tvtv = TestJson.Parse((await Send(runtime, "epg/channels?source=tvtv")).body);
        var tvtvChannels = tvtv.GetProperty("channels").EnumerateArray().ToArray();
        Check.Equal("45867", tvtvChannels[0].GetProperty("channelId").GetString(), "TVTV numeric channel id");
        Check.Equal("api/epg/logo?url=" + Uri.EscapeDataString(gracenoteIcon), tvtvChannels[0].GetProperty("logo").GetString(), "TVTV fallback logo");
        Check.Equal(JsonValueKind.Null, tvtvChannels[1].GetProperty("logo").ValueKind, "TVTV unmatched channel has no logo");

        var invalid = await Send(runtime, "epg/logo?url=" + Uri.EscapeDataString("https://evil.test/logo.png"));
        Check.Equal(400, invalid.status, "invalid logo URL rejected");
    }

    private static Task ProgressLanguage()
    {
        var root = TestEnv.PathOf("epg-progress-language");
        Directory.CreateDirectory(root);
        var options = EpgSettings.Validate(new EpgOptions(true, "J0J 1R0", "antenna", "", "tvtv"));
        var tvtv = new TvtvNativeEpg(root);
        using (PortalI18n.UseLanguage("en"))
        {
            var state = (Dictionary<string, object?>)tvtv.Status(options);
            Check.Equal("No guide downloaded", state["phase"] as string, "TVTV status phase in English");
            var gracenote = new GracenoteEpg(root).Status(options);
            Check.Equal("No guide generated", ((Dictionary<string, object?>)gracenote)["phase"] as string, "Gracenote status phase in English");
            Check.Equal("Downloading the TVTV guide…", PortalI18n.T("epg.phase.tvtv.downloading"), "TVTV running detail in English");
        }
        using (PortalI18n.UseLanguage("fr"))
        {
            var state = (Dictionary<string, object?>)tvtv.Status(options);
            Check.Equal("Aucun guide téléchargé", state["phase"] as string, "TVTV status phase in French");
            var gracenote = new GracenoteEpg(root).Status(options);
            Check.Equal("Aucun guide généré", ((Dictionary<string, object?>)gracenote)["phase"] as string, "Gracenote status phase in French");
            Check.Equal("Téléchargement du guide TVTV…", PortalI18n.T("epg.phase.tvtv.downloading"), "TVTV running detail in French");
        }
        return Task.CompletedTask;
    }

    private static void WriteGzip(string path, string content)
    {
        using var stream = File.Create(path);
        using var gzip = new GZipStream(stream, CompressionLevel.SmallestSize);
        var bytes = Encoding.UTF8.GetBytes(content);
        gzip.Write(bytes, 0, bytes.Length);
    }

    private static async Task GracenoteSaveNoRefresh()
    {
        var root = TestEnv.PathOf("epg-gracenote-save-no-refresh");
        var runtime = new PortalRuntime(TestConfig.Make(root));

        var payload = """
            {
              "enabled": true,
              "source": "gracenote",
              "postalCode": "J0J1R0",
              "country": "CA",
              "days": 7,
              "autoUpdateTime": "",
              "channelMode": "all",
              "selectedChannels": []
            }
            """;

        var response = await Send(runtime, "epg/config", "POST", payload);

        Check.Equal(200, response.status,
            "Gracenote configuration saved without acquisition");

        var saved = runtime.Epg.Get(EpgSettings.GracenoteSource);

        Check.True(saved.Enabled, "Gracenote enabled");
        Check.Equal(7, saved.Days, "seven days retained");
        Check.Equal("", saved.AutoUpdateTime, "no automatic schedule");

        var guide = TestJson.Parse(
            (await Send(runtime, "epg/config?source=gracenote")).body)
            .GetProperty("guide");

        Check.False(guide.GetProperty("running").GetBoolean(),
            "saving does not start a download");

        Check.False(File.Exists(runtime.Epg.GracenoteXmltvPath),
            "no XMLTV generated by saving");
    }

    private static async Task TvtvSaveNoRefresh()
    {
        var root = TestEnv.PathOf("epg-tvtv-save-no-refresh");
        var runtime = new PortalRuntime(TestConfig.Make(root));
        var payload = """
            {
              "enabled": true,
              "source": "tvtv",
              "postalCode": "J0J1R0",
              "reception": "antenna",
              "days": 14,
              "autoUpdateTime": "",
              "channelMode": "all",
              "selectedChannels": []
            }
            """;
        var response = await Send(runtime, "epg/config", "POST", payload);
        Check.Equal(200, response.status, "TVTV configuration saved without acquisition");
        var saved = runtime.Epg.Get(EpgSettings.TvtvSource);
        Check.True(saved.Enabled, "TVTV enabled");
        Check.Equal("CAN-OTAJ0J1R0-DEFAULT", saved.LineupId, "TVTV OTA lineup derived and saved");
        var guide = TestJson.Parse((await Send(runtime, "epg/config?source=tvtv")).body).GetProperty("guide");
        Check.False(guide.GetProperty("running").GetBoolean(), "saving TVTV does not start a download");
        Check.False(File.Exists(runtime.Epg.TvtvXmltvPath), "no TVTV XMLTV generated by saving");
    }

    private static async Task GracenoteManualRefreshSafety()
    {
        var runtime = new PortalRuntime(
            TestConfig.Make(TestEnv.PathOf("epg-gracenote-refresh-safety")));

        Check.False(
            runtime.Epg.Get(EpgSettings.GracenoteSource).Enabled,
            "Gracenote disabled by default");

        Check.Equal(401,
            (await Send(runtime, "epg/refresh", "POST",
                authenticated: false)).status,
            "manual refresh requires authentication");

        Check.Equal(403,
            (await Send(runtime, "epg/refresh", "POST",
                csrf: false)).status,
            "manual refresh requires CSRF");

        Check.Equal(409,
            (await Send(runtime, "epg/refresh", "POST")).status,
            "disabled Gracenote cannot refresh");

        Check.Equal(409,
            (await Send(runtime, "epg/refresh?source=tvtv", "POST")).status,
            "disabled TVTV.ca cannot refresh");

        Check.Equal(409,
            (await Send(runtime, "epg/refresh?source=local", "POST")).status,
            "local source cannot refresh");

        var status = TestJson.Parse(
            (await Send(runtime, "epg/config?source=gracenote")).body);

        Check.False(
            status.GetProperty("enabled").GetBoolean(),
            "status does not activate Gracenote");

        var readonlyRuntime = new PortalRuntime(
            TestConfig.Make(
                TestEnv.PathOf("epg-gracenote-refresh-readonly"),
                new() { ["PORTAL_READ_ONLY"] = "1" }));

        Check.Equal(403,
            (await Send(readonlyRuntime, "epg/refresh", "POST")).status,
            "read-only mode blocks manual refresh");
    }

    private static async Task ApiSafety()
    {
        var runtime = new PortalRuntime(TestConfig.Make(TestEnv.PathOf("epg-api")));
        var config = "{\"enabled\":true,\"source\":\"local\",\"postalCode\":\"J2G1A1\",\"reception\":\"iptv\",\"provider\":\"Fictif\"}";
        Check.Equal(401, (await Send(runtime, "epg/config", authenticated: false)).status, "auth required");
        Check.Equal(401,
            (await Send(runtime, "epg/local/remove", "POST", authenticated: false)).status,
            "local remove requires authentication");

        Check.Equal(403,
            (await Send(runtime, "epg/local/remove", "POST", csrf: false)).status,
            "local remove requires CSRF");

        Check.Equal(401, (await Send(runtime, "epg/providers?postalCode=J0J1R0&reception=antenna", authenticated: false)).status, "provider lookup auth required");
        var otaLookup = await Send(runtime, "epg/providers?postalCode=J0J1R0&reception=antenna");
        Check.Equal(200, otaLookup.status, "OTA provider lookup works offline");
        Check.Contains("CAN-OTAJ0J1R0-DEFAULT", otaLookup.body, "OTA lineup returned");
        Check.Equal(403, (await Send(runtime, "epg/config", "POST", config, csrf: false)).status, "csrf required");
        Check.Equal(409, (await Send(runtime, "epg/import", "POST", Fixture)).status, "cannot import when off");
        Check.Equal(404, (await Send(runtime, "epg/xmltv")).status, "no feed when off");
        Check.Equal(200, (await Send(runtime, "epg/config", "POST", config)).status, "can enable");
        Check.Equal(200, (await Send(runtime, "epg/import", "POST", Fixture)).status, "import locally");
        var xml = await Send(runtime, "epg/xmltv");
        Check.Equal(200, xml.status, "feed available");
        Check.Equal("tv", XDocument.Parse(xml.body).Root!.Name.LocalName, "download XMLTV");
        var removeResponse = await Send(runtime, "epg/local/remove", "POST");
        Check.Equal(200, removeResponse.status, "local source removal succeeds");

        var afterRemoval = TestJson.Parse(
            (await Send(runtime, "epg/config?source=local")).body);

        Check.False(afterRemoval.GetProperty("enabled").GetBoolean(),
            "local source disabled after removal");

        Check.True(
            File.Exists(runtime.Epg.XmltvPath),
            "existing local XMLTV file preserved after removal");

        Check.Equal(
            xml.body,
            File.ReadAllText(runtime.Epg.XmltvPath),
            "existing local XMLTV content preserved after removal");

        Check.Equal(404,
            (await Send(runtime, "epg/xmltv?source=local")).status,
            "disabled local source is not downloadable");

        var readonlyRuntime = new PortalRuntime(TestConfig.Make(TestEnv.PathOf("epg-readonly"), new() { ["PORTAL_READ_ONLY"] = "1" }));
        Check.Equal(403, (await Send(readonlyRuntime, "epg/config", "POST", config)).status, "read-only prevents settings write");
        Check.Equal(403,
            (await Send(readonlyRuntime, "epg/local/remove", "POST")).status,
            "read-only prevents local source removal");

        Check.Equal(403, (await Send(readonlyRuntime, "epg/import", "POST", Fixture)).status, "read-only prevents import");
    }
}
