namespace ScratchGround.Testing;

/// <summary>The screen a <see cref="HeadlessApp"/> starts on.</summary>
/// <param name="Width">The canvas's width in logical units (DIPs).</param>
/// <param name="Height">The canvas's height in logical units (DIPs).</param>
public sealed record HeadlessOptions(float Width = 1280, float Height = 800)
{
    /// <summary>Physical pixels per logical unit: 1 on a standard screen, 2 or 3 on most phones.</summary>
    public float PixelRatio { get; init; } = 1;

    /// <summary>The system's light or dark choice, as the app sees it in <see cref="UiBuilder.Appearance"/>.</summary>
    public UiColorScheme ColorScheme { get; init; } = UiColorScheme.Unknown;
}

/// <summary>Modifier keys held during input.</summary>
[Flags]
public enum HeadlessModifiers
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary>Shift.</summary>
    Shift = 1,

    /// <summary>Ctrl.</summary>
    Control = 2,

    /// <summary>Alt, or Option on a Mac keyboard.</summary>
    Alt = 4,

    /// <summary>The Windows key, or Command on a Mac keyboard.</summary>
    Meta = 8
}
