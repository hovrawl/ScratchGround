namespace ScratchGround.Tests;

// Round 6: sideways scroll areas, touch drags and flings, and the keyboard inset on the viewport.
public sealed class ScrollAreaTouchTests
{
    private static readonly ElementAddress StripAddress = ElementAddress.Root("root").Child("strip");

    private static ElementFrame Arrange(ScrollArea strip, int cards = 10, ScrollArea? page = null)
    {
        var ui = new UiBuilder();
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column) { Width = ElementSize.Grow, Height = ElementSize.Grow },
                   // A page that also clipped sideways would let a Grow strip widen to its content (as Clay does
                   // for scroll containers), leaving the strip nothing to scroll.
                   Clip = page?.Clip(horizontal: false)
               }))
        {
            using (ui.OpenElement("strip", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Row, Gap: 10) { Width = ElementSize.Grow },
                       Clip = strip.Clip(horizontal: false)
                   }))
            {
                for (int i = 0; i < cards; i++)
                {
                    using (ui.OpenElement($"card-{i}", new ElementOptions
                           {
                               Layout = new() { Width = ElementSize.Fixed(90), Height = ElementSize.Fixed(60) }
                           }))
                    {
                    }
                }
            }

            using (ui.OpenElement("tall", new ElementOptions
                   {
                       Layout = new() { Width = ElementSize.Fixed(10), Height = ElementSize.Fixed(1000) }
                   }))
            {
            }
        }

        using var layout = new UiLayout(new ApproximateTextMeasurer());
        return layout.Arrange(ui.Complete(), 300, 400);
    }

    private static UiInputEvent Touch(UiInputKind kind, float x, float y, double time,
        UiPointerKind pointer = UiPointerKind.Touch) =>
        new(kind, null, null, null, x, y, time, PointerKind: pointer);

    [Fact]
    public void AHorizontalAreaClipsMeasuresAndPlacesItsThumbSideways()
    {
        var strip = new ScrollArea(StripAddress, ScrollAxis.Horizontal);
        ElementClip clip = strip.Clip(horizontal: false);
        Assert.True(clip.Horizontal);
        Assert.False(clip.Vertical);
        Assert.True(clip.ScrollsX);
        Assert.False(clip.ScrollsY);

        ElementFrame frame = Arrange(strip);
        strip.Measure(frame);
        Assert.True(strip.CanScroll);
        Assert.Equal(990 - 300, strip.Model.MaxOffset, 0.01f);
        Assert.Empty(frame.FindOverflow().Where(finding => finding.Axis == LayoutAxis.Horizontal));

        strip.Model.ScrollTo(345);
        Assert.Equal(345, strip.Clip().OffsetX);
        DrawRect thumb = Assert.IsType<DrawRect>(strip.ThumbBounds(Arrange(strip), width: 4));
        ArrangedElement viewport = Assert.Single(frame.Elements, element => element.Id == "strip");
        Assert.Equal(viewport.Bounds.Bottom - 2 - 4, thumb.Y, 0.01f);
        Assert.Equal(4, thumb.Height);
        Assert.True(thumb.Width < viewport.Bounds.Width);
    }

    [Fact]
    public void AHorizontalAreaBringsACardIntoView()
    {
        var strip = new ScrollArea(StripAddress, ScrollAxis.Horizontal);
        ElementFrame frame = Arrange(strip);
        strip.Measure(frame);
        ArrangedElement last = Assert.Single(frame.Elements, element => element.Id == "card-9");

        Assert.True(strip.EnsureVisible(frame, last));
        Assert.Equal(strip.Model.MaxOffset, strip.Offset, 0.01f);
    }

    [Fact]
    public void EachAreaTakesTheWheelOfItsOwnDirection()
    {
        var strip = new ScrollArea(StripAddress, ScrollAxis.Horizontal);
        var page = new ScrollArea(ElementAddress.Root("root"));
        ElementFrame frame = Arrange(strip, page: page);
        strip.Measure(frame);
        page.Measure(frame);

        var down = new UiInputEvent(UiInputKind.PointerWheel, null, null, null, 10, 10, 0, WheelDelta: -120);
        var right = down with { WheelDelta = 120, HorizontalWheel = true };

        Assert.False(strip.Wheel(down));
        Assert.True(page.Wheel(down));
        Assert.Equal(48, page.Offset);

        Assert.False(page.Wheel(right));
        Assert.True(strip.Wheel(right));
        Assert.Equal(48, strip.Offset);

        Assert.False(page.Wheel(down with { Shift = true }));
        Assert.True(strip.Wheel(down with { Shift = true }));
        Assert.Equal(96, strip.Offset);
    }

    [Fact]
    public void AFingerDragsTheContentAfterTheSlopAndATapStillClicks()
    {
        var page = new ScrollArea(ElementAddress.Root("root"));
        page.Measure(Arrange(new ScrollArea(StripAddress, ScrollAxis.Horizontal), page: page));

        Assert.False(page.HandleTouch(Touch(UiInputKind.PointerDown, 100, 300, 0)));
        Assert.False(page.HandleTouch(Touch(UiInputKind.PointerMoved, 100, 295, 0.01)));
        Assert.Equal(0, page.Offset);

        // Past the slop the drag starts where the finger is, so the content doesn't jump.
        Assert.True(page.HandleTouch(Touch(UiInputKind.PointerMoved, 100, 285, 0.02)));
        Assert.True(page.IsDragging);
        Assert.Equal(0, page.Offset);
        Assert.True(page.HandleTouch(Touch(UiInputKind.PointerMoved, 100, 185, 0.12)));
        Assert.Equal(100, page.Offset);

        // A slow release doesn't fling.
        Assert.True(page.HandleTouch(Touch(UiInputKind.PointerUp, 100, 185, 1.0)));
        Assert.False(page.IsDragging);
        Assert.False(page.IsFlinging);

        // A tap: press and release without moving is left to the app.
        Assert.False(page.HandleTouch(Touch(UiInputKind.PointerDown, 100, 300, 2)));
        Assert.False(page.HandleTouch(Touch(UiInputKind.PointerUp, 100, 300, 2.05)));
        Assert.Equal(100, page.Offset);
    }

    [Fact]
    public void AQuickReleaseFlingsThatSlowsDownAndStops()
    {
        var page = new ScrollArea(ElementAddress.Root("root"));
        page.Measure(Arrange(new ScrollArea(StripAddress, ScrollAxis.Horizontal), page: page));

        page.HandleTouch(Touch(UiInputKind.PointerDown, 100, 300, 0));
        page.HandleTouch(Touch(UiInputKind.PointerMoved, 100, 288, 0.01));
        page.HandleTouch(Touch(UiInputKind.PointerMoved, 100, 248, 0.03));
        page.HandleTouch(Touch(UiInputKind.PointerUp, 100, 228, 0.04));
        Assert.True(page.IsFlinging);
        float released = page.Offset;

        // It slows down: each equal step moves less than the one before.
        Assert.True(page.Advance(0.1));
        float first = page.Offset - released;
        Assert.True(first > 0);
        float before = page.Offset;
        page.Advance(0.16);
        Assert.True(page.Offset - before < first);

        double time = 0.16;
        while (page.IsFlinging && time < 10)
        {
            time += 1 / 60.0;
            page.Advance(time);
        }

        Assert.False(page.IsFlinging);
        Assert.True(time < 5);
        Assert.False(page.Advance(time + 1));
    }

    [Fact]
    public void AnAreaLeavesADragAcrossItsAxisToAnotherArea()
    {
        var strip = new ScrollArea(StripAddress, ScrollAxis.Horizontal);
        var page = new ScrollArea(ElementAddress.Root("root"));
        ElementFrame frame = Arrange(strip, page: page);
        strip.Measure(frame);
        page.Measure(frame);

        // Up and down on the strip: the strip lets go, the page takes it.
        UiInputEvent[] upDown =
        [
            Touch(UiInputKind.PointerDown, 100, 30, 0),
            Touch(UiInputKind.PointerMoved, 102, 10, 0.02),
            Touch(UiInputKind.PointerMoved, 103, 0, 0.04),
        ];
        foreach (UiInputEvent input in upDown)
        {
            if (!strip.HandleTouch(input))
            {
                page.HandleTouch(input);
            }
        }

        Assert.False(strip.IsDragging);
        Assert.True(page.IsDragging);
        Assert.Equal(0, strip.Offset);
        Assert.Equal(10, page.Offset);
    }

    [Fact]
    public void TheMouseIsLeftAlone()
    {
        var page = new ScrollArea(ElementAddress.Root("root"));
        page.Measure(Arrange(new ScrollArea(StripAddress, ScrollAxis.Horizontal), page: page));

        Assert.False(page.HandleTouch(Touch(UiInputKind.PointerDown, 100, 300, 0, UiPointerKind.Mouse)));
        Assert.False(page.HandleTouch(Touch(UiInputKind.PointerMoved, 100, 100, 0.1, UiPointerKind.Mouse)));
        Assert.Equal(0, page.Offset);
    }

    [Fact]
    public void TheViewportCarriesTheKeyboardInset()
    {
        var ui = new UiBuilder();
        ui.BeginHostPass(new UiViewport(390, 844, 3) { BottomInset = 300 });
        Assert.Equal(300, ui.Viewport.BottomInset);
        ui.EndHostPass();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new UiBuilder().Viewport = new UiViewport(390, 844) { BottomInset = -1 });
    }
}
