using ScratchGround;
using ScratchGround.Dock;

namespace ScratchGround.Tests;

public sealed class DockSurfaceVisibilityTests
{
    [Fact]
    public void ResummonDuringDismissalRecoversFromTheSameSampleWithoutAJump()
    {
        var visibility = new DockVisibility();
        visibility.Dismiss(3);
        WindowsUiSurfaceAnimation dismissal =
            Assert.IsType<WindowsUiSurfaceAnimation>(visibility.TakePendingAnimation());
        WindowsUiSurfacePresentation beforeReverse = visibility.CurrentPresentationAt(3.12);

        visibility.Toggle(3.12);
        WindowsUiSurfaceAnimation
            recovery = Assert.IsType<WindowsUiSurfaceAnimation>(visibility.TakePendingAnimation());
        WindowsUiSurfacePresentation afterReverse = recovery.Evaluate(3.12);

        Assert.Equal(DockVisibility.RecoveryDurationSeconds, recovery.DurationSeconds);
        Assert.Equal(beforeReverse.OffsetYDips, afterReverse.OffsetYDips);
        Assert.Equal(beforeReverse.ScaleX, afterReverse.ScaleX);
        Assert.Equal(beforeReverse.ScaleY, afterReverse.ScaleY);
        Assert.Equal(beforeReverse.Opacity, afterReverse.Opacity);
        Assert.Equal(WindowsUiSurfacePresentation.VisibleRest, recovery.EndPresentation);
        Assert.True(visibility.TargetVisible);
        Assert.False(visibility.CanInteract);

        visibility.CompleteAnimation(recovery.EndTimeSeconds);
        Assert.True(visibility.CanInteract);
        Assert.Equal(WindowsUiSurfacePresentation.VisibleRest, visibility.CurrentPresentation);
        Assert.Null(visibility.TakePendingAnimation());
        Assert.Equal(0.28, dismissal.DurationSeconds);
    }

    [Fact]
    public void DismissDuringSummonAlsoReversesContinuouslyAndFinishesHidden()
    {
        var visibility = new DockVisibility(initiallyVisible: false);
        visibility.Toggle(4);
        _ = visibility.TakePendingAnimation();
        WindowsUiSurfacePresentation beforeReverse = visibility.CurrentPresentationAt(4.1);

        visibility.Toggle(4.1);
        WindowsUiSurfaceAnimation reverse = Assert.IsType<WindowsUiSurfaceAnimation>(visibility.TakePendingAnimation());
        WindowsUiSurfacePresentation afterReverse = reverse.Evaluate(4.1);

        Assert.Equal(DockVisibility.RecoveryDurationSeconds, reverse.DurationSeconds);
        Assert.Equal(beforeReverse.OffsetYDips, afterReverse.OffsetYDips);
        Assert.Equal(beforeReverse.ScaleX, afterReverse.ScaleX);
        Assert.Equal(beforeReverse.ScaleY, afterReverse.ScaleY);
        Assert.Equal(beforeReverse.Opacity, afterReverse.Opacity);
        Assert.False(reverse.EndPresentation.IsVisible);
        Assert.False(reverse.EndPresentation.AcceptsInput);

        visibility.CompleteAnimation(reverse.EndTimeSeconds);
        Assert.False(visibility.TargetVisible);
        Assert.False(visibility.CurrentPresentation.IsVisible);
        Assert.False(visibility.CanInteract);
    }

    [Fact]
    public void SummonAndDismissalReversalRequeryMonitorAndCenterUsingItsDpi()
    {
        const float widthDips = 1120;
        const float heightDips = 720;
        WindowsMonitorInfo[] monitors =
        [
            new(new ScreenPixelRect(-2560, 0, 2560, 1440), new ScreenPixelRect(-2560, 0, 2560, 1400), 96),
            new(new ScreenPixelRect(0, 0, 3840, 2160), new ScreenPixelRect(0, 0, 3840, 2080), 144)
        ];
        var visibility = new DockVisibility();
        var summonedBounds = new List<ScreenPixelRect>();
        int monitorQueries = 0;

        void PlaceOnCurrentMonitor()
        {
            WindowsMonitorInfo monitor = monitors[monitorQueries++];
            PixelSize size = WindowsUiGeometry.ToPixels(widthDips, heightDips, monitor.Dpi);
            summonedBounds.Add(WindowsUiGeometry.CenteredWithin(monitor.WorkArea, size));
        }

        visibility.Toggle(0, PlaceOnCurrentMonitor);
        Assert.False(visibility.TargetVisible);
        Assert.Equal(0, monitorQueries);
        _ = visibility.TakePendingAnimation();
        visibility.CompleteAnimation(DockVisibility.DismissDurationSeconds);

        visibility.Toggle(DockVisibility.DismissDurationSeconds, PlaceOnCurrentMonitor);
        Assert.True(visibility.TargetVisible);
        Assert.Equal(new ScreenPixelRect(-1840, 340, 1120, 720), Assert.Single(summonedBounds));
        _ = visibility.TakePendingAnimation();
        visibility.CompleteAnimation(DockVisibility.DismissDurationSeconds + DockVisibility.SummonDurationSeconds);

        visibility.Toggle(1.1, PlaceOnCurrentMonitor);
        Assert.False(visibility.TargetVisible);
        Assert.Equal(1, monitorQueries);
        _ = visibility.TakePendingAnimation();
        visibility.Toggle(1.2, PlaceOnCurrentMonitor);
        Assert.True(visibility.TargetVisible);
        Assert.Equal(2, monitorQueries);
        Assert.Equal(new ScreenPixelRect(1080, 500, 1680, 1080), summonedBounds[1]);
        Assert.Equal(DockVisibility.RecoveryDurationSeconds, visibility.TakePendingAnimation()!.DurationSeconds);
    }

    [Fact]
    public void SurfaceAndElementAnimationsHaveIndependentLifetimes()
    {
        var scene = new DockScene();
        var visibility = new DockVisibility();

        Assert.False(scene.HasActiveAnimations || visibility.IsAnimating);
        Assert.True(scene.Activate("add", 0));
        Assert.True(scene.HasActiveAnimations);
        Assert.False(visibility.IsAnimating);

        scene.AdvanceAnimations(0.3);
        Assert.False(scene.HasActiveAnimations);
        visibility.Dismiss(0.3);
        Assert.False(scene.HasActiveAnimations);
        Assert.True(visibility.IsAnimating);

        WindowsUiSurfaceAnimation dismissal =
            Assert.IsType<WindowsUiSurfaceAnimation>(visibility.TakePendingAnimation());
        visibility.CompleteAnimation(dismissal.EndTimeSeconds);
        Assert.False(scene.HasActiveAnimations || visibility.IsAnimating);
    }

    private static void AssertClose(float expected, float actual, float tolerance)
    {
        Assert.InRange(MathF.Abs(expected - actual), 0, tolerance);
    }
}