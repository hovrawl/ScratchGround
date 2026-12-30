namespace ScratchGround.Style;

/// <summary>The kinds of shape the painter has an exact distance function for.</summary>
public enum StyleShapeKind
{
    /// <summary>A rectangle with round corners (<see cref="StyleShape.Radius"/>; 0 for sharp corners).</summary>
    RoundedBox,
    /// <summary>A rounded box whose radius is half its smaller side.</summary>
    Pill,
    /// <summary>A rectangle with 45 degree cuts at the corners (<see cref="StyleShape.Chamfer"/>).</summary>
    ChamferedBox,
    /// <summary>A parallelogram leaning by <see cref="StyleShape.SlantDegrees"/>.</summary>
    SlantedBox,
    /// <summary>A diamond touching the middle of each side.</summary>
    Diamond,
    /// <summary>A circle of the smaller half size.</summary>
    Circle,
}

/// <summary>A shape's kind and the numbers that define it, apart from its size and position.</summary>
/// <param name="Kind">Which distance function to use.</param>
/// <param name="Radius">
/// Corner rounding. For <see cref="StyleShapeKind.RoundedBox"/> it is the corner radius; for the other kinds the
/// shape is shrunk by it and grown back, which rounds every corner by the same amount.
/// </param>
/// <param name="Chamfer">For <see cref="StyleShapeKind.ChamferedBox"/>, how far each corner cut reaches.</param>
/// <param name="SlantDegrees">
/// For <see cref="StyleShapeKind.SlantedBox"/>, the lean of the sides from upright; positive leans the top to the
/// right.
/// </param>
public readonly record struct StyleShape(
    StyleShapeKind Kind, float Radius = 0, float Chamfer = 0, float SlantDegrees = 0)
{
    /// <summary>The signed distance from a point to this shape, centred at the origin.</summary>
    /// <param name="x">Point x, relative to the centre.</param>
    /// <param name="y">Point y, relative to the centre.</param>
    /// <param name="halfWidth">Half the shape's width.</param>
    /// <param name="halfHeight">Half the shape's height.</param>
    /// <returns>Negative inside, 0 on the edge, positive outside.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The kind is not one of <see cref="StyleShapeKind"/>.</exception>
    public float Distance(float x, float y, float halfWidth, float halfHeight)
    {
        float hw = MathF.Max(halfWidth, 0), hh = MathF.Max(halfHeight, 0);
        if (Kind == StyleShapeKind.RoundedBox)
        {
            return ShapeDistance.RoundedBox(x, y, hw, hh, Radius);
        }

        // Round any other shape by shrinking it and growing the distance back out.
        float r = Math.Clamp(Radius, 0, MathF.Min(hw, hh));
        float sw = hw - r, sh = hh - r;
        float distance = Kind switch
        {
            StyleShapeKind.Pill => ShapeDistance.Pill(x, y, sw, sh),
            StyleShapeKind.ChamferedBox => ShapeDistance.ChamferedBox(x, y, sw, sh, Chamfer),
            // The leaning shape fills its box: the top and bottom edges are shortened by the lean.
            StyleShapeKind.SlantedBox => ShapeDistance.SlantedBox(x, y, MathF.Max(sw - MathF.Abs(Skew(sh)), 0), sh,
                Skew(sh)),
            StyleShapeKind.Diamond => ShapeDistance.Diamond(x, y, sw, sh),
            StyleShapeKind.Circle => ShapeDistance.Circle(x, y, MathF.Min(sw, sh)),
            _ => throw new ArgumentOutOfRangeException(nameof(Kind), Kind, "Unknown shape kind."),
        };
        return distance - r;
    }

    /// <summary>How far the top edge moves sideways over half a height of <paramref name="halfHeight"/>.</summary>
    private float Skew(float halfHeight) => MathF.Tan(SlantDegrees * MathF.PI / 180) * halfHeight;
}

/// <summary>
/// A signed distance for every point of a picture: the number the painter's layers are rules on.
/// </summary>
/// <remarks>
/// Coordinates are device pixels in the picture being painted, with (0, 0) at its top-left corner; the painter
/// samples each pixel at its centre (x + 0.5, y + 0.5). Subclass it for a field of your own, such as one read from a
/// font's glyph.
/// </remarks>
public abstract class DistanceField
{
    /// <summary>The signed distance at a point.</summary>
    /// <param name="x">X in device pixels.</param>
    /// <param name="y">Y in device pixels.</param>
    /// <returns>Negative inside, 0 on the edge, positive outside.</returns>
    public abstract float Distance(float x, float y);

    /// <summary>The same field moved by an offset, as for a shadow cast down and to the right.</summary>
    /// <param name="dx">Right, in device pixels.</param>
    /// <param name="dy">Down, in device pixels.</param>
    /// <returns>A field whose value at (x, y) is this field's at (x - dx, y - dy).</returns>
    public DistanceField Offset(float dx, float dy) => new OffsetDistanceField(this, dx, dy);

    private sealed class OffsetDistanceField(DistanceField inner, float dx, float dy) : DistanceField
    {
        public override float Distance(float x, float y) => inner.Distance(x - dx, y - dy);
    }
}

/// <summary>A <see cref="StyleShape"/> placed in a picture: the field of one shape inside a rectangle.</summary>
/// <param name="shape">The shape.</param>
/// <param name="x">The left of the shape's box, in device pixels.</param>
/// <param name="y">The top of the shape's box, in device pixels.</param>
/// <param name="width">The box's width, in device pixels.</param>
/// <param name="height">The box's height, in device pixels.</param>
public sealed class ShapeField(StyleShape shape, float x, float y, float width, float height) : DistanceField
{
    private readonly float centreX = x + width / 2;
    private readonly float centreY = y + height / 2;
    private readonly float halfWidth = width / 2;
    private readonly float halfHeight = height / 2;

    /// <summary>The shape.</summary>
    public StyleShape Shape { get; } = shape;
    /// <summary>The shape's box, in device pixels.</summary>
    public DrawRect Box { get; } = new(x, y, width, height);

    /// <inheritdoc/>
    public override float Distance(float x, float y) =>
        Shape.Distance(x - centreX, y - centreY, halfWidth, halfHeight);
}
