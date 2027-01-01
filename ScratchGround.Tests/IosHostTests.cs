using System.Numerics;

namespace ScratchGround.Tests;

/// <summary>The iOS host's parts without UIKit: turning commands into quads, sharing textures, and touches. Drawing on
/// a device is checked by the pictures from .github/workflows/ios.yml.</summary>
public sealed class IosHostTests
{
    private static readonly DrawColor Red = new(1, 0, 0);

    [Theory]
    [InlineData("Play", "Play")]
    [InlineData("\u25B6 Play \u2620", "\u25B6\uFE0E Play \u2620\uFE0E")]
    [InlineData("\u2694\uFE0F \u25B6\uFE0E \u2605", "\u2694\uFE0F \u25B6\uFE0E \u2605")]
    // A red heart on fire, joined from two; a hand in one skin colour.
    [InlineData("\u2764\u200D\U0001F525 \u270C\U0001F3FD", "\u2764\u200D\U0001F525 \u270C\U0001F3FD")]
    public void SymbolsStayTextUnlessTheyAskToBeEmoji(string text, string drawn) => Assert.Equal(drawn, TextPresentation.Apply(text));

    [Fact]
    public void ShapesShareOneDrawCallAndPicturesOnOnePageJoinIt()
    {
        var textures = new FakeTextures();
        var images = new MetalImages(textures);
        var quads = Builder(images);
        images.BeginFrame();
        quads.Build(
        [
            new RoundedRectangleCommand(new DrawRect(0, 0, 10, 10), 2, Red),
            new ImageCommand(new DrawRect(0, 0, 10, 10), Picture(8, 8)),
            new EllipseCommand(new DrawRect(5, 5, 10, 10), Fill: Red, Stroke: Red, StrokeWidth: 2),
            new ImageCommand(new DrawRect(20, 0, 10, 10), Picture(30, 8)),
            new LineSegmentCommand(0, 0, 20, 20, 1, Red),
        ], 300, 300, 3);

        MetalBatch batch = Assert.Single(quads.Batches);
        Assert.Equal(6, batch.Count);
        Assert.Equal(1, images.Pages);
        Assert.Equal(new Vector4(0, 0, 30, 30), quads.Quads[0].Bounds);
        Assert.Equal(6, quads.Quads[0].Shape.Y);
    }

    [Fact]
    public void ALargePictureBreaksTheBatchAndKeepsTheOrder()
    {
        var images = new MetalImages(new FakeTextures());
        var quads = Builder(images);
        PixelImage small = Picture(8, 8), large = Picture(1100, 8);
        images.BeginFrame();
        quads.Build(
        [
            new ImageCommand(new DrawRect(0, 0, 10, 10), small),
            new ImageCommand(new DrawRect(0, 0, 10, 10), large),
            new RoundedRectangleCommand(new DrawRect(0, 0, 10, 10), 0, Red),
            new ImageCommand(new DrawRect(0, 0, 10, 10), small),
        ], 100, 100, 1);

        Assert.Equal([1, 2, 1], quads.Batches.Select(batch => batch.Count));
        Assert.Equal([0, 1, 3], quads.Batches.Select(batch => batch.First));
        Assert.Equal(quads.Batches[0].Texture, quads.Batches[2].Texture);
    }

    [Fact]
    public void ClipsNestTravelWithTheirQuadsAndDropWhatIsOutside()
    {
        var quads = Builder(new MetalImages(new FakeTextures()));
        var whole = new RoundedRectangleCommand(new DrawRect(0, 0, 100, 100), 0, Red);
        quads.Build(
        [
            new PushClipCommand(new DrawRect(10, 10, 50, 50)),
            new PushClipCommand(new DrawRect(40, 0, 100, 30)),
            whole,
            new RoundedRectangleCommand(new DrawRect(0, 0, 30, 30), 0, Red),
            new PopClipCommand(),
            whole,
            new PopClipCommand(),
            whole,
        ], 200, 200, 2);

        Assert.Equal([new Vector4(80, 20, 120, 60), new Vector4(20, 20, 120, 120), new Vector4(0, 0, 200, 200)],
            quads.Quads.ToArray().Select(quad => quad.Clip));
        Assert.Single(quads.Batches);
    }

    [Fact]
    public void PushTransformTranslatesQuadsAndPopsCleanly()
    {
        var quads = Builder(new MetalImages(new FakeTextures()));
        var rect = new RoundedRectangleCommand(new DrawRect(10, 20, 30, 40), 0, Red);
        ElementTransform translate = ElementTransform.Translate(5, 25);
        quads.Build(
        [
            new PushTransformCommand(translate.Matrix, default),
            rect,
            new PopTransformCommand(),
            rect,
        ], 300, 300, 2);

        MetalQuad[] drawn = quads.Quads.ToArray();
        Assert.Equal(2, drawn.Length);
        Assert.Equal(new Vector4(30, 90, 90, 170), drawn[0].Bounds);
        Assert.Equal(new Vector4(20, 40, 80, 120), drawn[1].Bounds);
    }

