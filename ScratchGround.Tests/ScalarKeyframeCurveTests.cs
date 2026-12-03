using ScratchGround;

namespace ScratchGround.Tests;

public class ScalarKeyframeCurveTests
{
    [Fact]
    public void EvaluatesEachSegmentWithItsIncomingEasingAndExactEndpoints()
    {
        var curve = new ScalarKeyframeCurve(2,
        [
            new(.25f, 10, progress => 1 - progress),
            new(1, 20, progress => progress * progress)
        ]);

        Assert.Equal(2, curve.Evaluate(0));
        Assert.Equal(6, curve.Evaluate(.125f));
        Assert.Equal(10, curve.Evaluate(.25f));
        Assert.Equal(12.5f, curve.Evaluate(.625f));
        Assert.Equal(20, curve.Evaluate(1));
    }

    [Fact]
    public void SamplingIsStatelessAndCanMoveBackwardsOrRepeat()
    {
        var curve = new ScalarKeyframeCurve(0,
        [
            new(.4f, 8, Easing.OutCubic),
            new(1, 4, Easing.InCubic)
        ]);

        float later = curve.Evaluate(.8f);
        Assert.Equal(8, curve.Evaluate(.4f));
        Assert.Equal(later, curve.Evaluate(.8f));
        Assert.Equal(8, curve.Evaluate(.4f));
    }

    [Fact]
    public void FiniteProgressOutsideTheDomainClampsToEndpointValues()
    {
        var curve = new ScalarKeyframeCurve(-3,
        [
            new(.5f, 9, Easing.OutCubic),
            new(1, 2, Easing.OutCubic)
        ]);

        Assert.Equal(-3, curve.Evaluate(-100));
        Assert.Equal(-3, curve.Evaluate(0));
        Assert.Equal(2, curve.Evaluate(1));
        Assert.Equal(2, curve.Evaluate(100));
    }

    [Fact]
    public void CurveCopiesTheCallerKeyframeCollection()
    {
        ScalarKeyframe[] source =
        [
            new(.5f, 8, progress => progress),
            new(1, 4, progress => progress)
        ];
        var curve = new ScalarKeyframeCurve(2, source);
        source[0] = new(.25f, 100, Easing.OutCubic);

        Assert.Equal(5, curve.Evaluate(.25f));
        Assert.Equal(8, curve.Evaluate(.5f));
    }

    [Fact]
    public void ExactKeyframesReturnTheirValuesWithoutSamplingTheirEasingFunctions()
    {
        var curve = new ScalarKeyframeCurve(1,
        [
            new(.5f, 4, _ => float.NaN),
            new(1, 8, _ => float.PositiveInfinity)
        ]);

        Assert.Equal(4, curve.Evaluate(.5f));
        Assert.Equal(8, curve.Evaluate(1));
        Assert.Throws<InvalidOperationException>(() => curve.Evaluate(.25f));
    }

    [Fact]
    public void InvalidProgressAndCurveDefinitionsAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ScalarKeyframeCurve(float.NaN, [new(1, 1, Easing.OutCubic)]));
        Assert.Throws<ArgumentNullException>(() => new ScalarKeyframeCurve(0, null!));
        Assert.Throws<ArgumentException>(() => new ScalarKeyframeCurve(0, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScalarKeyframeCurve(0, [new(0, 1, Easing.OutCubic)]));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ScalarKeyframeCurve(0, [new(float.NaN, 1, Easing.OutCubic)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScalarKeyframeCurve(0, [new(1.1f, 1, Easing.OutCubic)]));
        Assert.Throws<ArgumentException>(() => new ScalarKeyframeCurve(0,
            [new(.5f, 1, Easing.OutCubic), new(.5f, 2, Easing.OutCubic)]));
        Assert.Throws<ArgumentException>(() => new ScalarKeyframeCurve(0,
            [new(.75f, 1, Easing.OutCubic), new(.5f, 2, Easing.OutCubic)]));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ScalarKeyframeCurve(0, [new(1, float.PositiveInfinity, Easing.OutCubic)]));
        Assert.Throws<ArgumentException>(() => new ScalarKeyframeCurve(0, [new(1, 1, null!)]));
        Assert.Throws<ArgumentException>(() => new ScalarKeyframeCurve(0, [new(.5f, 1, Easing.OutCubic)]));

        var curve = new ScalarKeyframeCurve(0, [new(1, 1, Easing.OutCubic)]);
        Assert.Throws<ArgumentOutOfRangeException>(() => curve.Evaluate(float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => curve.Evaluate(float.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => curve.Evaluate(float.NegativeInfinity));
    }

    [Fact]
    public void NonFiniteEasingAndInterpolatedValuesAreRejected()
    {
        var invalidEasing = new ScalarKeyframeCurve(0, [new(1, 10, _ => float.NegativeInfinity)]);
        Assert.Throws<InvalidOperationException>(() => invalidEasing.Evaluate(.5f));

        var overflowingResult = new ScalarKeyframeCurve(float.MaxValue,
            [new(1, -float.MaxValue, progress => progress)]);
        Assert.Throws<InvalidOperationException>(() => overflowingResult.Evaluate(.5f));
    }

    [Fact]
    public void IndependentCurvesKeepTheirOwnKeyframes()
    {
        var first = new ScalarKeyframeCurve(0, [new(1, 10, progress => progress)]);
        var second = new ScalarKeyframeCurve(5, [new(1, 15, progress => progress * progress)]);

        Assert.Equal(5, first.Evaluate(.5f));
        Assert.Equal(7.5f, second.Evaluate(.5f));
        Assert.Equal(5, first.Evaluate(.5f));
    }
}