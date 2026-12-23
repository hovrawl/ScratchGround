using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace ScratchGround.Kit;

/// <summary>
/// An app's settings kept as one JSON file in the user's app data folder: read once at start, written whole and
/// atomically (a temporary file renamed over the old one), with a version number so an older file can be brought up
/// to date.
/// </summary>
/// <remarks>
/// <para>The file holds <c>{"version": 2, "settings": { ... }}</c>. Pass a <see cref="JsonTypeInfo{T}"/> from a
/// <c>JsonSerializerContext</c>, so it stays trim and AOT safe. A file that can't be read is set aside as
/// <c>settings.json.bad</c>, and <see cref="Load"/> gives the defaults, so a broken file never stops the app.</para>
/// <para>The Bar, the Dock, the Emoter, the Visualiser, the Library and Passenger Scratch each wrote this same
/// load-and-save code, most without the atomic write.</para>
/// </remarks>
/// <typeparam name="T">The settings type.</typeparam>
public sealed class KitSettingsStore<T>
    where T : class
{
    private readonly JsonTypeInfo<T> typeInfo;
    private readonly Func<T> defaults;
    private readonly Func<JsonNode, int, JsonNode>? upgrade;

    /// <summary>Creates a store for a file at a given path.</summary>
    /// <param name="path">The settings file.</param>
    /// <param name="typeInfo">The settings type's JSON metadata, from a source-generated context.</param>
    /// <param name="defaults">Makes the settings to use when there is no file or it can't be read.</param>
    /// <param name="version">The version this build writes; 1 or more.</param>
    /// <param name="upgrade">Brings an older file's settings node up to <paramref name="version"/>, given the node
    /// and the file's version; null when there is nothing to upgrade.</param>
    public KitSettingsStore(string path, JsonTypeInfo<T> typeInfo, Func<T> defaults, int version = 1,
        Func<JsonNode, int, JsonNode>? upgrade = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);
        Path = System.IO.Path.GetFullPath(path);
        this.typeInfo = typeInfo ?? throw new ArgumentNullException(nameof(typeInfo));
        this.defaults = defaults ?? throw new ArgumentNullException(nameof(defaults));
        Version = version;
        this.upgrade = upgrade;
    }

    /// <summary>The settings file's full path.</summary>
    public string Path { get; }

    /// <summary>The version this build writes.</summary>
    public int Version { get; }

    /// <summary>The path an app's settings go to: <c>settings.json</c> in a folder named for the app under the
    /// user's app data folder (on Windows, %APPDATA%).</summary>
    /// <param name="appName">The app's folder name, such as "HomeSpace.Dock".</param>
    /// <param name="fileName">The file's name.</param>
    public static string DefaultPath(string appName, string fileName = "settings.json")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appName);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        if (appName.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 || appName is "." or "..")
        {
            throw new ArgumentException("The app name must be a plain folder name.", nameof(appName));
        }

        string root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolderOption.Create);
        if (string.IsNullOrEmpty(root))
        {
            root = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        }

        return System.IO.Path.Combine(root, appName, fileName);
    }

    /// <summary>Reads the settings, upgrading an older file; gives the defaults when there is no file, and sets a
    /// file that can't be read aside first.</summary>
    public T Load()
    {
        if (!File.Exists(Path))
        {
            return defaults();
        }

        try
        {
            return Parse(File.ReadAllText(Path, Encoding.UTF8)) ?? defaults();
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or IOException or
                                              UnauthorizedAccessException or NotSupportedException)
        {
            SetAside();
            return defaults();
        }
    }

    /// <summary>Writes the settings whole: to a temporary file beside the real one, which then replaces it, so a
    /// crash mid-write leaves the old file.</summary>
    /// <param name="settings">The settings to write.</param>
    public void Save(T settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string json = Write(settings);
        string folder = System.IO.Path.GetDirectoryName(Path)!;
        Directory.CreateDirectory(folder);
        string temp = Path + ".tmp";
        File.WriteAllText(temp, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temp, Path, overwrite: true);
    }

    /// <summary>Reads settings from the file's JSON text; null for a file with no settings.</summary>
    /// <exception cref="JsonException">The text isn't a settings file.</exception>
    /// <exception cref="InvalidDataException">The file is from a newer version of the app.</exception>
    public T? Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        JsonNode? root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip,
        });
        if (root is not JsonObject file || file["settings"] is not JsonNode settings)
        {
            throw new JsonException("A settings file is an object with a \"settings\" member.");
        }

        int version = file["version"] is JsonValue value && value.TryGetValue(out int number) ? number : 1;
        if (version > Version)
        {
            throw new InvalidDataException($"The settings are version {version}; this app reads up to {Version}.");
        }

        if (version < Version && upgrade is not null)
        {
            settings = upgrade(settings.DeepClone(), version);
        }

        return settings.Deserialize(typeInfo);
    }

    /// <summary>The file's JSON text for some settings, indented.</summary>
    public string Write(T settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var file = new JsonObject
        {
            ["version"] = Version,
            ["settings"] = JsonSerializer.SerializeToNode(settings, typeInfo),
        };
        return file.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
    }

    private void SetAside()
    {
        try
        {
            File.Move(Path, Path + ".bad", overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Leave it; the defaults still load.
        }
    }
}
