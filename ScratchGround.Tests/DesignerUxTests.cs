using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Preview;

namespace ScratchGround.Tests;

public sealed class DesignerUxTests
{
    [Fact]
    public void DocumentHistorySupportsUndoRedoBranchClearAndMaxDepth()
    {
        SceneDocument v0 = new() { Name = "v0" };
        SceneDocument v1 = v0 with { Name = "v1" };
        SceneDocument v2 = v0 with { Name = "v2" };
        SceneDocument v3 = v0 with { Name = "v3" };

        var history = new DocumentHistory(v0, maxDepth: 2);
        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);

        history.Record(v1);
        history.Record(v2);
        history.Record(v3); // v0 dropped due to maxDepth=2
        Assert.Equal(2, history.UndoCount);
        Assert.Equal("v3", history.Current.Name);

        Assert.True(history.TryUndo(out SceneDocument u1));
        Assert.Equal("v2", u1.Name);
        Assert.True(history.TryUndo(out SceneDocument u2));
        Assert.Equal("v1", u2.Name);
        Assert.False(history.TryUndo(out SceneDocument _));

        Assert.True(history.TryRedo(out SceneDocument r1));
        Assert.Equal("v2", r1.Name);

        // Recording a new branch clears redo stack
        SceneDocument v2b = v0 with { Name = "v2b" };
        history.Record(v2b);
        Assert.False(history.CanRedo);
        Assert.Equal("v2b", history.Current.Name);
    }

    [Fact]
    public void PreviewComposerZoomAndPanPreserveInverseHitTestAccuracy()
    {
        var measurer = new StubMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        using var scene = new DesignerScene();

        scene.PreviewComposer.SetZoom(1.5f);
        scene.PreviewComposer.PanBy(24f, -12f);

        ElementFrame shellFrame = shellAdapter.Arrange(scene.Describe(false, measurer), 1280, 780);
        scene.PresentFrame(shellFrame);

        DrawRect artboard = scene.PreviewComposer.LastArtboardRect;
        Assert.Equal(scene.Document.Artboard.Width * 1.5f, artboard.Width, precision: 1);
        Assert.Equal(scene.Document.Artboard.Height * 1.5f, artboard.Height, precision: 1);

        ArrangedElement menuButton = Assert.Single(
            scene.PreviewComposer.LastPreviewFrame!.Elements,
            e => e.Id == "menu-btn");

        double hitX = artboard.X + (menuButton.Bounds.X + menuButton.Bounds.Width / 2f) * 1.5f;
        double hitY = artboard.Y + (menuButton.Bounds.Y + menuButton.Bounds.Height / 2f) * 1.5f;

        PreviewHitResult? hit = scene.PreviewComposer.HitTest(hitX, hitY);
        Assert.NotNull(hit);
        Assert.Equal("root/toolbar/menu-btn", hit!.ElementPath);
        Assert.Equal("toggle-menu", hit.Action);
    }

    [Fact]
    public void KeyboardShortcutsHandleUndoRedoDeleteResetViewPreviewToggleAndPlayback()
    {
        using var scene = new DesignerScene();
        int initialRootChildren = scene.Document.RootNodes[0].Children.Count;

        scene.Activate("node-add-child");
        Assert.Equal(initialRootChildren + 1, scene.Document.RootNodes[0].Children.Count);

        // Ctrl+Z undoes
        bool handled = scene.HandleInput(MakeKey(WindowsUiKey.Z, control: true));
        Assert.True(handled);
        Assert.Equal(initialRootChildren, scene.Document.RootNodes[0].Children.Count);

        // Ctrl+Y redoes
        handled = scene.HandleInput(MakeKey(WindowsUiKey.Y, control: true));
        Assert.True(handled);
        Assert.Equal(initialRootChildren + 1, scene.Document.RootNodes[0].Children.Count);

        // Delete removes currently selected newly added node
        handled = scene.HandleInput(MakeKey(WindowsUiKey.Delete));
        Assert.True(handled);
        Assert.Equal(initialRootChildren, scene.Document.RootNodes[0].Children.Count);

        // Ctrl+P toggles Design/Preview
        Assert.Equal(DesignerMode.Design, scene.Mode);
        Assert.True(scene.HandleInput(MakeKey(WindowsUiKey.P, control: true)));
        Assert.Equal(DesignerMode.Preview, scene.Mode);

        // Ctrl+R resets zoom and pan
        scene.PreviewComposer.SetZoom(2.0f);
        scene.PreviewComposer.PanBy(40f, 30f);
        Assert.True(scene.HandleInput(MakeKey(WindowsUiKey.R, control: true)));
        Assert.Equal(1.0f, scene.PreviewComposer.Zoom);
        Assert.Equal(0f, scene.PreviewComposer.PanX);
        Assert.Equal(0f, scene.PreviewComposer.PanY);

        // Space toggles animation playback
        Assert.False(scene.AnimationEngine.IsPlaying);
        Assert.True(scene.HandleInput(MakeKey(WindowsUiKey.Space)));
        Assert.True(scene.AnimationEngine.IsPlaying);
    }

    [Fact]
    public void WheelScrollsLargeHierarchyAndZoomsPreviewViewport()
    {
        List<SceneNode> manyChildren = [];
        for (int i = 0; i < 16; i++)
        {
            manyChildren.Add(new SceneNode { Id = $"item-{i}" });
        }

        SceneDocument largeDoc = new()
        {
            Name = "LargeTree",
            RootNodes = [new SceneNode { Id = "root", Children = manyChildren }]
        };

        var measurer = new StubMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        using var scene = new DesignerScene(initialDocument: largeDoc);

        ElementFrame shellFrame = shellAdapter.Arrange(scene.Describe(false, measurer), 1280, 780);
        ElementFrame presented = scene.PresentFrame(shellFrame);

        string viewportPath = Assert.Single(presented.Elements, e => e.Id == PreviewComposer.ViewportElementId).Path;
        string hierarchyPath = Assert.Single(presented.Elements, e => e.Id == "hierarchy-panel").Path;

        // Ctrl+Wheel zooms preview viewport
        bool zoomed = scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.PointerWheel, presented, viewportPath, null, 0, 0, 96, 1.0, Control: true, WheelDelta: 120));
        Assert.True(zoomed);
        Assert.True(scene.PreviewComposer.Zoom > 1.0f);

        // Wheel over hierarchy panel scrolls rows
        Assert.Equal(0, scene.HierarchyScrollRow);
        bool scrolled = scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.PointerWheel, presented, hierarchyPath, null, 0, 0, 96, 1.1, WheelDelta: -120));
        Assert.True(scrolled);
        Assert.Equal(1, scene.HierarchyScrollRow);
    }

    private static WindowsUiInputEvent MakeKey(WindowsUiKey key, bool control = false, bool shift = false) =>
        new(WindowsUiInputKind.KeyDown, null, null, key, 0, 0, 96, 1.0, Shift: shift, Control: control);

    private sealed class StubMeasurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            float raw = string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f;
            if (!shape.Wrap || !float.IsFinite(shape.MaxWidth) || shape.MaxWidth <= 0f)
            {
                return new TextSize(raw, style.Size * 1.35f);
            }

            int lines = Math.Max(1, (int)Math.Ceiling(raw / shape.MaxWidth));
            return new TextSize(Math.Min(raw, shape.MaxWidth), lines * style.Size * 1.35f);
        }
    }
}
