namespace ScratchGround.Designer.Model;

/// <summary>A named artboard size, in logical units (DIPs), for checking a scene at common screen sizes.</summary>
internal sealed record ArtboardPreset(string Name, float Width, float Height)
{
    public string Label => $"{Width:0}x{Height:0}";

    public string Action => $"preset:{Width:0}x{Height:0}";
}

/// <summary>
/// The sizes the Sizes panel offers and checks. They live in the Designer, not the library: an app's own tests pick
/// the sizes that matter to it.
/// </summary>
internal static class ArtboardPresets
{
    public static IReadOnlyList<ArtboardPreset> All { get; } =
    [
        new("Small phone", 320, 640),
        new("Phone", 390, 844),
        new("Phone on its side", 844, 390),
        new("Tablet", 820, 1180),
        new("Desktop", 1280, 800)
    ];
}

/// <summary>What <see cref="Preview.PreviewComposer.CheckSizes"/> found at one size.</summary>
internal sealed record SizeCheckResult(ArtboardPreset Preset, int Overflows, int Warnings, string? Error);
