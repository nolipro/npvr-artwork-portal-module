using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace NextPVR.ArtworkPortal.Tests;

public static class TvtvSourceCompatibilityTests
{
    public static void Register(List<(string Name, Func<Task> Fn)> tests)
    {
        tests.Add(("tvtv.source-73120", () => TestSource("73120", "24.1 CIVS", "tvtv.ca.73120")));
        tests.Add(("tvtv.source-63040", () => TestSource("63040", "17.1 CIVM", "tvtv.ca.63040")));
        tests.Add(("tvtv.reject-other-source", RejectOtherSource));
        tests.Add(("tvtv.reject-cross-channel", RejectCrossChannel));
    }

    private static string Html(string source) => $"""
        <div class="grid-row" data-source="{source}">
          <div class="gridAiring" data-id="TEST001"
               data-time="1798207200000" data-runtime="60">
            Émission fictive
          </div>
        </div>
        """;

    private static Task TestSource(string source, string name, string id)
    {
        var xml = TvtvHtmlXmltv.Convert(Html(source), name, id, source);
        Check.Equal(1, xml.Root!.Elements("programme").Count(), source);
        Check.Equal(id, xml.Root.Element("channel")!.Attribute("id")!.Value, "channel ID");
        Check.Equal(id, xml.Root.Element("programme")!.Attribute("channel")!.Value, "programme ID");
        return Task.CompletedTask;
    }

    private static Task RejectOtherSource()
    {
        try
        {
            TvtvHtmlXmltv.Convert(Html("99999"));
            throw new CheckFailed("Source non autorisée acceptée.");
        }
        catch (FormatException)
        {
            return Task.CompletedTask;
        }
    }

    private static Task RejectCrossChannel()
    {
        try
        {
            TvtvHtmlXmltv.Convert(Html("63040"), "24.1 CIVS", "tvtv.ca.73120", "73120");
            throw new CheckFailed("Mélange de chaînes accepté.");
        }
        catch (FormatException)
        {
            return Task.CompletedTask;
        }
    }
}
