using ScratchGround;

namespace ScratchGround.Tests;

public class LayoutOverflowTests
{
    private static readonly TextStyle Style = new("Test font", 16);

    private sealed class Measuring : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 10, 20);
    }

    private static ElementFrame Arrange(UiBuilder ui, float width, float height) =>
        Arrange(ui.Complete(), width, height);

    private static ElementFrame Arrange(IReadOnlyList<ElementDescription> roots, float width, float height)
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        return adapter.Arrange(roots, width, height);
    }

    private static void Box(UiBuilder ui, string id, float width, float height)
    {
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout { Width = ElementSize.Fixed(width), Height = ElementSize.Fixed(height) }
               }))
        {
        }
    }

    // The demo's "art" row inside a padded root: 96 + 16 + 220 + 2 * 28 = 388 wide.
    private static UiBuilder PaddedRootWithFixedRow()
    {
        UiBuilder ui = new();
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Padding: 28, Gap: 18)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow
                   }
               }))
        {
            using (ui.OpenElement("art", new ElementOptions { Layout = new ElementLayout(ElementDirection.Row, Gap: 16) }))
            {
                Box(ui, "image", 96, 96);
                Box(ui, "shapes", 220, 96);
            }
        }

        return ui;
    }

    [Fact]
    public void NothingIsReportedWhenEverythingFits()
    {
        ElementFrame frame = Arrange(PaddedRootWithFixedRow(), 400, 300);

        Assert.Empty(frame.FindOverflow());
    }

    [Fact]
    public void FixedRowWidensTheRootPastTheViewport()
    {
        ElementFrame frame = Arrange(PaddedRootWithFixedRow(), 320, 300);

        LayoutOverflow finding = Assert.Single(frame.FindOverflow());
        Assert.Null(finding.Container);
        Assert.Equal(LayoutAxis.Horizontal, finding.Axis);
        Assert.Equal(LayoutOverflowGrade.Overflow, finding.Grade);
        Assert.Equal(68, finding.Amount, 0.01f);
        Assert.Equal("root", Assert.Single(finding.Elements).Id);
    }

    [Fact]
    public void ClipThatDoesNotScrollIsAWarning()
    {
        UiBuilder ui = new();
        using (ui.OpenElement("row", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Gap: 10) { Width = ElementSize.Fixed(100) },
                   Clip = new ElementClip(Horizontal: true, Vertical: false)
               }))
        {
            Box(ui, "a", 60, 20);
            Box(ui, "b", 60, 20);
        }

        LayoutOverflow finding = Assert.Single(Arrange(ui, 400, 300).FindOverflow());
        Assert.Equal("row", finding.Container?.Id);
        Assert.Equal(LayoutAxis.Horizontal, finding.Axis);
        Assert.Equal(LayoutOverflowGrade.Warning, finding.Grade);
        Assert.Equal(30, finding.Amount, 0.01f);
        Assert.Equal("b", Assert.Single(finding.Elements).Id);
    }

    [Fact]
    public void ScrollAreaContentIsNotReportedOnItsScrollingAxis()
    {
        var scroll = new ScrollArea(ElementAddress.Root("list"));
        Assert.True(scroll.Clip().ScrollsY);
        Assert.False(scroll.Clip().ScrollsX);

        UiBuilder ui = new();
        using (ui.OpenElement("list", new ElementOptions
               {
                   Layout = new ElementLayout(Gap: 4) { Width = ElementSize.Fixed(100), Height = ElementSize.Fixed(50) },
                   Clip = scroll.Clip()
               }))
        {
            for (int i = 0; i < 5; i++)
            {
                Box(ui, $"row{i}", 100, 20);
            }
        }

        Assert.Empty(Arrange(ui, 400, 300).FindOverflow());
    }

    [Fact]
    public void ScrollingVerticallyStillWarnsAboutContentCutOffSideways()
    {
        var scroll = new ScrollArea(ElementAddress.Root("list"));
        UiBuilder ui = new();
        using (ui.OpenElement("list", new ElementOptions
               {
                   Layout = new ElementLayout { Width = ElementSize.Fixed(100), Height = ElementSize.Fixed(50) },
                   Clip = scroll.Clip()
               }))
        {
            Box(ui, "wide", 150, 20);
        }

        LayoutOverflow finding = Assert.Single(Arrange(ui, 400, 300).FindOverflow());
        Assert.Equal(LayoutAxis.Horizontal, finding.Axis);
        Assert.Equal(LayoutOverflowGrade.Warning, finding.Grade);
    }

    [Fact]
    public void ScrollsXMarksAHandMadeHorizontalScroller()
    {
        UiBuilder ui = new();
        using (ui.OpenElement("tabs", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row) { Width = ElementSize.Fixed(100) },
                   Clip = new ElementClip(Horizontal: true, Vertical: false, OffsetX: 40) { ScrollsX = true }
               }))
        {
            Box(ui, "a", 80, 20);
            Box(ui, "b", 80, 20);
        }

        Assert.Empty(Arrange(ui, 400, 300).FindOverflow());
    }

    [Fact]
    public void ShortViewportReportsContentBelowTheBottom()
    {
        UiBuilder ui = new();
        using (ui.OpenElement("page", new ElementOptions
               {
                   Layout = new ElementLayout(Gap: 10) { Width = ElementSize.Grow, Height = ElementSize.Grow }
               }))
        {
            for (int i = 0; i < 4; i++)
            {
                Box(ui, $"card{i}", 100, 50);
            }
        }

        LayoutOverflow finding = Assert.Single(Arrange(ui, 400, 120).FindOverflow());
        Assert.Null(finding.Container);
        Assert.Equal(LayoutAxis.Vertical, finding.Axis);
        Assert.Equal(110, finding.Amount, 0.01f);
    }

    [Fact]
    public void ShrunkLabelIsNotReported()
    {
        UiBuilder ui = new();
        using (ui.OpenElement("row", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row) { Width = ElementSize.Fixed(60) }
               }))
        {
            using (ui.OpenElement("label", new ElementOptions
                   {
                       Text = new ElementText("A label much wider than its row", Style, new DrawColor(1, 1, 1))
                   }))
            {
            }
        }

        Assert.Empty(Arrange(ui, 400, 300).FindOverflow());
    }

    [Fact]
    public void FloatingElementIsCheckedAgainstTheViewportOnly()
    {
        UiBuilder ui = new();
        using (ui.OpenElement("button", new ElementOptions
               {
                   Layout = new ElementLayout { Width = ElementSize.Fixed(40), Height = ElementSize.Fixed(20) }
               }))
        {
            // A menu wider than its button, hanging below it: fine while it stays inside the viewport.
            using (ui.OpenElement("menu", new ElementOptions
                   {
                       Layout = new ElementLayout { Width = ElementSize.Fixed(150), Height = ElementSize.Fixed(80) },
                       Floating = new ElementFloating(ParentPoint: ElementAnchor.LeftBottom)
                   }))
            {
            }
        }

        IReadOnlyList<ElementDescription> roots = ui.Complete();
        Assert.Empty(Arrange(roots, 400, 300).FindOverflow());

        LayoutOverflow finding = Assert.Single(Arrange(roots, 100, 300).FindOverflow());
        Assert.Null(finding.Container);
        Assert.Equal("menu", Assert.Single(finding.Elements).Id);
        Assert.Equal(50, finding.Amount, 0.01f);
    }

    [Theory]
    [InlineData("/n4:root", null)]
    [InlineData("/n4:root/a2", "/n4:root")]
    [InlineData("/n3:a/b/n1:c", "/n3:a/b")]
    [InlineData("/a0/n5:x/y/z/a1", "/a0/n5:x/y/z")]
    public void ParentPathIsReadSegmentBySegment(string path, string? parent)
    {
        Assert.True(ElementPath.TryGetParent(path, out string? actual));
        Assert.Equal(parent, actual);
    }

    [Theory]
    [InlineData("")]
    [InlineData("root")]
    [InlineData("/n9:short")]
    public void MalformedPathHasNoParent(string path) => Assert.False(ElementPath.TryGetParent(path, out _));
}
