using System.Text;

namespace NextPVR.ArtworkPortal.Installer;

public static class Program
{
    public static int Main(string[] args) => Cli.Run(args);
}

public static class Cli
{
    public const string DefaultAppDir = "/app";
    public const string DefaultDepsFile = "/app/NextPVRServer.deps.json";

    public static int Run(string[] args, TextWriter? stdout = null, TextWriter? stderr = null)
    {
        stdout ??= Console.Out;
        stderr ??= Console.Error;

        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintUsage(stdout);
            return args.Length == 0 ? 1 : 0;
        }

        var command = args[0];
        try
        {
            return command switch
            {
                "patch-deps" => RunPatchDeps(args.AsSpan(1).ToArray(), stdout, stderr),
                "install" => RunInstall(args.AsSpan(1).ToArray(), stdout, stderr),
                _ => UnknownCommand(command, stderr),
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException
                                      or ArgumentException or FileNotFoundException or DirectoryNotFoundException)
        {
            stderr.WriteLine($"error: {e.Message}");
            return 1;
        }
    }

    private static int UnknownCommand(string command, TextWriter stderr)
    {
        stderr.WriteLine($"error: unknown command '{command}'");
        PrintUsage(stderr);
        return 1;
    }

    private static void PrintUsage(TextWriter w)
    {
        w.WriteLine("PortalInstaller 2.1.2 — NextPVR Artwork Portal module deployment helper");
        w.WriteLine();
        w.WriteLine("Usage:");
        w.WriteLine("  PortalInstaller patch-deps [--deps <file>] [--version <v>] [--check]");
        w.WriteLine("  PortalInstaller install [--source <dir>] [--app-dir <dir>] [--deps <file>] [--version <v>]");
        w.WriteLine();
        w.WriteLine("patch-deps  Adds NextPVR.ArtworkPortal to NextPVRServer.deps.json (idempotent).");
        w.WriteLine("            Default deps file: /app/NextPVRServer.deps.json, default version: 2.1.2.");
        w.WriteLine("            --check only verifies; exits 0 if already patched, 2 if a patch is needed.");
        w.WriteLine("install     Copies NextPVR.ArtworkPortal.dll from --source (default: current directory)");
        w.WriteLine("            into --app-dir (default: /app) and patches the deps file.");
        w.WriteLine("            The module also needs ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=NextPVR.ArtworkPortal.");
    }

