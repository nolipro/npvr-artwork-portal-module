using System.Text.Json;
using NextPVR.ArtworkPortal.Installer;

namespace NextPVR.ArtworkPortal.Tests;

public static class InstallerTests
{
    public static void Register(List<(string Name, Func<Task> Fn)> tests)
    {
        tests.Add(("installer.deps.patch-idempotent-upgrade", DepsPatchIdempotentUpgrade));
        tests.Add(("installer.deps.errors", DepsErrors));
        tests.Add(("installer.deps.file-and-cli", DepsFileAndCli));
        tests.Add(("installer.install-cli", InstallCli));
    }

    private const string SampleDeps = """
{
  "runtimeTarget": {
    "name": ".NETCoreApp,Version=v10.0",
    "signature": ""
  },
  "compilationOptions": {},
  "targets": {
    ".NETCoreApp,Version=v10.0": {
      "NextPVRServer/1.0.0": {
        "dependencies": {
          "Newtonsoft.Json": "13.0.3"
        },
        "runtime": {
          "NextPVRServer.dll": {}
        }
      },
      "Newtonsoft.Json/13.0.3": {
        "runtime": {
          "lib/net6.0/Newtonsoft.Json.dll": {}
        }
      }
    }
  },
  "libraries": {
    "NextPVRServer/1.0.0": {
      "type": "project",
      "serviceable": false,
      "sha512": ""
    },
    "Newtonsoft.Json/13.0.3": {
      "type": "package",
      "serviceable": true,
      "sha512": "abc",
      "path": "newtonsoft.json/13.0.3",
      "hashPath": "newtonsoft.json.13.0.3.nupkg.sha512"
    }
  }
}
""";

    private static Task DepsPatchIdempotentUpgrade()
    {
        var (patched, changed) = DepsPatcher.PatchJson(SampleDeps, "2.0.0");
        Check.True(changed, "first patch changes deps");
        using var doc = JsonDocument.Parse(patched);
        var target = doc.RootElement.GetProperty("targets").GetProperty(".NETCoreApp,Version=v10.0");
        Check.Equal("2.0.0", target.GetProperty("NextPVRServer/1.0.0").GetProperty("dependencies").GetProperty("NextPVR.ArtworkPortal").GetString());
        Check.Equal("13.0.3", target.GetProperty("NextPVRServer/1.0.0").GetProperty("dependencies").GetProperty("Newtonsoft.Json").GetString());
        Check.True(target.GetProperty("NextPVR.ArtworkPortal/2.0.0").GetProperty("runtime").TryGetProperty("NextPVR.ArtworkPortal.dll", out _), "runtime asset present");
        var lib = doc.RootElement.GetProperty("libraries").GetProperty("NextPVR.ArtworkPortal/2.0.0");
        Check.Equal("project", lib.GetProperty("type").GetString());
        Check.False(lib.GetProperty("serviceable").GetBoolean(), "serviceable false");
        Check.Equal("", lib.GetProperty("sha512").GetString());
        Check.True(doc.RootElement.GetProperty("libraries").TryGetProperty("Newtonsoft.Json/13.0.3", out _), "existing library kept");
        Check.True(doc.RootElement.GetProperty("libraries").TryGetProperty("NextPVRServer/1.0.0", out _), "server library kept");

        // Second run: no change, exact same text returned.
        var (again, changed2) = DepsPatcher.PatchJson(patched, "2.0.0");
        Check.False(changed2, "second patch is a no-op");
        Check.Equal(patched, again, "second patch returns input text");

        // Upgrade version: old module entries removed, new ones added.
        var (upgraded, changed3) = DepsPatcher.PatchJson(patched, "2.5.0");
        Check.True(changed3, "version bump changes deps");
        using var doc2 = JsonDocument.Parse(upgraded);
        var target2 = doc2.RootElement.GetProperty("targets").GetProperty(".NETCoreApp,Version=v10.0");
        Check.Equal("2.5.0", target2.GetProperty("NextPVRServer/1.0.0").GetProperty("dependencies").GetProperty("NextPVR.ArtworkPortal").GetString());
        Check.True(target2.TryGetProperty("NextPVR.ArtworkPortal/2.5.0", out _), "new target entry");
        Check.False(target2.TryGetProperty("NextPVR.ArtworkPortal/2.0.0", out _), "old target entry removed");
        var libs2 = doc2.RootElement.GetProperty("libraries");
        Check.True(libs2.TryGetProperty("NextPVR.ArtworkPortal/2.5.0", out _), "new library entry");
        Check.False(libs2.TryGetProperty("NextPVR.ArtworkPortal/2.0.0", out _), "old library entry removed");

        // Stale entries already present in the base file are cleaned too.
        using var staleDoc = JsonDocument.Parse(SampleDeps);
        var staleText = SampleDeps.Replace(
            "\"Newtonsoft.Json/13.0.3\": {\n        \"runtime\"",
            "\"NextPVR.ArtworkPortal/1.0.0\": { \"runtime\": { \"NextPVR.ArtworkPortal.dll\": {} } },\n      \"Newtonsoft.Json/13.0.3\": {\n        \"runtime\"");
        var (cleaned, changed4) = DepsPatcher.PatchJson(staleText, "2.0.0");
        Check.True(changed4, "stale entries cleaned");
        using var doc3 = JsonDocument.Parse(cleaned);
        Check.False(doc3.RootElement.GetProperty("targets").GetProperty(".NETCoreApp,Version=v10.0").TryGetProperty("NextPVR.ArtworkPortal/1.0.0", out _), "stale target removed");
        return Task.CompletedTask;
    }

