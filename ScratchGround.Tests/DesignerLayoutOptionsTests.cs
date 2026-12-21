using ScratchGround.Designer;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Persistence;
using ScratchGround.Designer.Project;

namespace ScratchGround.Tests;

/// <summary>
/// The 0.3.0 layout options in the Designer: the inspector edits them, the scene file keeps them (and leaves them out
/// when unset, so older scene files read the same), the code generator writes them and the importer reads them back.
/// </summary>
public sealed class DesignerLayoutOptionsTests
{
    private static readonly LayoutSpec Options = new()
    {
        Direction = ElementDirection.Row,
        Width = SizeSpec.Grow with { Min = 120, Max = 480, Shrink = true },
        Height = SizeSpec.Percent(0.5f) with { Max = 200 },
        Padding = 4,
        Gap = 6,
        Sides = new PaddingSpec(1, 2, 3, 4),
        AlignX = ElementAlign.Center,
        AlignY = ElementAlign.End,
        AspectRatio = 1.5f
    };

    [Fact]
    public void SceneFileKeepsTheOptionsAndLeavesUnsetOnesOut()
    {
        SceneDocument document = Document(Options);

        string json = SceneJsonSerializer.Serialize(document);
        SceneLoadResult loaded = SceneJsonSerializer.Deserialize(json);

        Assert.True(loaded.Succeeded, loaded.Error);
        Assert.Equal(Options, Assert.Single(loaded.Document!.RootNodes).Layout);

        string plain = SceneJsonSerializer.Serialize(Document(new LayoutSpec { Width = SizeSpec.Grow }));
        Assert.DoesNotContain("\"min\"", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("\"alignX\"", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("\"aspectRatio\"", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("\"sides\"", plain, StringComparison.Ordinal);
    }

    [Fact]
    public void GeneratedCodeHasTheOptionsAndImportsBackTheSame()
    {
        string code = CSharpSceneGenerator.Generate(Document(Options), new CodeGenOptions("MyApp.Views", "Options"));

        Assert.Contains("ElementSize.Grow with { Min = 120f, Max = 480f, Shrink = true }", code, StringComparison.Ordinal);
        Assert.Contains("ElementSize.Percent(0.5f) with { Max = 200f }", code, StringComparison.Ordinal);
        Assert.Contains("AlignX = ElementAlign.Center", code, StringComparison.Ordinal);
        Assert.Contains("Sides = new ElementPadding(1f, 2f, 3f, 4f)", code, StringComparison.Ordinal);
        Assert.Contains("AspectRatio = 1.5f", code, StringComparison.Ordinal);

        SceneImportResult imported = CSharpSceneImporter.ImportFromSource(code, "OptionsScene");
        Assert.True(imported.Succeeded, imported.Error);
        Assert.Equal(Options, Assert.Single(imported.Document!.RootNodes).Layout);
    }

    [Fact]
    public void PreviewKeepsTypedValuesInRangeInsteadOfThrowing()
    {
        ElementLayout layout = (Options with
        {
            Width = SizeSpec.Grow with { Min = 300, Max = 100 },
            Height = new SizeSpec(ElementSizeMode.Percent, 7),
            AspectRatio = -1
        }).ToElementLayout();

        Assert.Equal(300, layout.Width.Max);
        Assert.Equal(1, layout.Height.Value);
        Assert.Equal(0, layout.AspectRatio);
        using var arrange = new UiLayout(new ApproximateTextMeasurer());
        arrange.Arrange([new ElementDescription("node", new ElementOptions { Layout = layout }, [])], 400, 300);
    }

    [Fact]
    public void InspectorEditsTheOptions()
    {
        using var scene = new DesignerScene();
        Assert.NotNull(scene.SelectedNodePath);

        // Fit, Grow, Fixed, Percent: the width value is typed in percent.
        for (int step = 0; step < 4 && Selected(scene).Width.Mode != ElementSizeMode.Percent; step++)
        {
            scene.Activate("prop-cycle-w");
        }

        Assert.Equal(ElementSizeMode.Percent, Selected(scene).Width.Mode);
        scene.ApplyInspectorField("width-val", "25");
        Assert.Equal(0.25f, Selected(scene).Width.Value);

        scene.ApplyInspectorField("width-min", "80");
        scene.ApplyInspectorField("width-max", "400");
        scene.Activate("prop-toggle-wshrink");
        Assert.Equal(80, Selected(scene).Width.Min);
        Assert.Equal(400, Selected(scene).Width.Max);
        Assert.True(Selected(scene).Width.Shrink);

        scene.Activate("prop-cycle-alignx");
        scene.Activate("prop-cycle-aligny");
        scene.Activate("prop-cycle-aligny");
        Assert.Equal(ElementAlign.Center, Selected(scene).AlignX);
        Assert.Equal(ElementAlign.End, Selected(scene).AlignY);

        scene.ApplyInspectorField("aspect-ratio", "2");
        Assert.Equal(2, Selected(scene).AspectRatio);

        scene.Activate("prop-toggle-sides");
        scene.ApplyInspectorField("pad-right", "9");
        Assert.Equal(9, Selected(scene).Sides!.Value.Right);
        scene.Activate("prop-toggle-sides");
        Assert.Null(Selected(scene).Sides);

        var measurer = new RoslynCompileHarness.StubTextMeasurer();
        using var layout = new UiLayout(measurer);
        Assert.NotEmpty(layout.Arrange(scene.Describe(isMaximized: false, measurer), 1280, 760).Elements);
    }

    private static LayoutSpec Selected(DesignerScene scene) =>
        SceneDocumentMutations.FindNodeByPath(scene.Document, scene.SelectedNodePath)!.Layout;

    private static SceneDocument Document(LayoutSpec layout) => new()
    {
        Name = "OptionsScene",
        RootNodes = [new SceneNode { Id = "root", Layout = layout }]
    };
}
