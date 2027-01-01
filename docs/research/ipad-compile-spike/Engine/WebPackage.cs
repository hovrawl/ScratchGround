using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace IpadCompile;

/// <summary>
/// Makes a web app's whole upload from a compiled app, with no SDK: a copy of the shell (Template), the app's own
/// assemblies and page files put in, and the list the browser loads from rewritten. Cloudflare takes the result as it is.
/// </summary>
public static class WebPackage
{
    /// <param name="shell">The shell's publish folder as a zip.</param>
    /// <param name="build">The app. Its last assembly is the program.</param>
    /// <param name="pages">Page files of the app's own (its wwwroot), which win over the shell's.</param>
    public static Dictionary<string, byte[]> Make(Stream shell, BuildResult build, IReadOnlyDictionary<string, byte[]> pages)
    {
        var site = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using (var zip = new ZipArchive(shell, ZipArchiveMode.Read, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in zip.Entries.Where(entry => entry.Name.Length > 0))
            {
                using Stream stream = entry.Open();
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                site[entry.FullName.TrimStart('.', '/')] = copy.ToArray();
            }
        }

        const string Loader = "_framework/dotnet.js", Start = "/*json-start*/", End = "/*json-end*/";
        string loader = Encoding.UTF8.GetString(site[Loader]);
        int from = loader.IndexOf(Start, StringComparison.Ordinal) + Start.Length, to = loader.IndexOf(End, StringComparison.Ordinal);
        JsonNode config = JsonNode.Parse(loader[from..to])!;
        JsonArray assemblies = config["resources"]!["assembly"]!.AsArray();
        JsonNode placeholder = assemblies.Single(entry => (string)entry!["virtualPath"]! == "Shell.dll")!;
        site.Remove($"_framework/{(string)placeholder["name"]!}");
        assemblies.Remove(placeholder);
        foreach (CompiledAssembly compiled in build.Assemblies)
        {
            byte[] hash = SHA256.HashData(compiled.Pe);
            string name = $"{compiled.Name}.{Convert.ToHexStringLower(hash.AsSpan(0, 5))}.dll";
            site[$"_framework/{name}"] = compiled.Pe;
            assemblies.Add(new JsonObject
            {
                ["virtualPath"] = $"{compiled.Name}.dll",
                ["name"] = name,
                ["hash"] = $"sha256-{Convert.ToBase64String(hash)}",
                ["cache"] = "force-cache",
            });
        }

        config["mainAssemblyName"] = build.Assemblies[^1].Name;
        // Caches go by this, so it has to change whenever the app does.
        config["resources"]!["hash"] = $"sha256-{Convert.ToBase64String(SHA256.HashData(build.Assemblies.SelectMany(a => SHA256.HashData(a.Pe)).ToArray()))}";
        site[Loader] = Encoding.UTF8.GetBytes(loader[..from] + config.ToJsonString() + loader[to..]);
        foreach ((string path, byte[] bytes) in pages)
        {
            site[path] = bytes;
        }

        return site;
    }

    /// <summary>The list Cloudflare's upload starts with: every file's address, size and a hash of 32 hex digits. It
    /// answers with the ones it doesn't have yet, so a later upload sends little more than the app's own assemblies.</summary>
    public static JsonObject Manifest(IReadOnlyDictionary<string, byte[]> site)
    {
        var manifest = new JsonObject();
        foreach ((string path, byte[] bytes) in site.OrderBy(file => file.Key, StringComparer.Ordinal))
        {
            manifest["/" + path] = new JsonObject { ["hash"] = Convert.ToHexStringLower(SHA256.HashData(bytes).AsSpan(0, 16)), ["size"] = bytes.Length };
        }

        return new JsonObject { ["manifest"] = manifest };
    }
}
