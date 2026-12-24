using System.Numerics;

namespace ScratchGround;

/// <summary>
/// A 2D transform an element is drawn with after layout, like a CSS <c>transform</c>: rotate, skew, scale or move
/// the element and its whole subtree around an origin inside its bounds, without changing its size or anyone's
/// position.
/// </summary>
/// <remarks>
/// <para>
/// Layout ignores transforms: the element keeps its resting <see cref="ArrangedElement.Bounds"/> and its neighbours
/// stay where they are. The transform is applied when drawing, and hit-testing maps the pointer back through it, so
/// a tap lands on what the user sees. Nested transforms combine, the innermost first.
/// </para>
/// <para>
/// <see cref="Matrix"/> uses row vectors, as Direct2D and <see cref="System.Numerics"/> do: a point
/// <c>p</c> becomes <c>p * Matrix</c>, measured from the origin. Combine steps with <see cref="Then"/>, which applies
/// this transform first and the next one after it. Translations in the matrix are in logical units (DIPs).
/// </para>
/// <para>
/// Floating children attached to their parent are drawn with their ancestors' transforms; floating elements
/// attached to the viewport are not, so a popup that should stay flat over a tilted area attaches to the viewport.
/// </para>
/// </remarks>
public sealed record ElementTransform
{
    /// <summary>Makes a transform from a matrix and an origin.</summary>
    /// <param name="matrix">The matrix, applied around the origin. Every entry must be finite.</param>
    /// <param name="originX">The origin's x as a fraction of the element's width: 0 is the left edge, 0.5 (the default) the centre.</param>
    /// <param name="originY">The origin's y as a fraction of the element's height: 0 is the top edge, 0.5 (the default) the centre.</param>
    /// <exception cref="ArgumentOutOfRangeException">An entry of the matrix or the origin is not finite.</exception>
    public ElementTransform(Matrix3x2 matrix, float originX = 0.5f, float originY = 0.5f)
    {
        if (!TransformMath.IsFinite(matrix))
        {
            throw new ArgumentOutOfRangeException(nameof(matrix), matrix, "Every entry of a transform matrix must be finite.");
        }

        if (!float.IsFinite(originX) || !float.IsFinite(originY))
        {
            throw new ArgumentOutOfRangeException(nameof(originX), "A transform origin must be finite.");
        }

        Matrix = matrix;
        OriginX = originX;
        OriginY = originY;
    }

    /// <summary>The matrix, applied around the origin.</summary>
    public Matrix3x2 Matrix { get; }

    /// <summary>The origin's x as a fraction of the element's width; 0.5 is the centre.</summary>
    public float OriginX { get; }

    /// <summary>The origin's y as a fraction of the element's height; 0.5 is the centre.</summary>
    public float OriginY { get; }

    /// <summary>A rotation, clockwise on screen for positive angles, about the centre.</summary>
    /// <param name="degrees">The angle in degrees; must be finite.</param>
    public static ElementTransform Rotate(float degrees) => new(Matrix3x2.CreateRotation(Radians(degrees)));

    /// <summary>A scale about the centre; 1 keeps the size, negative values mirror.</summary>
    /// <param name="x">The horizontal factor; must be finite.</param>
    /// <param name="y">The vertical factor; must be finite.</param>
    public static ElementTransform Scale(float x, float y) => new(Matrix3x2.CreateScale(x, y));

    /// <summary>The same scale on both axes, about the centre.</summary>
    /// <param name="factor">The factor; must be finite.</param>
    public static ElementTransform Scale(float factor) => new(Matrix3x2.CreateScale(factor));

    /// <summary>A skew about the centre, like CSS <c>skew(x, y)</c>.</summary>
    /// <param name="xDegrees">How far vertical edges lean, in degrees, as CSS <c>skewX</c>: positive moves the bottom right and the top left.</param>
    /// <param name="yDegrees">How far horizontal edges lean, in degrees, as CSS <c>skewY</c>: positive moves the right side down and the left side up.</param>
    public static ElementTransform Skew(float xDegrees, float yDegrees) =>
        new(Matrix3x2.CreateSkew(Radians(xDegrees), Radians(yDegrees)));

    /// <summary>A move by a distance in logical units (DIPs), drawn only: layout and neighbours don't move.</summary>
    /// <param name="x">The horizontal distance; must be finite.</param>
    /// <param name="y">The vertical distance; must be finite.</param>
    public static ElementTransform Translate(float x, float y) => new(Matrix3x2.CreateTranslation(x, y));

    /// <summary>This transform followed by <paramref name="next"/>, keeping this one's origin.</summary>
    /// <param name="next">The transform applied after this one.</param>
    /// <exception cref="ArgumentNullException"><paramref name="next"/> is null.</exception>
    public ElementTransform Then(ElementTransform next)
    {
        ArgumentNullException.ThrowIfNull(next);
        return new(Matrix * next.Matrix, OriginX, OriginY);
    }

    /// <summary>The same matrix about another origin.</summary>
    /// <param name="originX">The origin's x as a fraction of the width: 0 is the left edge.</param>
    /// <param name="originY">The origin's y as a fraction of the height: 0 is the top edge.</param>
    public ElementTransform At(float originX, float originY) => new(Matrix, originX, originY);

