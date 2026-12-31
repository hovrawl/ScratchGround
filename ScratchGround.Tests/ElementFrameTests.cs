using ScratchGround;

namespace ScratchGround.Tests;

public class ElementFrameTests
{
    private static readonly DrawRect Viewport = new(-100, -100, 300, 300);

    [Fact]
    public void LastInteractiveElementInPaintOrderWins()
    {
        ArrangedElement first = Interactive("first", new(0, 0, 100, 100));
        ArrangedElement last = Interactive("last", new(50, 50, 100, 100));
        ElementFrame frame = new(Viewport, [], [first, last]);

        Assert.Same(last, frame.HitTest(60, 60));
        Assert.Same(first, frame.HitTest(20, 20));
        Assert.Same(last, frame.HitTest(120, 120));
        Assert.Null(frame.HitTest(180, 180));
        Assert.Null(new ElementFrame(Viewport, [], []).HitTest(0, 0));
    }

    [Fact]
    public void NoninteractiveLabelChildrenDoNotHideTheirOptedInParent()
    {
        ArrangedElement parent = Interactive("button", new(0, 0, 100, 50));
        ArrangedElement label = new("button/label", "label", new(10, 10, 80, 30), new()
        {
            Text = new("Label", new("Segoe UI", 16), new(1, 1, 1))
        });
        ElementFrame frame = new(Viewport, [], [parent, label]);

        Assert.Same(parent, frame.HitTest(20, 20));
        Assert.Same(parent, frame.HitTest(1, 1));
        Assert.Null(frame.HitTest(100, 20));
    }

    [Fact]
    public void InteractionMustBeExplicitAndDoesNotInheritFromParent()
    {
        ArrangedElement background = new("background", "background", new(0, 0, 100, 100), new()
        {
            Background = new(new(1, 0, 0), Radius: 10)
        });
        ArrangedElement child = Interactive("background/child", new(20, 20, 10, 10));
        ElementFrame frame = new(Viewport, [], [background, child]);

        Assert.Null(frame.HitTest(10, 10));
        Assert.Same(child, frame.HitTest(25, 25));
    }

    [Fact]
    public void InteractiveChildWinsOverParentWithoutImplicitAncestorClipping()
    {
        ArrangedElement parent = Interactive("parent", new(0, 0, 20, 20));
        ArrangedElement child = Interactive("parent/child", new(10, 10, 30, 30));
        ElementFrame frame = new(Viewport, [], [parent, child]);

        Assert.Same(child, frame.HitTest(15, 15));
        Assert.Same(child, frame.HitTest(35, 35));
        Assert.Same(parent, frame.HitTest(5, 5));
    }

    [Fact]
    public void FrameDoesNotValidateAnonymousInteractionIdentity()
    {
        ArrangedElement anonymous = new("anonymous", null, new(0, 0, 20, 20), new()
        {
            Interaction = new("activate")
        });
        ElementFrame frame = new(Viewport, [], [anonymous]);

        Assert.Same(anonymous, frame.HitTest(10, 10));
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(1, 1, false)]
    [InlineData(19, 1, false)]
    [InlineData(1, 19, false)]
    [InlineData(19, 19, false)]
    [InlineData(2, 1, true)] // Exactly on the radius-five arc (3-4-5 triangle).
    [InlineData(18, 1, true)]
    [InlineData(2, 19, true)]
    [InlineData(18, 19, true)]
    [InlineData(5, 0, true)]
    [InlineData(0, 5, true)]
    [InlineData(10, 10, true)]
    [InlineData(20, 10, false)]
    [InlineData(10, 20, false)]
    public void RoundedInteractionUsesItsOwnRadius(float x, float y, bool expected)
    {
        ArrangedElement element = Interactive("rounded", new(0, 0, 20, 20), radius: 5);
        element = element with { Options = element.Options with { Background = new(new(1, 0, 0), Radius: 0) } };
        ElementFrame frame = new(Viewport, [], [element]);

        Assert.Equal(expected, frame.HitTest(x, y) is not null);
    }