    [Fact]
    public void ColoursArePremultipliedAndInvisibleOnesDropped()
    {
        var quads = Builder(new MetalImages(new FakeTextures()));
        quads.Build(
        [
            new RoundedRectangleCommand(new DrawRect(0, 0, 10, 10), 0, new DrawColor(1, 0.5f, 0, 0.5f)),
            new RoundedRectangleCommand(new DrawRect(0, 0, 10, 10), 0, Red with { A = 0 }),
        ], 100, 100, 1);

        Assert.Equal(new Vector4(0.5f, 0.25f, 0, 0.5f), Assert.Single(quads.Quads.ToArray()).Color);
    }

    [Fact]
    public void AnUploadHappensOncePerPictureAndAgainForNewPixels()
    {
        var textures = new FakeTextures();
        var images = new MetalImages(textures);
        PixelImage still = Picture(8, 8);
        var surface = new PixelSurface();
        surface.BeginWrite(8, 8).Clear();
        PixelImage moving = surface.Commit();
        images.BeginFrame();
        Assert.Equal(images.Prepare(still), images.Prepare(still));
        MetalImageSlot first = images.Prepare(moving);
        Assert.Equal(2, textures.Writes);

        images.BeginFrame();
        images.Prepare(still);
        surface.BeginWrite(8, 8).Clear();
        MetalImageSlot second = images.Prepare(surface.Commit());
        Assert.Equal(3, textures.Writes);
        // The frame before may still be reading the old pixels.
        Assert.NotEqual(first.Texture, second.Texture);
        Assert.DoesNotContain(first.Texture, textures.Held);
    }

    [Fact]
    public void FullPagesAreReplacedWithoutTouchingTheFrameThatFilledThem()
    {
        var textures = new FakeTextures();
        var images = new MetalImages(textures, pageSize: 64, maxPages: 1);
        PixelImage[] pictures = [.. Enumerable.Range(0, 6).Select(_ => Picture(30, 30))];
        images.BeginFrame();
        MetalImageSlot[] slots = [.. pictures.Select(images.Prepare)];
        // Four fit on the page; the others got textures of their own, and nothing drawn already moved.
        Assert.Equal(3, textures.Held.Count);
        Assert.Equal(6, slots.Distinct().Count());

        images.BeginFrame();
        MetalImageSlot again = images.Prepare(pictures[0]);
        Assert.NotEqual(slots[0].Texture, again.Texture);
        Assert.DoesNotContain(slots[0].Texture, textures.Held);
    }

    [Fact]
    public void EachRowOfTextIsAPictureOnItsBaselineInTheTextsColour()
    {
        var ink = new FakeInk();
        var quads = Builder(new MetalImages(new FakeTextures()), ink);
        var style = new TextStyle("Any", 10);
        quads.Build([new TextBoxCommand("one two\nthree", style, new DrawRect(10.1f, 20, 200, 60), true, Red with { A = 0.5f })], 900, 900, 3);

        Assert.Equal(["one two", "three"], ink.Texts);
        MetalQuad first = quads.Quads[0], second = quads.Quads[1];
        Assert.Equal(new Vector4(0.5f, 0, 0, 0.5f), first.Color);
        // Whole pixels, so letters stay sharp: 10.1 DIPs is 30.3 pixels.
        Assert.Equal(30 - 2, first.Bounds.X);
        Assert.Equal(MathF.Round(second.Bounds.Y), second.Bounds.Y);
        Assert.True(second.Bounds.Y > first.Bounds.Y);
        Assert.Single(quads.Batches);
    }

    [Fact]
    public void TextThatDoesNotFitIsCutToItsBoxAndEndsInAnEllipsis()
    {
        var ink = new FakeInk();
        var quads = Builder(new MetalImages(new FakeTextures()), ink);
        quads.Build(
        [
            new TextBoxCommand("a very long label", new TextStyle("Any", 10), new DrawRect(0, 0, 40, 20), false, Red),
            new RoundedRectangleCommand(new DrawRect(0, 0, 100, 100), 0, Red),
        ], 100, 100, 1);

        Assert.EndsWith("…", Assert.Single(ink.Texts));
        Assert.Equal(40, quads.Quads[0].Clip.Z);
        Assert.Equal(100, quads.Quads[1].Clip.Z);
    }

