using ScratchGround;

namespace ScratchGround.Tests;

// Clip offsets, clip-aware hit-testing and ScrollArea. The layout cases are native win-x64 integration tests.
public class ClipScrollTests
{
    private static readonly DrawRect Viewport = new(0, 0, 400, 400);

    private sealed class Measuring : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 10, 20);
    }

    private static ArrangedElement Interactive(string path, DrawRect bounds, params string[] clips) =>
        new(path, path, bounds, new() { Interaction = new(path) }) { ClipAncestors = clips };

    private static ArrangedElement Clipping(string path, DrawRect bounds) =>
        new(path, path, bounds, new() { Clip = new() });

    [Fact]
    public void AClippedElementIsOnlyHitInsideItsClippingAncestors()
    {
        ArrangedElement pane = Clipping("pane", new(0, 0, 100, 100));
        ArrangedElement row = Interactive("pane/row", new(0, 80, 100, 40), "pane");
        ElementFrame frame = new(Viewport, [], [pane, row]);

        Assert.Same(row, frame.HitTest(50, 90));
        Assert.Null(frame.HitTest(50, 110));
    }

    [Fact]
    public void EveryClippingAncestorCuts()
    {
        ArrangedElement outer = Clipping("outer", new(0, 0, 200, 100));
        ArrangedElement inner = Clipping("inner", new(50, 0, 200, 200)) with { ClipAncestors = ["outer"] };
        ArrangedElement row = Interactive("row", new(0, 50, 300, 100), "outer", "inner");
        ElementFrame frame = new(Viewport, [], [outer, inner, row]);

        Assert.Same(row, frame.HitTest(100, 60));
        Assert.Null(frame.HitTest(20, 60)); // left of inner
        Assert.Null(frame.HitTest(220, 60)); // right of outer
        Assert.Null(frame.HitTest(100, 120)); // below outer
    }

    [Fact]
    public void AnAncestorMissingFromTheFrameDoesNotClip()
    {
        ElementFrame frame = new(Viewport, [], [Interactive("row", new(0, 0, 50, 50), "gone")]);

        Assert.NotNull(frame.HitTest(10, 10));
    }

    [Fact]
    public void ClippedAwayElementsFallThroughToWhatIsBeneath()
    {
        ArrangedElement backdrop = Interactive("backdrop", new(0, 0, 400, 400));
        ArrangedElement pane = Clipping("backdrop/pane", new(0, 0, 100, 100));
        ArrangedElement row = Interactive("backdrop/pane/row", new(0, 80, 100, 40), "backdrop/pane");
        ElementFrame frame = new(Viewport, [], [backdrop, pane, row]);

        Assert.Same(backdrop, frame.HitTest(50, 110));
    }

    [Fact]
    public void CursorResolutionRespectsClips()
    {
        ArrangedElement pane = Clipping("pane", new(0, 0, 100, 100));
        ArrangedElement link = new("pane/link", "link", new(0, 80, 100, 40), new() { Cursor = UiCursor.Pointer })
        {
            ClipAncestors = ["pane"]
        };
        ElementFrame frame = new(Viewport, [], [pane, link]);

        Assert.Equal(UiCursor.Pointer, frame.ResolveCursor(50, 90));
        Assert.Equal(UiCursor.Default, frame.ResolveCursor(50, 110));
    }

    [Fact]
    public void AnimatingTheClippingAncestorMovesItsClip()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame resting = adapter.Arrange(Scrolling(offsetY: 0), 300, 200);
        string pane = resting.Elements.Single(e => e.Id == "pane").Path;

        ElementFrame moved = ElementPresentation.TranslateSubtree(resting, pane, 0, 100);

        // At rest the pane ends at 150 and row4 (160..200) is cut off. Moved down 100, the pane ends at 250, so
        // row2 (now 180..220) is reached at 190 only because the clip moved with it.
        Assert.Null(resting.HitTest(10, 175));
        Assert.Equal("row2", moved.HitTest(10, 190)?.Id);
    }

    // A pane 150 high holding ten 40-high rows, then a footer.
    private static IReadOnlyList<ElementDescription> Scrolling(float offsetY, float offsetX = 0, bool horizontal = true,
        bool floatingBadge = false)
    {
        UiBuilder ui = new();
        using (ui.OpenElement("root", new() { Layout = new(ElementDirection.Column) { Width = ElementSize.Grow, Height = ElementSize.Grow } }))
        {
            using (ui.OpenElement("pane", new()
                   {
                       Layout = new(ElementDirection.Column) { Width = ElementSize.Grow, Height = ElementSize.Fixed(150) },
                       Clip = new(horizontal, true, offsetX, offsetY)
                   }))
            {
                for (int index = 0; index < 10; index++)
                {
                    using (ui.OpenElement("row" + index, new()
                           {
                               Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fixed(40) },
                               Interaction = new("row" + index)
                           }))
                    {
                    }
                }

                if (floatingBadge)
                {
                    using (ui.OpenElement("badge", new()
                           {
                               Layout = new() { Width = ElementSize.Fixed(20), Height = ElementSize.Fixed(20) },
                               Floating = new(ElementPoint: ElementAnchor.LeftTop, ParentPoint: ElementAnchor.LeftBottom),
                               Interaction = new("badge")
                           }))
                    {
                    }
                }
            }

            using (ui.OpenElement("footer", new() { Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fixed(20) } }))
            {
            }
        }

        return ui.Complete();
    }

    [Fact]
    public void TheOffsetScrollsTheChildrenAndNotTheClip()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(Scrolling(offsetY: 100), 300, 200);

        ArrangedElement pane = frame.Elements.Single(e => e.Id == "pane");
        Assert.Equal(new DrawRect(0, 0, 300, 150), pane.Bounds);
        Assert.Equal(-100, frame.Elements.Single(e => e.Id == "row0").Bounds.Y, 0.5f);
        Assert.Equal(60, frame.Elements.Single(e => e.Id == "row4").Bounds.Y, 0.5f);
        Assert.Equal(150, frame.Elements.Single(e => e.Id == "footer").Bounds.Y, 0.5f);
        Assert.Contains(frame.Commands, c => c is PushClipCommand push && push.Bounds == pane.Bounds);
    }

    [Fact]
    public void ArrangedChildrenRecordTheirClippingAncestor()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(Scrolling(offsetY: 0, floatingBadge: true), 300, 200);
        string pane = frame.Elements.Single(e => e.Id == "pane").Path;

        Assert.Equal(new[] { pane }, frame.Elements.Single(e => e.Id == "row3").ClipAncestors);
        Assert.Empty(frame.Elements.Single(e => e.Id == "pane").ClipAncestors);
        Assert.Empty(frame.Elements.Single(e => e.Id == "footer").ClipAncestors);
        Assert.Empty(frame.Elements.Single(e => e.Id == "badge").ClipAncestors);
    }

    [Fact]
    public void ScrolledAwayRowsAreNotHitButTheFooterIs()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(Scrolling(offsetY: 100), 300, 200);

        Assert.Equal("row3", frame.HitTest(10, 25)?.Id); // row3 now spans 20..60
        Assert.Null(frame.HitTest(10, 155)); // row6 lies here, but below the pane over the footer
    }

    [Fact]
    public void AnOffsetOnAnUnclippedAxisIsIgnored()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(Scrolling(offsetY: 0, offsetX: 50, horizontal: false), 300, 200);

        Assert.Equal(0, frame.Elements.Single(e => e.Id == "row0").Bounds.X, 0.5f);
    }

    [Fact]
    public void NonFiniteOffsetsAreRejected()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());

        Assert.Throws<ArgumentOutOfRangeException>(() => adapter.Arrange(Scrolling(offsetY: float.NaN), 300, 200));
    }

    [Fact]
    public void ScrollAreaMeasuresTheContentAndKeepsTheOffsetInRange()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ScrollArea scroll = new(ElementAddress.Root("root").Child("pane"));

        Assert.False(scroll.Measure(adapter.Arrange(Scrolling(scroll.Offset), 300, 200)));
        Assert.Equal(150, scroll.Model.ViewportHeight, 0.5f);
        Assert.Equal(400, scroll.Model.ContentHeight, 0.5f);

        Assert.True(scroll.Wheel(-120 * 10)); // far past the end
        Assert.Equal(250, scroll.Offset, 0.5f);

        // Measuring the scrolled frame reads the same extent and keeps the offset.
        Assert.False(scroll.Measure(adapter.Arrange(Scrolling(scroll.Offset), 300, 200)));
        Assert.Equal(400, scroll.Model.ContentHeight, 0.5f);
        Assert.Equal(250, scroll.Offset, 0.5f);
    }

    [Fact]
    public void ScrollAreaBringsAnElementIntoView()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ScrollArea scroll = new(ElementAddress.Root("root").Child("pane"));
        ElementFrame frame = adapter.Arrange(Scrolling(scroll.Offset), 300, 200);
        scroll.Measure(frame);

        Assert.True(scroll.EnsureVisible(frame, frame.Elements.Single(e => e.Id == "row5")));
        Assert.Equal(90, scroll.Offset, 0.5f); // row5 is 200..240; the pane shows 150

        frame = adapter.Arrange(Scrolling(scroll.Offset), 300, 200);
        Assert.False(scroll.EnsureVisible(frame, frame.Elements.Single(e => e.Id == "row4")));
    }

    [Fact]
    public void ScrollAreaThumbFollowsTheOffsetAndDrags()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ScrollArea scroll = new(ElementAddress.Root("root").Child("pane"));
        ElementFrame frame = adapter.Arrange(Scrolling(0), 300, 200);
        scroll.Measure(frame);

        DrawRect thumb = Assert.IsType<DrawRect>(scroll.ThumbBounds(frame, width: 6, inset: 0, minimumHeight: 10));
        Assert.Equal(new DrawRect(294, 0, 6, 56.25f), thumb); // 150 * 150 / 400

        scroll.BeginThumbDrag(10);
        Assert.True(scroll.DragThumbTo(10 + (150 - 56.25f), trackHeight: 150, minimumThumbHeight: 10));
        Assert.Equal(250, scroll.Offset, 0.5f);
        scroll.EndThumbDrag();
        Assert.False(scroll.DragThumbTo(0, 150, 10));
    }

    [Fact]
    public void ScrollAreaWithoutItsViewportChangesNothing()
    {
        ScrollArea scroll = new(ElementAddress.Root("missing"));
        ElementFrame frame = new(Viewport, [], []);

        Assert.False(scroll.Measure(frame));
        Assert.Null(scroll.ThumbBounds(frame, 6));
        Assert.False(scroll.CanScroll);
    }
}
