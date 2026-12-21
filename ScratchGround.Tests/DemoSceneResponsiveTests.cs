using ScratchGround;
using ScratchGround.Web.Scenes;

namespace ScratchGround.Tests;

// The browser demo scene laid out at phone and desktop sizes, the way an app's own tests would check theirs.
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
        var state = new DemoState("a test") { ViewportWidth = width };
        UiBuilder ui = new();
        DemoScene.Describe(ui, state);

        using var layout = new ClayLayoutAdapter(new ApproximateTextMeasurer());
        ElementFrame frame = layout.Arrange(ui.Complete(), width, height);

        Assert.Empty(frame.FindOverflow());
    }

    [Fact]
    public void SideBySideArtWouldOverflowAPhone()
    {
        // The scene laid out for a desktop width but shown on a 320-wide phone: the art row widens the page.
        var state = new DemoState("a test") { ViewportWidth = 1280 };
        UiBuilder ui = new();
        DemoScene.Describe(ui, state);

        using var layout = new ClayLayoutAdapter(new ApproximateTextMeasurer());
        LayoutOverflow finding = Assert.Single(layout.Arrange(ui.Complete(), 320, 640).FindOverflow());

        Assert.Null(finding.Container);
        Assert.Equal(LayoutAxis.Horizontal, finding.Axis);
        Assert.Equal("root", Assert.Single(finding.Elements).Id);
    }

    [Fact]
    public void ArtStacksWhenThePageIsNarrow()
    {
        Assert.Equal(ElementDirection.Column, ArtDirection(320));
        Assert.Equal(ElementDirection.Row, ArtDirection(390));
    }

    [Fact]
    public void ShortPageScrollsInsteadOfOverflowing()
    {
        var state = new DemoState("a test") { ViewportWidth = 844 };
        UiBuilder ui = new();
        DemoScene.Describe(ui, state);

        using var layout = new ClayLayoutAdapter(new ApproximateTextMeasurer());
        ElementFrame frame = layout.Arrange(ui.Complete(), 844, 390);

        Assert.True(state.Page.Measure(frame) || state.Page.CanScroll);
        Assert.True(state.Page.CanScroll);
    }

    private static ElementDirection ArtDirection(float width)
    {
        var state = new DemoState("a test") { ViewportWidth = width };
        UiBuilder ui = new();
        DemoScene.Describe(ui, state);
        ElementDescription root = Assert.Single(ui.Complete());
        ElementDescription art = Assert.Single(root.Children, child => child.Id == "art");
        return art.Options.Layout.Direction;
    }
}
