namespace ScratchGround;

/// <summary>
/// Easing curves mapping progress in [0, 1] to a value that is 0 at the start and 1 at the end.
/// Inputs outside [0, 1] are clamped. Pure math, no native calls.
/// </summary>
public static class Easing
{
    /// <summary>Clamps a value to the range 0 to 1.</summary>
    /// <param name="t">The value to clamp.</param>
    /// <returns><paramref name="t"/>, or 0 or 1 when it is outside that range.</returns>
    public static float Clamp01(float t)
    {
        return t < 0 ? 0 : t > 1 ? 1 : t;
    }

    /// <summary>Interpolates linearly between two values. <paramref name="t"/> is not clamped.</summary>
    /// <param name="from">The value at <paramref name="t"/> = 0.</param>
    /// <param name="to">The value at <paramref name="t"/> = 1.</param>
    /// <param name="t">The progress between the two values.</param>
    /// <returns><c>from + (to - from) * t</c>.</returns>
    public static float Lerp(float from, float to, float t)
    {
        return from + (to - from) * t;
    }

    /// <summary>Starts fast and slows into the end. A good default for things arriving on screen.</summary>
    /// <param name="t">Progress from 0 to 1.</param>
    /// <returns>The eased progress.</returns>
    public static float OutCubic(float t)
    {
        float u = 1 - Clamp01(t);
        return 1 - u * u * u;
    }

    /// <summary>Starts slow and speeds up to the end. Suits things leaving the screen.</summary>
    /// <param name="t">Progress from 0 to 1.</param>
    /// <returns>The eased progress.</returns>
    public static float InCubic(float t)
    {
        t = Clamp01(t);
        return t * t * t;
    }

    /// <summary>Overshoots 1 before settling on it. Larger <paramref name="overshoot"/> overshoots more.</summary>
    /// <param name="t">Progress from 0 to 1.</param>
    /// <param name="overshoot">How far past 1 it goes; the default overshoots by about 10%.</param>
    /// <returns>The eased progress, which goes above 1 before ending at 1.</returns>
    public static float OutBack(float t, float overshoot = 1.70158f)
    {
        float u = Clamp01(t) - 1;
        return 1 + (overshoot + 1) * u * u * u + overshoot * u * u;
    }

    /// <summary>Falls to 1, hits it, and bounces back down several times with decreasing height. Never exceeds 1.</summary>
    /// <param name="t">Progress from 0 to 1.</param>
    /// <returns>The eased progress.</returns>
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