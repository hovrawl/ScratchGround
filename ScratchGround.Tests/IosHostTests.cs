using System.Numerics;

namespace ScratchGround.Tests;

/// <summary>The iOS host's parts without UIKit: turning commands into quads, sharing textures, and touches. Drawing on
/// a device is checked by the pictures from .github/workflows/ios.yml.</summary>
public sealed class IosHostTests
{
    private static readonly DrawColor Red = new(1, 0, 0);

    [Fact]
    public void ShapesShareOneDrawCallAndPicturesOnOnePageJoinIt()
    {
        var textures = new FakeTextures();
        var images = new MetalImages(textures);
        var quads = new MetalQuadBuilder(images);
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
        var quads = new MetalQuadBuilder(images);
        PixelImage small = Picture(8, 8), large = Picture(700, 8);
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
        var quads = new MetalQuadBuilder(new MetalImages(new FakeTextures()));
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
    public void ColoursArePremultipliedAndInvisibleOnesDropped()
    {
        var quads = new MetalQuadBuilder(new MetalImages(new FakeTextures()));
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
