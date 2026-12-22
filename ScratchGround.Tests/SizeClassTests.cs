using ScratchGround.Web.Scenes;

namespace ScratchGround.Tests;

// The opt-in size classes: breakpoints, the viewport's class and a layout per class.
public sealed class SizeClassTests
{
    [Theory]
    [InlineData(320, UiSizeClass.Compact)]
    [InlineData(599.9f, UiSizeClass.Compact)]
    [InlineData(600, UiSizeClass.Medium)]
    [InlineData(839, UiSizeClass.Medium)]
    [InlineData(840, UiSizeClass.Expanded)]
    [InlineData(1920, UiSizeClass.Expanded)]
    public void TheDefaultsStartMediumAt600AndExpandedAt840(float width, UiSizeClass expected)
    {
        Assert.Equal(expected, UiSizeClasses.Default.Classify(width));
        Assert.Equal(expected, new UiViewport(width, 800).SizeClass());
    }

    [Fact]
    public void TheAppSetsTheBreakpoints()
    {
        var classes = new UiSizeClasses(MediumFrom: 500, ExpandedFrom: 1000);
        Assert.Equal(UiSizeClass.Medium, new UiViewport(500, 900).SizeClass(classes));
        Assert.Equal(UiSizeClass.Medium, new UiViewport(999, 900).SizeClass(classes));
        Assert.Equal(UiSizeClass.Expanded, new UiViewport(1000, 900).SizeClass(classes));

        // Equal breakpoints leave no Medium band.
        Assert.Equal(UiSizeClass.Expanded, new UiSizeClasses(700, 700).Classify(700));
    }

    [Theory]
    [InlineData(0, 840)]
    [InlineData(float.NaN, 840)]
    [InlineData(600, 599)]
    [InlineData(600, float.PositiveInfinity)]
    public void BreakpointsMustBePositiveAndInOrder(float medium, float expanded)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new UiSizeClasses(medium, expanded));
    }

    [Fact]
    public void AnUnknownViewportCountsAsExpanded()
    {
        Assert.Equal(UiSizeClass.Expanded, default(UiViewport).SizeClass());
    }

    [Theory]
    [InlineData(390, "compact")]
    [InlineData(700, "compact")]
    [InlineData(1280, "compact")]
    public void ASceneWithOnlyACompactLayoutUsesItEverywhere(float width, string expected)
    {
        Assert.Equal(expected, Describe(new CompactOnly(), width));
    }

    [Theory]
    [InlineData(390, "compact")]
    [InlineData(700, "medium")]
    [InlineData(1280, "medium")]
    public void ExpandedFallsBackToMedium(float width, string expected)
    {
        Assert.Equal(expected, Describe(new CompactAndMedium(), width));
    }

    [Theory]
    [InlineData(390, 900, "compact")]
    [InlineData(1280, 300, "compact")]
    [InlineData(1280, 800, "expanded")]
    public void TheBaseCanBeOverridden(float width, float height, string expected)
    {
        Assert.Equal(expected, Describe(new ShortIsCompact(), width, height));
    }

    [Theory]
    [InlineData(390, UiSizeClass.Compact)]
    [InlineData(719, UiSizeClass.Compact)]
    [InlineData(720, UiSizeClass.Medium)]
    [InlineData(1280, UiSizeClass.Expanded)]
    public void TheDemoUsesItsOwnBreakpoints(float width, UiSizeClass expected)
    {
        Assert.Equal(expected, new UiViewport(width, 800).SizeClass(DemoScene.SizeClasses));
    }

    private static string Describe<TScene>(TScene scene, float width, float height = 800)
        where TScene : ResponsiveScene<List<string>>
    {
        var ui = new UiBuilder { Viewport = new UiViewport(width, height) };
        var log = new List<string>();
        scene.Describe(ui, log);
        return Assert.Single(log);
    }

    private sealed class CompactOnly : ResponsiveScene<List<string>>
    {
        protected override void DescribeCompact(UiBuilder ui, List<string> state) => state.Add("compact");
    }

    private sealed class CompactAndMedium : ResponsiveScene<List<string>>
    {
        public override UiSizeClasses SizeClasses { get; } = new(MediumFrom: 600, ExpandedFrom: 1000);

        protected override void DescribeCompact(UiBuilder ui, List<string> state) => state.Add("compact");

        protected override void DescribeMedium(UiBuilder ui, List<string> state) => state.Add("medium");
    }

    private sealed class ShortIsCompact : ResponsiveScene<List<string>>
    {
        public override UiSizeClass Classify(UiViewport viewport) =>
            viewport.Height < 400 ? UiSizeClass.Compact : base.Classify(viewport);

        protected override void DescribeCompact(UiBuilder ui, List<string> state) => state.Add("compact");

        protected override void DescribeExpanded(UiBuilder ui, List<string> state) => state.Add("expanded");
    }
}
