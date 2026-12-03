using ScratchGround;

namespace ScratchGround.Tests;

public sealed class WindowsUiSurfaceAnimationTests
{
    [Fact]
    public void TrackInterpolatesBetweenCopiedKeyframesAndClampsEndpoints()
    {
        WindowsUiAnimationKeyframe[] keyframes =
        [
            new(0, 0),
            new(0.5, 10),
            new(1, 4)
        ];
        var track = new WindowsUiAnimationTrack(keyframes);
        keyframes[1] = new(0.5, -20);

        Assert.Equal(1, track.DurationSeconds);
        Assert.Equal(0, track.Evaluate(-1));
        Assert.Equal(5, track.Evaluate(0.25));
        Assert.Equal(10, track.Evaluate(0.5));
        Assert.Equal(7, track.Evaluate(0.75));
        Assert.Equal(4, track.Evaluate(2));
        Assert.Equal(10, track.Keyframes[1].Value);
        Assert.Throws<NotSupportedException>(() => ((IList<WindowsUiAnimationKeyframe>)track.Keyframes)[0] = new(0, 2));
    }

    [Fact]
    public void TrackRejectsInvalidTimesValuesAndSamples()
    {
        Assert.Throws<ArgumentNullException>(() => new WindowsUiAnimationTrack(null!));
        Assert.Throws<ArgumentException>(() => new WindowsUiAnimationTrack([new(0, 1)]));
        Assert.Throws<ArgumentException>(() => new WindowsUiAnimationTrack([new(0.1, 1), new(1, 2)]));
        Assert.Throws<ArgumentException>(() => new WindowsUiAnimationTrack([new(0, 1), new(0, 2)]));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new WindowsUiAnimationTrack([new(0, float.NaN), new(1, 2)]));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new WindowsUiAnimationTrack([new(0, 1), new(double.PositiveInfinity, 2)]));

        var track = Track(0, 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => track.Evaluate(double.NaN));
    }

    [Fact]
    public void SurfaceAnimationSamplesAllPropertiesAndKeepsInputGatedUntilCompletion()
    {
        WindowsUiSurfacePresentation start = new(0, 60, 0.7f, 1.35f, 0, false, false);
        WindowsUiSurfacePresentation end = WindowsUiSurfacePresentation.VisibleRest;
        var animation = new WindowsUiSurfaceAnimation(
            3,
            start,
            end,
            Track(0, 0),
            Track(60, 0),
            Track(0.7f, 1),
            Track(1.35f, 1),
            Track(0, 1));

        WindowsUiSurfacePresentation first = animation.Evaluate(3);
        Assert.True(first.IsVisible);
        Assert.False(first.AcceptsInput);
        Assert.Equal(60, first.OffsetYDips);
        Assert.Equal(0.7f, first.ScaleX);
        Assert.Equal(1.35f, first.ScaleY);

        WindowsUiSurfacePresentation middle = animation.Evaluate(3.5);
        Assert.True(middle.IsVisible);
        Assert.False(middle.AcceptsInput);
        Assert.Equal(30, middle.OffsetYDips);
        Assert.Equal(0.85f, middle.ScaleX);
        Assert.Equal(1.175f, middle.ScaleY);
        Assert.Equal(0.5f, middle.Opacity);

        Assert.Equal(end, animation.Evaluate(4));
    }

    [Fact]
    public void SurfaceAnimationRequiresMatchingFiniteTracksAndPresentationEndpoints()
    {
        WindowsUiSurfacePresentation start = WindowsUiSurfacePresentation.VisibleRest;
        WindowsUiSurfacePresentation end = new(0, 24, 1.15f, 0.25f, 0, false, false);
        WindowsUiAnimationTrack offsetY = Track(0, 24);

        Assert.Throws<ArgumentOutOfRangeException>(() => new WindowsUiSurfaceAnimation(
            double.NaN, start, end, Track(0, 0), offsetY, Track(1, 1.15f), Track(1, 0.25f), Track(1, 0)));
        Assert.Throws<ArgumentException>(() => new WindowsUiSurfaceAnimation(
            1, start, end, Track(0, 0), Track(0, 24, duration: 2), Track(1, 1.15f), Track(1, 0.25f), Track(1, 0)));
        Assert.Throws<ArgumentException>(() => new WindowsUiSurfaceAnimation(
            1, start, end, Track(1, 0), offsetY, Track(1, 1.15f), Track(1, 0.25f), Track(1, 0)));
    }

    private static WindowsUiAnimationTrack Track(float from, float to, double duration = 1) =>
        new([new(0, from), new(duration, to)]);
}
