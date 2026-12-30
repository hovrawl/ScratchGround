using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.Preview;
using ScratchGround.Designer.Style;
using ScratchGround.Style;

namespace ScratchGround.Tests;

/// <summary>Painted UI of your own, edited in the Designer's Style tab.</summary>
public class DesignerPieceEditorTests
{
    private const float Width = 1440, Height = 900;
    private double clock;

    [Fact]
    public void ATemplateIsCopiedAndEditedOnItsOwn()
    {
        var studio = new StyleStudio();
        StylePiece slanted = PieceTemplates.All.First(p => p.Name == "Slanted");
        studio.AddPiece(slanted);
        studio.AddPiece(slanted);
        Assert.Equal(["Slanted", "Slanted 2"], studio.Pieces.Select(p => p.Name));

        // Tying a point elsewhere doesn't move it.
        studio.PointIndex = 0;
        DrawPoint before = studio.Point!.At(200, 130);
        studio.TiePoint(1, 0.5f);
        Assert.Equal(before, studio.Point!.At(200, 130));
        Assert.Equal((1f, 0.5f, -172f, -65f), (studio.Point.AnchorX, studio.Point.AnchorY, studio.Point.X, studio.Point.Y));

        // The first copy and the template are as they were, and undo goes back a step at a time.
        Assert.Equal(slanted.Points, studio.Pieces[0].Points);
        Assert.True(studio.Undo());
        Assert.Equal(slanted.Points, studio.Pieces[1].Points);
        Assert.True(studio.Undo());
        Assert.Single(studio.Pieces);
        Assert.True(studio.Redo());
        Assert.Equal(2, studio.Pieces.Count);
    }

    [Fact]
    public void ALayerFollowsTheSharedStyleUntilItIsGivenItsOwnNumber()
    {
        var studio = new StyleStudio();
        studio.AddPiece(PieceTemplates.All[0]);
        studio.AddLayer(PieceLayerKind.Outline);
        Assert.Equal("outline", studio.LinkOf("layer:width"));
        Assert.True(studio.TrySetField("outlineWidth", "4"));
        Assert.Equal("4", studio.FieldText("layer:width"));

        studio.ToggleLink("layer:width");
        Assert.True(studio.TrySetField("outlineWidth", "2"));
        Assert.Equal("4", studio.FieldText("layer:width")); // kept its own

        Assert.True(studio.TrySetField("layer:color", "fire base"));
        Assert.Equal("fire.base", studio.ColorOf("color")!.Value.Link);
        Assert.True(studio.TrySetField("layer:color", "#102030"));
        Assert.Null(studio.ColorOf("color")!.Value.Link);
        Assert.False(studio.TrySetField("layer:color", "nice"));

        // A shadow goes under what's there; a layer moves, hides and goes.
        studio.AddLayer(PieceLayerKind.Shadow);
        Assert.Equal(PieceLayerKind.Shadow, studio.Piece!.Layers[0].Kind);
        studio.ChangeLayer("up");
        Assert.Equal(1, studio.LayerIndex);
        studio.ChangeLayer("hide");
        Assert.True(studio.Layer!.Hidden);
        studio.ChangeLayer("remove");
        Assert.DoesNotContain(studio.Piece!.Layers, l => l.Kind == PieceLayerKind.Shadow);
        Assert.Equal(studio.Pieces.Count, StyleJson.Read(StyleJson.Write(studio.Document)).Pieces!.Count);
    }

