namespace ScratchGround.Testing;

/// <summary>How a <see cref="WindowsApp"/> opens its window.</summary>
public sealed record WindowsOptions
{
    /// <summary>The window's width in logical units (DIPs), or null for the app's own size.</summary>
    public float? Width { get; init; }

    /// <summary>The window's height in logical units (DIPs), or null for the app's own size.</summary>
    public float? Height { get; init; }

    /// <summary>The system's light or dark choice, as the app sees it, whatever this computer is set to.</summary>
    public UiColorScheme ColorScheme { get; init; } = UiColorScheme.Light;
}
