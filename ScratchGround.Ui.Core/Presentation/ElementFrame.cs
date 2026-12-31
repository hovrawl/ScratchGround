using System.Numerics;
using System.Runtime.CompilerServices;

namespace ScratchGround;

/// <summary>One element's resting bounds in logical units, with its authored identity and options.</summary>
/// <param name="Path">
/// The element's unique path in the frame, built from its ancestors' ids (or positions, for anonymous elements).
/// Treat it as an opaque key; build lookups with <see cref="ElementAddress"/>.
/// </param>
/// <param name="Id">The id the element was opened with, or null for an anonymous element.</param>
/// <param name="Bounds">The element's bounds in logical units (DIPs), relative to the viewport's top-left.</param>
/// <param name="Options">The options the element was described with.</param>
public sealed record ArrangedElement(string Path, string? Id, DrawRect Bounds, ElementOptions Options)
{
    private IReadOnlyList<string> clipAncestors = Array.Empty<string>();
    private IReadOnlyList<string> transformAncestors = Array.Empty<string>();

    /// <summary>
    /// Paths of the ancestors with <see cref="ElementOptions.Transform"/> that this element is drawn through,
    /// outermost first; the element's own transform is not included. <see cref="Bounds"/> stay the resting layout
    /// bounds; <see cref="ElementFrame.TryMapToLayout"/> and <see cref="ElementFrame.MapToFrame"/> convert points
    /// between them and the screen. Layout fills this; an element made by hand has none.
    /// </summary>
    /// <exception cref="ArgumentNullException">The assigned list is null.</exception>
    public IReadOnlyList<string> TransformAncestors
    {
        get => transformAncestors;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            transformAncestors = value;
        }
    }

    /// <summary>
    /// Paths of the ancestors with <see cref="ElementOptions.Clip"/> that this element is drawn inside, outermost
    /// first. Hit-testing and cursor resolution only reach the element inside those ancestors' bounds in the same
    /// frame, so a presentation transform that moves an ancestor moves its clip too. Layout fills this; an element
    /// made by hand has none.
    /// </summary>
    /// <exception cref="ArgumentNullException">The assigned list is null.</exception>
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
/// <remarks>
/// Frames are immutable. <see cref="UiLayout.Arrange(IReadOnlyList{ElementDescription}, float, float)"/>
/// makes one; <see cref="ElementPresentation"/> makes moved copies for animation. All coordinates are logical units
/// (DIPs); use the <c>Pixels</c> overloads to hit-test with client pixels.
/// </remarks>
/// <param name="Viewport">The area laid out, in logical units (DIPs); points outside it hit nothing.</param>
/// <param name="Commands">The drawing commands, in paint order.</param>
/// <param name="Elements">The elements, in paint order: description order, with floating elements after the rest.</param>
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
    /// <param name="address">The element's route of named ids.</param>
    /// <returns>The element, or null when the frame has none at that address.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="address"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The frame holds more than one element with that path.</exception>
    public ArrangedElement? FindElement(ElementAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        string path = address.ToElementPath();
        return FindElement(path);
    }
    
    /// <summary>
    /// Finds an element by its <see cref="ArrangedElement.Path"/> in this resting or presented frame. Returns null
    /// when the path is absent; duplicate matching paths in a manually created frame are rejected as ambiguous.
    /// </summary>
    /// <param name="path">A path taken from an <see cref="ArrangedElement"/> of a frame from the same description.</param>
    /// <returns>The element, or null when the frame has none with that path.</returns>
    /// <exception cref="InvalidOperationException">The frame holds more than one element with that path.</exception>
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
    /// <remarks>
    /// Only elements with <see cref="ElementOptions.Interaction"/> are hit. A point cut off by a clipping ancestor
    /// misses, and a floating element that captures the pointer hides everything beneath it. Elements drawn through
    /// a <see cref="ElementOptions.Transform"/> are hit where they are drawn: the point is mapped back into their
    /// layout coordinates first.
    /// </remarks>
    /// <param name="x">The horizontal position in logical units (DIPs).</param>
    /// <param name="y">The vertical position in logical units (DIPs).</param>
    /// <returns>The topmost interactive element at the point, or null.</returns>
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
                ContainsRounded(element, interaction.Radius, x, y) && InsideClips(element, x, y))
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

    /// <summary>
    /// Hit-tests a point given in client pixels, converting it to logical units without rounding. See
    /// <see cref="HitTest"/>.
    /// </summary>
    /// <param name="x">The horizontal position in client pixels; may be negative.</param>
    /// <param name="y">The vertical position in client pixels; may be negative.</param>
    /// <param name="dpi">The window's DPI; 96 means one pixel per logical unit.</param>
    /// <returns>The topmost interactive element at the point, or null.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dpi"/> is 0.</exception>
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
    /// <param name="x">The horizontal position in logical units (DIPs).</param>
    /// <param name="y">The vertical position in logical units (DIPs).</param>
    /// <returns>The cursor to show at the point.</returns>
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
            if (ContainsRounded(element, radius, x, y) && InsideClips(element, x, y))
            {
                return cursor;
            }
        }

        return UiCursor.Default;
    }

    /// <summary>Converts signed client pixels to fractional logical units and resolves the cursor.</summary>
    /// <param name="x">The horizontal position in client pixels; may be negative.</param>
    /// <param name="y">The vertical position in client pixels; may be negative.</param>
    /// <param name="dpi">The window's DPI; 96 means one pixel per logical unit.</param>
    /// <returns>The cursor to show at the point.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dpi"/> is 0.</exception>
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
        ContainsRounded(element, element.Options.Background?.Radius ?? 0f, x, y) && InsideClips(element, x, y);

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
            if (byPath.TryGetValue(ancestors[index], out ArrangedElement? clip) &&
                (!TryMapToLayout(clip, x, y, out float localX, out float localY) ||
                 !Contains(clip.Bounds, localX, localY)))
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

    /// <summary>
    /// Lists content that doesn't fit its container in this frame: per container and axis, the children that pass
    /// its content box (its bounds less padding), or for a root element the viewport. Run it on an arranged frame,
    /// in tests or a tool such as the Designer; a presented frame may move elements out on purpose.
    /// </summary>
    /// <remarks>
    /// <para>Each finding is graded by what the container does on that axis. A container that doesn't clip gives an
    /// <see cref="LayoutOverflowGrade.Overflow"/>: the content is drawn past its edge. One that clips but doesn't
    /// scroll gives a <see cref="LayoutOverflowGrade.Warning"/>: the content is cut off, and an area that doesn't
    /// scroll is assumed not to be meant to overflow. One that clips and is marked as scrolling
    /// (<see cref="ElementClip.ScrollsX"/>, <see cref="ElementClip.ScrollsY"/>) isn't reported.</para>
    /// <para>Floating elements are checked against the viewport only, since they are placed against what they are
    /// attached to rather than inside it. A label shrunk to an ellipsis isn't reported: the label got smaller and
    /// nothing overflowed. Differences under 0.01 logical units are ignored.</para>
    /// </remarks>
    /// <returns>The findings in paint order of their containers, the viewport's first; empty when everything fits.</returns>
    public IReadOnlyList<LayoutOverflow> FindOverflow() => LayoutOverflowFinder.Find(this);

    /// <summary>
    /// Maps a point on the screen (frame coordinates) into an element's layout coordinates, undoing its own
    /// <see cref="ElementOptions.Transform"/> and those of the ancestors it is drawn through. Use it to place a
    /// press inside a turned or skewed element, for example a drag offset or a caret position.
    /// </summary>
    /// <param name="element">An element of this frame.</param>
    /// <param name="x">The point's x in logical units (DIPs), as input reports it.</param>
    /// <param name="y">The point's y in logical units (DIPs).</param>
    /// <param name="layoutX">The point's x in the element's layout coordinates, the same as its <see cref="ArrangedElement.Bounds"/>.</param>
    /// <param name="layoutY">The point's y in the element's layout coordinates.</param>
    /// <returns>False when a transform flattens the element to a line or a point, so no layout point maps there.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is null.</exception>
    public bool TryMapToLayout(ArrangedElement element, float x, float y, out float layoutX, out float layoutY)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.Options.Transform is null && element.TransformAncestors.Count == 0)
        {
            layoutX = x;
            layoutY = y;
            return true;
        }

        if (!Matrix3x2.Invert(WorldTransform(element), out Matrix3x2 inverse) || !TransformMath.IsFinite(inverse))
        {
            layoutX = layoutY = float.NaN;
            return false;
        }

        Vector2 local = Vector2.Transform(new Vector2(x, y), inverse);
        layoutX = local.X;
        layoutY = local.Y;
        return float.IsFinite(layoutX) && float.IsFinite(layoutY);
    }

    /// <summary>
    /// Maps a point in an element's layout coordinates to where it is drawn on the screen (frame coordinates),
    /// through its own transform and those of the ancestors it is drawn through.
    /// </summary>
    /// <param name="element">An element of this frame.</param>
    /// <param name="layoutPoint">A point in the element's layout coordinates, the same as its <see cref="ArrangedElement.Bounds"/>.</param>
    /// <returns>Where the point is drawn, in logical units (DIPs).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is null.</exception>
    public DrawPoint MapToFrame(ArrangedElement element, DrawPoint layoutPoint)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.Options.Transform is null && element.TransformAncestors.Count == 0)
        {
            return layoutPoint;
        }

        Vector2 drawn = Vector2.Transform(new Vector2(layoutPoint.X, layoutPoint.Y), WorldTransform(element));
        return new DrawPoint(drawn.X, drawn.Y);
    }

    /// <summary>
    /// The whole transform an element is drawn with, from its layout coordinates to the screen: its own transform,
    /// then its ancestors' from the innermost out. Identity when it has none. An ancestor missing from the frame
    /// is skipped.
    /// </summary>
    /// <param name="element">An element of this frame.</param>
    /// <returns>The matrix, with row vectors.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is null.</exception>
    public Matrix3x2 WorldTransform(ArrangedElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        Matrix3x2 world = element.Options.Transform?.Resolve(element.Bounds) ?? Matrix3x2.Identity;
        IReadOnlyList<string> ancestors = element.TransformAncestors;
        if (ancestors.Count == 0)
        {
            return world;
        }

        Dictionary<string, ArrangedElement> byPath = ElementsByPath();
        for (int index = ancestors.Count - 1; index >= 0; index--)
        {
            if (byPath.TryGetValue(ancestors[index], out ArrangedElement? ancestor) &&
                ancestor.Options.Transform is { } transform)
            {
                world *= transform.Resolve(ancestor.Bounds);
            }
        }

        return world;
    }

    private bool ContainsRounded(ArrangedElement element, float radius, float x, float y)
    {
        if (element.Options.Transform is null && element.TransformAncestors.Count == 0)
        {
            return ContainsRounded(element.Bounds, radius, x, y);
        }

        return TryMapToLayout(element, x, y, out float localX, out float localY) &&
               ContainsRounded(element.Bounds, radius, localX, localY);
    }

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

        // How far the point is outside the rectangle of the corner centres. Math.Clamp to that rectangle would throw: with
        // a radius of half the height its top and bottom are one line, and Bottom is rounded, so the bottom can come out
        // above the top. Double intermediates keep squared large logical distances from overflowing.
        double dx = Math.Max(0, Math.Max((double)bounds.X + radius - x, x - ((double)bounds.Right - radius)));
        double dy = Math.Max(0, Math.Max((double)bounds.Y + radius - y, y - ((double)bounds.Bottom - radius)));
        return dx * dx + dy * dy <= (double)radius * radius;
    }
}