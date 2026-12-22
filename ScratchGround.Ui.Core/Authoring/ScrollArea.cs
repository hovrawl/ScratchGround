namespace ScratchGround;

/// <summary>The direction a <see cref="ScrollArea"/> scrolls in.</summary>
public enum ScrollAxis
{
    /// <summary>Up and down; the content is taller than the viewport.</summary>
    Vertical,

    /// <summary>Left and right; the content is wider than the viewport, like a strip of cards.</summary>
    Horizontal,
}

/// <summary>
/// Scrolling for one clipped region of a description, up and down or left and right (<see cref="ScrollAxis"/>). The application keeps one per region, gives
/// <see cref="Clip"/> to the viewport element, calls <see cref="Measure"/> with each arranged frame, and routes the
/// wheel, thumb drags and touch here. It owns no input routing, focus or painting: which events reach it, how far a
/// wheel detent goes, where and how a thumb is drawn, and when to arrange again stay with the application. On touch
/// screens it follows a finger and flings (<see cref="HandleTouch"/>, <see cref="Advance"/>).
/// </summary>
/// <remarks>
/// Give the viewport's children a Fit (or Fixed) size along the axis: a Grow child fills the viewport and leaves
/// nothing to scroll.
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
    /// <summary>How far, in DIPs, a finger moves before a press becomes a drag. Hosts use the same distance to drop
    /// the press, so a drag never clicks what it started on.</summary>
    internal const float TouchSlop = 10;

    // Flings slow down exponentially with this time constant, in seconds (close to the platforms' own feel), and stop
    // below MinimumFlingSpeed DIPs per second.
    private const double FlingTimeConstant = 0.325;
    private const float MinimumFlingSpeed = 20;
    private const float MaximumFlingSpeed = 8000;
    private const double VelocityWindow = 0.1;

    private float dragStartPointer;
    private float dragStartOffset;
    private DrawRect? viewportBounds;
    private TouchState touch;
    private float touchStartX;
    private float touchStartY;
    private float touchStartOffset;
    private readonly (double Time, float Position)[] samples = new (double, float)[8];
    private int sampleCount;
    private int sampleNext;
    private double flingStartTime;
    private float flingStartOffset;
    private float flingVelocity;
    private bool flingStarted;

    private enum TouchState : byte
    {
        None,
        Pending,
        Dragging,
    }

    /// <summary>Creates the scroll state for the element at <paramref name="viewport"/>, scrolled to the top, scrolling
    /// up and down.</summary>
    /// <param name="viewport">The address of the element that clips and scrolls its children.</param>
    /// <exception cref="ArgumentNullException"><paramref name="viewport"/> is null.</exception>
    public ScrollArea(ElementAddress viewport)
        : this(viewport, ScrollAxis.Vertical)
    {
    }

    /// <summary>Creates the scroll state for the element at <paramref name="viewport"/>, scrolling along
    /// <paramref name="axis"/>, at the start.</summary>
    /// <param name="viewport">The address of the element that clips and scrolls its children.</param>
    /// <param name="axis">Up and down, or left and right.</param>
    /// <exception cref="ArgumentNullException"><paramref name="viewport"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="axis"/> is not a <see cref="ScrollAxis"/>.</exception>
    public ScrollArea(ElementAddress viewport, ScrollAxis axis)
    {
        ArgumentNullException.ThrowIfNull(viewport);
        if (axis is not (ScrollAxis.Vertical or ScrollAxis.Horizontal))
        {
            throw new ArgumentOutOfRangeException(nameof(axis), axis, "Use ScrollAxis.Vertical or ScrollAxis.Horizontal.");
        }

        Viewport = viewport;
        Axis = axis;
    }

    /// <summary>The element that clips and scrolls its children.</summary>
    public ElementAddress Viewport { get; }

    /// <summary>The direction it scrolls in.</summary>
    public ScrollAxis Axis { get; }

    /// <summary>Whether a finger is dragging the content, between a <see cref="HandleTouch"/> that started the drag
    /// and the one that ended it.</summary>
    public bool IsDragging => touch == TouchState.Dragging;

    /// <summary>Whether a fling is still moving the content; keep calling <see cref="Advance"/> each frame while it
    /// is, for example by reporting an active animation.</summary>
    public bool IsFlinging => flingVelocity != 0;

    /// <summary>The offset, its range and the thumb arithmetic.</summary>
    public ScrollModel Model { get; } = new();

    /// <summary>How far the content is scrolled, in logical units (DIPs): up for a vertical area, left for a horizontal
    /// one; 0 is the start.</summary>
    public float Offset => Model.Offset;

    /// <summary>Whether the content, as last measured, is longer than the viewport along the axis.</summary>
    public bool CanScroll => Model.CanScroll;

    /// <summary>Whether a thumb drag is in progress, between <see cref="BeginThumbDrag"/> and <see cref="EndThumbDrag"/>.</summary>
    public bool IsDraggingThumb { get; private set; }

    /// <summary>
    /// The viewport's clip along the axis, scrolled by <see cref="Offset"/> and marked as scrolling
    /// (<see cref="ElementClip.ScrollsY"/> or <see cref="ElementClip.ScrollsX"/>), and across it unless turned off.
    /// </summary>
    /// <param name="horizontal">For a vertical area, whether the viewport also cuts its content at the left and right
    /// edges. For a horizontal area it names the other direction: whether the viewport also cuts at the top and
    /// bottom.</param>
    /// <returns>The clip to set as the viewport's <see cref="ElementOptions.Clip"/>.</returns>
    public ElementClip Clip(bool horizontal = true) => Axis == ScrollAxis.Vertical
        ? new ElementClip(horizontal, Vertical: true, OffsetY: Model.Offset) { ScrollsY = true }
        : new ElementClip(Horizontal: true, Vertical: horizontal, OffsetX: Model.Offset) { ScrollsX = true };

    /// <summary>
    /// Reads the viewport's size and its content's extent along the axis from a frame arranged with
    /// <see cref="Clip"/>, and keeps the offset in range. The content is everything the viewport clips directly (not
    /// floating elements, nor what a nested clip cuts), plus the viewport's end padding. Returns whether the offset
    /// changed. A frame without the viewport changes nothing. It also remembers where the viewport is, for
    /// <see cref="HandleTouch"/>.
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

        viewportBounds = viewport.Bounds;
        ElementPadding padding = viewport.Options.Layout.EffectivePadding;
        bool vertical = Axis == ScrollAxis.Vertical;
        float extent = vertical ? padding.Top + padding.Bottom : padding.Left + padding.Right;
        foreach (ArrangedElement element in frame.Elements)
        {
            IReadOnlyList<string> clips = element.ClipAncestors;
            if (clips.Count > 0 && string.Equals(clips[^1], viewport.Path, StringComparison.Ordinal))
            {
                // Children sit Offset further back than they would unscrolled.
                extent = vertical
                    ? Math.Max(extent, element.Bounds.Bottom + Model.Offset - viewport.Bounds.Y + padding.Bottom)
                    : Math.Max(extent, element.Bounds.Right + Model.Offset - viewport.Bounds.X + padding.Right);
            }
        }

        float before = Model.Offset;
        Model.Configure(vertical ? viewport.Bounds.Height : viewport.Bounds.Width, extent);
        return Model.Offset != before;
    }

    /// <summary>
    /// Scrolls for a wheel event: <paramref name="wheelDelta"/> is in native 120-unit detents (positive away from the
    /// user, which scrolls back towards the start), <paramref name="detentDistance"/> how far one detent moves. Returns
    /// whether it moved. For a horizontal area this treats the delta as a vertical wheel; use
    /// <see cref="Wheel(UiInputEvent, float)"/> to take sideways wheels and Shift as well.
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

    /// <summary>
    /// Scrolls for a <see cref="UiInputKind.PointerWheel"/> event in the area's direction: a vertical area takes the
    /// up-and-down wheel; a horizontal area takes a sideways wheel (or trackpad swipe), and the up-and-down wheel
    /// while Shift is held. Returns whether it moved; false for any other event, or a wheel in the other direction,
    /// so it can go to an outer area.
    /// </summary>
    /// <param name="input">The input event.</param>
    /// <param name="detentDistance">How far one detent scrolls, in logical units (DIPs).</param>
    /// <returns>True when the offset changed.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="detentDistance"/> is negative or not finite.</exception>
    public bool Wheel(UiInputEvent input, float detentDistance = 48)
    {
        if (input.Kind != UiInputKind.PointerWheel)
        {
            return false;
        }

        if (Axis == ScrollAxis.Vertical)
        {
            return !input.HorizontalWheel && !input.Shift && Wheel(input.WheelDelta, detentDistance);
        }

        if (input.HorizontalWheel)
        {
            // A sideways wheel is positive to the right, which moves further along.
            return Wheel(-input.WheelDelta, detentDistance);
        }

        return input.Shift && Wheel(input.WheelDelta, detentDistance);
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

        if (Axis == ScrollAxis.Horizontal)
        {
            float left = target.Bounds.X + Model.Offset - viewport.Bounds.X;
            return Model.EnsureVisible(left, left + target.Bounds.Width);
        }

        float top = target.Bounds.Y + Model.Offset - viewport.Bounds.Y;
        return Model.EnsureVisible(top, top + target.Bounds.Height);
    }

    /// <summary>
    /// Where a thumb of the given thickness goes, against the viewport's right edge (a horizontal area: its bottom
    /// edge) and inset from its edges, in the frame's coordinates; null when the content fits or the viewport is
    /// absent. The application paints it and hit-tests it, for example with <see cref="BeginThumbDrag"/>.
    /// </summary>
    /// <param name="frame">The arranged frame holding the viewport.</param>
    /// <param name="width">The thumb's thickness in logical units (DIPs): its width, or its height for a horizontal
    /// area.</param>
    /// <param name="inset">The gap between the thumb and the viewport's edges.</param>
    /// <param name="minimumHeight">The thumb's smallest length along the axis.</param>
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

        bool vertical = Axis == ScrollAxis.Vertical;
        float track = (vertical ? viewport.Bounds.Height : viewport.Bounds.Width) - 2 * inset;
        if (Model.Thumb(track, minimumHeight) is not { } thumb)
        {
            return null;
        }

        if (!vertical)
        {
            return new DrawRect(viewport.Bounds.X + inset + thumb.Top, viewport.Bounds.Bottom - inset - width,
                thumb.Height, width);
        }

        return new DrawRect(viewport.Bounds.Right - inset - width, viewport.Bounds.Y + inset + thumb.Top, width,
            thumb.Height);
    }

    /// <summary>Starts a thumb drag at a pointer position along the track (any consistent coordinate along the axis:
    /// y for a vertical area, x for a horizontal one).</summary>
    /// <param name="pointerY">The pointer's position along the axis when the drag starts.</param>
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
    /// <param name="pointerY">The pointer's position along the axis, in the same coordinates as
    /// <see cref="BeginThumbDrag"/>.</param>
    /// <param name="trackHeight">The length of the track the thumb moves in (the viewport's length along the axis less
    /// twice the inset).</param>
    /// <param name="minimumThumbHeight">The smallest thumb length, as passed to <see cref="ThumbBounds"/>.</param>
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

    /// <summary>
    /// Follows a finger or pen: call it from the app's input handler with every event, before the app's own pointer
    /// handling. A touch or pen press inside the viewport (as last measured) becomes a drag once it moves
    /// <c>10</c> DIPs mostly along the axis; the content then follows it, and lifting it starts a fling that
    /// <see cref="Advance"/> moves. Returns true when it used the event (the drag moved or ended), so the app can skip
    /// its own handling; it returns false for the press itself, so a tap still clicks. Mouse input is ignored.
    /// </summary>
    /// <remarks>
    /// A press that moves mostly across the axis is left alone, so a sideways strip inside a scrolling page can both
    /// be given the events: call the inner area first, and give the event to the outer one only when the inner
    /// returns false. Once a drag starts, the host drops its press, so letting go doesn't click.
    /// </remarks>
    /// <param name="input">The input event.</param>
    /// <returns>True when the event moved or ended a drag.</returns>
    public bool HandleTouch(UiInputEvent input)
    {
        bool touchLike = input.PointerKind is UiPointerKind.Touch or UiPointerKind.Pen;
        switch (input.Kind)
        {
            case UiInputKind.PointerDown when touchLike && input.Button == UiPointerButton.Primary:
                StopFling();
                touch = viewportBounds is { } bounds && Contains(bounds, input.X, input.Y) && CanScroll
                    ? TouchState.Pending
                    : TouchState.None;
                touchStartX = input.X;
                touchStartY = input.Y;
                touchStartOffset = Model.Offset;
                sampleCount = 0;
                sampleNext = 0;
                return false;

            case UiInputKind.PointerMoved when touchLike && touch != TouchState.None:
            {
                float along = Along(input.X, input.Y) - Along(touchStartX, touchStartY);
                if (touch == TouchState.Pending)
                {
                    float across = Across(input.X, input.Y) - Across(touchStartX, touchStartY);
                    if (Math.Abs(along) < TouchSlop && Math.Abs(across) < TouchSlop)
                    {
                        return false;
                    }

                    if (Math.Abs(across) > Math.Abs(along))
                    {
                        touch = TouchState.None;
                        return false;
                    }

                    // Start from here, so the content doesn't jump by the slop.
                    touch = TouchState.Dragging;
                    touchStartX = input.X;
                    touchStartY = input.Y;
                    touchStartOffset = Model.Offset;
                    along = 0;
                }

                AddSample(input.TimeSeconds, Along(input.X, input.Y));
                Model.ScrollTo(touchStartOffset - along);
                return true;
            }

            case UiInputKind.PointerUp when touchLike && touch != TouchState.None:
            {
                bool dragging = touch == TouchState.Dragging;
                touch = TouchState.None;
                if (!dragging)
                {
                    return false;
                }

                AddSample(input.TimeSeconds, Along(input.X, input.Y));
                float velocity = -Velocity(input.TimeSeconds);
                if (Math.Abs(velocity) >= MinimumFlingSpeed && CanScroll)
                {
                    flingVelocity = Math.Clamp(velocity, -MaximumFlingSpeed, MaximumFlingSpeed);
                    flingStartOffset = Model.Offset;
                    flingStartTime = input.TimeSeconds;
                    flingStarted = true;
                }

                return true;
            }

            case UiInputKind.PointerLeft when touch != TouchState.None:
            {
                bool dragging = touch == TouchState.Dragging;
                touch = TouchState.None;
                return dragging;
            }
        }

        return false;
    }

    /// <summary>
    /// Moves a fling on to <paramref name="timeSeconds"/> (on the clock of <see cref="UiInputEvent.TimeSeconds"/> and
    /// the host's animation hooks). Returns true while the content is still moving; describe and draw again when it
    /// does. A fling slows down by itself and stops at either end, or when a new press starts.
    /// </summary>
    /// <param name="timeSeconds">The current time in seconds.</param>
    /// <returns>True when the offset changed.</returns>
    public bool Advance(double timeSeconds)
    {
        if (flingVelocity == 0)
        {
            return false;
        }

        if (!flingStarted)
        {
            flingStartTime = timeSeconds;
            flingStarted = true;
        }

        double elapsed = Math.Max(0, timeSeconds - flingStartTime);
        double decay = Math.Exp(-elapsed / FlingTimeConstant);
        float target = flingStartOffset + (float)(flingVelocity * FlingTimeConstant * (1 - decay));
        bool moved = Model.ScrollTo(target);
        bool atEnd = Model.Offset <= 0 && flingVelocity < 0 || Model.Offset >= Model.MaxOffset && flingVelocity > 0;
        if (Math.Abs(flingVelocity * decay) < MinimumFlingSpeed || atEnd)
        {
            StopFling();
        }

        return moved;
    }

    /// <summary>Stops a fling where it is, for example when the app scrolls the area itself.</summary>
    public void StopFling()
    {
        flingVelocity = 0;
        flingStarted = false;
    }

    private float Along(float x, float y) => Axis == ScrollAxis.Vertical ? y : x;

    private float Across(float x, float y) => Axis == ScrollAxis.Vertical ? x : y;

    private void AddSample(double time, float position)
    {
        samples[sampleNext] = (time, position);
        sampleNext = (sampleNext + 1) % samples.Length;
        sampleCount = Math.Min(sampleCount + 1, samples.Length);
    }

    /// <summary>The finger's speed along the axis in DIPs per second, over the samples of the last 100 ms.</summary>
    private float Velocity(double now)
    {
        if (sampleCount < 2)
        {
            return 0;
        }

        int newest = (sampleNext - 1 + samples.Length) % samples.Length;
        (double Time, float Position) last = samples[newest];
        (double Time, float Position) first = last;
        for (int i = 1; i < sampleCount; i++)
        {
            (double Time, float Position) sample = samples[(newest - i + samples.Length) % samples.Length];
            if (now - sample.Time > VelocityWindow)
            {
                break;
            }

            first = sample;
        }

        double span = last.Time - first.Time;
        return span <= 0 ? 0 : (float)((last.Position - first.Position) / span);
    }

    private static bool Contains(DrawRect bounds, float x, float y) =>
        x >= bounds.X && x < bounds.X + bounds.Width && y >= bounds.Y && y < bounds.Y + bounds.Height;
}
