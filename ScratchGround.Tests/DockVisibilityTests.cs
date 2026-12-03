using ScratchGround;
using ScratchGround.Dock;

namespace ScratchGround.Tests;

public sealed class DockSurfaceVisibilityTests
{
    [Fact]
    public void StartsVisibleAndDismissesToAnIdleHiddenState()
    {
        var visibility = new DockVisibility();
        WindowsUiSurfacePresentation initial = visibility.CurrentPresentation;

        Assert.True(initial.IsVisible);
        Assert.True(initial.AcceptsInput);
        Assert.Equal(1, initial.Opacity);
        Assert.False(visibility.IsAnimating);

        visibility.Dismiss(1);
        Assert.False(visibility.CurrentPresentation.AcceptsInput);
        Assert.True(visibility.CurrentPresentation.IsVisible);

        Assert.False(visibility.Advance(1 + DockVisibility.DurationSeconds));
        WindowsUiSurfacePresentation hidden = visibility.CurrentPresentation;
        Assert.False(hidden.IsVisible);
        Assert.False(hidden.AcceptsInput);
        Assert.Equal(0, hidden.Opacity);
        Assert.Equal(24, hidden.OffsetYDips);
        Assert.Equal(0.94f, hidden.Scale);
        Assert.False(visibility.Advance(1.31));
        Assert.False(visibility.IsAnimating);
    }

    [Fact]
    public void RapidSummonReversesDismissalContinuouslyAndRestoresInputAtRest()
    {
        var visibility = new DockVisibility();
        visibility.Dismiss(2);
        visibility.Advance(2.12);
        WindowsUiSurfacePresentation beforeReverse = visibility.CurrentPresentation;

        visibility.Toggle(2.12);
        WindowsUiSurfacePresentation afterReverse = visibility.CurrentPresentation;
        Assert.Equal(beforeReverse.OffsetYDips, afterReverse.OffsetYDips);
        Assert.Equal(beforeReverse.Scale, afterReverse.Scale);
        Assert.Equal(beforeReverse.Opacity, afterReverse.Opacity);
        Assert.True(afterReverse.IsVisible);
        Assert.False(afterReverse.AcceptsInput);
        Assert.True(visibility.IsAnimating);

        visibility.Advance(2.43);
        WindowsUiSurfacePresentation shown = visibility.CurrentPresentation;
        Assert.True(shown.IsVisible);
        Assert.True(shown.AcceptsInput);
        Assert.Equal(1, shown.Opacity);
        Assert.Equal(0, shown.OffsetYDips);
        Assert.Equal(1, shown.Scale);
        Assert.False(visibility.IsAnimating);
    }

    [Fact]
    public void ToggleDuringSummonReversesFromTheCurrentSampleAndHiddenStateIsIdle()
    {
        var visibility = new DockVisibility(initiallyVisible: false);
        Assert.False(visibility.CurrentPresentation.IsVisible);
        Assert.False(visibility.IsAnimating);

        visibility.Toggle(3);
        visibility.Advance(3.1);
        WindowsUiSurfacePresentation beforeReverse = visibility.CurrentPresentation;
        visibility.Toggle(3.1);

        Assert.Equal(beforeReverse.Opacity, visibility.CurrentPresentation.Opacity);
        Assert.True(visibility.IsAnimating);
        visibility.Advance(3.41);

        Assert.False(visibility.CurrentPresentation.IsVisible);
        Assert.False(visibility.CurrentPresentation.AcceptsInput);
        Assert.False(visibility.IsAnimating);
    }

    [Fact]
    public void SummonAndDismissalReversalRequeryMonitorAndCenterUsingItsDpi()
    {
        const float widthDips = 1120;
        const float heightDips = 620;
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
        visibility.Advance(DockVisibility.DurationSeconds);

        visibility.Toggle(DockVisibility.DurationSeconds, PlaceOnCurrentMonitor);
        Assert.True(visibility.TargetVisible);
        Assert.Equal(new ScreenPixelRect(-1840, 390, 1120, 620), Assert.Single(summonedBounds));

        visibility.Toggle(0.5, PlaceOnCurrentMonitor);
        Assert.False(visibility.TargetVisible);
        Assert.Equal(1, monitorQueries);
        visibility.Toggle(0.6, PlaceOnCurrentMonitor);
        Assert.True(visibility.TargetVisible);
        Assert.Equal(2, monitorQueries);
        Assert.Equal(new ScreenPixelRect(1080, 575, 1680, 930), summonedBounds[1]);
    }

    [Fact]
    public void VisibilityAndElementAnimationsRemainIndependent()
    {
        var scene = new DockScene();
        var visibility = new DockVisibility();

        Assert.False(scene.HasActiveAnimations || visibility.IsAnimating);
        Assert.True(scene.Activate("add", 0));
        Assert.True(scene.HasActiveAnimations || visibility.IsAnimating);

        scene.AdvanceAnimations(0.3);
        Assert.False(scene.HasActiveAnimations || visibility.IsAnimating);
        visibility.Dismiss(0.3);
        Assert.True(scene.HasActiveAnimations || visibility.IsAnimating);

        visibility.Advance(0.61);
        Assert.False(scene.HasActiveAnimations || visibility.IsAnimating);
    }
}