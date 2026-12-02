namespace ScratchGround;

/// <summary>One element's resting bounds in logical units, with its authored identity and options.</summary>
public sealed record ArrangedElement(string Path, string? Id, DrawRect Bounds, ElementOptions Options);

/// <summary>
/// Resting drawing commands and elements in paint order (preorder). Hit-testing uses only
/// resting bounds and the viewport clip, not hierarchy-specific clipping or presentation
/// transforms. This is not a full input tree; identity validation belongs to the adapter.
/// </summary>
public sealed record ElementFrame(
    DrawRect Viewport, IReadOnlyList<DrawCommand> Commands, IReadOnlyList<ArrangedElement> Elements)
{
    /// <summary>
    /// Returns the last interactive element containing a logical point. Rectangle left/top
    /// edges are inclusive and right/bottom edges exclusive; rounded corner arcs are inclusive.
    /// </summary>
    public ArrangedElement? HitTest(float x, float y)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y) || !Contains(Viewport, x, y))
        {
            return null;
        }

        for (int index = Elements.Count - 1; index >= 0; index--)
        {
            ArrangedElement element = Elements[index];
            if (element.Options.Interaction is not ElementInteraction interaction ||
                !Contains(element.Bounds, x, y))
            {
                continue;
            }

            DrawRect bounds = element.Bounds;
            float radius = Math.Clamp(interaction.Radius, 0, Math.Min(bounds.Width, bounds.Height) / 2);
            if (radius == 0)
            {
                return element;
            }

            // Use double intermediates so squaring large logical distances does not overflow.
            double nearestX = Math.Clamp((double)x, (double)bounds.X + radius, (double)bounds.Right - radius);
            double nearestY = Math.Clamp((double)y, (double)bounds.Y + radius, (double)bounds.Bottom - radius);
            double dx = x - nearestX;
            double dy = y - nearestY;
            if (dx * dx + dy * dy <= (double)radius * radius)
            {
                return element;
            }
        }

        return null;
    }

    /// <summary>Converts signed client pixels to fractional logical units without rounding.</summary>
    public ArrangedElement? HitTestPixels(int x, int y, uint dpi)
    {
        if (dpi == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dpi), dpi, "DPI must be greater than zero.");
        }

        return HitTest(x * 96f / dpi, y * 96f / dpi);
    }

    private static bool Contains(DrawRect bounds, float x, float y) =>
        x >= bounds.X && x < bounds.Right && y >= bounds.Y && y < bounds.Bottom;
}
