using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScratchGround.Mcp;

/// <summary>The project's own list of what the server may start: <c>scratchground-apps.json</c>. Nothing else can be
/// started, whatever the assistant asks for.</summary>
internal sealed class AppsFile
{
    internal const string Name = "scratchground-apps.json";

    /// <summary>The apps, by the name the assistant uses.</summary>
    public Dictionary<string, AppEntry> Apps { get; init; } = [];

    /// <summary>The folder paths in it are relative to.</summary>
    [JsonIgnore]
    public string Folder { get; private init; } = Environment.CurrentDirectory;

    internal static AppsFile Read(string path)
    {
        path = Path.GetFullPath(path);
        string folder = Path.GetDirectoryName(path)!;
        if (!File.Exists(path))
        {
            return new AppsFile { Folder = folder };
        }

        AppsFile read = JsonSerializer.Deserialize(File.ReadAllText(path), AppsJson.Default.AppsFile) ??
            throw new InvalidDataException($"{path} is empty.");
        foreach ((string name, AppEntry app) in read.Apps)
        {
            if (app.Site is null == app.Run is null)
            {
                throw new InvalidDataException($"In {path}, '{name}' needs either \"site\" (a web app) or \"run\" (a program).");
            }
        }

        return new AppsFile { Apps = read.Apps, Folder = folder };
    }
}

/// <summary>One app: a web app's site, or a program that connects by itself.</summary>
internal sealed record AppEntry
{
    /// <summary>A web app's published <c>wwwroot</c> folder, or the address of its running site.</summary>
    public string? Site { get; init; }

    /// <summary>The id of the web app's canvas.</summary>
    public string Canvas { get; init; } = "app";

    /// <summary>The page to open within the site.</summary>
    public string Page { get; init; } = "";

    /// <summary>Whether the browser shows on the desktop, to watch.</summary>
    public bool Show { get; init; }

    /// <summary>A program to run, such as <c>dotnet</c>.</summary>
    public string? Run { get; init; }

    /// <summary>The program's arguments.</summary>
    public string[] Arguments { get; init; } = [];
}

[JsonSerializable(typeof(AppsFile))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
internal sealed partial class AppsJson : JsonSerializerContext;
