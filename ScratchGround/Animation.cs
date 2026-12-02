namespace ScratchGround;

/// <summary>
/// How an element is presented at one instant, relative to its resting layout.
/// Offsets are in logical units. Scale is about the element's center. All values are
/// independent of how the element is rounded or rendered.
/// </summary>
public readonly record struct Presentation(
    float OffsetX,
    float OffsetY,
    float ScaleX,
    float ScaleY,
    float Opacity)
{
    public static Presentation Rest { get; } = new(0, 0, 1, 1, 1);

    /// <summary>Linear blend of every component: <paramref name="t"/> 0 gives <paramref name="from"/>, 1 gives <paramref name="to"/>.</summary>
    public static Presentation Lerp(Presentation from, Presentation to, float t)
    {
        return new Presentation(
            Easing.Lerp(from.OffsetX, to.OffsetX, t),
            Easing.Lerp(from.OffsetY, to.OffsetY, t),
            Easing.Lerp(from.ScaleX, to.ScaleX, t),
            Easing.Lerp(from.ScaleY, to.ScaleY, t),
            Easing.Lerp(from.Opacity, to.Opacity, t));
    }
}

/// <summary>
/// Easing curves mapping progress in [0, 1] to a value that is 0 at the start and 1 at the end.
/// Inputs outside [0, 1] are clamped. Pure math, no native calls.
/// </summary>
public static class Easing
{
    public static float Clamp01(float t)
    {
        return t < 0 ? 0 : t > 1 ? 1 : t;
    }

    public static float Lerp(float from, float to, float t)
    {
        return from + (to - from) * t;
    }

    public static float OutCubic(float t)
    {
        float u = 1 - Clamp01(t);
        return 1 - u * u * u;
    }

    public static float InCubic(float t)
    {
        t = Clamp01(t);
        return t * t * t;
    }

    /// <summary>Overshoots 1 before settling on it. Larger <paramref name="overshoot"/> overshoots more.</summary>
    public static float OutBack(float t, float overshoot = 1.70158f)
    {
        float u = Clamp01(t) - 1;
        return 1 + (overshoot + 1) * u * u * u + overshoot * u * u;
    }

    /// <summary>Falls to 1, hits it, and bounces back down several times with decreasing height. Never exceeds 1.</summary>
    public static float OutBounce(float t)
    {
        const float n = 7.5625f;
        const float d = 2.75f;

        t = Clamp01(t);

        if (t < 1 / d)
        {
            return n * t * t;
        }

        if (t < 2 / d)
        {
            t -= 1.5f / d;
            return n * t * t + 0.75f;
        }

        if (t < 2.5f / d)
        {
            t -= 2.25f / d;
            return n * t * t + 0.9375f;
        }

        t -= 2.625f / d;
        return n * t * t + 0.984375f;
    }
}

/// <summary>
/// Summon and dismiss presentations as pure functions of elapsed time, so the resting layout
/// is never touched and the same function can later drive hit-testing.
/// </summary>
public static class Transitions
{
    public const double SummonSeconds = 0.8;

    public const double DismissSeconds = 0.28;

    public const double RecoverSeconds = 0.2;

    // The fade-in finishes this fraction of the way through the summon.
    private const float SummonFadeFraction = 0.3f;

    /// <summary>
    /// Drops in from above with a bounce, fading in, starting squeezed and stretched tall and
    /// settling through a small squash. <paramref name="travel"/> is the starting height in logical units.
    /// </summary>
    public static Presentation Summon(double seconds, float travel)
    {
        float t = Easing.Clamp01((float)(seconds / SummonSeconds));
        float settle = Easing.OutBack(t);

        return new Presentation(
            0,
            -travel * (1 - Easing.OutBounce(t)),
            Easing.Lerp(0.7f, 1, settle),
            Easing.Lerp(1.35f, 1, settle),
            Easing.OutCubic(t / SummonFadeFraction));
    }

    /// <summary>
    /// Glides from <paramref name="from"/> (typically where an interrupted dismissal had reached) back to
    /// rest, so an interruption never jumps.
    /// </summary>
    public static Presentation Recover(Presentation from, double seconds)
    {
        float t = Easing.Clamp01((float)(seconds / RecoverSeconds));
        return Presentation.Lerp(from, Presentation.Rest, Easing.OutCubic(t));
    }

    /// <summary>
    /// Lifts slightly, flattens, widens, and fades out. Ends fully transparent; the caller keeps
    /// the element hidden afterwards.
    /// </summary>
    public static Presentation Dismiss(double seconds, float travel)
    {
        float t = Easing.Clamp01((float)(seconds / DismissSeconds));

        return new Presentation(
            0,
            -travel * 0.4f * Easing.InCubic(t),
            Easing.Lerp(1, 1.15f, Easing.OutCubic(t)),
            Easing.Lerp(1, 0.25f, Easing.InCubic(t)),
            1 - Easing.OutCubic(t));
    }
}
