namespace ScratchGround;

/// <summary>An inside border in DIPs: the outer contour minus the optional inner contour.</summary>
public readonly record struct BorderGeometry(
    DrawRect OuterBounds, float OuterRadius, DrawRect? InnerBounds, float InnerRadius)
{
    public static BorderGeometry? Create(DrawRect bounds, float radius, float width)
    {
        if (!float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y) ||
            !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height) ||
            !float.IsFinite(bounds.Right) || !float.IsFinite(bounds.Bottom))
        {
            throw new ArgumentOutOfRangeException(nameof(bounds), "Bounds and their edges must be finite.");
        }

        if (!float.IsFinite(radius) || radius < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(radius), "Radius must be finite and nonnegative.");
        }

        if (!float.IsFinite(width) || width < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Width must be finite and nonnegative.");
        }

        if (width == 0 || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return null;
        }

        float halfSize = MathF.Min(bounds.Width, bounds.Height) / 2;
        float outerRadius = MathF.Min(radius, halfSize);
        if (width >= halfSize)
        {
            return new(bounds, outerRadius, null, 0);
        }

        DrawRect inner = new(bounds.X + width, bounds.Y + width,
            bounds.Width - 2 * width, bounds.Height - 2 * width);
        float innerRadius = MathF.Min(MathF.Max(outerRadius - width, 0),
            MathF.Min(inner.Width, inner.Height) / 2);
        return new(bounds, outerRadius, inner, innerRadius);
    }
}
