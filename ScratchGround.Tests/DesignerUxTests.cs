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

        // Horizontal wheel right (+120) moves content left (negative PanX); left (-120) moves content right (positive PanX)
        Assert.Equal(0f, scene.PreviewComposer.PanX);
        Assert.True(scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.PointerWheel, presented, viewportPath, null, 0, 0, 96, 1.2,
            WheelDelta: 120, HorizontalWheel: true)));
        Assert.Equal(-28f, scene.PreviewComposer.PanX, 3);

        Assert.True(scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.PointerWheel, presented, viewportPath, null, 0, 0, 96, 1.3,
            WheelDelta: -120, HorizontalWheel: true)));
        Assert.Equal(0f, scene.PreviewComposer.PanX, 3);

        // Shift + wheel up (+120) scrolls left (moves content right / positive PanX)
        Assert.True(scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.PointerWheel, presented, viewportPath, null, 0, 0, 96, 1.4,
            Shift: true, WheelDelta: 120)));
        Assert.Equal(28f, scene.PreviewComposer.PanX, 3);
    }

    [Fact]
    public void MoveNodeSupportsBeforeInsideAfterAndRejectsInvalidMoves()
    {
        SceneDocument doc = new()
        {
            Name = "DragTree",
            RootNodes =
            [
                new SceneNode
                {
                    Id = "root",
                    Children =
                    [
                        new SceneNode { Id = "a" },
                        new SceneNode { Id = "b", Children = [new SceneNode { Id = "b1" }] },
                        new SceneNode { Id = "c" }
                    ]
                }
            ]
        };

        // Reorder sibling 'a' after 'c' -> [b, c, a]
        MutationResult afterC = SceneDocumentMutations.MoveNode(doc, "root/a", "root/c", NodeDropPosition.After);
        Assert.True(afterC.Succeeded);
        Assert.Equal("root/a", afterC.SelectedPath);
        Assert.Equal(["b", "c", "a"], afterC.Document.RootNodes[0].Children.Select(n => n.Id ?? string.Empty).ToArray());

        // Move 'a' inside 'b' -> root/b/a
        MutationResult insideB = SceneDocumentMutations.MoveNode(afterC.Document, "root/a", "root/b", NodeDropPosition.Inside);
        Assert.True(insideB.Succeeded);
        Assert.Equal("root/b/a", insideB.SelectedPath);
        Assert.Equal(["b1", "a"], insideB.Document.RootNodes[0].Children[0].Children.Select(n => n.Id ?? string.Empty).ToArray());

        // Move 'root/b/a' before 'root/b' -> [a, b, c]
        MutationResult beforeB = SceneDocumentMutations.MoveNode(insideB.Document, "root/b/a", "root/b", NodeDropPosition.Before);
        Assert.True(beforeB.Succeeded);
        Assert.Equal("root/a", beforeB.SelectedPath);
        Assert.Equal(["a", "b", "c"], beforeB.Document.RootNodes[0].Children.Select(n => n.Id ?? string.Empty).ToArray());

        // Reject moving parent 'root/b' into its own descendant 'root/b/b1'
        MutationResult cycle = SceneDocumentMutations.MoveNode(doc, "root/b", "root/b/b1", NodeDropPosition.Inside);
        Assert.False(cycle.Succeeded);
        Assert.Same(doc, cycle.Document);

        // Reject duplicate sibling ID on reparent
        SceneDocument dupDoc = new()
        {
            Name = "DupTree",
            RootNodes =
            [
                new SceneNode { Id = "p1", Children = [new SceneNode { Id = "x" }] },
                new SceneNode { Id = "p2", Children = [new SceneNode { Id = "x" }] }
            ]
        };
        MutationResult dupMove = SceneDocumentMutations.MoveNode(dupDoc, "p1/x", "p2", NodeDropPosition.Inside);
        Assert.False(dupMove.Succeeded);
    }

    [Fact]
    public void HierarchyDragMovesNodeLiveAndCommitsOnDropInsidePanel()
    {
        SceneDocument doc = CreateDragTestDocument();
        var measurer = new StubMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        using var scene = new DesignerScene(initialDocument: doc);

        ElementFrame frame = ArrangeAndPresent(scene, shellAdapter, measurer);
        ArrangedElement rowA = FindHierarchyRow(frame, "root/a");
        ArrangedElement rowC = FindHierarchyRow(frame, "root/c");

        int startX = (int)(rowA.Bounds.X + 20f);
        int startY = (int)(rowA.Bounds.Y + rowA.Bounds.Height * 0.5f);
        int dropX = (int)(rowC.Bounds.X + 20f);
        int dropY = (int)(rowC.Bounds.Bottom - 2f); // bottom 28% -> After 'c'

        // PointerDown on 'a' starts candidate without mutating yet
        scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.PointerDown, frame, rowA.Path, null, startX, startY, 96, 1.0));
        Assert.False(scene.IsDraggingHierarchyNode);

        // PointerMoved over bottom of 'c' activates drag and moves 'a' live
        bool moved = scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.PointerMoved, frame, rowC.Path, null, dropX, dropY, 96, 1.1));
        Assert.True(moved);
        Assert.True(scene.IsDraggingHierarchyNode);
        Assert.Equal("root/a", scene.DraggingNodePath);
        Assert.Equal(["b", "c", "a"], scene.Document.RootNodes[0].Children.Select(n => n.Id ?? string.Empty).ToArray());

        // PresentFrame renders floating drag ghost pill while dragging
        ElementFrame draggingFrame = ArrangeAndPresent(scene, shellAdapter, measurer);
        Assert.Contains(draggingFrame.Commands, c => c is TextBoxCommand tb && tb.Text == "a");

        // PointerUp inside hierarchy panel commits the move and records undo
        bool committed = scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.PointerUp, draggingFrame, rowC.Path, null, dropX, dropY, 96, 1.2));
        Assert.True(committed);
        Assert.False(scene.IsDraggingHierarchyNode);
        Assert.True(scene.IsDirty);
        Assert.Equal(["b", "c", "a"], scene.Document.RootNodes[0].Children.Select(n => n.Id ?? string.Empty).ToArray());

        // Single Ctrl+Z restores original order
        Assert.True(scene.HandleInput(MakeKey(WindowsUiKey.Z, control: true)));
        Assert.Equal(["a", "b", "c"], scene.Document.RootNodes[0].Children.Select(n => n.Id ?? string.Empty).ToArray());
    }

    [Fact]
    public void HierarchyDragCancelsOnEscapeKey()
    {
        SceneDocument doc = CreateDragTestDocument();
        var measurer = new StubMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        using var scene = new DesignerScene(initialDocument: doc);

        ElementFrame frame = ArrangeAndPresent(scene, shellAdapter, measurer);
        ArrangedElement rowA = FindHierarchyRow(frame, "root/a");
        ArrangedElement rowC = FindHierarchyRow(frame, "root/c");

        scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.PointerDown, frame, rowA.Path, null,
            (int)(rowA.Bounds.X + 20f), (int)(rowA.Bounds.Y + 10f), 96, 1.0));
        scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.PointerMoved, frame, rowC.Path, null,
            (int)(rowC.Bounds.X + 20f), (int)(rowC.Bounds.Bottom - 2f), 96, 1.1));

        Assert.True(scene.IsDraggingHierarchyNode);
        Assert.Equal(["b", "c", "a"], scene.Document.RootNodes[0].Children.Select(n => n.Id ?? string.Empty).ToArray());

        // Press Escape to cancel
        bool cancelled = scene.HandleInput(MakeKey(WindowsUiKey.Escape));
        Assert.True(cancelled);
        Assert.False(scene.IsDraggingHierarchyNode);
        Assert.False(scene.IsDirty);
        Assert.Equal(["a", "b", "c"], scene.Document.RootNodes[0].Children.Select(n => n.Id ?? string.Empty).ToArray());
    }

    [Fact]
    public void HierarchyDragCancelsWhenDroppedOutsideHierarchyPanel()
    {
        SceneDocument doc = CreateDragTestDocument();
        var measurer = new StubMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        using var scene = new DesignerScene(initialDocument: doc);

        ElementFrame frame = ArrangeAndPresent(scene, shellAdapter, measurer);
        ArrangedElement rowA = FindHierarchyRow(frame, "root/a");
        ArrangedElement rowC = FindHierarchyRow(frame, "root/c");
        ArrangedElement hierarchyPanel = Assert.Single(frame.Elements, e => e.Id == "hierarchy-panel");

        scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.PointerDown, frame, rowA.Path, null,
            (int)(rowA.Bounds.X + 20f), (int)(rowA.Bounds.Y + 10f), 96, 1.0));
        scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.PointerMoved, frame, rowC.Path, null,
            (int)(rowC.Bounds.X + 20f), (int)(rowC.Bounds.Bottom - 2f), 96, 1.1));

        Assert.True(scene.IsDraggingHierarchyNode);
        Assert.Equal(["b", "c", "a"], scene.Document.RootNodes[0].Children.Select(n => n.Id ?? string.Empty).ToArray());

        int outsideX = (int)(hierarchyPanel.Bounds.Right + 120f);
        int outsideY = (int)(rowC.Bounds.Y + 10f);

        // Drag outside shows cancel state, release restores original document
        scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.PointerMoved, frame, null, null, outsideX, outsideY, 96, 1.15));
        bool droppedOutside = scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.PointerUp, frame, null, null, outsideX, outsideY, 96, 1.2));

        Assert.True(droppedOutside);
        Assert.False(scene.IsDraggingHierarchyNode);
        Assert.False(scene.IsDirty);
        Assert.Equal(["a", "b", "c"], scene.Document.RootNodes[0].Children.Select(n => n.Id ?? string.Empty).ToArray());
    }

    [Fact]
    public void HierarchyLevelsIndentAndRenderTreeConnectorLines()
    {
        SceneDocument doc = new()
        {
            Name = "NestedTreeScene",
            RootNodes =
            [
                new SceneNode
                {
                    Id = "root",
                    Children =
                    [
                        new SceneNode
                        {
                            Id = "branch",
                            Children =
                            [
                                new SceneNode { Id = "leaf-1" },
                                new SceneNode { Id = "leaf-2" }
                            ]
                        },
                        new SceneNode { Id = "sibling" }
                    ]
                }
            ]
        };

        var measurer = new StubMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        using var scene = new DesignerScene(initialDocument: doc);

        ElementFrame frame = ArrangeAndPresent(scene, shellAdapter, measurer);
        ArrangedElement hierarchyPanel = Assert.Single(frame.Elements, e => e.Id == "hierarchy-panel");
        float RowContentStartX(string nodePath)
        {
            ArrangedElement rowBtn = FindHierarchyRow(frame, nodePath);
            ArrangedElement? fold = frame.Elements.FirstOrDefault(
                e => e.Options.Interaction?.Action == $"toggle-collapse:{nodePath}");
            return fold is not null ? MathF.Min(fold.Bounds.X, rowBtn.Bounds.X) : rowBtn.Bounds.X;
        }

        float rootStartX = RowContentStartX("root");
        float branchStartX = RowContentStartX("root/branch");
        float siblingStartX = RowContentStartX("root/sibling");
        float leaf1StartX = RowContentStartX("root/branch/leaf-1");

        // Each nesting depth indents further to the right, and siblings at the same depth align identically
        Assert.True(branchStartX > rootStartX);
        Assert.Equal(branchStartX, siblingStartX, precision: 2);
        Assert.True(leaf1StartX > branchStartX);

        // Tree guide lines (vertical down + horizontal right) are emitted for the hierarchy panel
        List<LineSegmentCommand> hierarchyLines = [];
        for (int i = 0; i < frame.Commands.Count; i++)
        {
            if (frame.Commands[i] is LineSegmentCommand line &&
                frame.CommandSources[i].ElementPath == hierarchyPanel.Path)
            {
                hierarchyLines.Add(line);
            }
        }

        // Expect vertical down segments and horizontal right segments
        Assert.Contains(hierarchyLines, l => MathF.Abs(l.StartX - l.EndX) < 0.01f && l.EndY > l.StartY);
        Assert.Contains(hierarchyLines, l => MathF.Abs(l.StartY - l.EndY) < 0.01f && l.EndX > l.StartX);
        // 4 non-root rows => 4 horizontal right ticks, plus vertical branches & ancestor continuation lines
        Assert.Equal(4, hierarchyLines.Count(l => MathF.Abs(l.StartY - l.EndY) < 0.01f && l.EndX > l.StartX));
        Assert.True(hierarchyLines.Count(l => MathF.Abs(l.StartX - l.EndX) < 0.01f && l.EndY > l.StartY) >= 6);
    }

    private static SceneDocument CreateDragTestDocument() =>
        new()
        {
            Name = "DragScene",
            RootNodes =
            [
                new SceneNode
                {
                    Id = "root",
                    Children =
                    [
                        new SceneNode { Id = "a" },
                        new SceneNode { Id = "b" },
                        new SceneNode { Id = "c" }
                    ]
                }
            ]
        };

    private static ElementFrame ArrangeAndPresent(DesignerScene scene, ClayLayoutAdapter adapter, StubMeasurer measurer)
    {
        ElementFrame arranged = adapter.Arrange(scene.Describe(false, measurer), 1280, 780);
        return scene.PresentFrame(arranged);
    }

    private static ArrangedElement FindHierarchyRow(ElementFrame frame, string nodePath) =>
        Assert.Single(frame.Elements, e => e.Options.Interaction?.Action == $"select-node:{nodePath}");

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
