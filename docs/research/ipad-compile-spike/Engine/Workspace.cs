using System.Xml.Linq;

namespace IpadCompile;

/// <summary>A repository's files held in memory, by path with forward slashes, as a git tree gives them.</summary>
public sealed class Workspace
{
    private readonly Dictionary<string, string> files = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, string> Files => files;

    /// <summary>Changes one file. Null text deletes it.</summary>
    public void Set(string path, string? text)
    {
        if (text is null)
        {
            files.Remove(path);
        }
        else
        {
            files[path] = text;
        }
    }
}

/// <summary>What a compile needs from a .csproj: the small, common part of it, read without MSBuild.</summary>
/// <param name="Name">The assembly's name.</param>
/// <param name="Path">The .csproj file's path.</param>
/// <param name="Sources">The paths of its C# files.</param>
/// <param name="Projects">The .csproj files it references that are in the workspace.</param>
/// <param name="Unsupported">What this reader saw and does not do, in words for a person.</param>
public sealed record ProjectModel(
    string Name,
    string Path,
    IReadOnlyList<string> Sources,
    IReadOnlyList<string> Projects,
    bool ImplicitUsings,
    bool Nullable,
    bool Unsafe,
    bool IsProgram,
    IReadOnlyList<string> Defines,
    IReadOnlyList<string> Friends,
    IReadOnlyList<string> Unsupported);

/// <summary>
/// Reads projects the way MSBuild would for the common case: the nearest Directory.Build.props, the properties that
/// reach the compiler, every .cs file below the project, project references. It evaluates no conditions, targets,
/// imports or packages; those belong to a real build in the cloud.
/// </summary>
public static class ProjectReader
{
    public static ProjectModel Read(Workspace workspace, string path, Func<string, bool> isHostAssembly)
    {
        var unsupported = new List<string>();
        string folder = Folder(path);
        XElement project = XDocument.Parse(workspace.Files[path]).Root!;
        var properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (string at = folder; ; at = Folder(at))
        {
            if (workspace.Files.TryGetValue(Join(at, "Directory.Build.props"), out string? props))
            {
                Collect(XDocument.Parse(props).Root!, properties);
                break;
            }

            if (at.Length == 0)
            {
                break;
            }
        }

        Collect(project, properties);
        if (project.Descendants("Target").Any())
        {
            unsupported.Add($"{path}: MSBuild targets are not run");
        }

        List<string> projects = [];
        foreach (XElement reference in project.Descendants("ProjectReference"))
        {
            if (reference.Attribute("OutputItemType")?.Value == "Analyzer" ||
                reference.Attribute("ReferenceOutputAssembly")?.Value == "false")
            {
                continue;
            }

            string target = Join(folder, reference.Attribute("Include")!.Value.Replace('\\', '/'));
            string name = System.IO.Path.GetFileNameWithoutExtension(target);
            if (isHostAssembly(name))
            {
                continue; // the app that compiles already has it
            }

            if (!workspace.Files.ContainsKey(target))
            {
                unsupported.Add($"{path}: {name} is not in the workspace");
                continue;
            }

            projects.Add(target);
        }

        foreach (XElement package in project.Descendants("PackageReference"))
        {
            string name = package.Attribute("Include")?.Value ?? "";
            if (!isHostAssembly(name))
            {
                unsupported.Add($"{path}: package {name} is not available here");
            }
        }

        string prefix = folder.Length == 0 ? "" : folder + "/";
        string[] others = workspace.Files.Keys.Where(file => file.EndsWith(".csproj") && file != path).Select(Folder)
            .Where(other => other.StartsWith(prefix, StringComparison.Ordinal) && other != folder).Select(other => other + "/").ToArray();
        string[] sources = workspace.Files.Keys
            .Where(file => file.EndsWith(".cs", StringComparison.Ordinal) && file.StartsWith(prefix, StringComparison.Ordinal) &&
                           !file[prefix.Length..].StartsWith("bin/") && !file[prefix.Length..].StartsWith("obj/") &&
                           !others.Any(other => file.StartsWith(other, StringComparison.Ordinal)))
            .Order(StringComparer.Ordinal).ToArray();

        string Get(string name, string fallback) => properties.GetValueOrDefault(name, fallback);
        return new ProjectModel(
            Get("AssemblyName", System.IO.Path.GetFileNameWithoutExtension(path)), path, sources, projects,
            Get("ImplicitUsings", "disable") is "enable" or "true", Get("Nullable", "disable") == "enable",
            Get("AllowUnsafeBlocks", "false") == "true", Get("OutputType", "Library") is "Exe" or "WinExe",
            Get("DefineConstants", "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(define => !define.StartsWith('$')).ToArray(),
            project.Descendants("InternalsVisibleTo").Select(friend => friend.Attribute("Include")!.Value).ToArray(),
            unsupported);
    }

    private static void Collect(XElement root, Dictionary<string, string> properties)
    {
        foreach (XElement property in root.Elements("PropertyGroup").Where(group => group.Attribute("Condition") is null).Elements())
        {
            properties[property.Name.LocalName] = property.Value.Trim();
        }
    }

    public static string Folder(string path) => path.LastIndexOf('/') is var slash and >= 0 ? path[..slash] : "";

    public static string Join(string folder, string relative)
    {
        var parts = new List<string>(folder.Split('/', StringSplitOptions.RemoveEmptyEntries));
        foreach (string part in relative.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == "..")
            {
                parts.RemoveAt(parts.Count - 1);
            }
            else if (part != ".")
            {
                parts.Add(part);
            }
        }

        return string.Join('/', parts);
    }
}
