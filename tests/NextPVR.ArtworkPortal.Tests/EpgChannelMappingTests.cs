using System.Text;
using Microsoft.Data.Sqlite;

namespace NextPVR.ArtworkPortal.Tests;

public static class EpgChannelMappingTests
{
    public static void Register(List<(string Name, Func<Task> Fn)> tests)
    {
        tests.Add(("epg.mapping-readonly-db-and-explicit-save", Mapping));
        tests.Add(("epg.mapping-invalid-ambiguous-and-no-invention", Invalid));
    }

    private static string Setup()
    {
        var root = Path.Combine(Path.GetTempPath(), "artwork-epg-map-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        using (var db = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = Path.Combine(root, "npvr.db3") }.ToString()))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "CREATE TABLE CHANNEL (oid INTEGER PRIMARY KEY, name TEXT, channel_number INTEGER);" +
                              "INSERT INTO CHANNEL VALUES (10, 'Télé Québec', 5), (11, 'CH 2', 6)," +
                              "(12, 'Duplicate', 7), (13, 'Duplicate', 8);";
            cmd.ExecuteNonQuery();
        }
        Directory.CreateDirectory(Path.Combine(root, "artwork-portal"));
        File.WriteAllText(Path.Combine(root, "artwork-portal", "epg.xml"),
            "<tv><channel id=\"tvqc\"><display-name>Tele Quebec</display-name></channel>" +
            "<channel id=\"ch2\"><display-name>CH 2</display-name></channel>" +
            "<channel id=\"duplicate\"><display-name>Duplicate</display-name></channel></tv>");
        return root;
    }

    private static Task Mapping()
    {
        var root = Setup();
        var database = Path.Combine(root, "npvr.db3");
        var before = File.ReadAllBytes(database);
        var engine = new EpgChannelMappings(root);
        var status = engine.Read();
        Check.True(status.DatabaseAvailable, "test-channel schema recognized");
        Check.Equal(4, status.NextPvrChannels.Count, "all existing NextPVR channels visible");
        Check.Equal(3, status.XmltvChannels.Count, "XMLTV channels visible");
        Check.Equal(2, status.Suggestions.Count, "only unique exact normalized name suggestions");
        var saved = engine.Save(new[] { new EpgChannelMappings.Association(10, "tvqc") });
        Check.Equal(1, saved.Mappings.Count, "one explicit mapping persisted");
        Check.Equal("tvqc", new EpgChannelMappings(root).Read().Mappings[0].XmltvId, "saved mappings survive restart");
        Check.True(before.SequenceEqual(File.ReadAllBytes(database)), "NextPVR database unchanged");
        Check.True(!File.Exists(Path.Combine(root, "config.xml")), "no native EPG config created");
        return Task.CompletedTask;
    }

    private static Task Invalid()
    {
        var root = Setup();
        var engine = new EpgChannelMappings(root);
        foreach (var candidates in new[]
        {
            new[] { new EpgChannelMappings.Association(9999, "tvqc") },
            new[] { new EpgChannelMappings.Association(10, "missing") },
            new[] { new EpgChannelMappings.Association(10, "tvqc"), new EpgChannelMappings.Association(10, "ch2") },
            new[] { new EpgChannelMappings.Association(10, "tvqc"), new EpgChannelMappings.Association(11, "tvqc") }
        })
        {
            try { engine.Save(candidates); throw new CheckFailed("Expected invalid mapping rejection"); }
            catch (HttpError e) { Check.Equal(400, e.Status, "reject unknown/duplicate mapping"); }
        }
        Check.Equal(0, engine.Read().Mappings.Count, "failed requests never persist partial mappings");
        File.WriteAllText(Path.Combine(root, "artwork-portal", "epg.xml"),
            "<!DOCTYPE tv [<!ENTITY x SYSTEM 'file:///etc/passwd'>]><tv><channel id='x'><display-name>&x;</display-name></channel></tv>");
        Check.Equal(0, engine.Read().XmltvChannels.Count, "external entities prohibited");
        return Task.CompletedTask;
    }
}
