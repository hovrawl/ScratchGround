using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.Model;

namespace ScratchGround.Tests;

public class DesignerSizesPanelTests
{
    // A padded column with a row of two Fixed boxes: 96 + 16 + 220 + 2 * 28 = 388 wide, like the web demo's art row.
    private static SceneDocument FixedRowDocument() =>
        new()
        {
            Name = "FixedRow",
            RootNodes =
            [
                new SceneNode
                {
                    Id = "root",
                    Layout = new LayoutSpec { Width = SizeSpec.Grow, Height = SizeSpec.Grow, Padding = 28, Gap = 18 },
                    Children =
                    [
                        new SceneNode
                        {
                            Id = "art",
                            Layout = new LayoutSpec { Direction = ElementDirection.Row, Gap = 16 },
                            Children =
                            [
                                new SceneNode { Id = "image", Layout = new LayoutSpec { Width = SizeSpec.Fixed(96), Height = SizeSpec.Fixed(96) } },
                                new SceneNode { Id = "shapes", Layout = new LayoutSpec { Width = SizeSpec.Fixed(220), Height = SizeSpec.Fixed(96) } }
                            ]
                        }
                    ]
                }
            ]
        };

    [Fact]
    public void SizesPanelIsADockPanelOnTheLeft()
    {
        using var scene = new DesignerScene(initialDocument: FixedRowDocument());
        Assert.Equal(DockSide.Left, scene.GetDockSide(DockPanelId.Sizes));

        scene.Activate("dock-tab:Sizes");
        Assert.True(scene.ShowSizesPanel);
    }

    [Fact]
    public void PresetAndTurnSetTheArtboard()
    {
        using var scene = new DesignerScene(initialDocument: FixedRowDocument());

        scene.Activate("preset:390x844");
        Assert.Equal((390f, 844f), (scene.Document.Artboard.Width, scene.Document.Artboard.Height));

        scene.Activate("artboard-swap");
        Assert.Equal((844f, 390f), (scene.Document.Artboard.Width, scene.Document.Artboard.Height));
    }

    [Fact]
    public void PreviewReportsAndOutlinesOverflowAtANarrowArtboard()
    {
        var measurer = new StubMeasurer();
        using var adapter = new ClayLayoutAdapter(measurer);
        using var scene = new DesignerScene(initialDocument: FixedRowDocument());

        scene.Activate("preset:640x420");
        ArrangeAndPresent(scene, adapter, measurer);
        Assert.Empty(scene.PreviewOverflow);

        scene.Activate("preset:320x640");
        ElementFrame frame = ArrangeAndPresent(scene, adapter, measurer);
        LayoutOverflow finding = Assert.Single(scene.PreviewOverflow);
        Assert.Equal(LayoutOverflowGrade.Overflow, finding.Grade);
        Assert.Equal(68, finding.Amount, 0.01f);
        Assert.Contains(frame.Commands, command => command is RoundedBorderCommand { Width: 2f } border &&
                                                   border.Color.R > 0.9f && border.Color.G < 0.4f);

        scene.Activate("overflow-toggle");
        ElementFrame withoutOutlines = ArrangeAndPresent(scene, adapter, measurer);
        Assert.DoesNotContain(withoutOutlines.Commands, command => command is RoundedBorderCommand { Width: 2f } border &&
                                                                   border.Color.R > 0.9f && border.Color.G < 0.4f);
    }

    [Fact]
    public void CheckSizesListsEveryPresetAndWhichOnesOverflow()
    {
        var measurer = new StubMeasurer();
        using var adapter = new ClayLayoutAdapter(measurer);
        using var scene = new DesignerScene(initialDocument: FixedRowDocument());
        ArrangeAndPresent(scene, adapter, measurer);

        scene.Activate("sizes-check");

        IReadOnlyList<SizeCheckResult> results = Assert.IsAssignableFrom<IReadOnlyList<SizeCheckResult>>(scene.LastSizeCheck);
        Assert.Equal(ArtboardPresets.All.Count, results.Count);
        Assert.Equal(1, Assert.Single(results, result => result.Preset.Width == 320).Overflows);
        Assert.All(results.Where(result => result.Preset.Width >= 390), result =>
        {
            Assert.Null(result.Error);
            Assert.Equal(0, result.Overflows);
            Assert.Equal(0, result.Warnings);
        });
    }

    private static ElementFrame ArrangeAndPresent(DesignerScene scene, ClayLayoutAdapter adapter, StubMeasurer measurer)
    {
        ElementFrame arranged = adapter.Arrange(scene.Describe(false, measurer), 1280, 780);
        return scene.PresentFrame(arranged);
    }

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
