using ScratchGround.Designer;
using ScratchGround.Designer.Preview;

namespace ScratchGround.Tests;

public sealed class DesignerPanAndResizeTests
{
    private const float Width = 1366;
    private const float Height = 768;
    private double clock = 1;

    private sealed class Measurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape) => Measure(text, style);
    }

    [Theory]
    [InlineData(UiPointerKind.Mouse)]
    [InlineData(UiPointerKind.Touch)]
    public void DraggingThePreviewPansIt(UiPointerKind kind)
    {
        using var scene = new DesignerScene();
        ElementFrame frame = Present(scene);
        ArrangedElement viewport = Element(frame, PreviewComposer.ViewportElementId);
        float x = viewport.Bounds.X + 6;
        float y = viewport.Bounds.Y + 6;

        Pointer(scene, frame, UiInputKind.PointerDown, viewport.Path, x, y, kind);
        Pointer(scene, frame, UiInputKind.PointerMoved, viewport.Path, x + 40, y + 10, kind);
        Assert.True(scene.IsPanningPreview);
        Pointer(scene, frame, UiInputKind.PointerMoved, viewport.Path, x + 100, y + 50, kind);
        Pointer(scene, frame, UiInputKind.PointerUp, viewport.Path, x + 100, y + 50, kind);

        Assert.Equal((100f, 50f), scene.PreviewPan);
        Assert.False(scene.IsPanningPreview);
    }

    [Fact]
    public void ATapOnThePreviewDoesNotPan()
    {
        using var scene = new DesignerScene();
        ElementFrame frame = Present(scene);
        ArrangedElement viewport = Element(frame, PreviewComposer.ViewportElementId);
        float x = viewport.Bounds.X + 6;
        float y = viewport.Bounds.Y + 6;

        Pointer(scene, frame, UiInputKind.PointerDown, viewport.Path, x, y, UiPointerKind.Touch);
        Pointer(scene, frame, UiInputKind.PointerMoved, viewport.Path, x + 3, y + 2, UiPointerKind.Touch);
        Pointer(scene, frame, UiInputKind.PointerUp, viewport.Path, x + 3, y + 2, UiPointerKind.Touch);

        Assert.Equal((0f, 0f), scene.PreviewPan);
    }

    [Fact]
    public void TheMiddleButtonPansStraightAway()
    {
        using var scene = new DesignerScene();
        ElementFrame frame = Present(scene);
        ArrangedElement viewport = Element(frame, PreviewComposer.ViewportElementId);
        float x = viewport.Bounds.X + viewport.Bounds.Width / 2;
        float y = viewport.Bounds.Y + viewport.Bounds.Height / 2;

        Pointer(scene, frame, UiInputKind.PointerDown, viewport.Path, x, y, UiPointerKind.Mouse, UiPointerButton.Middle);
        Pointer(scene, frame, UiInputKind.PointerMoved, viewport.Path, x - 2, y + 3, UiPointerKind.Mouse);
        Pointer(scene, frame, UiInputKind.PointerUp, viewport.Path, x - 2, y + 3, UiPointerKind.Mouse, UiPointerButton.Middle);

        Assert.Equal((-2f, 3f), scene.PreviewPan);
    }

    [Theory]
    [InlineData(UiPointerKind.Mouse)]
    [InlineData(UiPointerKind.Touch)]
    public void DraggingAPanelsEdgeResizesItAndADoublePressResetsIt(UiPointerKind kind)
    {
        using var scene = new DesignerScene();
        ElementFrame frame = Present(scene);
        float before = Element(frame, "left-dock-panel").Bounds.Width;
        float previewBefore = Element(frame, "center-column").Bounds.Width;
        Drag(scene, frame, "dock-resize-Left", 80, kind);

        ElementFrame wider = Present(scene);
        Assert.Equal(before + 80, Element(wider, "left-dock-panel").Bounds.Width, 0.5f);
        Assert.Equal(previewBefore - 80, Element(wider, "center-column").Bounds.Width, 0.5f);

        Drag(scene, wider, "dock-resize-Right", -60, kind);
        Assert.Equal(before + 60, Element(Present(scene), "right-dock-panel").Bounds.Width, 0.5f);

        // Past the limit the panel stops at 40% of the window.
        Drag(scene, Present(scene), "dock-resize-Left", 2000, kind);
        Assert.Equal(Width * 0.4f, scene.DockWidth(DockSide.Left), 0.5f);

        ElementFrame current = Present(scene);
        ArrangedElement handle = Element(current, "dock-resize-Left");
        float hx = handle.Bounds.X + handle.Bounds.Width / 2;
        float hy = handle.Bounds.Y + 100;
        Pointer(scene, current, UiInputKind.PointerDown, handle.Path, hx, hy, kind, timeStep: 0.1);
        Pointer(scene, current, UiInputKind.PointerUp, handle.Path, hx, hy, kind, timeStep: 0.1);
        Pointer(scene, current, UiInputKind.PointerDown, handle.Path, hx, hy, kind, timeStep: 0.1);
        Pointer(scene, current, UiInputKind.PointerUp, handle.Path, hx, hy, kind, timeStep: 0.1);
        Assert.Equal(before, Element(Present(scene), "left-dock-panel").Bounds.Width, 0.5f);
    }

    [Fact]
    public void ACollapsedSideHasNoResizeHandle()
    {
        using var scene = new DesignerScene();
        scene.Activate("dock-collapse:Left");
        ElementFrame frame = Present(scene);
        Assert.DoesNotContain(frame.Elements, e => e.Id == "dock-resize-Left");
        Assert.Contains(frame.Elements, e => e.Id == "dock-resize-Right");
    }

    [Theory]
    [InlineData(1366, 768)]
    [InlineData(1180, 820)]
    [InlineData(1024, 768)]
    public void TheShellStillFitsWithTheHandles(float width, float height)
    {
        using var scene = new DesignerScene();
        var measurer = new Measurer();
        using var layout = new UiLayout(measurer);
        var ui = new UiBuilder { Viewport = new UiViewport(width, height) };
        scene.Describe(ui, true, measurer);
        ElementFrame frame = layout.Arrange(ui.Complete(), width, height);
        ArrangedElement right = Element(frame, "right-dock-panel");
        Assert.True(right.Bounds.Right <= width + 0.5f, $"The right panel ends at {right.Bounds.Right}.");
    }

    [Fact]
    public void APinchOnThePreviewZoomsAboutTheMidpointAndPansWithIt()
    {
        using var scene = new DesignerScene();
        ElementFrame frame = Present(scene);
        ArrangedElement viewport = Element(frame, PreviewComposer.ViewportElementId);
        DrawRect before = scene.PreviewArtboardRect;
        float x = before.X + before.Width * 0.25f;
        float y = before.Y + before.Height * 0.75f;

        Assert.True(Pinch(scene, frame, viewport.Path, x, y, 1f, repeat: false));
        Assert.True(Pinch(scene, frame, viewport.Path, x, y, 1.5f, repeat: true));
        Assert.Equal(1.5f, scene.PreviewZoom, 0.001f);
        DrawRect zoomed = ArtboardAfter(scene);
        Assert.Equal(0.25f, (x - zoomed.X) / zoomed.Width, 0.001f);
        Assert.Equal(0.75f, (y - zoomed.Y) / zoomed.Height, 0.001f);

        // Moving both fingers together pans by as much.
        Assert.True(Pinch(scene, frame, viewport.Path, x + 30, y - 20, 1f, repeat: true));
        DrawRect moved = ArtboardAfter(scene);
        Assert.Equal(zoomed.X + 30, moved.X, 0.01f);
        Assert.Equal(zoomed.Y - 20, moved.Y, 0.01f);
    }

    [Fact]
    public void AFingerSelectsWhenItLiftsAndADragLeavesTheSelectionAlone()
    {
        using var scene = new DesignerScene();
        ElementFrame frame = Present(scene);
        ArrangedElement viewport = Element(frame, PreviewComposer.ViewportElementId);
        DrawRect artboard = scene.PreviewArtboardRect;
        float x = artboard.X + artboard.Width / 2;
        float y = artboard.Y + artboard.Height / 2;
        string? before = scene.SelectedNodePath;

        Pointer(scene, frame, UiInputKind.PointerDown, viewport.Path, x, y, UiPointerKind.Touch);
        Pointer(scene, frame, UiInputKind.PointerMoved, viewport.Path, x + 60, y, UiPointerKind.Touch);
        Pointer(scene, frame, UiInputKind.PointerUp, viewport.Path, x + 60, y, UiPointerKind.Touch);
        Assert.Equal(before, scene.SelectedNodePath);

        frame = Present(scene);
        artboard = scene.PreviewArtboardRect;
        x = artboard.X + artboard.Width / 2;
        y = artboard.Y + artboard.Height / 2;
        Pointer(scene, frame, UiInputKind.PointerDown, viewport.Path, x, y, UiPointerKind.Touch);
        Assert.Equal(before, scene.SelectedNodePath);
        Pointer(scene, frame, UiInputKind.PointerUp, viewport.Path, x, y, UiPointerKind.Touch);
        Assert.NotNull(scene.SelectedNodePath);
        Assert.NotEqual(before, scene.SelectedNodePath);
    }

    [Fact]
    public void APinchOverASidePanelLeavesThePreviewAlone()
    {
        using var scene = new DesignerScene();
        ElementFrame frame = Present(scene);
        ArrangedElement handle = Element(frame, "dock-resize-Left");

        Assert.False(Pinch(scene, frame, handle.Path, handle.Bounds.X, handle.Bounds.Y + 50, 1f, repeat: false));
        Assert.False(Pinch(scene, frame, handle.Path, handle.Bounds.X, handle.Bounds.Y + 50, 2f, repeat: true));
        Assert.Equal(1f, scene.PreviewZoom);
    }

    [Fact]
    public void CtrlWheelZoomsInProportionToTheTurn()
    {
        using var scene = new DesignerScene();
        ElementFrame frame = Present(scene);
        ArrangedElement viewport = Element(frame, PreviewComposer.ViewportElementId);
        clock += 1;
        scene.HandleInput(new UiInputEvent(UiInputKind.PointerWheel, frame, viewport.Path, null,
            viewport.Bounds.X + 50, viewport.Bounds.Y + 50, clock, Control: true, WheelDelta: 60));
        Assert.Equal(MathF.Sqrt(1.12f), scene.PreviewZoom, 0.001f);
    }

    [Theory]
    [InlineData(1366f, 768f, 1f)] // a computer
    [InlineData(1024f, 1366f, 2f)] // an iPad, upright
    [InlineData(390f, 844f, 3f)] // an iPhone
    public void TheStyleGalleryPansAndZoomsByTouchAndItsZoomButtonsWhileTheSceneStaysPut(float width, float height, float scale)
    {
        using var scene = new DesignerScene();
        scene.Activate("style-toggle");
        Assert.True(scene.ShowStyleStudio);
        ElementFrame frame = Present(scene, width, height, scale);
        ArrangedElement viewport = Element(frame, PreviewComposer.ViewportElementId);
        Assert.True(viewport.Bounds.Width > 0 && viewport.Bounds.Height > 0, "the canvas shows with the Style panel");
        DrawRect firstFrame = FirstImage(frame);
        float x = viewport.Bounds.X + viewport.Bounds.Width / 2, y = viewport.Bounds.Y + viewport.Bounds.Height / 2;

        // One finger drags the gallery, and doesn't select anything in the scene hidden under it.
        string? selected = scene.SelectedNodePath;
        Pointer(scene, frame, UiInputKind.PointerDown, viewport.Path, x, y, UiPointerKind.Touch);
        Pointer(scene, frame, UiInputKind.PointerMoved, viewport.Path, x + 20, y + 10, UiPointerKind.Touch);
        Pointer(scene, frame, UiInputKind.PointerMoved, viewport.Path, x + 30, y + 40, UiPointerKind.Touch);
        Pointer(scene, frame, UiInputKind.PointerUp, viewport.Path, x + 30, y + 40, UiPointerKind.Touch);
        Assert.Equal((30f, 40f), (scene.StyleGallery.PanX, scene.StyleGallery.PanY));
        Assert.Equal(selected, scene.SelectedNodePath);
        frame = Present(scene, width, height, scale);
        Assert.Equal(firstFrame.X + 30, FirstImage(frame).X, 0.5f);

        // Two fingers zoom about their midpoint: the point under them stays under them.
        Assert.True(Pinch(scene, frame, viewport.Path, x, y, 1f, repeat: false));
        Assert.True(Pinch(scene, frame, viewport.Path, x, y, 2f, repeat: true));
        Assert.Equal(2f, scene.StyleGallery.Zoom, 0.001f);
        frame = Present(scene, width, height, scale);
        DrawRect zoomed = FirstImage(frame);
        // Within a few units: frames are painted again at the zoomed density, so their edges round a little differently.
        Assert.Equal(firstFrame.Width * 2, zoomed.Width, 4f);
        Assert.Equal(x - (x - (firstFrame.X + 30)) * 2, zoomed.X, 4f);

        // The zoom buttons work on the gallery too, and its 100% button puts it back.
        scene.Activate("zoom-out");
        Assert.Equal(2f / 1.15f, scene.StyleGallery.Zoom, 0.001f);
        scene.Activate("zoom-in");
        Assert.Equal(2f, scene.StyleGallery.Zoom, 0.001f);
        Assert.Contains(frame.Elements, e => e.Id == "zoom-in");
        scene.Activate(width < 600 ? "zoom-fit" : "zoom-reset");
        Assert.Equal((1f, 0f, 0f), (scene.StyleGallery.Zoom, scene.StyleGallery.PanX, scene.StyleGallery.PanY));

        // None of it moved the scene's own canvas.
        Assert.Equal(1f, scene.PreviewZoom);
        Assert.Equal((0f, 0f), scene.PreviewPan);
    }

    [Fact]
    public void TheStyleGalleryZoomsByCtrlWheelAndScrollsByWheel()
    {
        using var scene = new DesignerScene();
        scene.Activate("style-toggle");
        ElementFrame frame = Present(scene);
        ArrangedElement viewport = Element(frame, PreviewComposer.ViewportElementId);
        clock += 1;
        scene.HandleInput(new UiInputEvent(UiInputKind.PointerWheel, frame, viewport.Path, null,
            viewport.Bounds.X + 50, viewport.Bounds.Y + 50, clock, WheelDelta: -120));
        Assert.Equal(-28f, scene.StyleGallery.PanY, 0.01f);
        clock += 1;
        scene.HandleInput(new UiInputEvent(UiInputKind.PointerWheel, frame, viewport.Path, null,
            viewport.Bounds.X + 50, viewport.Bounds.Y + 50, clock, Control: true, WheelDelta: 120));
        Assert.Equal(1.12f, scene.StyleGallery.Zoom, 0.001f);
        Assert.Equal(1f, scene.PreviewZoom);
    }

    [Fact]
    public void TheStyleGalleryRepaintsSharperWhenZoomedIn()
    {
        Assert.Equal(1f, ScratchGround.Designer.Style.StyleStudioGallery.PaintScaleFor(1f, 1f));
        Assert.Equal(2f, ScratchGround.Designer.Style.StyleStudioGallery.PaintScaleFor(1f, 1.9f));
        Assert.Equal(6f, ScratchGround.Designer.Style.StyleStudioGallery.PaintScaleFor(3f, 2f));
        Assert.Equal(6f, ScratchGround.Designer.Style.StyleStudioGallery.PaintScaleFor(3f, 4f));
        Assert.Equal(1f, ScratchGround.Designer.Style.StyleStudioGallery.PaintScaleFor(2f, 0.4f));

        using var scene = new DesignerScene();
        scene.Activate("style-toggle");
        ElementFrame frame = Present(scene, 1024, 1366, 2);
        ImageCommand before = frame.Commands.OfType<ImageCommand>().First();
        scene.Activate("zoom-in");
        scene.Activate("zoom-in");
        scene.Activate("zoom-in");
        frame = Present(scene, 1024, 1366, 2);
        ImageCommand after = frame.Commands.OfType<ImageCommand>().First();
        Assert.True(after.Image.Width > before.Image.Width, "frames are painted again at the zoomed density");
    }

    private static DrawRect FirstImage(ElementFrame frame) => frame.Commands.OfType<ImageCommand>().First().Bounds;

    private ElementFrame Present(DesignerScene scene, float width, float height, float scale)
    {
        var measurer = new Measurer();
        using var layout = new UiLayout(measurer);
        var ui = new UiBuilder { Viewport = new UiViewport(width, height, scale) };
        scene.Describe(ui, true, measurer);
        return scene.PresentFrame(layout.Arrange(ui.Complete(), width, height));
    }

    private DrawRect ArtboardAfter(DesignerScene scene)
    {
        Present(scene);
        return scene.PreviewArtboardRect;
    }

    private bool Pinch(DesignerScene scene, ElementFrame frame, string path, float x, float y, float scale, bool repeat)
    {
        clock += 0.05;
        return scene.HandleInput(new UiInputEvent(UiInputKind.Pinch, frame, path, null, x, y, clock,
            IsRepeat: repeat, PointerKind: UiPointerKind.Touch, Scale: scale));
    }

    private void Drag(DesignerScene scene, ElementFrame frame, string handleId, float dx, UiPointerKind kind)
    {
        ArrangedElement handle = Element(frame, handleId);
        float x = handle.Bounds.X + handle.Bounds.Width / 2;
        float y = handle.Bounds.Y + 100;
        Pointer(scene, frame, UiInputKind.PointerDown, handle.Path, x, y, kind);
        Assert.True(scene.IsResizingDock);
        Pointer(scene, frame, UiInputKind.PointerMoved, handle.Path, x + dx / 2, y + 4, kind);
        Pointer(scene, frame, UiInputKind.PointerMoved, handle.Path, x + dx, y + 8, kind);
        Pointer(scene, frame, UiInputKind.PointerUp, handle.Path, x + dx, y + 8, kind);
        Assert.False(scene.IsResizingDock);
    }

    private ElementFrame Present(DesignerScene scene)
    {
        var measurer = new Measurer();
        using var layout = new UiLayout(measurer);
        var ui = new UiBuilder { Viewport = new UiViewport(Width, Height) };
        scene.Describe(ui, true, measurer);
        return scene.PresentFrame(layout.Arrange(ui.Complete(), Width, Height));
    }

    private static ArrangedElement Element(ElementFrame frame, string id) =>
        Assert.Single(frame.Elements, e => e.Id == id);

    private void Pointer(DesignerScene scene, ElementFrame frame, UiInputKind kind, string path, float x, float y,
        UiPointerKind pointer, UiPointerButton button = UiPointerButton.Primary, double timeStep = 1)
    {
        clock += timeStep;
        scene.HandleInput(new UiInputEvent(kind, frame, path, null, x, y, clock, Button: button, PointerKind: pointer));
    }
}