    [Fact]
    public void AStretchOfACircleIsDrawnWithoutAPicture()
    {
        var ink = new FakeInk();
        var quads = Builder(new MetalImages(new FakeTextures()), ink);
        // From the top a quarter of the way round, clockwise.
        quads.Build([new PathCommand([new PathFigure(new DrawPoint(50, 30), [new ArcToSegment(70, 50, 20, 20)], IsClosed: false)], Stroke: Red, StrokeWidth: 4)], 100, 100, 1);

        MetalQuad arc = Assert.Single(quads.Quads.ToArray());
        Assert.Equal(MetalQuadKind.Arc, arc.Kind);
        Assert.Equal(new Vector4(30, 30, 70, 70), Rounded(arc.Bounds));
        Assert.Equal(-MathF.PI / 2, arc.Source.X, 3);
        Assert.Equal(MathF.PI / 2, arc.Source.Y, 3);
        Assert.Empty(ink.Outlines);
    }

    [Theory]
    [InlineData(false, true, 90)]
    [InlineData(true, true, 270)]
    [InlineData(false, false, -90)]
    [InlineData(true, false, -270)]
    public void ArcsTurnTheWayTheySay(bool large, bool clockwise, float degrees)
    {
        ArcTurn? turn = ArcTurn.From(50, 30, new ArcToSegment(70, 50, 20, 20, 0, large, clockwise), 1);
        Assert.Equal(degrees, turn!.Value.Sweep * 180 / MathF.PI, 1);
    }

    [Fact]
    public void OnePictureServesAShapeWhereverItIs()
    {
        PathFigure Shape(float x, float y) => new(new DrawPoint(x, y),
            [new LineToSegment(x + 10, y), new ArcToSegment(x + 10, y + 8, 4, 4), new QuadraticBezierToSegment(x + 5, y + 12, x, y + 8)]);
        var here = new PathOutline([Shape(0, 0)], 2);
        var there = new PathOutline([Shape(30, 70)], 2);
        Assert.Equal(here, there);
        Assert.Equal(here.GetHashCode(), there.GetHashCode());
        Assert.Equal((60, 140), (there.OriginX, there.OriginY));
        // The arc bulges 4 DIPs past the line's end.
        Assert.Equal(28, here.Width, 1);
        Assert.NotEqual(here, new PathOutline([Shape(0, 0)], 3));
    }

    [Fact]
    public void AnEditorDrawsItsSelectionTextAndCaretInsideItsBorder()
    {
        var ink = new FakeInk();
        var quads = Builder(new MetalImages(new FakeTextures()), ink);
        var editor = new TextEditor("hello", new TextStyle("Any", 12));
        quads.Build([new TextEditorCommand(new DrawRect(0, 0, 100, 30), editor.Snapshot(true))], 100, 100, 1);
        Assert.Equal(["hello"], ink.Texts);
        Assert.Equal(MetalQuadKind.Fill, quads.Quads[0].Kind);
        Assert.All(quads.Quads[2..].ToArray(), quad => Assert.True(quad.Clip.Z < 100));
    }

    [Fact]
    public void DepthPrimitivesEmitShadowAndGradientQuads()
    {
        var quads = Builder(new MetalImages(new FakeTextures()));
        quads.Build(
            [
                new BoxShadowCommand(new DrawRect(10, 20, 100, 60), CornerRadii.All(10), 0, 6, 12, 0, new DrawColor(0, 0, 0, 0.4f)),
                new LinearGradientRectCommand(new DrawRect(10, 20, 100, 60), CornerRadii.All(10), DrawBrush.Vertical(new DrawColor(1, 0, 0), new DrawColor(0, 0, 1))),
                new GradientBorderCommand(new DrawRect(10, 20, 100, 60), CornerRadii.All(10), 1, DrawBrush.Vertical(new DrawColor(1, 1, 1, 0.2f), new DrawColor(1, 1, 1, 0.05f))),
            ],
            200,
            200,
            2);
        Assert.Equal(3, quads.Quads.Length);
        Assert.Equal(MetalQuadKind.Shadow, quads.Quads[0].Kind);
        Assert.Equal(MetalQuadKind.Fill, quads.Quads[1].Kind);
        Assert.Equal(1f, quads.Quads[1].Shape.W);
        Assert.Equal(MetalQuadKind.Ring, quads.Quads[2].Kind);
        Assert.Equal(1f, quads.Quads[2].Shape.W);
    }

    [Fact]
    public void ATapActivatesAndADragDoesNot()
    {
        var touch = new Touches(multiTouch: false);
        touch.Router.Down(1, 10, 10, UiPointerKind.Touch);
        touch.Router.Up(1, 12, 10, UiPointerKind.Touch);
        Assert.Equal(["button"], touch.Activated);
        Assert.Equal([UiInputKind.PointerDown, UiInputKind.PointerUp, UiInputKind.PointerLeft], touch.Kinds);

        touch.Router.Down(2, 10, 10, UiPointerKind.Touch);
        touch.Router.Moved(2, 60, 10, UiPointerKind.Touch);
        touch.Router.Up(2, 12, 10, UiPointerKind.Touch);
        Assert.Single(touch.Activated);
    }

