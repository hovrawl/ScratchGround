namespace ScratchGround;

/// <summary>
/// A dot's horizontal extent and height, in logical units. The dot is vertically centered on a line
/// the caller chooses, so only its height is stored.
/// </summary>
public readonly record struct DotRect(float Left, float Right, float Height)
{
    public float Width => Right - Left;
}

/// <summary>
/// A row of dots added left to right. A new dot buds from the previous one like a dividing cell: its
/// right edge stretches out toward its slot while its left edge lags behind, so it forms a neck that
/// pinches before it separates and settles. The first dot has nothing to bud from, so it pops in with a
/// small overshoot. Pure geometry as a function of time (injected as seconds), so it can be tested and
/// can drive a per-frame redraw of just the strip.
/// </summary>
public sealed class DotStrip(float size, float gap, float padding, int maxDots)
{
    public const double DurationSeconds = 0.4;

    // The right edge leads; the left edge starts this fraction of the way through.
    private const float RightEdgePortion = 0.6f;
    private const float LeftEdgeDelay = 0.25f;

    // How much the neck pinches the height at its narrowest, as a fraction of the dot's height.
    private const float Pinch = 0.3f;

    private readonly List<double> starts = [];

    /// <summary>The number of dots, including any still animating.</summary>
    public int Count => starts.Count;

    /// <summary>Adds a dot that starts animating at <paramref name="now"/>. False if the strip is full.</summary>
    public bool TryAdd(double now)
    {
        if (starts.Count >= maxDots)
        {
            return false;
        }

        starts.Add(now);
        return true;
    }

    /// <summary>Finishes every animation at once, leaving the dots at their slots.</summary>
    public void SettleAll()
    {
        for (int i = 0; i < starts.Count; i++)
        {
            starts[i] = double.NegativeInfinity;
        }
    }

    public bool IsAnimating(double now)
    {
        foreach (double start in starts)
        {
            if (now - start < DurationSeconds)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Where dot <paramref name="index"/> rests.</summary>
    public DotRect Slot(int index)
    {
        float left = padding + index * (size + gap);
        return new DotRect(left, left + size, size);
    }

    /// <summary>
    /// Where dot <paramref name="index"/> is at <paramref name="now"/>. A dot buds from where the previous
    /// dot is right now (not from its slot), so dots added in quick succession follow one another.
    /// </summary>
    public DotRect Rect(int index, double now)
    {
        double elapsed = now - starts[index];
        DotRect slot = Slot(index);

        if (elapsed >= DurationSeconds)
        {
            return slot;
        }

        elapsed = Math.Max(0, elapsed);

        return index == 0
            ? PopIn(elapsed, slot)
            : Cloned(elapsed, Rect(index - 1, now), slot);
    }

    public IReadOnlyList<DotRect> Rects(double now)
    {
        var rects = new List<DotRect>(starts.Count);

        for (int i = 0; i < starts.Count; i++)
        {
            rects.Add(Rect(i, now));
        }

        return rects;
    }

    /// <summary>Grows from nothing at its slot's center, overshooting a little before settling.</summary>
    public static DotRect PopIn(double elapsed, DotRect slot)
    {
        float t = Easing.Clamp01((float)(elapsed / DurationSeconds));
        float scale = Easing.OutBack(t);
        float center = (slot.Left + slot.Right) / 2;
        float half = slot.Width * scale / 2;

        return new DotRect(center - half, center + half, slot.Height * scale);
    }

    /// <summary>
    /// Buds out of <paramref name="from"/> (the previous dot) into <paramref name="slot"/>. At the start it
    /// coincides with <paramref name="from"/>. The width never drops below the dot's own width, because
    /// the left edge never overtakes the right edge's lead.
    /// </summary>
    public static DotRect Cloned(double elapsed, DotRect from, DotRect slot)
    {
        float t = Easing.Clamp01((float)(elapsed / DurationSeconds));

        float rightProgress = Easing.OutCubic(t / RightEdgePortion);
        float leftProgress = Easing.OutCubic((t - LeftEdgeDelay) / (1 - LeftEdgeDelay));

        float right = Easing.Lerp(from.Right, slot.Right, rightProgress);
        float left = Easing.Lerp(from.Left, slot.Left, leftProgress);
        // Start at the previous dot's current height (so there is no jump if it is still animating), blend
        // to this dot's own height, and pinch the neck in between.
        float height = Easing.Lerp(from.Height, slot.Height, t) * (1 - Pinch * MathF.Sin(MathF.PI * t));

        return new DotRect(left, right, height);
    }
}
