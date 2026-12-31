namespace NextPVR.ArtworkPortal.Tests;

public static class Program
{
    public static async Task<int> Main()
    {
        var tests = new List<(string Name, Func<Task> Fn)>();
        ConfigAndCatalogTests.Register(tests);
        EpgTests.Register(tests);
        LocalXmltvImportTests.Register(tests);
        GracenoteEpgTests.Register(tests);
        TvtvSourceCompatibilityTests.Register(tests);
        BackupThumbnailTests.Register(tests);
        ImageAndLibraryTests.Register(tests);
        MutationsTests.Register(tests);
        GridTests.Register(tests);
        NextPvrArtworkTests.Register(tests);
        TvtvArtworkTests.Register(tests);
        MiddlewareTests.Register(tests);
        InstallerTests.Register(tests);
        UiIntegrationTests.Register(tests);
        return await TestRunner.RunAsync(tests);
    }
}