    private static Task DepsErrors()
    {
        Expect<ArgumentException>(() => DepsPatcher.PatchJson(SampleDeps, "2.0 beta"));
        Expect<ArgumentException>(() => DepsPatcher.PatchJson(SampleDeps, ""));
        Expect<InvalidOperationException>(() => DepsPatcher.PatchJson("{ not json", "2.0.0"));

        var noServer = """
        {"targets":{".NETCoreApp,Version=v10.0":{"Other/1.0.0":{"runtime":{"Other.dll":{}}}}},"libraries":{"Other/1.0.0":{"type":"project","serviceable":false,"sha512":""}}}
        """;
        Expect<InvalidOperationException>(() => DepsPatcher.PatchJson(noServer, "2.0.0"));

        var noTargets = """{"libraries":{}}""";
        Expect<InvalidOperationException>(() => DepsPatcher.PatchJson(noTargets, "2.0.0"));
        return Task.CompletedTask;
    }

    private static Task DepsFileAndCli()
    {
        var deps = TestEnv.PathOf("NextPVRServer.deps.json");
        var original = SampleDeps;
        File.WriteAllText(deps, original);

        var err = new StringWriter();
        var check = new StringWriter();
        var checkRc = Cli.Run(["patch-deps", "--deps", deps, "--check"], check, err);
        Check.Equal(2, checkRc, "check before patch returns 2");
        Check.Contains("needed", check.ToString());
        Check.Equal(original, File.ReadAllText(deps), "check does not modify file");

        var out1 = new StringWriter();
        var rc1 = Cli.Run(["patch-deps", "--deps", deps, "--version", "2.5.0"], out1, err);
        Check.Equal(0, rc1, "patch rc");
        Check.Contains("Patched", out1.ToString());
        var once = File.ReadAllText(deps);
        Check.True(once != original, "file modified");

        var out2 = new StringWriter();
        var rc2 = Cli.Run(["patch-deps", "--deps", deps], out2, err);
        Check.Equal(0, rc2, "second patch rc");
        Check.Contains("Already patched", out2.ToString());
        Check.Equal(once, File.ReadAllText(deps), "second patch does not rewrite file");

        var check2 = new StringWriter();
        Check.Equal(0, Cli.Run(["patch-deps", "--deps", deps, "--check"], check2, err), "check after patch returns 0");

        var usage = new StringWriter();
        Check.Equal(0, Cli.Run(["--help"], usage, err), "help rc");
        Check.Contains("patch-deps", usage.ToString());
        Check.Equal(1, Cli.Run(["bogus"], new StringWriter(), new StringWriter()), "unknown command rc");
        Check.Equal(1, Cli.Run(["patch-deps", "--deps", Path.Combine(TestEnv.Root, "missing.json")], new StringWriter(), new StringWriter()), "missing deps rc");
        Check.Equal(1, Cli.Run(["patch-deps", "--bogus"], new StringWriter(), new StringWriter()), "unknown option rc");
        return Task.CompletedTask;
    }