    [Theory]
    [InlineData(UiPointerKind.Mouse)]
    [InlineData(UiPointerKind.Touch)]
    public void PointsAreDraggedOnTheCanvasAndADragIsOneUndo(UiPointerKind kind)
    {
        using var scene = new DesignerScene();
        scene.Activate("style-toggle");
        scene.Activate("piece-start:0");
        ElementFrame frame = Present(scene);
        Assert.Contains(frame.Commands, c => c is ImageCommand);
        string canvas = frame.Elements.First(e => e.Id == PreviewComposer.ViewportElementId).Path;
        StyleStudio studio = scene.StyleStudio;
        StylePiece start = studio.Piece!;
        float scale = scene.PieceCanvas.Scale;

        // A press near the first corner picks it; the drag moves it by whole units.
        DrawPoint corner = scene.PieceCanvas.OnScreen(new DrawPoint(0, 0));
        Pointer(scene, frame, UiInputKind.PointerDown, canvas, corner.X + 4, corner.Y + 4, kind);
        Assert.Equal(0, studio.PointIndex);
        Assert.Same(start, studio.Piece);
        Pointer(scene, frame, UiInputKind.PointerMoved, canvas, corner.X + 4 + 10 * scale, corner.Y + 4, kind);
        Pointer(scene, frame, UiInputKind.PointerMoved, canvas, corner.X + 4 + 20.2f * scale, corner.Y + 4 + 12 * scale, kind);
        Pointer(scene, frame, UiInputKind.PointerUp, canvas, corner.X + 4 + 20.2f * scale, corner.Y + 4 + 12 * scale, kind);
        Assert.Equal((20f, 12f), (studio.Point!.X, studio.Point.Y));
        Present(scene);
        scene.Activate("edit-undo");
        Assert.Equal(start.Points, studio.Piece!.Points);

        // The middle of a side becomes a point, tied to the middle.
        frame = Present(scene);
        DrawPoint top = scene.PieceCanvas.OnScreen(new DrawPoint(start.Width / 2, 0));
        Pointer(scene, frame, UiInputKind.PointerDown, canvas, top.X, top.Y, kind);
        Pointer(scene, frame, UiInputKind.PointerMoved, canvas, top.X, top.Y - 15 * scale, kind);
        Pointer(scene, frame, UiInputKind.PointerUp, canvas, top.X, top.Y - 15 * scale, kind);
        Assert.Equal(5, studio.Piece!.Points.Count);
        Assert.Equal((0.5f, 0f, 0f, -15f), (studio.Point!.AnchorX, studio.Point.AnchorY, studio.Point.X, studio.Point.Y));

        // The box's corner tries another size, and its points keep to their sides.
        frame = Present(scene);
        DrawPoint size = scene.PieceCanvas.OnScreen(new DrawPoint(start.Width, start.Height));
        Pointer(scene, frame, UiInputKind.PointerDown, canvas, size.X + 20, size.Y + 20, kind);
        Pointer(scene, frame, UiInputKind.PointerMoved, canvas, size.X + 20 + 40 * scene.PieceCanvas.Scale, size.Y + 20, kind);
        Pointer(scene, frame, UiInputKind.PointerUp, canvas, size.X + 20 + 40 * scene.PieceCanvas.Scale, size.Y + 20, kind);
        Assert.Equal((start.Width + 40, start.Height), (studio.Piece!.Width, studio.Piece.Height));
        Assert.Equal(start.Width + 40, studio.Piece.Points[2].At(studio.Piece.Width, studio.Piece.Height).X);
    }

    [Fact]
    public void ThePanelListsPiecesAndATapOnTheCanvasOpensOne()
    {
        using var scene = new DesignerScene();
        scene.Activate("style-toggle");
        for (int i = 0; i < PieceTemplates.All.Count; i++)
        {
            scene.Activate("piece-close");
            scene.Activate($"piece-start:{i}");
            // Every template shows its points and every one of its layers' settings.
            for (int layer = 0; layer < scene.StyleStudio.Piece!.Layers.Count; layer++)
            {
                scene.StyleStudio.PointIndex = 0;
                scene.Activate($"piece-layer:{layer}");
                scene.Activate("piece-palette:color");
                Assert.Contains(Present(scene).Elements, e => e.Id == "piece-layer-do");
            }
        }

        scene.Activate("piece-close");
        ElementFrame frame = Present(scene);
        Assert.Contains(frame.Elements, e => e.Id == "piece-3");
        Assert.True(frame.Commands.Count(c => c is ImageCommand) >= PieceTemplates.All.Count);
        string canvas = frame.Elements.First(e => e.Id == PreviewComposer.ViewportElementId).Path;
        TextBoxCommand caption = frame.Commands.OfType<TextBoxCommand>().First(c => c.Text == "Notched" && c.Bounds.X < Width / 2);
        Pointer(scene, frame, UiInputKind.PointerDown, canvas, caption.Bounds.X + 10, caption.Bounds.Y + 40, UiPointerKind.Touch);
        Pointer(scene, frame, UiInputKind.PointerUp, canvas, caption.Bounds.X + 10, caption.Bounds.Y + 40, UiPointerKind.Touch);
        Assert.Equal("Notched", scene.StyleStudio.Piece?.Name);
    }

    private ElementFrame Present(DesignerScene scene)
    {
        var measurer = new Measurer();
        using var layout = new UiLayout(measurer);
        var ui = new UiBuilder { Viewport = new UiViewport(Width, Height) };
        scene.Describe(ui, true, measurer);
        return scene.PresentFrame(layout.Arrange(ui.Complete(), Width, Height));
    }

    private void Pointer(DesignerScene scene, ElementFrame frame, UiInputKind kind, string path, float x, float y, UiPointerKind pointer) =>
        scene.HandleInput(new UiInputEvent(kind, frame, path, null, x, y, clock += 1, PointerKind: pointer));

    private sealed class Measurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new((text?.Length ?? 0) * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape) => Measure(text, style);
    }
}
