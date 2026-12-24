using System.Text;
using Microsoft.AspNetCore.Http;

namespace NextPVR.ArtworkPortal.Tests;

public static class BackupThumbnailTests
{
    public static void Register(List<(string Name, Func<Task> Fn)> tests)
    {
        tests.Add(("backups.thumbnail-image-from-snapshot", ImageAndMissing));
        tests.Add(("backups.thumbnail-path-traversal-guard", PathTraversal));
    }

    private static async Task<DefaultHttpContext> Preview(MutationsService mutations, string name)
    {
        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();
        try { await mutations.ServeBackupThumbnailAsync(ctx, name); }
        catch (HttpError error) { ctx.Response.StatusCode = error.Status; }
        return ctx;
    }

    private static async Task ImageAndMissing()
    {
        var config = TestConfig.Make(TestEnv.PathOf("backup-preview"));
        var library = new LibraryService(config);
        var mutations = new MutationsService(config, library);
        var show = "Demo_101";
        var saved = TestImages.LargeJpg(400, 600);
        File.WriteAllBytes(Path.Combine(config.ShowsDir, show + ".jpg"), saved);
        var backup = await mutations.CreateBackupAsync("upload", show, [show + ".jpg"], new());
        var name = Path.GetFileName(backup.Dir);

        // Live artwork changes; preview must still be based on backed-up bytes.
        File.Delete(Path.Combine(config.ShowsDir, show + ".jpg"));
        var result = await Preview(mutations, name);
        Check.Equal(200, result.Response.StatusCode, "preview status");
        Check.Equal("image/jpeg", result.Response.ContentType, "preview mime");
        var jpg = ((MemoryStream)result.Response.Body).ToArray();
        Check.True(jpg.Length > 100, "thumbnail returned");
        Check.Equal("image/jpeg", ImageTools.DetectImage(jpg)?.Mime, "valid JPEG signature");
        Check.True(jpg.Length < saved.Length, "thumbnail is smaller than saved image");
        var listing = await mutations.ListBackupsAsync();
        var row = ((List<Dictionary<string, object?>>)listing["backups"]!).Single();
        Check.Equal(show + ".jpg", row["thumbnailFile"], "saved image selected");
        Check.Equal(404, (await Preview(mutations, "no-such-backup")).Response.StatusCode, "missing backup rejected");

        var catalogOnly = await mutations.CreateBackupAsync("catalog", show, [show + "-catalog.xml"], new());
        var emptyName = Path.GetFileName(catalogOnly.Dir);
        Check.Equal(404, (await Preview(mutations, emptyName)).Response.StatusCode, "catalog-only preview is unavailable");
    }

    private static async Task PathTraversal()
    {
        var config = TestConfig.Make(TestEnv.PathOf("backup-traversal"));
        var mutations = new MutationsService(config, new LibraryService(config));
        foreach (var dangerous in new[] { "../secret", "/etc/passwd", "..\\secrets", "", "../", "x%2fetc" })
            Check.Equal(404, (await Preview(mutations, dangerous)).Response.StatusCode, "path rejected: " + dangerous);
    }
}
