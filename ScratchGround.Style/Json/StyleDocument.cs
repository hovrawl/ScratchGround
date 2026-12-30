using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScratchGround.Style;

/// <summary>One line of a style file's bake list: a component in a role, in some states and sizes.</summary>
/// <param name="Recipe">The component.</param>
/// <param name="Role">Its colour role.</param>
/// <param name="States">The states to paint; each becomes its own frame.</param>
/// <param name="Sizes">The size classes to paint; each becomes its own frame.</param>
public sealed record StyleFrameEntry(
    StyleRecipeKind Recipe,
    StyleRole Role,
    IReadOnlyList<StyleState> States,
    IReadOnlyList<StyleSizeClass> Sizes);

/// <summary>
/// A style file (<c>.sgstyle.json</c>): a theme and the list of frames to paint from it, at each pixel density.
/// </summary>
/// <remarks>
/// The file is data, not code: changing a theme number or adding a line restyles every screen that names the frames,
/// with no screen changed. Read and write it with <see cref="StyleJson"/>.
/// </remarks>
/// <param name="Version">The file format's version; <see cref="CurrentVersion"/> when written by this library.</param>
/// <param name="Theme">The theme.</param>
/// <param name="Scales">The pixel densities to paint for, such as 1, 2 and 3.</param>
/// <param name="Frames">What to paint.</param>
public sealed record StyleDocument(
    int Version,
    StyleTheme Theme,
    IReadOnlyList<float> Scales,
    IReadOnlyList<StyleFrameEntry> Frames)
{
    /// <summary>The format version this library writes.</summary>
    public const int CurrentVersion = 1;

    /// <summary>Every frame the document asks for, one key per state and size of each line, in file order.</summary>
    /// <returns>The keys; a key listed twice appears once.</returns>
    public IReadOnlyList<StyleFrameKey> FrameKeys()
    {
        var keys = new List<StyleFrameKey>();
        var seen = new HashSet<StyleFrameKey>();
        foreach (StyleFrameEntry entry in Frames)
        {
            foreach (StyleState state in entry.States)
            {
                foreach (StyleSizeClass size in entry.Sizes)
                {
                    var key = new StyleFrameKey(entry.Recipe, entry.Role, state, size);
                    if (seen.Add(key))
                    {
                        keys.Add(key);
                    }
                }
            }
        }

        return keys;
    }

    /// <summary>A document with the storybook theme and one line per component, for a starting point.</summary>
    public static StyleDocument Starter { get; } = new(CurrentVersion, StyleTheme.Storybook, [1, 2],
    [
        new(StyleRecipeKind.Button, StyleRole.AccentGreen, [StyleState.Normal, StyleState.Pressed, StyleState.Disabled], [StyleSizeClass.Medium]),
        new(StyleRecipeKind.Button, StyleRole.NeutralDark, [StyleState.Normal, StyleState.Pressed, StyleState.Disabled], [StyleSizeClass.Medium]),
        new(StyleRecipeKind.Button, StyleRole.Fire, [StyleState.Normal, StyleState.Pressed, StyleState.Disabled], [StyleSizeClass.Medium]),
        new(StyleRecipeKind.Panel, StyleRole.NeutralDark, [StyleState.Normal], [StyleSizeClass.Medium]),
        new(StyleRecipeKind.Tab, StyleRole.NeutralDark, [StyleState.Normal], [StyleSizeClass.Small]),
        new(StyleRecipeKind.Tab, StyleRole.Water, [StyleState.Selected], [StyleSizeClass.Small]),
        new(StyleRecipeKind.RoundBadge, StyleRole.Fire, [StyleState.Normal], [StyleSizeClass.Small]),
        new(StyleRecipeKind.DiamondBadge, StyleRole.Light, [StyleState.Normal], [StyleSizeClass.Small]),
        new(StyleRecipeKind.Ribbon, StyleRole.Shadow, [StyleState.Normal], [StyleSizeClass.Medium]),
        new(StyleRecipeKind.BarBody, StyleRole.Fire, [StyleState.Normal], [StyleSizeClass.Small]),
    ]);
}

/// <summary>Reads and writes <see cref="StyleDocument"/>s as JSON, with source-generated serialisation (trim and AOT safe).</summary>
/// <remarks>Colours are written as <c>#RRGGBB</c>, or <c>#RRGGBBAA</c> when not opaque; enums as their names.</remarks>
public static class StyleJson
{
    /// <summary>Writes a document as indented JSON.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The JSON text, ending with a new line.</returns>
    public static string Write(StyleDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return JsonSerializer.Serialize(document, StyleJsonContext.Default.StyleDocument) + "\n";
    }

    /// <summary>Reads a document.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The document.</returns>
    /// <exception cref="JsonException">The text is not a style document, or is from a newer format version.</exception>
    public static StyleDocument Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        StyleDocument document = JsonSerializer.Deserialize(json, StyleJsonContext.Default.StyleDocument)
            ?? throw new JsonException("The file is empty.");
        if (document.Version > StyleDocument.CurrentVersion)
        {
            throw new JsonException(
                $"The style file is format version {document.Version}; this library reads up to {StyleDocument.CurrentVersion}.");
        }

        if (document.Theme is null || document.Scales is null || document.Frames is null)
        {
            throw new JsonException("A style file needs a theme, scales and frames.");
        }

        return document;
    }
}

/// <summary>Writes a <see cref="DrawColor"/> as <c>#RRGGBB</c> or <c>#RRGGBBAA</c>.</summary>
internal sealed class HexColorJsonConverter : JsonConverter<DrawColor>
{
    public override DrawColor Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string text = reader.GetString() ?? throw new JsonException("A colour must be a string such as #1B2340.");
        ReadOnlySpan<char> hex = text.AsSpan().TrimStart('#');
        if ((hex.Length != 6 && hex.Length != 8) ||
            !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint value))
        {
            throw new JsonException($"'{text}' is not a colour; write #RRGGBB or #RRGGBBAA.");
        }

        if (hex.Length == 6)
        {
            value = (value << 8) | 0xFF;
        }

        return new DrawColor(((value >> 24) & 0xFF) / 255f, ((value >> 16) & 0xFF) / 255f, ((value >> 8) & 0xFF) / 255f,
            (value & 0xFF) / 255f);
    }

    public override void Write(Utf8JsonWriter writer, DrawColor value, JsonSerializerOptions options)
    {
        static int Byte(float channel) => (int)MathF.Round(Math.Clamp(channel, 0, 1) * 255);
        int a = Byte(value.A);
        writer.WriteStringValue(a == 255
            ? $"#{Byte(value.R):X2}{Byte(value.G):X2}{Byte(value.B):X2}"
            : $"#{Byte(value.R):X2}{Byte(value.G):X2}{Byte(value.B):X2}{a:X2}");
    }
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    Converters = [typeof(HexColorJsonConverter)])]
[JsonSerializable(typeof(StyleDocument))]
internal sealed partial class StyleJsonContext : JsonSerializerContext;
