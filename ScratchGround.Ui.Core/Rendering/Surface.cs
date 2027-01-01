namespace ScratchGround;

/// <summary>The base geometric silhouette evaluated for a live procedural <see cref="SurfaceCommand"/>.</summary>
public enum SurfaceShapeKind
{
    /// <summary>A rectangle with per-corner rounding from <see cref="SurfaceStyle.Corners"/>.</summary>
    RoundedBox,

    /// <summary>A capsule whose corner radius is half of the shorter dimension.</summary>
    Pill,

    /// <summary>A rectangle whose corners are cut at 45° by <see cref="SurfaceStyle.Chamfer"/>.</summary>
    ChamferedBox,

    /// <summary>A parallelogram leaning by <see cref="SurfaceStyle.SlantDegrees"/>.</summary>
    SlantedBox,
}

/// <summary>An optional procedural surface texture evaluated inside a live <see cref="SurfaceCommand"/>.</summary>
public enum SurfacePatternKind
{
    /// <summary>No procedural texture.</summary>
    None,

    /// <summary>Regular halftone dot grid, optionally ramping in dot radius from top to bottom.</summary>
    HalftoneDots,

    /// <summary>Subtle tactile micro-grain noise.</summary>
    MicroGrain,
}

/// <summary>
/// Describes a live, non-baked procedural UI surface (shape, shadow, fill brush, inner rim highlight, specular gloss
/// cap, procedural pattern, and crisp outline) rendered natively by each host at any size or DPI.
/// </summary>
public sealed record SurfaceStyle
{
    /// <summary>The silhouette evaluated for this surface.</summary>
    public SurfaceShapeKind Shape { get; init; } = SurfaceShapeKind.RoundedBox;

    /// <summary>Corner radii in logical units (DIPs) when <see cref="Shape"/> is <see cref="SurfaceShapeKind.RoundedBox"/>.</summary>
    public CornerRadii Corners { get; init; } = CornerRadii.All(10);

    /// <summary>Corner chamfer distance in DIPs when <see cref="Shape"/> is <see cref="SurfaceShapeKind.ChamferedBox"/>.</summary>
    public float Chamfer { get; init; }

    /// <summary>Lean angle in degrees when <see cref="Shape"/> is <see cref="SurfaceShapeKind.SlantedBox"/>; positive leans the top right.</summary>
    public float SlantDegrees { get; init; }

    /// <summary>Body fill brush (solid or linear gradient).</summary>
    public DrawBrush Fill { get; init; } = DrawBrush.Solid(default);

    /// <summary>Crisp outer outline colour; transparent disables the outline.</summary>
    public DrawColor OutlineColor { get; init; } = default;

    /// <summary>Outer outline thickness in DIPs, inset inside the shape boundary.</summary>
    public float OutlineWidth { get; init; }

    /// <summary>Inner bevel / rim highlight colour just inside the outline; transparent disables the rim.</summary>
    public DrawColor RimColor { get; init; } = default;

    /// <summary>Inner rim thickness in DIPs.</summary>
    public float RimWidth { get; init; } = 1.25f;

    /// <summary>
    /// Normalized vertical fraction (0..1) where the top rim highlight fades out; values &gt;= 1 draw a uniform inner
    /// rim all the way around.
    /// </summary>
    public float RimFadeFraction { get; init; } = 0.5f;

    /// <summary>Specular gloss pill colour across the upper body; transparent disables the gloss cap.</summary>
    public DrawColor GlossColor { get; init; } = default;

    /// <summary>Gloss pill height as a fraction of the surface height (0..1).</summary>
    public float GlossHeightFraction { get; init; } = 0.36f;

    /// <summary>Horizontal inset of the gloss pill as a fraction of surface height.</summary>
    public float GlossSideInset { get; init; } = 0.25f;

    /// <summary>Procedural pattern drawn inside the surface fill.</summary>
    public SurfacePatternKind Pattern { get; init; } = SurfacePatternKind.None;

    /// <summary>Pattern tint colour; transparent disables the pattern.</summary>
    public DrawColor PatternColor { get; init; } = default;

    /// <summary>Pattern cell spacing in DIPs (used by <see cref="SurfacePatternKind.HalftoneDots"/>).</summary>
    public float PatternSpacing { get; init; } = 8f;

    /// <summary>Maximum dot radius in DIPs (used by <see cref="SurfacePatternKind.HalftoneDots"/>).</summary>
    public float PatternRadius { get; init; } = 1.6f;

    /// <summary>Normalized Y (0..1) where halftone dots start growing from radius 0; equal to <see cref="PatternFadeTo"/> for uniform dots.</summary>
    public float PatternFadeFrom { get; init; }

    /// <summary>Normalized Y (0..1) where halftone dots reach full <see cref="PatternRadius"/>.</summary>
    public float PatternFadeTo { get; init; }

    /// <summary>Horizontal drop-shadow offset in DIPs.</summary>
    public float ShadowOffsetX { get; init; }

    /// <summary>Vertical drop-shadow offset in DIPs.</summary>
    public float ShadowOffsetY { get; init; }

    /// <summary>Drop-shadow blur / softness radius in DIPs.</summary>
    public float ShadowBlur { get; init; }

    /// <summary>Drop-shadow colour; transparent disables the shadow.</summary>
    public DrawColor ShadowColor { get; init; } = default;

    /// <summary>Whether the surface defines a visible drop shadow.</summary>
    public bool HasShadow => ShadowColor.A > 0f && (ShadowBlur > 0f || ShadowOffsetX != 0f || ShadowOffsetY != 0f);
}

/// <summary>
/// Draws a live, responsive procedural UI surface inside <paramref name="Bounds"/> using <paramref name="Style"/>.
/// </summary>
/// <param name="Bounds">The surface's logical bounds in DIPs.</param>
/// <param name="Style">The surface material, shape, rim, gloss, pattern, and shadow specification.</param>
public sealed record SurfaceCommand(DrawRect Bounds, SurfaceStyle Style) : DrawCommand
{
    /// <summary>Computes the conservative logical bounding box painted by this surface, including its drop shadow.</summary>
    public DrawRect ComputePaintBounds()
    {
        if (Style is null || !Style.HasShadow)
        {
            return Bounds;
        }

        float expand = MathF.Max(0f, Style.ShadowBlur) * 2.5f + 2f;
        float left = MathF.Min(Bounds.X, Bounds.X + Style.ShadowOffsetX - expand);
        float top = MathF.Min(Bounds.Y, Bounds.Y + Style.ShadowOffsetY - expand);
        float right = MathF.Max(Bounds.Right, Bounds.Right + Style.ShadowOffsetX + expand);
        float bottom = MathF.Max(Bounds.Bottom, Bounds.Bottom + Style.ShadowOffsetY + expand);
        return new DrawRect(left, top, MathF.Max(0f, right - left), MathF.Max(0f, bottom - top));
    }
}

/// <summary>
/// Paint aspect that emits a live procedural <see cref="SurfaceCommand"/> behind an element's content.
/// Supported automatically by the default <see cref="ElementAspectRenderer"/>.
/// </summary>
/// <param name="Style">The surface style to paint.</param>
public sealed record SurfaceAspect(SurfaceStyle Style) : IElementPaintAspect;
