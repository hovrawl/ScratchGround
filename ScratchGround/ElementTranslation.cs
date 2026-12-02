namespace ScratchGround;

/// <summary>Time-based scalar translation that can be retargeted without a positional jump.</summary>
public sealed class ElementTranslation
{
    public const double DurationSeconds = 0.3;

    private readonly ScalarTransition transition;

    public ElementTranslation(float initialValue = 0)
    {
        transition = new ScalarTransition(initialValue, DurationSeconds, Easing.OutCubic);
    }

    public float Value => transition.Value;

    public float Target => transition.Target;

    public bool IsRunning => transition.IsRunning;

    /// <summary>Retargets from the value reached at <paramref name="nowSeconds"/>.</summary>
    public void Retarget(float target, double nowSeconds)
    {
        transition.Retarget(target, nowSeconds);
    }

    /// <summary>Samples the transition at an elapsed time; returns true while another frame is needed.</summary>
    public bool Advance(double nowSeconds)
    {
        return transition.Advance(nowSeconds);
    }

    /// <summary>Immediately sets both the current value and endpoint, returning whether state changed.</summary>
    public bool Snap(float value)
    {
        return transition.Snap(value);
    }
}
