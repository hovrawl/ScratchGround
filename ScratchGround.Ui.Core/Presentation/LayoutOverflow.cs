namespace ScratchGround;

/// <summary>An axis of a layout: horizontal (widths, X) or vertical (heights, Y).</summary>
public enum LayoutAxis
{
    /// <summary>Left to right.</summary>
    Horizontal,

    /// <summary>Top to bottom.</summary>
    Vertical
}

/// <summary>How serious a <see cref="LayoutOverflow"/> is, from what its container does on that axis.</summary>
public enum LayoutOverflowGrade
{
    /// <summary>
    /// The container clips but doesn't scroll on that axis, so the content is cut off at its edge. An area that
    /// doesn't scroll is assumed not to be meant to overflow.
    /// </summary>
    Warning,

    /// <summary>
    /// The container doesn't clip on that axis, so the content is drawn past its edge, where an ancestor's clip or
    /// the edge of the window or canvas cuts it off.
    /// </summary>
    Overflow
}

/// <summary>
/// Content that doesn't fit its container on one axis, found by <see cref="ElementFrame.FindOverflow"/>.
/// </summary>
/// <param name="Container">The element whose content box the children pass, or null for the viewport.</param>
/// <param name="Axis">The axis the children pass the content box on.</param>
/// <param name="Grade">Whether the content is drawn past the edge or cut off by a clip that doesn't scroll.</param>
/// <param name="Amount">
/// How far the furthest child passes the content box on that axis, in logical units (DIPs): the larger of the
/// distance before its start and the distance after its end.
/// </param>
/// <param name="Elements">The children that pass the content box, in paint order.</param>
public sealed record LayoutOverflow(
    ArrangedElement? Container,
    LayoutAxis Axis,
    LayoutOverflowGrade Grade,
    float Amount,
    IReadOnlyList<ArrangedElement> Elements);

internal static class LayoutOverflowFinder
{
    private const float Tolerance = 0.01f;

    public static IReadOnlyList<LayoutOverflow> Find(ElementFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        IReadOnlyList<ArrangedElement> elements = frame.Elements;
        var byPath = new Dictionary<string, ArrangedElement>(elements.Count, StringComparer.Ordinal);
        foreach (ArrangedElement element in elements)
        {
            byPath.TryAdd(element.Path, element);
        }

        // Group children by (container, axis) in the order containers are first met, the viewport first.
        var groups = new List<Group>();
        var index = new Dictionary<(string? Path, LayoutAxis Axis), int>();
        foreach (ArrangedElement element in elements)
        {
            ArrangedElement? container = null;
            if (element.Options.Floating is null &&
                ElementPath.TryGetParent(element.Path, out string? parentPath) && parentPath is not null)
            {
                byPath.TryGetValue(parentPath, out container);
            }

            DrawRect box = container is null ? frame.Viewport : ContentBox(container);
            Check(element, container, box, LayoutAxis.Horizontal, groups, index);
            Check(element, container, box, LayoutAxis.Vertical, groups, index);
        }

        if (groups.Count == 0)
        {
            return Array.Empty<LayoutOverflow>();
        }

        // Viewport findings first, then containers in paint order.
        var order = new Dictionary<string, int>(elements.Count, StringComparer.Ordinal);
        for (int i = 0; i < elements.Count; i++)
        {
            order.TryAdd(elements[i].Path, i);
        }

        groups.Sort((a, b) =>
        {
            int left = a.Container is null ? -1 : order[a.Container.Path];
            int right = b.Container is null ? -1 : order[b.Container.Path];
            return left != right ? left.CompareTo(right) : a.Axis.CompareTo(b.Axis);
        });

        var findings = new LayoutOverflow[groups.Count];
        for (int i = 0; i < groups.Count; i++)
        {
            Group group = groups[i];
            findings[i] = new LayoutOverflow(group.Container, group.Axis, group.Grade, group.Amount, group.Elements);
        }

        return findings;
    }

    private static void Check(ArrangedElement element, ArrangedElement? container, DrawRect box, LayoutAxis axis,
        List<Group> groups, Dictionary<(string?, LayoutAxis), int> index)
    {
        DrawRect bounds = element.Bounds;
        float before = axis == LayoutAxis.Horizontal ? box.X - bounds.X : box.Y - bounds.Y;
        float after = axis == LayoutAxis.Horizontal ? bounds.Right - box.Right : bounds.Bottom - box.Bottom;
        float amount = Math.Max(before, after);
        if (!(amount > Tolerance))
        {
            return;
        }

        LayoutOverflowGrade? grade = Grade(container, axis);
        if (grade is null)
        {
            return;
        }

        var key = (container?.Path, axis);
        if (!index.TryGetValue(key, out int at))
        {
            at = groups.Count;
            index.Add(key, at);
            groups.Add(new Group(container, axis, grade.Value));
        }

        Group group = groups[at];
        group.Elements.Add(element);
        group.Amount = Math.Max(group.Amount, amount);
    }

    // Null when the container scrolls that axis: content reached by scrolling is fine.
    private static LayoutOverflowGrade? Grade(ArrangedElement? container, LayoutAxis axis)
    {
        if (container?.Options.Clip is not { } clip)
        {
            return LayoutOverflowGrade.Overflow;
        }

        bool clips = axis == LayoutAxis.Horizontal ? clip.Horizontal : clip.Vertical;
        if (!clips)
        {
            return LayoutOverflowGrade.Overflow;
        }

        bool scrolls = axis == LayoutAxis.Horizontal ? clip.ScrollsX : clip.ScrollsY;
        return scrolls ? null : LayoutOverflowGrade.Warning;
    }

    private static DrawRect ContentBox(ArrangedElement container)
    {
        ElementPadding padding = container.Options.Layout.EffectivePadding;
        DrawRect bounds = container.Bounds;
        return new DrawRect(bounds.X + padding.Left, bounds.Y + padding.Top,
            Math.Max(0, bounds.Width - (padding.Left + padding.Right)),
            Math.Max(0, bounds.Height - (padding.Top + padding.Bottom)));
    }

    private sealed class Group(ArrangedElement? container, LayoutAxis axis, LayoutOverflowGrade grade)
    {
        public ArrangedElement? Container { get; } = container;
        public LayoutAxis Axis { get; } = axis;
        public LayoutOverflowGrade Grade { get; } = grade;
        public float Amount { get; set; }
        public List<ArrangedElement> Elements { get; } = [];
    }
}
