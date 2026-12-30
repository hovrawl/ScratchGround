using ScratchGround.Designer;
using ScratchGround.Designer.Preview;

namespace ScratchGround.Testing.Tests;

/// <summary>The Designer's touch gestures, from the finger to the scene: what is under it, the press, the capture and the
/// drag all come from the browser host. ScratchGround.Tests checks the same gestures on the scene alone.</summary>
public sealed class DesignerTouchTests
{
    private static readonly HeadlessOptions Computer = new(1366, 768);
    private static readonly HeadlessOptions Tablet = new(820, 1180) { PixelRatio = 2 };
    private static readonly HeadlessOptions Phone = new(390, 844) { PixelRatio = 3 };

    [Theory]
    [InlineData(UiPointerKind.Mouse)]
    [InlineData(UiPointerKind.Touch)]
    public async Task DraggingTheGripResizesTheSheetAndATapHidesIt(UiPointerKind kind)
    {
        DesignerScene scene = null!;
        await using var app = Start(created => scene = created, Tablet);
        float before = app.Get("bottom-sheet").Bounds.Height;

        await app.Get("sheet-grip").DragByAsync(0, -100, kind);
        await app.SettleAsync();
        Assert.Equal(before + 100, app.Get("bottom-sheet").Bounds.Height, 1f);

        await app.Get("sheet-grip").TapAsync(kind);
        await app.SettleAsync();
        Assert.True(scene.IsSheetCollapsed);
        Assert.False(app.Get("bottom-sheet-body").Exists);

        await app.Get("dock-tab-btn-Inspector").TapAsync(kind);
        await app.SettleAsync();
        Assert.False(scene.IsSheetCollapsed);
        Assert.Equal(DockPanelId.Inspector, scene.SheetPanel);
        Assert.True(app.Get("bottom-sheet-body").IsVisible);
    }

    [Fact]
    public async Task TurningTheTabletSwapsTheSheetForSidePanels()
    {
        await using var app = Start(_ => { }, Tablet);
        Assert.True(app.Get("bottom-sheet").IsVisible);
        await app.ResizeAsync(1180, 820);
        await app.SettleAsync();
        Assert.False(app.Get("bottom-sheet").Exists);
        Assert.True(app.Get("left-dock-panel").IsVisible);
        Assert.True(app.Get("right-dock-panel").IsVisible);
    }

    [Theory]
    [InlineData(UiPointerKind.Mouse)]
    [InlineData(UiPointerKind.Touch)]
    public async Task DraggingAPanelsEdgeResizesItPastItsOwnBounds(UiPointerKind kind)
    {
        await using var app = Start(_ => { }, Computer);
        float before = app.Get("left-dock-panel").Bounds.Width;
        await app.Get("dock-resize-Left").DragByAsync(80, 0, kind);
        Assert.Equal(before + 80, app.Get("left-dock-panel").Bounds.Width, 0.5f);

        await app.Get("dock-resize-Left").DoubleTapAsync(kind);
        Assert.Equal(before, app.Get("left-dock-panel").Bounds.Width, 0.5f);
    }

    [Fact]
    public async Task TwoFingersZoomThePreviewAndSelectNothing()
    {
        DesignerScene scene = null!;
        await using var app = Start(created => scene = created, Computer);
        string? selected = scene.SelectedNodePath;
        float zoom = scene.PreviewZoom;
        await app.Get(PreviewComposer.ViewportElementId).PinchAsync(1.5f);
        Assert.Equal(zoom * 1.5f, scene.PreviewZoom, 0.01f);
        Assert.Equal(selected, scene.SelectedNodePath);
        Assert.False(scene.IsPanningPreview);
    }

    [Fact]
    public async Task AFingerScrollsThePhonesSheetWithoutPickingUpARow()
    {
        DesignerScene scene = null!;
        await using var app = Start(created => scene = created, Phone);
        Assert.True(scene.CanScrollSheet);
        await app.Get("bottom-sheet-body").GetByText("toolbar", exact: false).DragByAsync(0, -90, UiPointerKind.Touch);
        await app.SettleAsync();
        Assert.True(scene.SheetScrollOffset > 0);
        Assert.False(scene.IsDraggingHierarchyNode);
    }

    // A finger moves a little at a time, so it passes the 4 units that start a row's drag with a mouse before the 10 that
    // start a scroll.
    [Fact]
    public async Task ScrollingThePhonesSheetByARowLeavesTheSceneAlone()
    {
        DesignerScene scene = null!;
        await using var app = Start(created => scene = created, Phone);
        string? selected = scene.SelectedNodePath;
        await app.Get("bottom-sheet-body").GetByText("toolbar", exact: false).DragByAsync(0, -90, UiPointerKind.Touch);
        await app.SettleAsync();
        Assert.Equal(selected, scene.SelectedNodePath);
        Assert.True(app.GetByAction("select-node:root/toolbar").Exists, app.Tree());
        Assert.False(scene.IsDirty);
    }

    // A finger's first touch makes the buttons bigger, which used to move them from under it.
    [Fact]
    public async Task TheFirstTapOnAPhonePressesTheButtonItIsOn()
    {
        await using var app = Start(_ => { }, Phone);
        float before = app.Get("btn-preview").Bounds.Width;
        await app.Get("btn-preview").TapAsync(UiPointerKind.Touch);
        await app.SettleAsync();
        Assert.True(app.Get("btn-preview").Bounds.Width > before);
        Assert.Equal(UiStates.Selected, app.Get("btn-preview").Semantics!.Value.States);
    }

    [Fact]
    public async Task AMouseStillDragsARowToAnotherPlace()
    {
        DesignerScene scene = null!;
        await using var app = Start(created => scene = created, Computer);
        await app.GetByAction("select-node:root/toolbar").DragToAsync(app.GetByAction("select-node:root/content-row/status-card"));
        Assert.True(scene.IsDirty);
        Assert.False(app.GetByAction("select-node:root/toolbar").Exists);
    }

    internal static HeadlessApp Start(Action<DesignerScene> created, HeadlessOptions options)
    {
        var app = HeadlessApp.Start(() =>
        {
            var scene = new DesignerScene();
            created(scene);
            return new DesignerCanvas(scene);
        }, options);
        return app;
    }

    /// <summary>The scene on a canvas, as ScratchGround.Designer.Web puts it on one, without the page's files and
    /// dialogs.</summary>
    private sealed class DesignerCanvas(DesignerScene scene) : BrowserUiCanvas(new BrowserUiHostOptions("designer")
    {
        AspectRenderer = DesignerScene.AspectRenderer
    })
    {
        protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout) => scene.Describe(ui, isMaximized: true, layout);
        protected override void OnActivate(ArrangedElement element) => scene.Activate(element.Options.Interaction?.Action);
        protected override bool IsTextEditorFocused() => scene.HasFocusedTextEditor;
        protected override bool OnInput(UiInputEvent input) => scene.HandleInput(input);
        protected override bool HasActiveAnimations() => scene.HasActiveAnimations;
        protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds) => scene.AdvanceAnimations(elapsedSeconds, deltaSeconds);
        protected override ElementFrame PresentFrame(ElementFrame arrangedFrame) => scene.PresentFrame(arrangedFrame);
        protected override void DisposeApplicationResources() => scene.Dispose();
    }
}
