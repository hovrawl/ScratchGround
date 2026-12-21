namespace ScratchGround;

/// <summary>
/// Vertical scrolling for one clipped region of a description. The application keeps one per region, gives
/// <see cref="Clip"/> to the viewport element, calls <see cref="Measure"/> with each arranged frame, and routes the
/// wheel and thumb drags here. It owns no input routing, focus, painting or animation: which events reach it, how
/// far a wheel detent goes, where and how a thumb is drawn, and when to arrange again stay with the application.
/// </summary>
/// <remarks>
/// Give the viewport's children a Fit (or Fixed) height: a Grow child fills the viewport and leaves nothing to scroll.
/// The content's extent is read from the frame, so it is one arrangement behind a description change; when
/// <see cref="Measure"/> reports that the offset moved, arrange again before presenting.
/// Offsets and sizes are in logical units (DIPs).
/// </remarks>
/// <example>
/// <code>
/// readonly ScrollArea results = new(ElementAddress.Root("panel").Child("results"));
///
/// // In the description:
/// using (ui.OpenElement("results", new ElementOptions
///        {
///            Layout = new ElementLayout(Gap: 4) { Width = ElementSize.Grow, Height = ElementSize.Grow },
///            Clip = results.Clip()
///        }))
/// { /* rows with Fit or Fixed heights */ }
///
/// // After each arrange:
/// if (results.Measure(frame)) { /* arrange again before presenting */ }
///
/// // On a wheel event over the viewport:
/// if (results.Wheel(wheelDelta)) { /* describe and arrange again */ }
/// </code>
/// </example>
public sealed class ScrollArea
{
    private float dragStartPointer;
    private float dragStartOffset;

    /// <summary>Creates the scroll state for the element at <paramref name="viewport"/>, scrolled to the top.</summary>
    /// <param name="viewport">The address of the element that clips and scrolls its children.</param>
    /// <exception cref="ArgumentNullException"><paramref name="viewport"/> is null.</exception>
    public ScrollArea(ElementAddress viewport)
    {
        ArgumentNullException.ThrowIfNull(viewport);
        Viewport = viewport;
    }

    /// <summary>The element that clips and scrolls its children.</summary>
    public ElementAddress Viewport { get; }

    /// <summary>The offset, its range and the thumb arithmetic.</summary>
    public ScrollModel Model { get; } = new();

    /// <summary>How far the content is scrolled up, in logical units (DIPs); 0 is the top.</summary>
    public float Offset => Model.Offset;

    /// <summary>Whether the content, as last measured, is taller than the viewport.</summary>
    public bool CanScroll => Model.CanScroll;

    /// <summary>Whether a thumb drag is in progress, between <see cref="BeginThumbDrag"/> and <see cref="EndThumbDrag"/>.</summary>
    public bool IsDraggingThumb { get; private set; }

    /// <summary>
    /// The viewport's clip: vertical, scrolled by <see cref="Offset"/> and marked with
    /// <see cref="ElementClip.ScrollsY"/>, and horizontal unless turned off.
    /// </summary>
    /// <param name="horizontal">Whether the viewport also cuts its content at the left and right edges.</param>
    /// <returns>The clip to set as the viewport's <see cref="ElementOptions.Clip"/>.</returns>
    public ElementClip Clip(bool horizontal = true) =>
        new(horizontal, Vertical: true, OffsetY: Model.Offset) { ScrollsY = true };

    /// <summary>
    /// Reads the viewport's height and its content's extent from a frame arranged with <see cref="Clip"/>, and keeps
    /// the offset in range. The content is everything the viewport clips directly (not floating elements, nor what a
    /// nested clip cuts), plus the viewport's bottom padding. Returns whether the offset changed. A frame without the
    /// viewport changes nothing.
    /// </summary>
    /// <param name="frame">A frame arranged from a description whose viewport uses <see cref="Clip"/>.</param>
    /// <returns>True when the offset moved to stay in range; arrange again before presenting.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> is null.</exception>
    public bool Measure(ElementFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArrangedElement? viewport = frame.FindElement(Viewport);
        if (viewport is null)
        {
            return false;
        }

        ElementPadding padding = viewport.Options.Layout.EffectivePadding;
        float extent = padding.Top + padding.Bottom;
        foreach (ArrangedElement element in frame.Elements)
        {
            IReadOnlyList<string> clips = element.ClipAncestors;
            if (clips.Count > 0 && string.Equals(clips[^1], viewport.Path, StringComparison.Ordinal))
            {
                // Children sit Offset higher than they would unscrolled.
                extent = Math.Max(extent, element.Bounds.Bottom + Model.Offset - viewport.Bounds.Y + padding.Bottom);
            }
        }

        float before = Model.Offset;
        Model.Configure(viewport.Bounds.Height, extent);
        return Model.Offset != before;
    }

