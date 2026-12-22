namespace ScratchGround;

/// <summary>
/// The size a description is laid out at: the window, canvas or artboard, in logical units (DIPs), with the number
/// of device pixels per DIP. Read it in <c>Describe</c> from <see cref="UiBuilder.Viewport"/> to switch layouts at a
/// size, for example a side rail when wide and a stacked column when narrow.
/// </summary>
/// <remarks>
/// Every host sets it before each <c>Describe</c>: the Windows host from the window's size and DPI, the browser host
/// from the canvas's CSS size and <c>devicePixelRatio</c>. The Designer sets it from the artboard or the size being
/// checked. In tests, set <see cref="UiBuilder.Viewport"/> before describing. Switch on width rather than orientation
/// where you can: a desktop window can be tall, and a tablet on its side is wide.
/// </remarks>
/// <param name="Width">The width in DIPs.</param>
/// <param name="Height">The height in DIPs.</param>
/// <param name="Scale">Device pixels per DIP: 1 at 96 DPI or 100% zoom, 2 on most phones.</param>
public readonly record struct UiViewport(float Width, float Height, float Scale = 1)
{
    /// <summary>
    /// How much of the viewport's bottom, in DIPs, an on-screen keyboard covers; 0 when none shows. Pad the page's
    /// bottom by it (or end a scroll area above it) and keep the focused editor in view, so what is typed stays
    /// visible. The browser host sets it from <c>window.visualViewport</c>; other hosts leave it 0.
    /// </summary>
    public float BottomInset { get; init; }

    /// <summary>
    /// The size class of the viewport's width, by <paramref name="classes"/> (<see cref="UiSizeClasses.Default"/>
    /// when null). A viewport that isn't known (<see cref="IsKnown"/> false) counts as
    /// <see cref="UiSizeClass.Expanded"/>, the desktop layout.
    /// </summary>
    /// <param name="classes">The widths the classes start at; null for the defaults.</param>
    /// <returns>The size class.</returns>
    public UiSizeClass SizeClass(UiSizeClasses? classes = null) =>
        IsKnown ? (classes ?? UiSizeClasses.Default).Classify(Width) : UiSizeClass.Expanded;

    /// <summary>Whether the viewport is taller than it is wide.</summary>
    public bool IsPortrait => Height > Width;

    /// <summary>Whether a host, the Designer or a test has set a size; false for <c>default</c>, which a
    /// <see cref="UiBuilder"/> starts with.</summary>
    public bool IsKnown => Width > 0 && Height > 0;

    internal static void Validate(UiViewport viewport, string name)
    {
        if (!float.IsFinite(viewport.Width) || viewport.Width < 0 ||
            !float.IsFinite(viewport.Height) || viewport.Height < 0 ||
            !float.IsFinite(viewport.Scale) || viewport.Scale < 0 ||
            !float.IsFinite(viewport.BottomInset) || viewport.BottomInset < 0)
        {
            throw new ArgumentOutOfRangeException(name,
                "A viewport's width, height, scale and bottom inset must be finite and not negative.");
        }
    }
}
