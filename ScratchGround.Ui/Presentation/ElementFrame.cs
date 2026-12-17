using System.Runtime.CompilerServices;

namespace ScratchGround;

/// <summary>One element's resting bounds in logical units, with its authored identity and options.</summary>
public sealed record ArrangedElement(string Path, string? Id, DrawRect Bounds, ElementOptions Options)
{
    private IReadOnlyList<string> clipAncestors = Array.Empty<string>();

    /// <summary>
    /// Paths of the ancestors with <see cref="ElementOptions.Clip"/> that this element is drawn inside, outermost
    /// first. Hit-testing and cursor resolution only reach the element inside those ancestors' bounds in the same
    /// frame, so a presentation transform that moves an ancestor moves its clip too. Layout fills this; an element
    /// made by hand has none.
    /// </summary>
    public IReadOnlyList<string> ClipAncestors
    {
        get => clipAncestors;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            clipAncestors = value;
        }
    }
}

/// <summary>
/// Drawing commands and elements in paint order (preorder). An arranged frame is resting
/// geometry; a presentation frame may contain derived bounds while keeping the same viewport
/// and stable identities. Hit-testing uses the bounds in this frame, cut by each element's
/// clipping ancestors (<see cref="ArrangedElement.ClipAncestors"/>). This is not a full input
/// tree; identity validation belongs to the adapter.
/// </summary>
public sealed record ElementFrame(
    DrawRect Viewport, IReadOnlyList<DrawCommand> Commands, IReadOnlyList<ArrangedElement> Elements)
{
    /// <summary>
    /// Optional per-command provenance, aligned with <see cref="Commands"/>. Layout-produced
    /// frames populate this so presentation transforms can move commands with their element.
    /// </summary>
    public IReadOnlyList<DrawCommandSource> CommandSources { get; init; } = Array.Empty<DrawCommandSource>();

    /// <summary>
    /// Finds a named element in this resting or presented frame. Returns null when the route is absent;
    /// duplicate matching paths in a manually created frame are rejected as ambiguous.
    /// </summary>
    public ArrangedElement? FindElement(ElementAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        string path = address.ToElementPath();
        return FindElement(path);
    }
    
    /// <summary>
    /// Finds a named element in this resting or presented frame. Returns null when the route is absent;
    /// duplicate matching paths in a manually created frame are rejected as ambiguous.
    /// </summary>
    public ArrangedElement? FindElement(string path)
    {
       
        ArrangedElement? match = null;
        foreach (ArrangedElement element in Elements)
        {
            if (!string.Equals(element.Path, path, StringComparison.Ordinal))
            {
                continue;
            }

            if (match is not null)
            {
                throw new InvalidOperationException($"The frame contains multiple elements for address '{path}'.");
            }

            match = element;
        }

        return match;
    }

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
            if (element.Options.Interaction is ElementInteraction interaction &&
                ContainsRounded(element.Bounds, interaction.Radius, x, y) && InsideClips(element, x, y))
            {
                return element;
            }

            if (Blocks(element, x, y))
            {
                // A floating element that captures the pointer hides what lies beneath it.
                return null;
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

    /// <summary>
    /// Resolves the semantic cursor at a logical point by walking elements in reverse paint order
    /// and returning the first non-null <see cref="ElementOptions.Cursor"/> whose bounds contain the point.
    /// Falls back to <see cref="UiCursor.Default"/>.
    /// </summary>
    public UiCursor ResolveCursor(float x, float y)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y) || !Contains(Viewport, x, y))
        {
            return UiCursor.Default;
        }

        for (int index = Elements.Count - 1; index >= 0; index--)
        {
            ArrangedElement element = Elements[index];
            if (element.Options.Cursor is not UiCursor cursor)
            {
                if (Blocks(element, x, y))
                {
                    return UiCursor.Default;
                }

                continue;
            }

            float radius = element.Options.Interaction?.Radius ?? element.Options.Background?.Radius ?? 0f;
            if (ContainsRounded(element.Bounds, radius, x, y) && InsideClips(element, x, y))
            {
                return cursor;
            }
        }

        return UiCursor.Default;
    }

    /// <summary>Converts signed client pixels to fractional logical units and resolves the cursor.</summary>
    public UiCursor ResolveCursorPixels(int x, int y, uint dpi)
    {
        if (dpi == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dpi), dpi, "DPI must be greater than zero.");
        }

        return ResolveCursor(x * 96f / dpi, y * 96f / dpi);
    }

    /// <summary>Whether a floating element that captures the pointer covers a point, so nothing beneath it is reached.</summary>
    private bool Blocks(ArrangedElement element, float x, float y) =>
        element.Options.Floating is { CapturesPointer: true } &&
        ContainsRounded(element.Bounds, element.Options.Background?.Radius ?? 0f, x, y) && InsideClips(element, x, y);

    /// <summary>
    /// Whether a point lies inside every clipping ancestor of an element, using those ancestors' bounds in this
    /// frame. An ancestor path missing from the frame doesn't clip.
    /// </summary>
    private bool InsideClips(ArrangedElement element, float x, float y)
    {
        IReadOnlyList<string> ancestors = element.ClipAncestors;
        if (ancestors.Count == 0)
        {
            return true;
        }

        Dictionary<string, ArrangedElement> byPath = ElementsByPath();
        for (int index = 0; index < ancestors.Count; index++)
        {
            if (byPath.TryGetValue(ancestors[index], out ArrangedElement? clip) && !Contains(clip.Bounds, x, y))
            {
                return false;
            }
        }

        return true;
    }

    // Keyed by the element list, not stored on the record, so a `with` copy that replaces Elements never reads a
    // stale index. Built only when a clipped element is first reached.
    private static readonly ConditionalWeakTable<IReadOnlyList<ArrangedElement>, Dictionary<string, ArrangedElement>>
        PathIndexes = new();

    private Dictionary<string, ArrangedElement> ElementsByPath() =>
        PathIndexes.GetValue(Elements, static elements =>
        {
            Dictionary<string, ArrangedElement> index = new(elements.Count, StringComparer.Ordinal);
            foreach (ArrangedElement element in elements)
            {
                // A duplicated path in a hand-made frame keeps its first element; layout never produces one.
                index.TryAdd(element.Path, element);
            }

            return index;
        });

    private static bool Contains(DrawRect bounds, float x, float y) =>
        x >= bounds.X && x < bounds.Right && y >= bounds.Y && y < bounds.Bottom;

    private static bool ContainsRounded(DrawRect bounds, float requestedRadius, float x, float y)
    {
        if (!Contains(bounds, x, y))
        {
            return false;
        }

        float radius = Math.Clamp(requestedRadius, 0, Math.Min(bounds.Width, bounds.Height) / 2);
        if (radius == 0)
        {
            return true;
        }

        // Use double intermediates so squaring large logical distances does not overflow.
        double nearestX = Math.Clamp((double)x, (double)bounds.X + radius, (double)bounds.Right - radius);
        double nearestY = Math.Clamp((double)y, (double)bounds.Y + radius, (double)bounds.Bottom - radius);
        double dx = x - nearestX;
        double dy = y - nearestY;
        return dx * dx + dy * dy <= (double)radius * radius;
    }
}