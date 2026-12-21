using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace NextPVR.ArtworkPortal.Installer;

/// <summary>
/// Adds NextPVR.ArtworkPortal to NextPVRServer.deps.json so ASP.NET Core's
/// HostingStartup loader (ASPNETCORE_HOSTINGSTARTUPASSEMBLIES) can find the module assembly.
/// Idempotent: re-running only changes what is missing or stale.
/// </summary>
public static class DepsPatcher
{
    public const string ModuleName = "NextPVR.ArtworkPortal";
    public const string ModuleDll = ModuleName + ".dll";
    public const string ServerName = "NextPVRServer";
    public const string DefaultVersion = "2.1.1";

    private static readonly Regex VersionPattern = new(@"^[0-9A-Za-z][0-9A-Za-z.+-]*$", RegexOptions.Compiled);
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static bool PatchFile(string depsPath, string version = DefaultVersion)
    {
        if (!File.Exists(depsPath))
            throw new FileNotFoundException($"NextPVR deps file not found: {depsPath}", depsPath);

        var json = File.ReadAllText(depsPath);
        var (patched, changed) = PatchJson(json, version);
        if (!changed) return false;

        var dir = Path.GetDirectoryName(Path.GetFullPath(depsPath)) ?? ".";
        var tmp = Path.Combine(dir, $".{Path.GetFileName(depsPath)}.portal-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(tmp, patched, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tmp, depsPath, overwrite: true);
        }
        catch
        {
            try { File.Delete(tmp); } catch { /* ignore */ }
            throw;
        }
        return true;
    }

    public static (string Json, bool Changed) PatchJson(string json, string version = DefaultVersion)
    {
        if (string.IsNullOrWhiteSpace(version) || !VersionPattern.IsMatch(version))
            throw new ArgumentException($"Invalid module version: '{version}'", nameof(version));

        JsonObject root;
        try
        {
            var node = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
            });
            root = node as JsonObject
                ?? throw new InvalidOperationException("NextPVR deps file root is not a JSON object.");
        }
        catch (JsonException e)
        {
            throw new InvalidOperationException($"NextPVR deps file is not valid JSON: {e.Message}", e);
        }

        if (root["targets"] is not JsonObject targets)
            throw new InvalidOperationException("NextPVR deps file has no 'targets' object.");
        if (root["libraries"] is not JsonObject libraries)
            throw new InvalidOperationException("NextPVR deps file has no 'libraries' object.");

        var changed = false;
        var entryKey = $"{ModuleName}/{version}";
        var depsUpdatedForTarget = 0;

        foreach (var (targetName, targetNode) in targets.ToList())
        {
            if (targetNode is not JsonObject target) continue;

            var serverKey = target.Select(kv => kv.Key)
                .FirstOrDefault(k => k == ServerName || k.StartsWith(ServerName + "/", StringComparison.Ordinal));
            if (serverKey == null) continue;
            if (target[serverKey] is not JsonObject serverEntry) continue;

            depsUpdatedForTarget++;

            if (serverEntry["dependencies"] is not JsonObject deps)
            {
                deps = new JsonObject();
                serverEntry["dependencies"] = deps;
                changed = true;
            }
            var existingDep = deps[ModuleName];
            if (existingDep == null || existingDep.GetValueKind() != JsonValueKind.String
                || existingDep.GetValue<string>() != version)
            {
                deps[ModuleName] = version;
                changed = true;
            }

            // Remove stale module versions from this target.
            foreach (var key in target.Select(kv => kv.Key)
                         .Where(k => k.StartsWith(ModuleName + "/", StringComparison.Ordinal) && k != entryKey)
                         .ToList())
            {
                target.Remove(key);
                changed = true;
            }

            if (target[entryKey] is not JsonObject modEntry)
            {
                modEntry = new JsonObject();
                target[entryKey] = modEntry;
                changed = true;
            }
            if (modEntry["runtime"] is not JsonObject runtime)
            {
                runtime = new JsonObject();
                modEntry["runtime"] = runtime;
                changed = true;
            }
            foreach (var key in runtime.Select(kv => kv.Key).Where(k => k != ModuleDll).ToList())
            {
                runtime.Remove(key);
                changed = true;
            }
            if (runtime[ModuleDll] is not JsonObject)
            {
                runtime[ModuleDll] = new JsonObject();
                changed = true;
            }
            _ = targetName;
        }

        if (depsUpdatedForTarget == 0)
            throw new InvalidOperationException($"No '{ServerName}' entry found in deps 'targets'; unsupported NextPVRServer.deps.json layout.");

        // Remove stale module libraries.
        foreach (var key in libraries.Select(kv => kv.Key)
                     .Where(k => k.StartsWith(ModuleName + "/", StringComparison.Ordinal) && k != entryKey)
                     .ToList())
        {
            libraries.Remove(key);
            changed = true;
        }

        if (libraries[entryKey] is not JsonObject lib)
        {
            lib = new JsonObject();
            libraries[entryKey] = lib;
            changed = true;
        }
        if (lib["type"] is not JsonValue typeVal || typeVal.GetValueKind() != JsonValueKind.String || typeVal.GetValue<string>() != "project")
        {
            lib["type"] = "project";
            changed = true;
        }
        if (lib["serviceable"] is not JsonValue svcVal || svcVal.GetValueKind() != JsonValueKind.False)
        {
            lib["serviceable"] = false;
            changed = true;
        }
        if (lib["sha512"] is not JsonValue shaVal || shaVal.GetValueKind() != JsonValueKind.String || shaVal.GetValue<string>() != "")
        {
            lib["sha512"] = "";
            changed = true;
        }

        if (!changed) return (json, false);
        return (root.ToJsonString(WriteOptions) + "\n", true);
    }
}
