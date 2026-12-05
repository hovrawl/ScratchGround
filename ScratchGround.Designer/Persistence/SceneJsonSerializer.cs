using System.Text.Json;
using System.Text.Json.Serialization;
using ScratchGround.Designer.Model;

namespace ScratchGround.Designer.Persistence;

public sealed record SceneLoadResult(bool Succeeded, SceneDocument? Document, string? Error = null)
{
    public static SceneLoadResult Ok(SceneDocument document) => new(true, document);
    public static SceneLoadResult Fail(string error) => new(false, null, error);
}

public static class SceneJsonSerializer
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static string Serialize(SceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        SceneDocument normalized = document with { SchemaVersion = SceneDocument.CurrentSchemaVersion };
        return JsonSerializer.Serialize(normalized, SerializerOptions);
    }

    public static SceneLoadResult Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return SceneLoadResult.Fail("Scene JSON is empty.");
        }

        try
        {
            SceneDocument? doc = JsonSerializer.Deserialize<SceneDocument>(json, SerializerOptions);
            if (doc is null)
            {
                return SceneLoadResult.Fail("Scene JSON deserialized to null.");
            }

            if (doc.SchemaVersion != SceneDocument.CurrentSchemaVersion)
            {
                return SceneLoadResult.Fail(
                    $"Unsupported scene schemaVersion '{doc.SchemaVersion}'. Expected {SceneDocument.CurrentSchemaVersion}.");
            }

            if (doc.Artboard is null || !float.IsFinite(doc.Artboard.Width) || !float.IsFinite(doc.Artboard.Height) ||
                doc.Artboard.Width <= 0f || doc.Artboard.Height <= 0f)
            {
                return SceneLoadResult.Fail("Scene artboard dimensions must be finite positive numbers.");
            }

            SceneDocument sanitized = doc with
            {
                Name = string.IsNullOrWhiteSpace(doc.Name) ? "UntitledScene" : doc.Name.Trim(),
                RootNodes = doc.RootNodes ?? Array.Empty<SceneNode>(),
                Overlays = doc.Overlays ?? Array.Empty<SceneOverlay>(),
                States = doc.States ?? Array.Empty<SceneStateVariable>(),
                Rules = doc.Rules ?? Array.Empty<InteractionRule>(),
                Animations = doc.Animations ?? Array.Empty<AnimationTrackSpec>(),
                SurfaceAnimations = doc.SurfaceAnimations ?? Array.Empty<SurfaceAnimationSpec>(),
                Shapes = doc.Shapes ?? Array.Empty<CustomShapeSpec>()
            };

            return SceneLoadResult.Ok(sanitized);
        }
        catch (JsonException ex)
        {
            return SceneLoadResult.Fail($"Invalid scene JSON: {ex.Message}");
        }
        catch (Exception ex)
        {
            return SceneLoadResult.Fail($"Could not load scene: {ex.Message}");
        }
    }

    public static void SaveToFile(string filePath, SceneDocument document)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(document);
        string json = Serialize(document);
        File.WriteAllText(filePath, json);
    }

    public static SceneLoadResult LoadFromFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return SceneLoadResult.Fail("File path is empty.");
        }

        if (!File.Exists(filePath))
        {
            return SceneLoadResult.Fail($"Scene file not found: '{filePath}'.");
        }

        try
        {
            string json = File.ReadAllText(filePath);
            return Deserialize(json);
        }
        catch (Exception ex)
        {
            return SceneLoadResult.Fail($"Failed to read scene file: {ex.Message}");
        }
    }
}
