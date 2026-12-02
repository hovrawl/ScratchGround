namespace ScratchGround;

/// <summary>Visibility presentation for a retained surface, independent of motion inside that surface.</summary>
public sealed class SurfaceTransition
{
    public const double DurationSeconds = 0.3;

    private static readonly Presentation Hidden = new(0, 24, .94f, .94f, 0);
    private readonly ScalarTransition visibility;

    public SurfaceTransition(bool initiallyVisible = true)
    {
        float initialValue = initiallyVisible ? 1 : 0;
        visibility = new ScalarTransition(initialValue, DurationSeconds, Easing.OutCubic);
    }

    public bool IsRunning => visibility.IsRunning;

    public bool TargetVisible => visibility.Target == 1;

    public bool IsVisible => TargetVisible && !IsRunning;

    public bool CanInteract => IsVisible;

    public Presentation CurrentPresentation => Presentation.Lerp(Hidden, Presentation.Rest, visibility.Value);

    public void Toggle(double nowSeconds)
    {
        SetVisible(!TargetVisible, nowSeconds);
    }

    public void SetVisible(bool visible, double nowSeconds)
    {
        visibility.Retarget(visible ? 1 : 0, nowSeconds);
    }

    /// <summary>Samples the current presentation; returns true while another frame is needed.</summary>
    public bool Advance(double nowSeconds)
    {
        return visibility.Advance(nowSeconds);
    }
}