    /// <summary>
    /// Scrolls for a wheel event: <paramref name="wheelDelta"/> is in native 120-unit detents (positive away from the
    /// user, which scrolls up), <paramref name="detentDistance"/> how far one detent moves. Returns whether it moved.
    /// </summary>
    /// <param name="wheelDelta">The wheel delta as Windows reports it; 120 is one detent.</param>
    /// <param name="detentDistance">How far one detent scrolls, in logical units (DIPs).</param>
    /// <returns>True when the offset changed.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="detentDistance"/> is negative or not finite.</exception>
    public bool Wheel(int wheelDelta, float detentDistance = 48)
    {
        if (!float.IsFinite(detentDistance) || detentDistance < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(detentDistance), detentDistance,
                "The detent distance must be finite and non-negative.");
        }

        return Model.ScrollBy(-wheelDelta / 120f * detentDistance);
    }

    /// <summary>Scrolls by the least amount that shows an element of the viewport's content. Returns whether it moved.</summary>
    /// <param name="frame">The frame <paramref name="target"/> comes from.</param>
    /// <param name="target">An element inside the viewport.</param>
    /// <returns>True when the offset changed; false also when the frame has no viewport.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> or <paramref name="target"/> is null.</exception>
    public bool EnsureVisible(ElementFrame frame, ArrangedElement target)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(target);
        ArrangedElement? viewport = frame.FindElement(Viewport);
        if (viewport is null)
        {
            return false;
        }

        float top = target.Bounds.Y + Model.Offset - viewport.Bounds.Y;
        return Model.EnsureVisible(top, top + target.Bounds.Height);
    }

    /// <summary>
    /// Where a thumb of the given width goes, against the viewport's right edge and inset from its edges, in the
    /// frame's coordinates; null when the content fits or the viewport is absent. The application paints it and
    /// hit-tests it, for example with <see cref="BeginThumbDrag"/>.
    /// </summary>
    /// <param name="frame">The arranged frame holding the viewport.</param>
    /// <param name="width">The thumb width in logical units (DIPs).</param>
    /// <param name="inset">The gap between the thumb and the viewport's right, top and bottom edges.</param>
    /// <param name="minimumHeight">The smallest thumb height.</param>
    /// <returns>The thumb's bounds, or null when there is nothing to scroll or no viewport.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> is null.</exception>
    public DrawRect? ThumbBounds(ElementFrame frame, float width, float inset = 2, float minimumHeight = 24)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArrangedElement? viewport = frame.FindElement(Viewport);
        if (viewport is null)
        {
            return null;
        }

        float track = viewport.Bounds.Height - 2 * inset;
        if (Model.Thumb(track, minimumHeight) is not { } thumb)
        {
            return null;
        }

        return new DrawRect(viewport.Bounds.Right - inset - width, viewport.Bounds.Y + inset + thumb.Top, width,
            thumb.Height);
    }

    /// <summary>Starts a thumb drag at a pointer position along the track (any consistent vertical coordinate).</summary>
    /// <param name="pointerY">The pointer's vertical position when the drag starts.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pointerY"/> is not finite.</exception>
    public void BeginThumbDrag(float pointerY)
    {
        if (!float.IsFinite(pointerY))
        {
            throw new ArgumentOutOfRangeException(nameof(pointerY), pointerY, "The pointer position must be finite.");
        }

        dragStartPointer = pointerY;
        dragStartOffset = Model.Offset;
        IsDraggingThumb = true;
    }

    /// <summary>
    /// Moves the content so the thumb follows the pointer since <see cref="BeginThumbDrag"/>, for a track and minimum
    /// thumb height matching the painted thumb. Returns whether the offset changed; does nothing when not dragging.
    /// </summary>
    /// <param name="pointerY">The pointer's vertical position, in the same coordinates as <see cref="BeginThumbDrag"/>.</param>
    /// <param name="trackHeight">The height of the track the thumb moves in (the viewport height less twice the inset).</param>
    /// <param name="minimumThumbHeight">The smallest thumb height, as passed to <see cref="ThumbBounds"/>.</param>
    /// <returns>True when the offset changed.</returns>
    public bool DragThumbTo(float pointerY, float trackHeight, float minimumThumbHeight = 24)
    {
        if (!IsDraggingThumb || !float.IsFinite(pointerY) ||
            Model.Thumb(trackHeight, minimumThumbHeight) is not { } thumb)
        {
            return false;
        }

        float travel = trackHeight - thumb.Height;
        if (travel <= 0)
        {
            return false;
        }

        return Model.ScrollTo(dragStartOffset + (pointerY - dragStartPointer) * Model.MaxOffset / travel);
    }

    /// <summary>Ends a thumb drag; later <see cref="DragThumbTo"/> calls do nothing until the next <see cref="BeginThumbDrag"/>.</summary>
    public void EndThumbDrag() => IsDraggingThumb = false;
}