    [Fact]
    public void ASecondFingerTapsWhileTheFirstDrags()
    {
        var touch = new Touches(multiTouch: true);
        touch.Router.Down(1, 200, 200, UiPointerKind.Touch);
        touch.Router.Down(2, 10, 10, UiPointerKind.Touch);
        // The walking finger moves far, which must not count against the other one's tap.
        touch.Router.Moved(1, 300, 200, UiPointerKind.Touch);
        touch.Router.Up(2, 10, 10, UiPointerKind.Touch);
        Assert.Equal(["button"], touch.Activated);
        Assert.Equal([1, 2, 1, 2], touch.Inputs.Select(input => input.PointerId));
        touch.Router.Up(1, 300, 200, UiPointerKind.Touch);
        Assert.DoesNotContain(UiInputKind.PointerLeft, touch.Kinds);
    }

    [Fact]
    public void ACancelledFingerSaysSoAndActivatesNothing()
    {
        var touch = new Touches(multiTouch: true);
        touch.Router.Down(1, 10, 10, UiPointerKind.Touch);
        touch.Router.Cancelled(1, UiPointerKind.Touch);
        Assert.Empty(touch.Activated);
        Assert.Equal(UiInputKind.PointerCaptureLost, touch.Inputs[^1].Kind);
        Assert.Equal(1, touch.Inputs[^1].PointerId);
        Assert.False(touch.Core.HasPress);
    }

    private static MetalQuadBuilder Builder(MetalImages images, IMetalInk? ink = null) =>
        new(images, new TextLineService(new HalfWidths()), ink ?? new FakeInk());

    private static Vector4 Rounded(Vector4 v) => new(MathF.Round(v.X, 2), MathF.Round(v.Y, 2), MathF.Round(v.Z, 2), MathF.Round(v.W, 2));

    private sealed class HalfWidths : ITextRunMeasure
    {
        public float Width(TextStyle style, string text) => text.Length * style.Size / 2;
        public (float Ascent, float Descent) Metrics(TextStyle style) => (style.Size, style.Size / 4);
    }

    private sealed class FakeInk : IMetalInk
    {
        public List<string> Texts { get; } = [];
        public List<PathOutline> Outlines { get; } = [];

        public InkPicture Text(TextStyle style, string text, float scale, DrawColor color)
        {
            Texts.Add(text);
            return new InkPicture(Picture(20, 12), -2, -10, false);
        }

        public InkPicture Path(PathOutline outline, float strokeWidth, PathFillRule rule)
        {
            Outlines.Add(outline);
            return new InkPicture(Picture(20, 12), -1, -1, false);
        }
    }

    private static PixelImage Picture(int width, int height) => new(width, height, new byte[width * height * 4]);

    private sealed class FakeTextures : IMetalTextures
    {
        private int next;

        public HashSet<int> Held { get; } = [];
        public int Writes { get; private set; }

        public int Create(int width, int height)
        {
            Held.Add(++next);
            return next;
        }

        public void Write(int texture, int x, int y, PixelImage image)
        {
            Assert.Contains(texture, Held);
            Writes++;
        }

        public void Release(int texture) => Assert.True(Held.Remove(texture));
    }

    /// <summary>A 400 by 400 surface with a 100 by 40 button in its corner.</summary>
    private sealed class Touches
    {
        public Touches(bool multiTouch)
        {
            Core = new FrameCore(new ApproximateTextMeasurer());
            var ui = new UiBuilder();
            using (ui.OpenElement("root", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Column, Padding: 0, Gap: 0) { Width = ElementSize.Grow, Height = ElementSize.Grow },
                   }))
            {
                using (ui.OpenElement("button", new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Column, Padding: 0, Gap: 0) { Width = ElementSize.Fixed(100), Height = ElementSize.Fixed(40) },
                           Interaction = new ElementInteraction("press"),
                       }))
                {
                }
            }

            Core.Arrange(ui, 400, 400, 96, null);
            Router = new TouchRouter(Core, multiTouch, input =>
            {
                Inputs.Add(input);
                return false;
            }, element => Activated.Add(element.Id!), () => 0);
        }

        public FrameCore Core { get; }
        public TouchRouter Router { get; }
        public List<UiInputEvent> Inputs { get; } = [];
        public IEnumerable<UiInputKind> Kinds => Inputs.Select(input => input.Kind);
        public List<string> Activated { get; } = [];
    }
}
