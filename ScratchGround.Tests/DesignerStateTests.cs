using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Preview;
using ScratchGround.Designer.Runtime;

namespace ScratchGround.Tests;

public sealed class DesignerStateTests
{
    [Fact]
    public void RuntimeStateEvaluatesToggleSetAndCycleRules()
    {
        SceneDocument doc = SampleScenes.CreateStarterScene();
        var runtime = new PreviewRuntimeState(doc);

        Assert.Equal("false", runtime.GetValue("menuOpen"));
        Assert.Equal("Ready", runtime.GetValue("statusMode"));

        Assert.True(runtime.Activate(doc, "toggle-menu"));
        Assert.Equal("true", runtime.GetValue("menuOpen"));

        Assert.True(runtime.Activate(doc, "set-running"));
        Assert.Equal("Running", runtime.GetValue("statusMode"));
        Assert.Equal("false", runtime.GetValue("menuOpen"));

        Assert.True(runtime.Activate(doc, "cycle-status"));
        Assert.Equal("Paused", runtime.GetValue("statusMode"));

        Assert.True(runtime.Activate(doc, "cycle-status"));
        Assert.Equal("Ready", runtime.GetValue("statusMode"));
    }

    [Fact]
    public void ConditionalVisibilityAndStyleOverridesApplyToDescriptions()
    {
        SceneDocument doc = SampleScenes.CreateStarterScene();
        var runtime = new PreviewRuntimeState(doc);

        // Initial state -> status-badge text is "Ready"
        IReadOnlyList<ElementDescription> initial = PreviewComposer.BuildDescriptions(doc, runtime);
        ElementDescription badgeReady = FindById(initial, "status-badge")!;
        Assert.Equal("Ready", badgeReady.Options.Text?.Content);

        // Switch to Running -> override replaces text to "Running"
        runtime.Activate(doc, "set-running");
        IReadOnlyList<ElementDescription> running = PreviewComposer.BuildDescriptions(doc, runtime);
        ElementDescription badgeRunning = FindById(running, "status-badge")!;
        Assert.Equal("Running", badgeRunning.Options.Text?.Content);

        // Node with VisibleWhen + Negate
        SceneDocument conditionalDoc = new()
        {
            States = [new SceneStateVariable("showBanner", StateValueKind.Bool, "false", ["false", "true"])],
            RootNodes =
            [
                new SceneNode
                {
                    Id = "banner",
                    VisibleWhen = new StateCondition("showBanner", "true")
                },
                new SceneNode
                {
                    Id = "placeholder",
                    VisibleWhen = new StateCondition("showBanner", "true", Negate: true)
                }
            ]
        };

        var condState = new PreviewRuntimeState(conditionalDoc);
        IReadOnlyList<ElementDescription> hiddenPass = PreviewComposer.BuildDescriptions(conditionalDoc, condState);
        Assert.Null(FindById(hiddenPass, "banner"));
        Assert.NotNull(FindById(hiddenPass, "placeholder"));

        condState.SetValue("showBanner", "true");
        IReadOnlyList<ElementDescription> shownPass = PreviewComposer.BuildDescriptions(conditionalDoc, condState);
        Assert.NotNull(FindById(shownPass, "banner"));
        Assert.Null(FindById(shownPass, "placeholder"));
    }

    [Fact]
    public void AnchoredOverlayPositionsBelowAnchorAndCapturesHitTestsFirst()
    {
        var measurer = new StubTextLayoutMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        using var scene = new DesignerScene();

        // Switch to Preview mode and open the menu via rule
        scene.Activate("mode-preview");
        scene.RuntimeState.Activate(scene.Document, "toggle-menu");

        ElementFrame shellFrame = shellAdapter.Arrange(scene.Describe(false, measurer), 1280, 780);
        ElementFrame presented = scene.PresentFrame(shellFrame);

        ComposedOverlay overlay = Assert.Single(scene.PreviewComposer.LastOverlays);
        Assert.Equal("actions-menu", overlay.OverlayId);

        ArrangedElement menuBtn = Assert.Single(
            scene.PreviewComposer.LastPreviewFrame!.Elements,
            e => e.Id == "menu-btn");

        // Overlay should appear below menu-btn without shifting base elements
        Assert.True(overlay.OffsetY >= menuBtn.Bounds.Bottom);
        Assert.Contains(presented.Commands, cmd => cmd is TextBoxCommand { Text: "Start Running" });

        // Hit-testing inside overlay's first item hits the overlay item BEFORE base elements underneath
        ArrangedElement runItem = Assert.Single(overlay.Frame.Elements, e => e.Id == "item-run");
        DrawRect artboard = scene.PreviewComposer.LastArtboardRect;
        double hitX = artboard.X + overlay.OffsetX + runItem.Bounds.X + runItem.Bounds.Width / 2.0;
        double hitY = artboard.Y + overlay.OffsetY + runItem.Bounds.Y + runItem.Bounds.Height / 2.0;

        PreviewHitResult? hit = scene.PreviewComposer.HitTest(hitX, hitY);
        Assert.NotNull(hit);
        Assert.True(hit!.IsOverlay);
        Assert.Equal("actions-menu", hit.OverlayId);
        Assert.Equal("set-running", hit.Action);
    }

    [Fact]
    public void MissingOverlayAnchorTargetDegradesGracefullyWithoutThrowing()
    {
        var measurer = new StubTextLayoutMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        SceneDocument doc = SampleScenes.CreateStarterScene();
        doc = doc with
        {
            Overlays =
            [
                doc.Overlays[0] with { Anchor = new OverlayAnchor("deleted-node", OverlayEdge.BottomLeft, 12f, 18f) }
            ]
        };

        using var scene = new DesignerScene(initialDocument: doc);
        scene.RuntimeState.SetValue("menuOpen", "true");

        ElementFrame shellFrame = shellAdapter.Arrange(scene.Describe(false, measurer), 1280, 780);
        _ = scene.PresentFrame(shellFrame);

        Assert.Null(scene.PreviewComposer.LastError);
        ComposedOverlay overlay = Assert.Single(scene.PreviewComposer.LastOverlays);
        Assert.Equal(12f, overlay.OffsetX);
        Assert.Equal(18f, overlay.OffsetY);
    }

    private static ElementDescription? FindById(IReadOnlyList<ElementDescription> nodes, string id)
    {
        foreach (ElementDescription node in nodes)
        {
            if (node.Id == id) return node;
            ElementDescription? child = FindById(node.Children, id);
            if (child is not null) return child;
        }
        return null;
    }

    private sealed class StubTextLayoutMeasurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            float rawWidth = string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f;
            if (!shape.Wrap || !float.IsFinite(shape.MaxWidth) || shape.MaxWidth <= 0f)
            {
                return new TextSize(rawWidth, style.Size * 1.35f);
            }

            int lines = Math.Max(1, (int)Math.Ceiling(rawWidth / shape.MaxWidth));
            return new TextSize(Math.Min(rawWidth, shape.MaxWidth), lines * style.Size * 1.35f);
        }
    }
}