    private static Task InstallCli()
    {
        var srcDir = TestEnv.PathOf("publish");
        var appDir = TestEnv.PathOf("app");
        Directory.CreateDirectory(srcDir);
        Directory.CreateDirectory(appDir);
        var dllBytes = new byte[] { 0x4D, 0x5A, 0x01, 0x02, 0x03 };
        File.WriteAllBytes(Path.Combine(srcDir, "NextPVR.ArtworkPortal.dll"), dllBytes);
        File.WriteAllBytes(Path.Combine(appDir, "NextPVRServer.dll"), [0x4D, 0x5A]);
        var depsPath = Path.Combine(appDir, "NextPVRServer.deps.json");
        File.WriteAllText(depsPath, SampleDeps);

        var oldEnv = Environment.GetEnvironmentVariable("ASPNETCORE_HOSTINGSTARTUPASSEMBLIES");
        try
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_HOSTINGSTARTUPASSEMBLIES", "NextPVR.ArtworkPortal");
            var output = new StringWriter();
            var err = new StringWriter();
            var rc = Cli.Run(["install", "--source", srcDir, "--app-dir", appDir, "--version", "2.5.0"], output, err);
            Check.Equal(0, rc, "install rc: " + err);
            Check.True(File.ReadAllBytes(Path.Combine(appDir, "NextPVR.ArtworkPortal.dll")).SequenceEqual(dllBytes), "dll copied");
            var depsText = File.ReadAllText(depsPath);
            Check.Contains("/2.5.0", depsText);
            using var doc = JsonDocument.Parse(depsText);
            Check.True(doc.RootElement.GetProperty("libraries").TryGetProperty("NextPVR.ArtworkPortal/2.5.0", out _), "deps patched by install");
            Check.Contains("Installed", output.ToString());
            Check.Contains("includes NextPVR.ArtworkPortal", output.ToString());
            Check.False(output.ToString().Contains("WARNING", StringComparison.Ordinal), "no warning when env is set");

            // Idempotent reinstall.
            var output2 = new StringWriter();
            Check.Equal(0, Cli.Run(["install", "--source", srcDir, "--app-dir", appDir], output2, err), "second install rc");
            Check.Contains("Already patched", output2.ToString());

            // Warning when hosting-startup env is not set.
            Environment.SetEnvironmentVariable("ASPNETCORE_HOSTINGSTARTUPASSEMBLIES", null);
            var output3 = new StringWriter();
            Check.Equal(0, Cli.Run(["install", "--source", srcDir, "--app-dir", appDir], output3, err), "install rc without env");
            Check.Contains("WARNING", output3.ToString());
            Check.True(Cli.HostingStartupEnvLooksSet("Other,NextPVR.ArtworkPortal"), "env list detection");
            Check.False(Cli.HostingStartupEnvLooksSet("Other"), "env list detection false");

            // Failures.
            var emptySrc = TestEnv.PathOf("empty-src");
            Directory.CreateDirectory(emptySrc);
            Check.Equal(1, Cli.Run(["install", "--source", emptySrc, "--app-dir", appDir], new StringWriter(), new StringWriter()), "missing source dll fails");
            var emptyApp = TestEnv.PathOf("empty-app");
            Directory.CreateDirectory(emptyApp);
            Check.Equal(1, Cli.Run(["install", "--source", srcDir, "--app-dir", emptyApp], new StringWriter(), new StringWriter()), "missing NextPVRServer.dll fails");
            Check.Equal(1, Cli.Run(["install", "--source", srcDir, "--app-dir", appDir, "--bogus"], new StringWriter(), new StringWriter()), "unknown option fails");
        }
        finally
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_HOSTINGSTARTUPASSEMBLIES", oldEnv);
        }
        return Task.CompletedTask;
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            return;
        }
        catch (Exception e)
        {
            throw new CheckFailed($"expected {typeof(T).Name} but got {e.GetType().Name}: {e.Message}");
        }
        throw new CheckFailed($"expected {typeof(T).Name} but no exception was thrown");
    }
}
