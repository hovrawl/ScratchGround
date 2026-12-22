using ScratchGround;
using ScratchGround.Web.Scenes;

namespace ScratchGround.Tests;

// The browser demo scene laid out at phone and desktop sizes, the way an app's own tests would check theirs: set the
// builder's viewport, describe, arrange at the same size.
public class DemoSceneResponsiveTests
{
    [Theory]
    [InlineData(320, 640)]
    [InlineData(390, 844)]
    [InlineData(844, 390)]
    [InlineData(820, 1180)]
    [InlineData(1280, 800)]
    public void DemoFitsAtEverySize(float width, float height)
    {
        var state = new DemoState("a test");
        using var layout = new UiLayout(new ApproximateTextMeasurer());
        ElementFrame frame = layout.Arrange(Describe(state, width, height), width, height);

        Assert.Empty(frame.FindOverflow());
    }

    [Fact]
    public void TheDesktopLayoutWouldOverflowAPhone()
    {
        // The scene described for a desktop window but shown on a 320-wide phone: the two panes widen the page.
        var state = new DemoState("a test");
        using var layout = new UiLayout(new ApproximateTextMeasurer());
        IReadOnlyList<LayoutOverflow> findings =
            layout.Arrange(Describe(state, 1280, 800), 320, 640).FindOverflow();

        Assert.NotEmpty(findings);
        Assert.All(findings, finding => Assert.Equal(LayoutAxis.Horizontal, finding.Axis));
    }

    [Theory]
    [InlineData(320, 640, false, ElementDirection.Column)]
    [InlineData(390, 844, false, ElementDirection.Row)]
    [InlineData(719, 900, false, ElementDirection.Row)]
    [InlineData(720, 900, true, ElementDirection.Column)]
    [InlineData(844, 390, true, ElementDirection.Column)]
    [InlineData(1280, 800, true, ElementDirection.Column)]
    public void LayoutSwitchesOnTheViewportWidth(float width, float height, bool twoPanes, ElementDirection art)
    {
        ElementDescription root = Assert.Single(Describe(new DemoState("a test"), width, height));

        Assert.Equal(twoPanes, root.Children.Any(child => child.Id == "panes"));
        Assert.Equal(art, Find(root, "art").Options.Layout.Direction);
        // The same ids in both layouts, so editor text and focus survive a rotation.
        Assert.NotNull(Find(root, "name"));
        Assert.NotNull(Find(root, "notes"));
    }

    [Fact]
    public void ShortPageScrollsInsteadOfOverflowing()
    {
        var state = new DemoState("a test");
        using var layout = new UiLayout(new ApproximateTextMeasurer());
        ElementFrame frame = layout.Arrange(Describe(state, 844, 390), 844, 390);

        state.Page.Measure(frame);
        Assert.True(state.Page.CanScroll);
    }

    [Theory]
    [InlineData(320, 640, true)]
    [InlineData(1280, 800, false)]
    public void TheSwatchesScrollSidewaysOnlyWhenTheyDontFit(float width, float height, bool scrolls)
    {
        var state = new DemoState("a test");
        using var layout = new UiLayout(new ApproximateTextMeasurer());
        ElementFrame frame = layout.Arrange(Describe(state, width, height), width, height);
        state.SwatchesNarrow.Measure(frame);
        state.SwatchesWide.Measure(frame);

        Assert.Equal(scrolls, state.SwatchesNarrow.CanScroll || state.SwatchesWide.CanScroll);
    }

    [Fact]
    public void TheKeyboardInsetAddsRoomAtTheEndOfThePage()
    {
        var ui = new UiBuilder { Viewport = new UiViewport(390, 844) { BottomInset = 300 } };
        DemoScene.Describe(ui, new DemoState("a test"));

        ElementDescription root = Assert.Single(ui.Complete());
        Assert.Equal(320, root.Options.Layout.EffectivePadding.Bottom);
    }

    [Fact]
    public void ABuilderWithNoViewportGetsTheDesktopLayout()
    {
        var ui = new UiBuilder();
        DemoScene.Describe(ui, new DemoState("a test"));

        Assert.Contains(Assert.Single(ui.Complete()).Children, child => child.Id == "panes");
    }

    private static IReadOnlyList<ElementDescription> Describe(DemoState state, float width, float height)
    {
        var ui = new UiBuilder { Viewport = new UiViewport(width, height) };
        DemoScene.Describe(ui, state);
        return ui.Complete();
    }

    private static ElementDescription Find(ElementDescription root, string id) =>
        FindOrNull(root, id) ?? throw new Xunit.Sdk.XunitException($"No element '{id}'.");

    private static ElementDescription? FindOrNull(ElementDescription element, string id)
    {
        if (element.Id == id)
        {
            return element;
        }

        foreach (ElementDescription child in element.Children)
        {
            if (FindOrNull(child, id) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
