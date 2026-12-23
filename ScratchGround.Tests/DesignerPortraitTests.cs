using ScratchGround.Designer;
using ScratchGround.Designer.Preview;

namespace ScratchGround.Tests;

// The Designer's portrait shell: the preview on top and the side panels in one sheet of tabs below it.
public sealed class DesignerPortraitTests
{
    private double clock = 1;

    private sealed class Measurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape) => Measure(text, style);
    }

    [Fact]
    public void AnUprightPageGetsTheSheetAndAWidePageKeepsTheSidePanels()
    {
        using var scene = new DesignerScene();
        ElementFrame portrait = Present(scene, 820, 1180);

        Assert.True(scene.IsPortraitShell);
        Assert.False(scene.IsNarrowShell);
        Assert.Contains(portrait.Elements, e => e.Id == "bottom-sheet");
        Assert.DoesNotContain(portrait.Elements, e => e.Id is "left-dock-panel" or "right-dock-panel");
        // Every panel from both sides has a tab in the sheet.
        Assert.Contains(portrait.Elements, e => e.Id == "dock-tab-btn-Hierarchy");
        Assert.Contains(portrait.Elements, e => e.Id == "dock-tab-btn-Inspector");
        Assert.DoesNotContain(portrait.Elements, e => e.Id == "app-name");

        ElementFrame landscape = Present(scene, 1366, 768);
        Assert.False(scene.IsPortraitShell);
        Assert.DoesNotContain(landscape.Elements, e => e.Id == "bottom-sheet");
        Assert.Contains(landscape.Elements, e => e.Id == "left-dock-panel");
        Assert.Contains(landscape.Elements, e => e.Id == "right-dock-panel");
    }

    [Fact]
    public void OnlyThePanelInTheSheetIsOpen()
    {
        using var scene = new DesignerScene();
        Present(scene, 820, 1180);
        Assert.Equal(DockPanelId.Hierarchy, scene.SheetPanel);

        scene.Activate("dock-tab:Inspector");
        Present(scene, 820, 1180);

        Assert.Equal(DockPanelId.Inspector, scene.SheetPanel);
        Assert.True(scene.IsDockPanelActive(DockPanelId.Inspector));
        Assert.False(scene.IsDockPanelActive(DockPanelId.Hierarchy));

        // Turned sideways, both sides' panels are open again.
        Present(scene, 1366, 768);
        Assert.True(scene.IsDockPanelActive(DockPanelId.Hierarchy));
        Assert.True(scene.IsDockPanelActive(DockPanelId.Inspector));
    }

    [Theory]
    [InlineData(UiPointerKind.Mouse)]
    [InlineData(UiPointerKind.Touch)]
    public void DraggingTheGripResizesTheSheetAndATapHidesIt(UiPointerKind kind)
    {
        using var scene = new DesignerScene();
        ElementFrame frame = Present(scene, 820, 1180);
        float before = Element(frame, "bottom-sheet").Bounds.Height;
        ArrangedElement grip = Element(frame, "sheet-grip");
        float x = grip.Bounds.X + grip.Bounds.Width / 2;
        float y = grip.Bounds.Y + grip.Bounds.Height / 2;

        Pointer(scene, frame, UiInputKind.PointerDown, grip.Path, x, y, kind);
        Pointer(scene, frame, UiInputKind.PointerMoved, grip.Path, x, y - 60, kind);
        Assert.True(scene.IsResizingSheet);
        Pointer(scene, frame, UiInputKind.PointerMoved, grip.Path, x, y - 100, kind);
        Pointer(scene, frame, UiInputKind.PointerUp, grip.Path, x, y - 100, kind);

        frame = Present(scene, 820, 1180);
        Assert.Equal(before + 100, Element(frame, "bottom-sheet").Bounds.Height, 1);

        // A tap on the grip hides the panels and leaves the tabs; a tap on a tab shows them again.
        grip = Element(frame, "sheet-grip");
        Pointer(scene, frame, UiInputKind.PointerDown, grip.Path, grip.Bounds.X + 4, grip.Bounds.Y + 4, kind);
        Pointer(scene, frame, UiInputKind.PointerUp, grip.Path, grip.Bounds.X + 4, grip.Bounds.Y + 4, kind);
        frame = Present(scene, 820, 1180);
        Assert.True(scene.IsSheetCollapsed);
        Assert.DoesNotContain(frame.Elements, e => e.Id == "bottom-sheet-body");
        Assert.Contains(frame.Elements, e => e.Id == "dock-tab-btn-Inspector");

        scene.Activate("dock-tab:Inspector");
        Assert.False(scene.IsSheetCollapsed);
    }

    [Fact]
    public void TheSheetKeepsThePreviewInView()
    {
        using var scene = new DesignerScene();
        scene.SetSheetHeight(5000);
        ElementFrame frame = Present(scene, 820, 1180);

        Assert.True(Element(frame, PreviewComposer.ViewportElementId).Bounds.Height >= 120);
    }

    [Fact]
    public void APhoneGetsATwoRowTopBarAndAFittedPreview()
    {
        using var scene = new DesignerScene();
        Present(scene, 390, 844);
        ElementFrame frame = Present(scene, 390, 844);

        Assert.True(scene.IsNarrowShell);
        Assert.Contains(frame.Elements, e => e.Id == "top-bar-row-scene");
        Assert.Contains(frame.Elements, e => e.Id == "top-bar-row-actions");
        // The 640 wide starter artboard is zoomed out to fit the preview.
        Assert.True(scene.PreviewZoom < 1f);
        ArrangedElement viewport = Element(frame, PreviewComposer.ViewportElementId);
        Assert.True(scene.PreviewArtboardRect.Width <= viewport.Bounds.Width);
    }

    [Fact]
    public void AFingerScrollsTheSheetWithoutDraggingARow()
    {
        using var scene = new DesignerScene();
        Present(scene, 390, 844);
        ElementFrame frame = Present(scene, 390, 844);
        Assert.True(scene.CanScrollSheet);

        ArrangedElement row = Assert.Single(frame.Elements, e =>
            e.Options.Interaction?.Action?.StartsWith("select-node:", StringComparison.Ordinal) == true &&
            e.Options.Text?.Content.Trim() == "content-row");
        float x = row.Bounds.X + 20;
        float y = row.Bounds.Y + row.Bounds.Height / 2;

        Pointer(scene, frame, UiInputKind.PointerDown, row.Path, x, y, UiPointerKind.Touch);
        Pointer(scene, frame, UiInputKind.PointerMoved, row.Path, x, y - 30, UiPointerKind.Touch);
        Pointer(scene, frame, UiInputKind.PointerMoved, row.Path, x, y - 90, UiPointerKind.Touch);
        Assert.False(scene.IsDraggingHierarchyNode);
        Pointer(scene, frame, UiInputKind.PointerUp, row.Path, x, y - 90, UiPointerKind.Touch);

        Assert.True(scene.SheetScrollOffset > 0);
        Assert.False(scene.IsDraggingHierarchyNode);
    }

    private ElementFrame Present(DesignerScene scene, float width, float height)
    {
        var measurer = new Measurer();
        using var layout = new UiLayout(measurer);
        var ui = new UiBuilder { Viewport = new UiViewport(width, height) };
        scene.Describe(ui, true, measurer);
        return scene.PresentFrame(layout.Arrange(ui.Complete(), width, height));
    }

    private static ArrangedElement Element(ElementFrame frame, string id) =>
        Assert.Single(frame.Elements, e => e.Id == id);

    private void Pointer(DesignerScene scene, ElementFrame frame, UiInputKind kind, string path, float x, float y,
        UiPointerKind pointer)
    {
        clock += 0.05;
        scene.HandleInput(new UiInputEvent(kind, frame, path, null, x, y, clock, Button: UiPointerButton.Primary, PointerKind: pointer));
    }
}
