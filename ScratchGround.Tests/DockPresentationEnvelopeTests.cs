using ScratchGround;
using ScratchGround.Dock;

namespace ScratchGround.Tests;

public sealed class DockPresentationEnvelopeTests
{
    [Fact]
    public void PresentationPaddingContainsSampledDockSurfaceAnimations()
    {
        const float contentWidth = 1120;
        const float contentHeight = 720;
        const float paddingDips = 192;
        var animations = new List<WindowsUiSurfaceAnimation>();

        var visibility = new DockVisibility(initiallyVisible: false);
        visibility.Toggle(1);
        animations.Add(Assert.IsType<WindowsUiSurfaceAnimation>(visibility.TakePendingAnimation()));
        visibility.CompleteAnimation(1 + DockVisibility.SummonDurationSeconds);
        visibility.Dismiss(2);
        animations.Add(Assert.IsType<WindowsUiSurfaceAnimation>(visibility.TakePendingAnimation()));
        visibility.CompleteAnimation(2 + DockVisibility.DismissDurationSeconds);
        visibility.Toggle(3);
        _ = visibility.TakePendingAnimation();
        visibility.Dismiss(3.1);
        animations.Add(Assert.IsType<WindowsUiSurfaceAnimation>(visibility.TakePendingAnimation()));

        foreach (WindowsUiSurfaceAnimation animation in animations)
        {
            foreach (WindowsUiAnimationKeyframe keyframe in animation.OffsetY.Keyframes)
            {
                WindowsUiSurfacePresentation sample = animation.Evaluate(
                    animation.StartTimeSeconds + keyframe.TimeSeconds);
                float left = paddingDips + sample.OffsetXDips + contentWidth / 2 * (1 - sample.ScaleX);
                float right = paddingDips + sample.OffsetXDips + contentWidth / 2 * (1 + sample.ScaleX);
                float top = paddingDips + sample.OffsetYDips + contentHeight / 2 * (1 - sample.ScaleY);
                float bottom = paddingDips + sample.OffsetYDips + contentHeight / 2 * (1 + sample.ScaleY);

                Assert.InRange(left, 0, contentWidth + 2 * paddingDips);
                Assert.InRange(right, 0, contentWidth + 2 * paddingDips);
                Assert.InRange(top, 0, contentHeight + 2 * paddingDips);
                Assert.InRange(bottom, 0, contentHeight + 2 * paddingDips);
            }
        }
    }
}