namespace ScratchGround;

/// <summary>A time-based transition of a rectangle's position and size.</summary>
/// <remarks>
/// Four <see cref="ScalarTransition"/>s (X, Y, width and height) sharing one duration and easing. Times are seconds on any
/// clock that only moves forward, such as the frame time the host gives you. Pair it with
/// <see cref="ElementPresentation.MapSubtreeToBounds"/> to move an element smoothly to where layout puts it.
/// </remarks>
public sealed class BoundsTransition
{
    private readonly ScalarTransition x;
    private readonly ScalarTransition y;
    private readonly ScalarTransition width;
    private readonly ScalarTransition height;

    /// <summary>Creates a transition resting at <paramref name="initialBounds"/>.</summary>
    /// <param name="initialBounds">The starting bounds; finite, with a width and height of 0 or more.</param>
    /// <param name="durationSeconds">How long each retarget takes, in seconds; finite and above 0.</param>
    /// <param name="easing">Maps progress from 0 to 1 onto eased progress, such as <see cref="Easing.OutCubic"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="initialBounds"/> is not finite or has a negative size, or <paramref name="durationSeconds"/> is
    /// not finite or not above 0.
    /// </exception>
    /// <exception cref="ArgumentNullException"><paramref name="easing"/> is null.</exception>
    public BoundsTransition(DrawRect initialBounds, double durationSeconds, Func<float, float> easing)
    {
        ValidateBounds(initialBounds, nameof(initialBounds));
        x = new(initialBounds.X, durationSeconds, easing);
        y = new(initialBounds.Y, durationSeconds, easing);
        width = new(initialBounds.Width, durationSeconds, easing);
        height = new(initialBounds.Height, durationSeconds, easing);
    }

    /// <summary>The bounds at the last <see cref="Advance"/>, with width and height kept at 0 or more.</summary>
    public DrawRect Value => new(x.Value, y.Value, Math.Max(width.Value, 0), Math.Max(height.Value, 0));

    /// <summary>The bounds the transition is heading for.</summary>
    public DrawRect Target => new(x.Target, y.Target, width.Target, height.Target);

    /// <summary>Whether the bounds have not yet reached <see cref="Target"/>.</summary>
    public bool IsRunning => x.IsRunning || y.IsRunning || width.IsRunning || height.IsRunning;

    /// <summary>Retargets from the bounds reached at <paramref name="nowSeconds"/>.</summary>
    /// <param name="target">The new bounds to head for; finite, with a width and height of 0 or more.</param>
    /// <param name="nowSeconds">The current time in seconds; finite, 0 or more, and not earlier than the last sample.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="target"/> is not finite or has a negative size, or <paramref name="nowSeconds"/> is negative,
    /// not finite or earlier than the last sample while running.
    /// </exception>
    public void Retarget(DrawRect target, double nowSeconds)
    {
        ValidateBounds(target, nameof(target));
        x.Retarget(target.X, nowSeconds);
        y.Retarget(target.Y, nowSeconds);
        width.Retarget(target.Width, nowSeconds);
        height.Retarget(target.Height, nowSeconds);
    }

    /// <summary>Samples the transition; returns true while another frame is needed.</summary>
    /// <param name="nowSeconds">The current time in seconds; finite, 0 or more, and not earlier than the last sample.</param>
    /// <returns>True while the transition is still running.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="nowSeconds"/> is negative or not finite, or earlier than the last sample while running.
    /// </exception>
    /// <exception cref="InvalidOperationException">The easing function returned a non-finite value.</exception>
    public bool Advance(double nowSeconds)
    {
        bool xRunning = x.Advance(nowSeconds);
        bool yRunning = y.Advance(nowSeconds);
        bool widthRunning = width.Advance(nowSeconds);
        bool heightRunning = height.Advance(nowSeconds);
        return xRunning || yRunning || widthRunning || heightRunning;
    }

    /// <summary>Immediately sets both current and target bounds, returning whether state changed.</summary>
    /// <param name="bounds">The bounds to jump to; finite, with a width and height of 0 or more.</param>
    /// <returns>True when the bounds or running state changed.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bounds"/> is not finite or has a negative size.</exception>
    public bool Snap(DrawRect bounds)
    {
        ValidateBounds(bounds, nameof(bounds));
        bool changed = x.Snap(bounds.X);
        changed |= y.Snap(bounds.Y);
        changed |= width.Snap(bounds.Width);
        changed |= height.Snap(bounds.Height);
        return changed;
    }

    private static void ValidateBounds(DrawRect bounds, string parameterName)
    {
        if (!float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y) || !float.IsFinite(bounds.Width) ||
            !float.IsFinite(bounds.Height) || bounds.Width < 0 || bounds.Height < 0)
        {
            throw new ArgumentOutOfRangeException(parameterName, bounds,
                "Bounds must be finite and have non-negative dimensions.");
        }
    }
}