    [Fact]
    public void RoundedCornerMissCanFallThroughToEarlierInteractiveElement()
    {
        ArrangedElement behind = Interactive("behind", new(0, 0, 20, 20));
        ArrangedElement rounded = Interactive("rounded", new(0, 0, 20, 20), radius: 5);
        ElementFrame frame = new(Viewport, [], [behind, rounded]);

        Assert.Same(behind, frame.HitTest(1, 1));
        Assert.Same(rounded, frame.HitTest(10, 10));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void ZeroAndNegativeRadiusUseRectangularBounds(float radius)
    {
        ArrangedElement element = Interactive("square", new(0, 0, 20, 20), radius);
        ElementFrame frame = new(Viewport, [], [element]);

        Assert.Same(element, frame.HitTest(0, 0));
        Assert.Null(frame.HitTest(20, 10));
    }

    [Theory]
    [InlineData(20, 10)]
    [InlineData(10, 20)]
    public void OversizedRadiusClampsToHalfTheSmallerDimension(float width, float height)
    {
        ArrangedElement element = Interactive("capsule", new(0, 0, width, height), radius: 100);
        ElementFrame frame = new(Viewport, [], [element]);

        Assert.Null(frame.HitTest(1, 1));
        Assert.Same(element, frame.HitTest(2, 1));
        Assert.Same(element, frame.HitTest(5, 0));
        Assert.Same(element, frame.HitTest(0, 5));
        Assert.Same(element, frame.HitTest(width / 2, height / 2));
    }

    [Theory]
    [InlineData(21, 0)]
    [InlineData(40, 0)]
    [InlineData(21, 0.1f)]
    public void FullyRoundedElementsAreHitWhereverTheyLand(float radius, float larger)
    {
        // Bottom is Y + Height rounded, so at some places the two corner centres of a side cross by a hair.
        for (int step = 0; step < 4000; step++)
        {
            float at = -40 + step * 0.137f;
            foreach (DrawRect bounds in new DrawRect[] { new(10, at, 176, radius * 2), new(at, 10, radius * 2, 176) })
            {
                ArrangedElement round = new("round", "round", bounds, new()
                {
                    Interaction = new("activate", radius + larger), Cursor = UiCursor.Pointer,
                });
                ElementFrame frame = new(new(-100, -100, 1000, 1000), [], [round]);
                float x = bounds.X + bounds.Width / 2, y = bounds.Y + bounds.Height / 2;

                Assert.Same(round, frame.HitTest(x, y));
                Assert.Equal(UiCursor.Pointer, frame.ResolveCursor(x, y));
                Assert.Null(frame.HitTest(bounds.X + 1, bounds.Y + 1));
            }
        }
    }

    [Fact]
    public void AFullyRoundedPopupBlocksWhereverItLands()
    {
        for (int step = 0; step < 4000; step++)
        {
            DrawRect bounds = new(10, -40 + step * 0.137f, 176, 42);
            ArrangedElement under = Interactive("under", new(-100, -100, 1000, 1000));
            ArrangedElement popup = new("popup", "popup", bounds, new()
            {
                Background = new(new(1, 0, 0), Radius: 21), Floating = new() { CapturesPointer = true },
            });
            ElementFrame frame = new(new(-100, -100, 1000, 1000), [], [under, popup]);

            Assert.Null(frame.HitTest(98, bounds.Y + 21));
            Assert.Same(under, frame.HitTest(bounds.X + 1, bounds.Y + 1));
        }
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(20, 0)]
    [InlineData(0, 0)]
    [InlineData(-1, 20)]
    [InlineData(20, -1)]
    public void EmptyOrInvertedBoundsCannotBeHit(float width, float height)
    {
        ElementFrame frame = new(Viewport, [], [Interactive("empty", new(0, 0, width, height), radius: 5)]);

        Assert.Null(frame.HitTest(0, 0));
        Assert.Null(frame.HitTest(1, 1));
    }

    [Theory]
    [InlineData(-20, -10, true)]
    [InlineData(-0.25f, -0.25f, true)]
    [InlineData(0, -5, false)]
    [InlineData(-5, 0, false)]
    [InlineData(-20.25f, -5, false)]
    [InlineData(-5, -10.25f, false)]
    public void SignedFractionalCoordinatesRespectHalfOpenBounds(float x, float y, bool expected)
    {
        ElementFrame frame = new(Viewport, [], [Interactive("negative", new(-20, -10, 20, 10))]);

        Assert.Equal(expected, frame.HitTest(x, y) is not null);
    }

    [Theory]
    [InlineData(-5, -5, true)]
    [InlineData(4.75f, 4.75f, true)]
    [InlineData(-5.25f, 0, false)]
    [InlineData(0, -5.25f, false)]
    [InlineData(5, 0, false)]
    [InlineData(0, 5, false)]
    public void ViewportClipsElementsWithHalfOpenEdges(float x, float y, bool expected)
    {
        ElementFrame frame = new(new(-5, -5, 10, 10), [], [Interactive("large", new(-20, -20, 40, 40))]);

        Assert.Equal(expected, frame.HitTest(x, y) is not null);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, 0)]
    public void EmptyViewportRejectsAllHits(float width, float height)
    {
        ElementFrame frame = new(new(0, 0, width, height), [], [Interactive("large", Viewport)]);

        Assert.Null(frame.HitTest(0, 0));
    }

