namespace NextPVR.ArtworkPortal.Tests;

public static class GracenoteEpgTests
{
    public static void Register(List<(string Name, Func<Task> Fn)> tests)
    {
        tests.Add(("gracenote.xmltv-valid", ValidGuide));
        tests.Add(("gracenote.xmltv-incomplete", IncompleteGuide));
        tests.Add(("gracenote.xmltv-invalid", InvalidGuide));
    }

    private static Task ValidGuide()
    {
        var previous = TestEnv.PathOf("previous.xml");
        var candidate = TestEnv.PathOf("candidate.xml");

        WriteGuide(previous, 100);
        WriteGuide(candidate, 100);

        GracenoteXmltvValidator.Validate(candidate, previous);

        return Task.CompletedTask;
    }

    private static Task IncompleteGuide()
    {
        var previous = TestEnv.PathOf("previous.xml");
        var candidate = TestEnv.PathOf("candidate.xml");

        WriteGuide(previous, 100);
        WriteGuide(candidate, 10);

        var rejected = false;

        try
        {
            GracenoteXmltvValidator.Validate(candidate, previous);
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }

        Check.True(rejected, "incomplete Gracenote guide must be rejected");

        return Task.CompletedTask;
    }

    private static Task InvalidGuide()
    {
        var previous = TestEnv.PathOf("previous.xml");
        var candidate = TestEnv.PathOf("candidate.xml");

        WriteGuide(previous, 100);
        File.WriteAllText(candidate, "<tv><programme>");

        var rejected = false;

        try
        {
            GracenoteXmltvValidator.Validate(candidate, previous);
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }

        Check.True(rejected, "invalid XMLTV must be rejected");

        return Task.CompletedTask;
    }

    private static void WriteGuide(string path, int count)
    {
        using var writer = new StreamWriter(path);

        writer.WriteLine("<tv>");
        writer.WriteLine("<channel id=\"test.channel\"><display-name>Test</display-name></channel>");

        var start = new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Utc);

        for (var i = 0; i < count; i++)
        {
            var begin = start.AddMinutes(i * 30);
            var end = begin.AddMinutes(30);

            writer.WriteLine(
                $"<programme channel=\"test.channel\" start=\"{begin:yyyyMMddHHmmss} +0000\" stop=\"{end:yyyyMMddHHmmss} +0000\">" +
                $"<title>Programme {i}</title></programme>");
        }

        writer.WriteLine("</tv>");
    }
}
