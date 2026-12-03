using ScratchGround;

namespace ScratchGround.Dock;

internal sealed class DockVisibility
{
    internal const double DurationSeconds = 0.3;
    private const float HiddenOffsetYDips = 24;
    private const float HiddenScale = 0.94f;

    private readonly ScalarTransition visibility;
    private bool targetVisible;

    internal DockVisibility(bool initiallyVisible = true)
    {
        float initialProgress = initiallyVisible ? 1 : 0;
        visibility = new ScalarTransition(initialProgress, DurationSeconds, Easing.OutCubic);
        targetVisible = initiallyVisible;
    }

    internal bool IsAnimating => visibility.IsRunning;

    internal bool TargetVisible => targetVisible;

    internal bool IsVisible => targetVisible || visibility.Value > 0;

    internal bool CanInteract => targetVisible && !visibility.IsRunning;

    internal WindowsUiSurfacePresentation CurrentPresentation
    {
        get
        {
            float progress = visibility.Value;
            return new WindowsUiSurfacePresentation(
                0,
                HiddenOffsetYDips * (1 - progress),
                HiddenScale + (1 - HiddenScale) * progress,
                progress,
                IsVisible,
                CanInteract);
        }
    }

    internal void Toggle(double nowSeconds, Action? positionOnSummon = null)
    {
        SetVisible(!targetVisible, nowSeconds);
        if (targetVisible)
        {
            positionOnSummon?.Invoke();
        }
    }

    internal void SetVisible(bool visible, double nowSeconds)
    {
        visibility.Retarget(visible ? 1 : 0, nowSeconds);
        targetVisible = visible;
    }

    internal void Dismiss(double nowSeconds) => SetVisible(false, nowSeconds);

    /// <summary>Samples the transition; returns true while another frame is required.</summary>
    internal bool Advance(double nowSeconds) => visibility.Advance(nowSeconds);
}