    [Theory]
    [InlineData(float.NaN, 0)]
    [InlineData(float.PositiveInfinity, 0)]
    [InlineData(float.NegativeInfinity, 0)]
    [InlineData(0, float.NaN)]
    [InlineData(0, float.PositiveInfinity)]
    [InlineData(0, float.NegativeInfinity)]
    public void NonfiniteCoordinatesAreRejected(float x, float y)
    {
        ElementFrame frame = new(Viewport, [], [Interactive("target", Viewport)]);

        Assert.Null(frame.HitTest(x, y));
    }

    [Theory]
    [InlineData(96, 1, -1, 1f, -1f)]
    [InlineData(120, 1, -1, .8f, -.8f)]
    [InlineData(144, -1, 1, -.6666667f, .6666667f)]
    [InlineData(192, -1, -1, -.5f, -.5f)]
    [InlineData(120, -127, 63, -101.6f, 50.4f)]
    public void PixelConversionPreservesSignedFractionalLogicalCoordinates(
        uint dpi, int x, int y, float logicalX, float logicalY)
    {
        ArrangedElement target = Interactive("tiny", new(logicalX - .01f, logicalY - .01f, .02f, .02f));
        ElementFrame frame = new(new(-200, -200, 400, 400), [], [target]);

        Assert.Same(target, frame.HitTestPixels(x, y, dpi));
    }

    [Theory]
    [InlineData(120, 5)]
    [InlineData(144, 6)]
    [InlineData(192, 8)]
    public void PixelConversionKeepsRightAndBottomEdgesExclusive(uint dpi, int edge)
    {
        ArrangedElement target = Interactive("target", new(0, 0, 4, 4));
        ElementFrame frame = new(Viewport, [], [target]);

        Assert.Same(target, frame.HitTestPixels(edge - 1, edge - 1, dpi));
        Assert.Null(frame.HitTestPixels(edge, 0, dpi));
        Assert.Null(frame.HitTestPixels(0, edge, dpi));
    }

    [Fact]
    public void ZeroDpiThrowsEvenForAnEmptyFrame()
    {
        ElementFrame frame = new(Viewport, [], []);

        ArgumentOutOfRangeException error = Assert.Throws<ArgumentOutOfRangeException>(() => frame.HitTestPixels(0, 0, 0));
        Assert.Equal("dpi", error.ParamName);
    }

    private static ArrangedElement Interactive(string path, DrawRect bounds, float radius = 0) =>
        new(path, path, bounds, new() { Interaction = new("activate", radius) });
}
