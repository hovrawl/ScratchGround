using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Preview;

namespace ScratchGround.Tests;

public sealed class DesignerDocumentTests
{
    [Fact]
    public void StarterSceneTranslatesToValidUiBuilderDescriptions()
    {
        SceneDocument document = SampleScenes.CreateStarterScene();

        IReadOnlyList<ElementDescription> descriptions = PreviewComposer.BuildDescriptions(document);

        ElementDescription root = Assert.Single(descriptions);
        Assert.Equal("root", root.Id);
        Assert.Equal(2, root.Children.Count);
        Assert.Equal("toolbar", root.Children[0].Id);
        Assert.Equal("content-row", root.Children[1].Id);
        Assert.Equal("toggle-menu", root.Children[0].Children[1].Options.Interaction?.Action);
    }

    [Fact]
    public void PreviewComposerArrangesAndSplicesClippedCommandsIntoShellViewport()
    {
        var measurer = new StubTextLayoutMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        using var scene = new DesignerScene();

        IReadOnlyList<ElementDescription> shellDescriptions = scene.Describe(isMaximized: false, measurer);
        ElementFrame shellFrame = shellAdapter.Arrange(shellDescriptions, 1280, 780);
        int baseCommandCount = shellFrame.Commands.Count;

        ElementFrame presented = scene.PresentFrame(shellFrame);

        Assert.Null(scene.PreviewComposer.LastError);
        Assert.NotNull(scene.PreviewComposer.LastPreviewFrame);
        Assert.Equal(presented.Commands.Count, presented.CommandSources.Count);
        Assert.True(presented.Commands.Count > baseCommandCount);
        Assert.Contains(presented.Commands, command => command is PushClipCommand);
        Assert.Contains(presented.Commands, command => command is PopClipCommand);
        Assert.Contains(presented.Commands, command => command is TextBoxCommand { Text: "ScratchGround Scene" });

        ArrangedElement viewport = Assert.Single(presented.Elements, e => e.Id == PreviewComposer.ViewportElementId);
        DrawRect artboardRect = scene.PreviewComposer.LastArtboardRect;
        Assert.True(artboardRect.X >= viewport.Bounds.X);
        Assert.True(artboardRect.Y >= viewport.Bounds.Y);
        Assert.Equal(scene.Document.Artboard.Width, artboardRect.Width);
        Assert.Equal(scene.Document.Artboard.Height, artboardRect.Height);
    }

    [Fact]
    public void PreviewComposerCapturesLayoutErrorsWithoutCrashing()
    {
        var measurer = new StubTextLayoutMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        SceneDocument broken = new()
        {
            Name = "BrokenDuplicateIds",
            RootNodes =
            [
                new SceneNode { Id = "dup" },
                new SceneNode { Id = "dup" }
            ]
        };
        using var scene = new DesignerScene(initialDocument: broken);

        ElementFrame shellFrame = shellAdapter.Arrange(scene.Describe(false, measurer), 1280, 780);
        ElementFrame presented = scene.PresentFrame(shellFrame);

        Assert.NotNull(scene.PreviewComposer.LastError);
        Assert.Null(scene.PreviewComposer.LastPreviewFrame);
        Assert.Contains(presented.Commands, command =>
            command is TextBoxCommand text && text.Text.Contains("Preview layout error:", StringComparison.Ordinal));
    }

    private sealed class StubTextLayoutMeasurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style)
        {
            float width = string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f;
            float height = style.Size * 1.35f;
            return new TextSize(width, height);
        }

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            if (string.IsNullOrEmpty(text))
            {
                return new TextSize(0f, style.Size * 1.35f);
            }

            float rawWidth = text.Length * style.Size * 0.55f;
            if (!shape.Wrap || !float.IsFinite(shape.MaxWidth) || shape.MaxWidth <= 0f)
            {
                return new TextSize(rawWidth, style.Size * 1.35f);
            }

            int lines = Math.Max(1, (int)Math.Ceiling(rawWidth / shape.MaxWidth));
            return new TextSize(Math.Min(rawWidth, shape.MaxWidth), lines * style.Size * 1.35f);
        }
    }
}
