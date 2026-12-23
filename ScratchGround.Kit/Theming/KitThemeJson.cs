using System.Text;
using System.Text.Json;

namespace ScratchGround.Kit;

/// <summary>
/// Reads and writes themes as JSON palettes, so a person can add their own without a build:
/// <code>
/// { "name": "My Mocha", "base": "Catppuccin Mocha", "dark": true, "type": "compact", "family": "Cascadia Code",
///   "colors": { "Window": "#11111b", "Accent": "#89b4fa" } }
/// </code>
/// </summary>
/// <remarks>
/// <para>
/// <c>name</c> is required. <c>base</c> names the theme the palette starts from (the Light theme when left out);
/// every colour it doesn't set comes from there. <c>dark</c> defaults to the base's; Passenger Scratch's
/// <c>light</c> is read too. <c>type</c> is <c>comfortable</c> or <c>compact</c>, and <c>family</c> changes the font
/// of every style. <c>colors</c> takes slot names from <see cref="KitTheme.Slots"/>, ignoring case, as
/// <c>#rrggbb</c> or <c>#rrggbbaa</c>. Unknown names and colours that don't read are skipped.
/// </para>
/// <para>Comments and trailing commas are allowed. Reading uses <see cref="JsonDocument"/>, so it is trim and
/// Native AOT safe.</para>
/// </remarks>
public static class KitThemeJson
{
    private static readonly JsonDocumentOptions Lenient = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    /// <summary>The theme a palette describes; null when the text isn't JSON or has no name.</summary>
    /// <param name="json">The palette's text.</param>
    /// <param name="bases">The themes <c>base</c> can name; <see cref="KitThemes.BuiltIn"/> when not given.</param>
    public static KitTheme? Parse(string json, IReadOnlyList<KitTheme>? bases = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using JsonDocument document = JsonDocument.Parse(json, Lenient);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Text(root, "name") is not { Length: > 0 } name)
            {
                return null;
            }

            KitTheme theme = (KitThemes.Find(Text(root, "base"), bases ?? KitThemes.BuiltIn) ?? KitThemes.Light) with { Name = name };
            if (Flag(root, "dark") is bool dark)
            {
                theme = theme with { IsDark = dark };
            }
            else if (Flag(root, "light") is bool light)
            {
                theme = theme with { IsDark = !light };
            }

            KitTypeScale type = Text(root, "type")?.ToLowerInvariant() switch
            {
                "compact" => KitTypeScale.Compact(theme.Type.Family),
                "comfortable" => KitTypeScale.Comfortable(theme.Type.Family),
                _ => theme.Type,
            };
            if (Text(root, "family") is { Length: > 0 } family && !string.IsNullOrWhiteSpace(family))
            {
                type = type.WithFamily(family);
            }

            theme = theme with { Type = type };
            if (root.TryGetProperty("colors", out JsonElement colors) && colors.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty entry in colors.EnumerateObject())
                {
                    if (entry.Value.ValueKind == JsonValueKind.String
                        && KitColors.Parse(entry.Value.GetString()) is { } color
                        && FindSlot(entry.Name) is { } slot)
                    {
                        theme = slot.Write(theme, color);
                    }
                }
            }

            return theme;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>A palette with every colour of <paramref name="theme"/>, which <see cref="Parse"/> reads back to the
    /// same colours. The type scale is written as its family, and as <c>comfortable</c> or <c>compact</c> when it is
    /// one of those unchanged; other changes to it are not kept.</summary>
    public static string Write(KitTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("name", theme.Name);
            writer.WriteBoolean("dark", theme.IsDark);
            writer.WriteString("family", theme.Type.Family);
            if (theme.Type == KitTypeScale.Compact(theme.Type.Family))
            {
                writer.WriteString("type", "compact");
            }
            else if (theme.Type == KitTypeScale.Comfortable(theme.Type.Family))
            {
                writer.WriteString("type", "comfortable");
            }

            writer.WriteStartObject("colors");
            foreach (KitThemeSlot slot in KitTheme.Slots)
            {
                writer.WriteString(slot.Name, KitColors.ToHex(slot.Read(theme)));
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>The built-in themes, then every <c>*.json</c> palette in <paramref name="folder"/> in name order. A
    /// palette with a built-in's name replaces it. A folder that is missing or can't be read adds nothing.</summary>
    public static IReadOnlyList<KitTheme> LoadFolder(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        List<KitTheme> themes = [.. KitThemes.BuiltIn];
        try
        {
            if (!Directory.Exists(folder))
            {
                return themes;
            }

            foreach (string file in Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.OrdinalIgnoreCase))
            {
                if (Parse(File.ReadAllText(file), themes) is { } theme)
                {
                    themes.RemoveAll(existing => string.Equals(existing.Name, theme.Name, StringComparison.OrdinalIgnoreCase));
                    themes.Add(theme);
                }
            }
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            // An unreadable folder or file adds what was read before it.
        }

        return themes;
    }

    private static KitThemeSlot? FindSlot(string name)
    {
        foreach (KitThemeSlot slot in KitTheme.Slots)
        {
            if (string.Equals(slot.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return slot;
            }
        }

        return null;
    }

    private static string? Text(JsonElement root, string key) =>
        root.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool? Flag(JsonElement root, string key) =>
        root.TryGetProperty(key, out JsonElement value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;
}
