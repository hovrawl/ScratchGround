using ScratchGround;

namespace ScratchGround.Tests;

public class AnimationTests
{
    private const float Tolerance = 1e-4f;

    public static TheoryData<string> EasingNames =>
        ["OutCubic", "InCubic", "OutBack", "OutBounce"];

    private static float Evaluate(string name, float t)
    {
        return name switch
        {
            "OutCubic" => Easing.OutCubic(t),
            "InCubic" => Easing.InCubic(t),
            "OutBack" => Easing.OutBack(t),
            "OutBounce" => Easing.OutBounce(t),
            _ => throw new ArgumentOutOfRangeException(nameof(name))
        };
    }

    [Theory]
    [MemberData(nameof(EasingNames))]
    public void Easing_StartsAtZeroAndEndsAtOne(string name)
    {
        Assert.Equal(0, Evaluate(name, 0), Tolerance);
        Assert.Equal(1, Evaluate(name, 1), Tolerance);
    }

    [Theory]
    [MemberData(nameof(EasingNames))]
    public void Easing_ClampsOutOfRangeInput(string name)
    {
        Assert.Equal(Evaluate(name, 0), Evaluate(name, -3), Tolerance);
        Assert.Equal(Evaluate(name, 1), Evaluate(name, 7), Tolerance);
    }

    [Fact]
    public void OutBack_OvershootsOneBeforeSettling()
    {
        float peak = Enumerable.Range(0, 101).Max(i => Easing.OutBack(i / 100f));

        Assert.True(peak > 1.05f);
    }

    [Fact]
    public void OutBounce_NeverExceedsOneOrGoesBelowZero()
    {
        for (int i = 0; i <= 200; i++)
        {
            float value = Easing.OutBounce(i / 200f);

            Assert.InRange(value, 0f, 1f);
        }
    }

    [Fact]
    public void OutBounce_BouncesBackDown()
    {
        // Past the first contact the curve dips below its earlier peak.
        float firstContact = Easing.OutBounce(1 / 2.75f);
        float afterContact = Easing.OutBounce(1.3f / 2.75f);

        Assert.True(afterContact < firstContact);
    }

    [Fact]
    public void Summon_StartsHiddenAboveAndSqueezed()
    {
        Presentation start = Transitions.Summon(0, 90);

        Assert.Equal(0, start.Opacity, Tolerance);
        Assert.Equal(-90, start.OffsetY, Tolerance);
        Assert.Equal(0.7f, start.ScaleX, Tolerance);
        Assert.Equal(1.35f, start.ScaleY, Tolerance);
    }

    [Theory]
    [InlineData(Transitions.SummonSeconds)]
    [InlineData(Transitions.SummonSeconds + 5)]
    public void Summon_EndsAtRest(double seconds)
    {
        Presentation end = Transitions.Summon(seconds, 90);

        Assert.Equal(Presentation.Rest.OffsetX, end.OffsetX, Tolerance);
        Assert.Equal(Presentation.Rest.OffsetY, end.OffsetY, Tolerance);
        Assert.Equal(Presentation.Rest.ScaleX, end.ScaleX, Tolerance);
        Assert.Equal(Presentation.Rest.ScaleY, end.ScaleY, Tolerance);
        Assert.Equal(Presentation.Rest.Opacity, end.Opacity, Tolerance);
    }

    [Fact]
    public void Summon_OpacityNeverDecreasesAndStaysInRange()
    {
        float previous = 0;

        for (int i = 0; i <= 100; i++)
        {
            float opacity = Transitions.Summon(i / 100.0 * Transitions.SummonSeconds, 90).Opacity;

            Assert.InRange(opacity, 0f, 1f);
            Assert.True(opacity >= previous - Tolerance);
            previous = opacity;
        }
    }

    [Fact]
    public void Summon_NeverLowersTheElementBelowItsRestingPosition()
    {
        for (int i = 0; i <= 100; i++)
        {
            Presentation p = Transitions.Summon(i / 100.0 * Transitions.SummonSeconds, 90);

            Assert.InRange(p.OffsetY, -90f, 0f);
        }
    }

    [Fact]
    public void Summon_KeepsScalePositive()
    {
        for (int i = 0; i <= 100; i++)
        {
            Presentation p = Transitions.Summon(i / 100.0 * Transitions.SummonSeconds, 90);

            Assert.True(p.ScaleX > 0);
            Assert.True(p.ScaleY > 0);
        }
    }

    [Fact]
    public void Dismiss_StartsAtRest()
    {
        Presentation start = Transitions.Dismiss(0, 90);

        Assert.Equal(Presentation.Rest.OffsetY, start.OffsetY, Tolerance);
        Assert.Equal(Presentation.Rest.ScaleX, start.ScaleX, Tolerance);
        Assert.Equal(Presentation.Rest.ScaleY, start.ScaleY, Tolerance);
        Assert.Equal(Presentation.Rest.Opacity, start.Opacity, Tolerance);
    }

    [Theory]
    [InlineData(Transitions.DismissSeconds)]
    [InlineData(Transitions.DismissSeconds + 5)]
    public void Dismiss_EndsTransparentAndFlattened(double seconds)
    {
        Presentation end = Transitions.Dismiss(seconds, 90);

        Assert.Equal(0, end.Opacity, Tolerance);
        Assert.Equal(0.25f, end.ScaleY, Tolerance);
        Assert.Equal(-36, end.OffsetY, Tolerance);
    }

    [Fact]
    public void Dismiss_OpacityNeverIncreases()
    {
        float previous = 1;

        for (int i = 0; i <= 100; i++)
        {
            float opacity = Transitions.Dismiss(i / 100.0 * Transitions.DismissSeconds, 90).Opacity;

            Assert.True(opacity <= previous + Tolerance);
            previous = opacity;
        }
    }

    [Fact]
    public void Transitions_NegativeElapsedTimeBehavesLikeTheStart()
    {
        Assert.Equal(Transitions.Summon(0, 90), Transitions.Summon(-1, 90));
        Assert.Equal(Transitions.Dismiss(0, 90), Transitions.Dismiss(-1, 90));
    }
}
