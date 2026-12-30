using System.Text.Json.Serialization;
using ScratchGround.Kit;

namespace ScratchGround.Designer.Persistence;

/// <summary>What the desktop Designer remembers between runs, besides the recent projects.</summary>
internal sealed record DesignerSettings
{
    /// <summary>Light, dark, or whichever Windows asks for.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<KitThemePreference>))]
    public KitThemePreference Theme { get; init; } = KitThemePreference.System;

    /// <summary>The settings file: beside the recent projects unless a path is given.</summary>
    internal static KitSettingsStore<DesignerSettings> OpenStore(string? path = null) => new(
        path ?? Path.Combine(Path.GetDirectoryName(new RecentProjectsStore().StoragePath)!, "settings.json"),
        DesignerSettingsJson.Default.DesignerSettings, static () => new DesignerSettings());
}

[JsonSerializable(typeof(DesignerSettings))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal sealed partial class DesignerSettingsJson : JsonSerializerContext;
