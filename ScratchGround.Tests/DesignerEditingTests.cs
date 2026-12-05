using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Preview;

namespace ScratchGround.Tests;

public sealed class DesignerEditingTests
{
    [Fact]
    public void TreeMutationsAddDuplicateMoveAndDeleteNodesCleanly()
    {
        SceneDocument doc = SampleScenes.CreateStarterScene();

        MutationResult added = SceneDocumentMutations.AddChild(doc, "root/toolbar", new SceneNode { Id = "badge" });
        Assert.True(added.Succeeded);
        Assert.Equal("root/toolbar/badge", added.SelectedPath);
        Assert.NotNull(SceneDocumentMutations.FindNodeByPath(added.Document, "root/toolbar/badge"));

        MutationResult dup = SceneDocumentMutations.DuplicateSubtree(added.Document, "root/toolbar/badge");
        Assert.True(dup.Succeeded);
        Assert.Equal("root/toolbar/badge-copy", dup.SelectedPath);

        MutationResult movedUp = SceneDocumentMutations.MoveUp(dup.Document, "root/toolbar/badge-copy");
        Assert.True(movedUp.Succeeded);
        SceneNode toolbar = SceneDocumentMutations.FindNodeByPath(movedUp.Document, "root/toolbar")!;
        Assert.Equal("badge-copy", toolbar.Children[2].Id);
        Assert.Equal("badge", toolbar.Children[3].Id);

        MutationResult deleted = SceneDocumentMutations.DeleteNode(movedUp.Document, "root/toolbar/badge-copy");
        Assert.True(deleted.Succeeded);
        Assert.Null(SceneDocumentMutations.FindNodeByPath(deleted.Document, "root/toolbar/badge-copy"));
    }

    [Fact]
    public void UpdateNodeRejectsDuplicateSiblingIdAndSlashInId()
    {
        SceneDocument doc = SampleScenes.CreateStarterScene();

        MutationResult dup = SceneDocumentMutations.UpdateNode(doc, "root/toolbar/menu-btn", n => n with { Id = "app-title" });
        Assert.False(dup.Succeeded);
        Assert.Contains("Duplicate sibling", dup.Error);

        MutationResult slash = SceneDocumentMutations.UpdateNode(doc, "root/toolbar/menu-btn", n => n with { Id = "bad/id" });
        Assert.False(slash.Succeeded);
        Assert.Contains("'/'", slash.Error);
    }

    [Fact]
    public void ReparentRejectsSelfOrDescendantAndMovesValidNode()
    {
        SceneDocument doc = SampleScenes.CreateStarterScene();

        MutationResult invalid = SceneDocumentMutations.Reparent(doc, "root/toolbar", "root/toolbar/menu-btn");
        Assert.False(invalid.Succeeded);

        MutationResult moved = SceneDocumentMutations.Reparent(doc, "root/toolbar/menu-btn", "root/content-row/status-card");
        Assert.True(moved.Succeeded);
        Assert.Equal("root/content-row/status-card/menu-btn", moved.SelectedPath);
        Assert.Null(SceneDocumentMutations.FindNodeByPath(moved.Document, "root/toolbar/menu-btn"));
        Assert.NotNull(SceneDocumentMutations.FindNodeByPath(moved.Document, "root/content-row/status-card/menu-btn"));
    }

    [Fact]
    public void InspectorValueParserClampsNumbersAndParsesHexColors()
    {
        Assert.True(InspectorValueParser.TryParseFloat("9999", 0f, 512f, out float clamped));
        Assert.Equal(512f, clamped);

        Assert.True(InspectorValueParser.TryParseInt("50", 100, 900, out int weight));
        Assert.Equal(100, weight);

        Assert.True(InspectorValueParser.TryParseHexColor("#3366FF", out DrawColorSpec color));
        Assert.Equal("#3366FF", InspectorValueParser.FormatHexColor(color));

        Assert.True(InspectorValueParser.TryParseHexColor("#FF000080", out DrawColorSpec alphaColor));
        Assert.InRange(alphaColor.A, 0.49f, 0.51f);
        Assert.False(InspectorValueParser.TryParseHexColor("not-a-color", out _));
    }

    [Fact]
    public void DesignModeHitTestSelectsDeepestElementInsideArtboardAndDrawsGuides()
    {
        var measurer = new StubTextLayoutMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        using var scene = new DesignerScene();

        ElementFrame shellFrame = shellAdapter.Arrange(scene.Describe(false, measurer), 1280, 780);
        ElementFrame presented = scene.PresentFrame(shellFrame);

        ArrangedElement menuBtn = Assert.Single(
            scene.PreviewComposer.LastPreviewFrame!.Elements,
            e => e.Id == "menu-btn");
        DrawRect artboard = scene.PreviewComposer.LastArtboardRect;

        double hitX = artboard.X + menuBtn.Bounds.X + menuBtn.Bounds.Width / 2.0;
        double hitY = artboard.Y + menuBtn.Bounds.Y + menuBtn.Bounds.Height / 2.0;

        PreviewHitResult? hit = scene.PreviewComposer.HitTest(hitX, hitY);
        Assert.NotNull(hit);
        Assert.Equal("root/toolbar/menu-btn", hit!.ElementPath);
        Assert.Equal("toggle-menu", hit.Action);

        // Outside artboard returns null
        Assert.Null(scene.PreviewComposer.HitTest(artboard.X - 10, artboard.Y - 10));

        // Selection guide borders are emitted for selected root element
        Assert.Contains(presented.Commands, cmd => cmd is RoundedBorderCommand { Width: 2f });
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
