using System.Numerics;
using ScratchGround;

namespace ScratchGround.Tests;

public class ElementTransformTests
{
    private static readonly DrawColor Fill = new(0.2f, 0.4f, 0.6f);

    private sealed class Measuring : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 10, 20);
    }

    // A 400x300 viewport with a 100x40 button at (100, 100) inside a "card" that may carry a transform.
    private static ElementFrame Arrange(ElementTransform? cardTransform, ElementTransform? buttonTransform = null,
        bool clipCard = false, ElementFloating? popupFloating = null)
    {
        var ui = new UiBuilder();
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout
                   {
                       Sides = new ElementPadding(100, 100, 0, 0),
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow
                   }
               }))
        {
            using (ui.OpenElement("card", new ElementOptions
                   {
                       Layout = new ElementLayout { Width = ElementSize.Fixed(100), Height = ElementSize.Fixed(40) },
                       Background = new ElementBackground(Fill),
                       Transform = cardTransform,
                       Clip = clipCard ? new ElementClip(Horizontal: true, Vertical: true) : null
                   }))
            {
                using (ui.OpenElement("button", new ElementOptions
                       {
                           Layout = new ElementLayout
                           {
                               Width = ElementSize.Fixed(clipCard ? 200 : 100), Height = ElementSize.Fixed(40)
                           },
                           Background = new ElementBackground(Fill),
                           Interaction = new ElementInteraction("press"),
                           Transform = buttonTransform
                       }))
                {
                }

                if (popupFloating is { } floating)
                {
                    using (ui.OpenElement("popup", new ElementOptions
                           {
                               Layout = new ElementLayout { Width = ElementSize.Fixed(20), Height = ElementSize.Fixed(20) },
                               Background = new ElementBackground(Fill),
                               Floating = floating,
                               Interaction = new ElementInteraction("popup")
                           }))
                    {
                    }
                }
            }
        }

        using var layout = new UiLayout(new Measuring());
        return layout.Arrange(ui.Complete(), 400, 300);
    }

    private static ArrangedElement Element(ElementFrame frame, string id) =>
        Assert.Single(frame.Elements, element => element.Id == id);

    [Fact]
    public void LayoutWrapsATransformedElementAndItsSubtreeInOnePushAndPop()
    {
        ElementTransform rotate = ElementTransform.Rotate(30);
        ElementFrame frame = Arrange(rotate);
        ArrangedElement card = Element(frame, "card");

        int push = frame.Commands.ToList().FindIndex(command => command is PushTransformCommand);
        int pop = frame.Commands.ToList().FindIndex(command => command is PopTransformCommand);
        Assert.True(push >= 0 && pop > push);
        var pushed = (PushTransformCommand)frame.Commands[push];
        Assert.Equal(rotate.Matrix, pushed.Matrix);
        Assert.Equal(new DrawPoint(150, 120), pushed.Origin);
        Assert.Equal(card.Path, frame.CommandSources[push].ElementPath);

        // The card's background and the button's background are both inside it.
        Assert.Equal(2, frame.Commands.Skip(push + 1).Take(pop - push - 1).OfType<RoundedRectangleCommand>().Count());
        Assert.Equal(frame.Commands.Count, frame.CommandSources.Count);
        Assert.Equal([card.Path], Element(frame, "button").TransformAncestors);
        Assert.Empty(card.TransformAncestors);
    }

    [Fact]
    public void ElementsWithoutTransformsDrawNoTransformCommands()
    {
        ElementFrame frame = Arrange(null);
        Assert.DoesNotContain(frame.Commands, command => command is PushTransformCommand or PopTransformCommand);
    }

    [Fact]
    public void TransformsLeaveLayoutBoundsAlone()
    {
        Assert.Equal(Element(Arrange(null), "button").Bounds,
            Element(Arrange(ElementTransform.Rotate(45).Then(ElementTransform.Scale(2))), "button").Bounds);
    }

    [Fact]
    public void HitTestFollowsARotatedElement()
    {
        // Turned a quarter around its centre (150, 120), the 100x40 card stands 40 wide and 100 tall.
        ElementFrame frame = Arrange(ElementTransform.Rotate(90));

        Assert.Equal("button", frame.HitTest(150, 165)?.Id); // below the resting bounds, inside the turned card
        Assert.Null(frame.HitTest(105, 120)); // inside the resting bounds, outside the turned card
        Assert.Equal("button", frame.HitTest(150, 120)?.Id);
    }

    [Fact]
    public void HitTestFollowsASkewedElement()
    {
        // skewX(45): rows move right by their distance below the centre line (y = 120).
        ElementFrame frame = Arrange(ElementTransform.Skew(45, 0));

        Assert.Equal("button", frame.HitTest(215, 138)?.Id); // bottom row shifted right by about 18
        Assert.Null(frame.HitTest(103, 138)); // the bottom-left corner of the resting bounds is now empty
        Assert.Equal("button", frame.HitTest(85, 102)?.Id); // the top row moved left past the resting edge
    }

    [Fact]
    public void NestedTransformsComposeInnermostFirst()
    {
        // The card moves right 50; the button inside also turns a quarter about its own centre.
        ElementFrame frame = Arrange(ElementTransform.Translate(50, 0), ElementTransform.Rotate(90));
        ArrangedElement button = Element(frame, "button");

        DrawPoint drawn = frame.MapToFrame(button, new DrawPoint(150, 100)); // the top edge's middle turns to the right
        Assert.Equal(220, drawn.X, 3);
        Assert.Equal(120, drawn.Y, 3);
        Assert.Equal("button", frame.HitTest(200, 165)?.Id);
        Assert.Null(frame.HitTest(110, 120));
    }

    [Fact]
    public void MappingRoundTripsThroughTheInverse()
    {
        ElementFrame frame = Arrange(ElementTransform.Skew(20, 10).Then(ElementTransform.Rotate(33)),
            ElementTransform.Scale(1.5f, 0.75f).At(0, 0));
        ArrangedElement button = Element(frame, "button");

        DrawPoint drawn = frame.MapToFrame(button, new DrawPoint(123, 117));
        Assert.True(frame.TryMapToLayout(button, drawn.X, drawn.Y, out float x, out float y));
        Assert.Equal(123, x, 3);
        Assert.Equal(117, y, 3);
    }

    [Fact]
    public void AFlattenedElementCannotBeHitOrMappedBack()
    {
        ElementFrame frame = Arrange(ElementTransform.Scale(0, 1));
        ArrangedElement button = Element(frame, "button");

        Assert.False(frame.TryMapToLayout(button, 150, 120, out _, out _));
        Assert.Null(frame.HitTest(150, 120));
    }

    [Fact]
    public void AClipTurnsWithItsElementForHitTesting()
    {
        // The button is 200 wide, cut by the 100-wide card, and the card is turned a quarter.
        ElementFrame frame = Arrange(ElementTransform.Rotate(90), clipCard: true);

        Assert.Equal("button", frame.HitTest(150, 160)?.Id);
        Assert.Null(frame.HitTest(150, 220)); // where the button runs past the clip, turned
        Assert.True(frame.TryMapToLayout(Element(frame, "button"), 150, 220, out float x, out float y));
        Assert.True(Element(frame, "button").Bounds.X <= x && x < Element(frame, "button").Bounds.Right); // in the button
        Assert.Equal(120, y, 3);
    }

    [Fact]
    public void FloatingChildrenAttachedToTheParentKeepItsTransform()
    {
        var floating = new ElementFloating(FloatingAttach.Parent);
        ElementFrame frame = Arrange(ElementTransform.Translate(0, 100), popupFloating: floating);
        ArrangedElement popup = Element(frame, "popup");
        ArrangedElement card = Element(frame, "card");

        Assert.Equal([card.Path], popup.TransformAncestors);
        int popupPush = frame.Commands.ToList().FindLastIndex(command => command is PushTransformCommand);
        Assert.Equal(card.Path, frame.CommandSources[popupPush].ElementPath);
        Assert.Equal("popup", frame.HitTest(popup.Bounds.X + 5, popup.Bounds.Y + 105)?.Id);
        Assert.IsType<PopTransformCommand>(frame.Commands[^1]);
    }

    [Fact]
    public void FloatingElementsAttachedToTheViewportAreDrawnFlat()
    {
        var floating = new ElementFloating(FloatingAttach.Root);
        ElementFrame frame = Arrange(ElementTransform.Translate(0, 100), popupFloating: floating);
        ArrangedElement popup = Element(frame, "popup");

        Assert.Empty(popup.TransformAncestors);
        Assert.Single(frame.Commands.OfType<PushTransformCommand>());
        Assert.Equal("popup", frame.HitTest(popup.Bounds.X + 5, popup.Bounds.Y + 5)?.Id);
    }

    [Fact]
    public void TranslatingASubtreeMovesTheTransformOriginWithIt()
    {
        ElementFrame frame = Arrange(ElementTransform.Rotate(90));
        string card = Element(frame, "card").Path;
        ElementFrame moved = ElementPresentation.TranslateSubtree(frame, card, 100, 0);

        var push = Assert.Single(moved.Commands.OfType<PushTransformCommand>());
        Assert.Equal(new DrawPoint(250, 120), push.Origin);
        Assert.Equal("button", moved.HitTest(250, 165)?.Id);
        Assert.Null(moved.HitTest(150, 165));
    }

    [Fact]
    public void MappingASubtreeToNewBoundsKeepsTheOriginAtTheSameFraction()
    {
        ElementFrame frame = Arrange(ElementTransform.Rotate(10).At(0, 0));
        string card = Element(frame, "card").Path;
        ElementFrame mapped = ElementPresentation.MapSubtreeToBounds(frame, card, new DrawRect(200, 50, 50, 20));

        Assert.Equal(new DrawPoint(200, 50), Assert.Single(mapped.Commands.OfType<PushTransformCommand>()).Origin);
    }

    [Fact]
    public void FramePresentationKeepsTransformCommandsAligned()
    {
        ElementFrame frame = Arrange(ElementTransform.Rotate(15));
        var presentation = new FramePresentation();
        presentation.Begin(frame);
        presentation.TranslateSubtree(Element(frame, "card").Path, 0, 10);
        ElementFrame presented = presentation.Build();

        Assert.Equal(presented.Commands.Count, presented.CommandSources.Count);
        Assert.Equal(new DrawPoint(150, 130), Assert.Single(presented.Commands.OfType<PushTransformCommand>()).Origin);
    }

    [Fact]
    public void ThenAppliesThisTransformFirst()
    {
        ElementTransform turnThenMove = ElementTransform.Rotate(90).Then(ElementTransform.Translate(10, 0));
        Vector2 point = Vector2.Transform(new Vector2(1, 0), turnThenMove.Matrix);
        Assert.Equal(10, point.X, 4);
        Assert.Equal(1, point.Y, 4);
        Assert.Equal(new DrawPoint(10, 20), ElementTransform.Scale(2).At(0, 0).OriginPoint(new DrawRect(10, 20, 30, 40)));
    }

    [Fact]
    public void NonFiniteTransformsThrowWhenMade()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ElementTransform.Rotate(float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => ElementTransform.Scale(float.PositiveInfinity, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ElementTransform(Matrix3x2.Identity, float.NaN));
        Assert.Throws<ArgumentNullException>(() => ElementTransform.Rotate(1).Then(null!));
    }

    [Fact]
    public void TransformAndClipScopesMustNest()
    {
        var push = new PushTransformCommand(Matrix3x2.Identity, default);
        var clip = new PushClipCommand(new DrawRect(0, 0, 10, 10));
        DrawingClipScope.Validate([push, clip, new PopClipCommand(), new PopTransformCommand()]);

        Assert.Throws<InvalidOperationException>(() =>
            DrawingClipScope.Validate([push, clip, new PopTransformCommand(), new PopClipCommand()]));
        Assert.Throws<InvalidOperationException>(() => DrawingClipScope.Validate([new PopTransformCommand()]));
        Assert.Throws<InvalidOperationException>(() => DrawingClipScope.Validate([push]));
        Assert.Throws<ArgumentOutOfRangeException>(() => DrawingClipScope.Validate(
            [new PushTransformCommand(new Matrix3x2(float.NaN, 0, 0, 1, 0, 0), default), new PopTransformCommand()]));
    }

    [Fact]
    public void TheCommandBufferCarriesTheWholeTransform()
    {
        var push = new PushTransformCommand(Matrix3x2.CreateRotation(0.5f), new DrawPoint(30, 40));
        var buffer = new RenderCommandBuffer();
        buffer.Encode([push, new PopTransformCommand()]);

        Assert.Equal(RenderCommandKind.PushTransform, buffer.Commands[0].Kind);
        Assert.Equal(push.Effective, buffer.Commands[0].Transform);
        Assert.Equal(RenderCommandKind.PopTransform, buffer.Commands[1].Kind);
    }

    [Fact]
    public void AChangeInsideATransformRedrawsTheWholeSurface()
    {
        var push = new PushTransformCommand(Matrix3x2.CreateRotation(0.5f), new DrawPoint(50, 50));
        DrawCommand[] before =
        [
            new RoundedRectangleCommand(new DrawRect(0, 0, 10, 10), 0, Fill), push,
            new RoundedRectangleCommand(new DrawRect(40, 40, 10, 10), 0, Fill), new PopTransformCommand(),
            new RoundedRectangleCommand(new DrawRect(300, 300, 10, 10), 0, Fill)
        ];
        DrawCommand[] insideChanged = [.. before];
        insideChanged[2] = new RoundedRectangleCommand(new DrawRect(40, 40, 10, 10), 0, new DrawColor(1, 0, 0));
        DrawCommand[] outsideChanged = [.. before];
        outsideChanged[4] = new RoundedRectangleCommand(new DrawRect(300, 300, 10, 10), 0, new DrawColor(1, 0, 0));
        DrawCommand[] turned = [.. before];
        turned[1] = push with { Matrix = Matrix3x2.CreateRotation(0.6f) };

        Assert.Equal(DirtyRegionKind.FullSurface, FrameDirtyRegion.Compute(before, insideChanged, 1000, 1000, 96).Kind);
        Assert.Equal(DirtyRegionKind.FullSurface, FrameDirtyRegion.Compute(before, turned, 1000, 1000, 96).Kind);
        Assert.Equal(DirtyRegionKind.Partial, FrameDirtyRegion.Compute(before, outsideChanged, 1000, 1000, 96).Kind);
        Assert.Equal(DirtyRegionKind.Unchanged, FrameDirtyRegion.Compute(before, [.. before], 1000, 1000, 96).Kind);

        var previous = new RenderCommandBuffer();
        previous.Encode(before);
        var current = new RenderCommandBuffer();
        current.Encode(insideChanged);
        Assert.Equal(DirtyRegionKind.FullSurface,
            FrameDirtyRegion.Compute(previous.Commands, current.Commands, true, 1000, 1000, 96).Kind);
        current.Encode(outsideChanged);
        Assert.Equal(DirtyRegionKind.Partial,
            FrameDirtyRegion.Compute(previous.Commands, current.Commands, true, 1000, 1000, 96).Kind);
    }

    [Fact]
    public void CullingKeepsWhatATransformMayBringIntoView()
    {
        // Moved left by 500 the rectangle lies outside the 100x100 viewport by its own bounds, yet is drawn inside.
        var inside = new RoundedRectangleCommand(new DrawRect(520, 10, 20, 20), 0, Fill);
        var outside = new RoundedRectangleCommand(new DrawRect(520, 10, 20, 20), 0, Fill);
        DrawCommand[] commands =
        [
            new PushTransformCommand(Matrix3x2.CreateTranslation(-500, 0), default), inside, new PopTransformCommand(),
            outside
        ];
        var frame = new ElementFrame(new DrawRect(0, 0, 100, 100), commands, []);

        ElementFrame culled = new FrameCuller().Cull(frame);
        Assert.Contains(culled.Commands, command => ReferenceEquals(command, inside));
        Assert.DoesNotContain(culled.Commands, command => ReferenceEquals(command, outside));
    }

    [Fact]
    public void TheBrowserEncoderSendsTheWholeMatrix()
    {
        var push = new PushTransformCommand(Matrix3x2.CreateSkew(0.3f, 0.1f), new DrawPoint(5, 7));
        var encoder = new BrowserCommandEncoder(new TextLineService(new FixedWidthRunMeasure()), new NoImages());
        encoder.Encode([push, new PopTransformCommand()]);
        Matrix3x2 m = push.Effective;

        Assert.Equal(new double[]
            {
                BrowserCommandEncoder.PushTransform, m.M11, m.M12, m.M21, m.M22, m.M31, m.M32,
                BrowserCommandEncoder.PopTransform
            }, encoder.Ops.ToArray());
    }

    private sealed class NoImages : IBrowserImageCache
    {
        public int Prepare(PixelImage image) => 0;
    }
}
