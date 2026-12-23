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
}