    private static int RunPatchDeps(string[] args, TextWriter stdout, TextWriter stderr)
    {
        var deps = DefaultDepsFile;
        var version = DepsPatcher.DefaultVersion;
        var check = false;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--deps":
                    deps = RequireValue(args, ref i, "--deps", stderr);
                    break;
                case "--version":
                    version = RequireValue(args, ref i, "--version", stderr);
                    break;
                case "--check":
                    check = true;
                    break;
                default:
                    stderr.WriteLine($"error: unknown option '{args[i]}' for patch-deps");
                    return 1;
            }
        }

        if (check)
        {
            if (!File.Exists(deps))
            {
                stderr.WriteLine($"error: NextPVR deps file not found: {deps}");
                return 1;
            }
            var (_, changed) = DepsPatcher.PatchJson(File.ReadAllText(deps), version);
            if (changed)
            {
                stdout.WriteLine($"deps patch needed: {deps} (module {version})");
                return 2;
            }
            stdout.WriteLine($"deps already patched: {deps} (module {version})");
            return 0;
        }

        var patched = DepsPatcher.PatchFile(deps, version);
        stdout.WriteLine(patched
            ? $"Patched {deps} (NextPVR.ArtworkPortal {version})"
            : $"Already patched: {deps} (NextPVR.ArtworkPortal {version})");
        return 0;
    }

    private static int RunInstall(string[] args, TextWriter stdout, TextWriter stderr)
    {
        var source = Directory.GetCurrentDirectory();
        var appDir = DefaultAppDir;
        string? deps = null;
        var version = DepsPatcher.DefaultVersion;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--source":
                    source = RequireValue(args, ref i, "--source", stderr);
                    break;
                case "--app-dir":
                    appDir = RequireValue(args, ref i, "--app-dir", stderr);
                    break;
                case "--deps":
                    deps = RequireValue(args, ref i, "--deps", stderr);
                    break;
                case "--version":
                    version = RequireValue(args, ref i, "--version", stderr);
                    break;
                default:
                    stderr.WriteLine($"error: unknown option '{args[i]}' for install");
                    return 1;
            }
        }

        var sourceDll = Path.Combine(source, DepsPatcher.ModuleDll);
        if (!File.Exists(sourceDll))
            throw new FileNotFoundException($"Module assembly not found in --source: {sourceDll}", sourceDll);

        if (!Directory.Exists(appDir))
            throw new DirectoryNotFoundException($"NextPVR application directory not found: {appDir}");

        if (!File.Exists(Path.Combine(appDir, "NextPVRServer.dll")))
            throw new InvalidOperationException($"NextPVRServer.dll not found in {appDir}; is --app-dir a NextPVR install directory?");

        deps ??= Path.Combine(appDir, "NextPVRServer.deps.json");
        if (!File.Exists(deps))
            throw new FileNotFoundException($"NextPVR deps file not found: {deps}", deps);

        var destDll = Path.Combine(appDir, DepsPatcher.ModuleDll);
        var tmpDll = Path.Combine(appDir, "." + DepsPatcher.ModuleDll + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp");
        try
        {
            File.Copy(sourceDll, tmpDll, overwrite: true);
            File.Move(tmpDll, destDll, overwrite: true);
            if (!OperatingSystem.IsWindows())
            {
                try { File.SetUnixFileMode(destDll, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead); }
                catch { /* best effort */ }
            }
        }
        catch
        {
            try { File.Delete(tmpDll); } catch { /* ignore */ }
            throw;
        }
        stdout.WriteLine($"Installed {destDll}");

        var patched = DepsPatcher.PatchFile(deps, version);
        stdout.WriteLine(patched
            ? $"Patched {deps} (NextPVR.ArtworkPortal {version})"
            : $"Already patched: {deps} (NextPVR.ArtworkPortal {version})");

        if (!HostingStartupEnvLooksSet())
        {
            stdout.WriteLine();
            stdout.WriteLine("WARNING: ASPNETCORE_HOSTINGSTARTUPASSEMBLIES does not include NextPVR.ArtworkPortal.");
            stdout.WriteLine("Set it in the environment that starts NextPVR, then restart NextPVR:");
            stdout.WriteLine("  Docker : ENV ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=NextPVR.ArtworkPortal");
            stdout.WriteLine("  Linux  : export ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=NextPVR.ArtworkPortal");
            stdout.WriteLine("  Windows: set ASPNETCORE_HOSTINGSTARTUPASSEMBLIES=NextPVR.ArtworkPortal");
        }
        else
        {
            stdout.WriteLine("ASPNETCORE_HOSTINGSTARTUPASSEMBLIES includes NextPVR.ArtworkPortal.");
        }

        stdout.WriteLine("Restart NextPVR, then open /artwork-portal/index.html on the NextPVR web server.");
        return 0;
    }

    internal static bool HostingStartupEnvLooksSet(string? raw = null)
    {
        raw ??= Environment.GetEnvironmentVariable("ASPNETCORE_HOSTINGSTARTUPASSEMBLIES");
        if (string.IsNullOrWhiteSpace(raw)) return false;
        return raw.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(name => string.Equals(name, DepsPatcher.ModuleName, StringComparison.OrdinalIgnoreCase));
    }

    private static string RequireValue(string[] args, ref int index, string option, TextWriter stderr)
    {
        if (index + 1 >= args.Length)
            throw new ArgumentException($"missing value for {option}");
        index++;
        return args[index];
    }
}