    /// <summary>
    /// The matrix in frame coordinates for an element laid out at <paramref name="bounds"/>: the origin moved to
    /// the frame's top-left, <see cref="Matrix"/>, then the origin moved back.
    /// </summary>
    /// <param name="bounds">The element's bounds in logical units (DIPs).</param>
    /// <returns>A matrix that maps a point of the element's layout to where it is drawn.</returns>
    public Matrix3x2 Resolve(DrawRect bounds) =>
        TransformMath.AroundOrigin(Matrix, OriginPoint(bounds));

    /// <summary>The origin point in frame coordinates for an element laid out at <paramref name="bounds"/>.</summary>
    /// <param name="bounds">The element's bounds in logical units (DIPs).</param>
    /// <returns>The point the matrix is applied around.</returns>
    public DrawPoint OriginPoint(DrawRect bounds) =>
        new(bounds.X + bounds.Width * OriginX, bounds.Y + bounds.Height * OriginY);

    /// <summary>Whether two transforms have the same matrix and origin.</summary>
    /// <param name="other">The other transform.</param>
    /// <returns>True when they draw the same.</returns>
    public bool Equals(ElementTransform? other) =>
        other is not null && Matrix.Equals(other.Matrix) && OriginX.Equals(other.OriginX) && OriginY.Equals(other.OriginY);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Matrix, OriginX, OriginY);

    private static float Radians(float degrees)
    {
        if (!float.IsFinite(degrees))
        {
            throw new ArgumentOutOfRangeException(nameof(degrees), degrees, "An angle must be finite.");
        }

        return degrees * (MathF.PI / 180f);
    }
}

/// <summary>
/// Starts drawing the commands after it through a transform, until the matching <see cref="PopTransformCommand"/>.
/// Transforms nest: each one is applied inside the ones already open.
/// </summary>
/// <remarks>
/// <para>
/// A point <c>p</c> of the commands inside is drawn at <c>p</c> moved by <c>-Origin</c>, multiplied by
/// <paramref name="Matrix"/> (row vectors), then moved back by <c>+Origin</c>, and then through any transform
/// already open. Layout makes these for elements with <see cref="ElementOptions.Transform"/>; keeping the origin
/// separate lets <see cref="ElementPresentation"/> move or resize the element without changing how it turns.
/// </para>
/// <para>
/// Every push needs a pop later in the same frame, and transform and clip scopes must nest inside each other
/// properly: a pop that closes a scope of the other kind throws <see cref="InvalidOperationException"/> while
/// drawing. Entries must be finite, or drawing throws <see cref="ArgumentOutOfRangeException"/>. Clips inside a
/// rotated or skewed transform turn with it on the canvas and WebGL hosts; on Windows they do too, drawn through a
/// layer, which costs more than an upright clip.
/// </para>
/// </remarks>
/// <param name="Matrix">The matrix, applied around <paramref name="Origin"/>.</param>
/// <param name="Origin">The point the matrix is applied around, in logical units (DIPs).</param>
public sealed record PushTransformCommand(Matrix3x2 Matrix, DrawPoint Origin) : DrawCommand
{
    /// <summary>The whole transform this command opens: <see cref="Matrix"/> around <see cref="Origin"/>.</summary>
    public Matrix3x2 Effective => TransformMath.AroundOrigin(Matrix, Origin);
}

/// <summary>Ends the most recently opened transform.</summary>
/// <remarks>Must close a <see cref="PushTransformCommand"/> in the same frame, or drawing throws <see cref="InvalidOperationException"/>.</remarks>
public sealed record PopTransformCommand : DrawCommand;

internal static class TransformMath
{
    public static bool IsFinite(in Matrix3x2 m) =>
        float.IsFinite(m.M11) && float.IsFinite(m.M12) && float.IsFinite(m.M21) &&
        float.IsFinite(m.M22) && float.IsFinite(m.M31) && float.IsFinite(m.M32);

    public static Matrix3x2 AroundOrigin(in Matrix3x2 matrix, DrawPoint origin) =>
        Matrix3x2.CreateTranslation(-origin.X, -origin.Y) * matrix * Matrix3x2.CreateTranslation(origin.X, origin.Y);

    /// <summary>Whether a matrix keeps rectangles upright (no rotation or skew), so an axis-aligned clip stays one.</summary>
    public static bool KeepsAxes(in Matrix3x2 m) => m.M12 == 0 && m.M21 == 0;

    /// <summary>The upright box around a rectangle after a transform.</summary>
    public static DrawRect Bounds(DrawRect rect, in Matrix3x2 m)
    {
        Vector2 a = Vector2.Transform(new Vector2(rect.X, rect.Y), m);
        Vector2 b = Vector2.Transform(new Vector2(rect.Right, rect.Y), m);
        Vector2 c = Vector2.Transform(new Vector2(rect.X, rect.Bottom), m);
        Vector2 d = Vector2.Transform(new Vector2(rect.Right, rect.Bottom), m);
        float left = MathF.Min(MathF.Min(a.X, b.X), MathF.Min(c.X, d.X));
        float top = MathF.Min(MathF.Min(a.Y, b.Y), MathF.Min(c.Y, d.Y));
        float right = MathF.Max(MathF.Max(a.X, b.X), MathF.Max(c.X, d.X));
        float bottom = MathF.Max(MathF.Max(a.Y, b.Y), MathF.Max(c.Y, d.Y));
        return new DrawRect(left, top, right - left, bottom - top);
    }
}
