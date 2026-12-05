using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Persistence;
using ScratchGround.Designer.Preview;
using ScratchGround.Designer.Shapes;

namespace ScratchGround.Tests;

public sealed class DesignerShapeStudioTests
{
    [Fact]
    public void ShapeGeometryMapperProducesEllipseAndPathCommandsWithAspectPreservation()
    {
        CustomShapeSpec star = ShapePresets.CreateStarBadge();
        var bounds = new DrawRect(10, 20, 200, 100); // aspect-preserved square should be 100x100 centered at X=60

        IReadOnlyList<DrawCommand> commands = ShapeGeometryMapper.ToDrawCommands(star, bounds);

        Assert.Equal(2, commands.Count);
        EllipseCommand ring = Assert.IsType<EllipseCommand>(commands[0]);
        Assert.Equal(65f, ring.Bounds.X, precision: 3);
        Assert.Equal(25f, ring.Bounds.Y, precision: 3);
        Assert.Equal(90f, ring.Bounds.Width, precision: 3);
        Assert.Equal(90f, ring.Bounds.Height, precision: 3);

        PathCommand path = Assert.IsType<PathCommand>(commands[1]);
        PathFigure fig = Assert.Single(path.Figures);
        Assert.True(fig.IsClosed);
        Assert.Equal(9, fig.Segments.Count);
    }

    [Fact]
    public void ShapeStudioCanvasSupportsAppendDragAndCurveConversion()
    {
        CustomShapeSpec shape = ShapePresets.CreateWaveRibbon();
        CustomShapeSpec appended = ShapeStudioCanvas.AppendPoint(shape, 0, new ShapePointSpec(0.50f, 0.25f), ShapeSegmentKind.QuadraticBezier);
        Assert.Equal(4, appended.EffectiveLayers[0].EffectiveSegments.Count);
        Assert.Equal(ShapeSegmentKind.QuadraticBezier, appended.EffectiveLayers[0].EffectiveSegments[3].Kind);

        CustomShapeSpec converted = ShapeStudioCanvas.ConvertSegmentKind(appended, 0, 3, ShapeSegmentKind.CubicBezier);
        Assert.Equal(ShapeSegmentKind.CubicBezier, converted.EffectiveLayers[0].EffectiveSegments[3].Kind);

        CustomShapeSpec moved = ShapeStudioCanvas.UpdateHandle(
            converted,
            new ShapeHandleRef(0, 3, ShapeHandleKind.Control2),
            new ShapePointSpec(0.75f, 0.30f));
        Assert.Equal(0.75f, moved.EffectiveLayers[0].EffectiveSegments[3].Control2X, precision: 3);
        Assert.Equal(0.30f, moved.EffectiveLayers[0].EffectiveSegments[3].Control2Y, precision: 3);
    }

    [Fact]
    public void AttachedShapeRendersLiveInPreviewComposerAndRoundTripsJson()
    {
        CustomShapeSpec star = ShapePresets.CreateStarBadge("hero-star");
        SceneDocument doc = SampleScenes.CreateStarterScene();
        doc = doc with { Shapes = [star] };
        MutationResult attached = SceneDocumentMutations.UpdateNode(doc, "root", n => n with { ShapeId = "hero-star" });
        Assert.True(attached.Succeeded);

        // JSON round-trip preserves Shapes and ShapeId
        string json = SceneJsonSerializer.Serialize(attached.Document);
        SceneLoadResult loaded = SceneJsonSerializer.Deserialize(json);
        Assert.True(loaded.Succeeded);
        Assert.Single(loaded.Document!.Shapes);
        Assert.Equal("hero-star", loaded.Document.RootNodes[0].ShapeId);

        // PreviewComposer emits live EllipseCommand and PathCommand for the attached shape
        var measurer = new StubMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        using var scene = new DesignerScene(initialDocument: loaded.Document);
        ElementFrame shellFrame = shellAdapter.Arrange(scene.Describe(false, measurer), 1280, 780);
        ElementFrame presented = scene.PresentFrame(shellFrame);

        Assert.Contains(presented.Commands, c => c is EllipseCommand);
        Assert.Contains(presented.Commands, c => c is PathCommand);
    }

    [Fact]
    public void ShapeStudioCanvasComposesIntoDesignerViewport()
    {
        var measurer = new StubMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        using var scene = new DesignerScene();
        scene.Activate("shape-toggle");
        Assert.True(scene.ShowShapeStudio);

        ElementFrame shellFrame = shellAdapter.Arrange(scene.Describe(false, measurer), 1280, 780);
        ElementFrame presented = scene.PresentFrame(shellFrame);

        Assert.True(scene.ShapeStudio.LastCanvasRect.Width > 50f);
        Assert.Contains(presented.Commands, c => c is PathCommand);
        Assert.Contains(presented.Commands, c => c is EllipseCommand);
    }

    [Fact]
    public void GeneratedShapeAspectAndSceneCodeParseWithZeroSyntaxErrors()
    {
        CustomShapeSpec star = ShapePresets.CreateStarBadge("star-badge");
        CustomShapeSpec wave = ShapePresets.CreateWaveRibbon("wave-ribbon");

        string standalone = CSharpShapeAspectGenerator.GenerateStandalone(wave, "MyApp.Shapes");
        Assert.Contains("public sealed record WaveRibbonAspect : IElementPaintAspect;", standalone, StringComparison.Ordinal);
        Assert.Contains("CubicBezierToSegment", standalone, StringComparison.Ordinal);
        AssertNoSyntaxErrors(standalone);

        SceneDocument doc = SampleScenes.CreateStarterScene() with { Shapes = [star, wave] };
        MutationResult attached = SceneDocumentMutations.UpdateNode(doc, "root", n => n with { ShapeId = "star-badge" });
        string sceneCode = CSharpSceneGenerator.Generate(attached.Document, new CodeGenOptions("MyApp.Views", "BadgeDemo", IncludeWindowWrapper: true));

        Assert.Contains("PaintAspects = [new StarBadgeAspect()],", sceneCode, StringComparison.Ordinal);
        Assert.Contains("public sealed class BadgeDemoSceneAspectRenderer : ElementAspectRenderer", sceneCode, StringComparison.Ordinal);
        AssertNoSyntaxErrors(sceneCode);
    }

    private static void AssertNoSyntaxErrors(string code)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(code);
        List<Diagnostic> errors = tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.Empty(errors);
    }

    private sealed class StubMeasurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape) => Measure(text, style);
    }
}
