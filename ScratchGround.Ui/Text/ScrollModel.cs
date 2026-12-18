namespace ScratchGround;

/// <summary>
/// The vertical scroll position of a viewport onto taller content, in logical units. Pure arithmetic: it
/// keeps the offset within range and says how to show a position, and where a scroll thumb goes.
/// </summary>
/// <remarks>
/// The app owns the offset: it keeps one model per scrolling region, calls <see cref="Configure"/> when the
/// viewport or content size changes, moves it from its own input handling, and applies <see cref="Offset"/> when it
/// describes or draws the content. Nothing scrolls by itself. <see cref="ScrollArea"/> builds on it for a clipped
/// element region, and <see cref="TextEditor"/> uses it too. The names say height, but it works the same for a
/// horizontal axis.
/// </remarks>
public sealed class ScrollModel
{
    /// <summary>How far the content is scrolled, in logical units (DIPs): 0 at the top, up to <see cref="MaxOffset"/>.</summary>
    public float Offset { get; private set; }

    /// <summary>The visible height in logical units (DIPs), from the last <see cref="Configure"/>.</summary>
    public float ViewportHeight { get; private set; }

    /// <summary>The full content height in logical units (DIPs), from the last <see cref="Configure"/>.</summary>
    public float ContentHeight { get; private set; }

    /// <summary>The largest offset: how far the content extends past the viewport (0 when it fits).</summary>
    public float MaxOffset => Math.Max(0, ContentHeight - ViewportHeight);

    /// <summary>True when the content is taller than the viewport.</summary>
    public bool CanScroll => MaxOffset > 0;

    /// <summary>Sets the sizes (for example after the text or the box changed) and keeps the offset in range.</summary>
    /// <param name="viewportHeight">The visible height in logical units (DIPs); below 0 counts as 0.</param>
    /// <param name="contentHeight">The full content height in logical units (DIPs); below 0 counts as 0.</param>
    public void Configure(float viewportHeight, float contentHeight)
    {
        ViewportHeight = Math.Max(0, viewportHeight);
        ContentHeight = Math.Max(0, contentHeight);
        Offset = Math.Clamp(Offset, 0, MaxOffset);
    }

    /// <summary>Scrolls to an absolute offset. Returns whether the offset changed.</summary>
    /// <param name="offset">The new offset in logical units (DIPs); clamped to 0 through <see cref="MaxOffset"/>.</param>
    /// <returns>True when the offset changed, so the app should describe and draw again.</returns>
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

    /// <summary>Scrolls by a distance from the current offset. Returns whether the offset changed.</summary>
    /// <param name="delta">The distance in logical units (DIPs); positive scrolls further down the content.</param>
    /// <returns>True when the offset changed, so the app should describe and draw again.</returns>
    public bool ScrollBy(float delta)
    {
        return ScrollTo(Offset + delta);
    }

    /// <summary>
    /// Scrolls by the least amount that brings the content range [top, bottom] fully into view (or its top
    /// edge, if it is taller than the viewport). Returns whether the offset changed.
    /// </summary>
    /// <param name="top">The range's top, in content coordinates (logical units, DIPs).</param>
    /// <param name="bottom">The range's bottom, in content coordinates (logical units, DIPs).</param>
    /// <returns>True when the offset changed.</returns>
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
    /// <param name="trackHeight">The height of the track the thumb moves in, in logical units (DIPs).</param>
    /// <param name="minimumHeight">The smallest thumb height, in logical units (DIPs); capped at the track height.</param>
    /// <returns>The thumb's top (relative to the track) and height, or null when there is nothing to scroll.</returns>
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
