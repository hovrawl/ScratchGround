namespace ScratchGround;

/// <summary>
/// The vertical scroll position of a viewport onto taller content, in logical units. Pure arithmetic: it
/// keeps the offset within range and says how to show a position, and where a scroll thumb goes.
/// </summary>
public sealed class ScrollModel
{
    public float Offset { get; private set; }

    public float ViewportHeight { get; private set; }

    public float ContentHeight { get; private set; }

    /// <summary>The largest offset: how far the content extends past the viewport (0 when it fits).</summary>
    public float MaxOffset => Math.Max(0, ContentHeight - ViewportHeight);

    public bool CanScroll => MaxOffset > 0;

    /// <summary>Sets the sizes (for example after the text or the box changed) and keeps the offset in range.</summary>
    public void Configure(float viewportHeight, float contentHeight)
    {
        ViewportHeight = Math.Max(0, viewportHeight);
        ContentHeight = Math.Max(0, contentHeight);
        Offset = Math.Clamp(Offset, 0, MaxOffset);
    }

    /// <summary>Scrolls to an absolute offset. Returns whether the offset changed.</summary>
    public bool ScrollTo(float offset)
    {
        float clamped = Math.Clamp(offset, 0, MaxOffset);

        if (clamped == Offset)
        {
            return false;
        }

        Offset = clamped;
        return true;
    }

    public bool ScrollBy(float delta)
    {
        return ScrollTo(Offset + delta);
    }

    /// <summary>
    /// Scrolls by the least amount that brings the content range [top, bottom] fully into view (or its top
    /// edge, if it is taller than the viewport). Returns whether the offset changed.
    /// </summary>
    public bool EnsureVisible(float top, float bottom)
    {
        if (top < Offset)
        {
            return ScrollTo(top);
        }

        if (bottom > Offset + ViewportHeight)
        {
            return ScrollTo(Math.Min(top, bottom - ViewportHeight));
        }

        return false;
    }

    /// <summary>
    /// The scroll thumb within a track of the given height: its top and height, or null when the content fits.
    /// The thumb is proportional to the visible fraction and never smaller than <paramref name="minimumHeight"/>.
    /// </summary>
    public (float Top, float Height)? Thumb(float trackHeight, float minimumHeight)
    {
        if (!CanScroll || ContentHeight <= 0 || trackHeight <= 0)
        {
            return null;
        }

        float height = Math.Clamp(trackHeight * ViewportHeight / ContentHeight, Math.Min(minimumHeight, trackHeight), trackHeight);
        float top = (trackHeight - height) * (Offset / MaxOffset);
        return (top, height);
    }
}
