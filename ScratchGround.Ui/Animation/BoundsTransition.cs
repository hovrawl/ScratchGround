namespace ScratchGround;

/// <summary>A time-based transition of a rectangle's position and size.</summary>
public sealed class BoundsTransition
{
    private readonly ScalarTransition x;
    private readonly ScalarTransition y;
    private readonly ScalarTransition width;
    private readonly ScalarTransition height;

    public BoundsTransition(DrawRect initialBounds, double durationSeconds, Func<float, float> easing)
    {
        ValidateBounds(initialBounds, nameof(initialBounds));
        x = new(initialBounds.X, durationSeconds, easing);
        y = new(initialBounds.Y, durationSeconds, easing);
        width = new(initialBounds.Width, durationSeconds, easing);
        height = new(initialBounds.Height, durationSeconds, easing);
    }

    public DrawRect Value => new(x.Value, y.Value, Math.Max(width.Value, 0), Math.Max(height.Value, 0));

    public DrawRect Target => new(x.Target, y.Target, width.Target, height.Target);

    public bool IsRunning => x.IsRunning || y.IsRunning || width.IsRunning || height.IsRunning;

    /// <summary>Retargets from the bounds reached at <paramref name="nowSeconds"/>.</summary>
    public void Retarget(DrawRect target, double nowSeconds)
    {
        ValidateBounds(target, nameof(target));
        x.Retarget(target.X, nowSeconds);
        y.Retarget(target.Y, nowSeconds);
        width.Retarget(target.Width, nowSeconds);
        height.Retarget(target.Height, nowSeconds);
    }

    /// <summary>Samples the transition; returns true while another frame is needed.</summary>
    public bool Advance(double nowSeconds)
    {
        bool xRunning = x.Advance(nowSeconds);
        bool yRunning = y.Advance(nowSeconds);
        bool widthRunning = width.Advance(nowSeconds);
        bool heightRunning = height.Advance(nowSeconds);
        return xRunning || yRunning || widthRunning || heightRunning;
    }

    /// <summary>Immediately sets both current and target bounds, returning whether state changed.</summary>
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
