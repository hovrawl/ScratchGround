using System.Reflection;
using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Preview;
using ScratchGround.Designer.Project;
using Xunit;

namespace ScratchGround.Tests;

public sealed class DesignerProjectShapeRoundTripTests
{
    [Fact]
    public void CSharpShapeImporter_RoundTripsPathBezierArcAndEllipseLayers()
    {
        var original = new CustomShapeSpec(
            Id: "complex-badge",
            Name: "ComplexBadge",
            PreserveAspectRatio: true,
            Layers:
            [
                new ShapeLayerSpec(
                    Id: "ring",
                    Kind: ShapeLayerKind.Ellipse,
                    Fill: new DrawColorSpec(0.12f, 0.24f, 0.42f, 0.9f),
                    Stroke: new DrawColorSpec(0.40f, 0.80f, 1.00f, 1.0f),
                    StrokeWidth: 2.5f,
                    EllipseX: 0.10f,
                    EllipseY: 0.15f,
                    EllipseWidth: 0.80f,
                    EllipseHeight: 0.70f),
                new ShapeLayerSpec(
                    Id: "glyph",
                    Kind: ShapeLayerKind.Path,
                    Fill: new DrawColorSpec(0.95f, 0.75f, 0.20f, 1.0f),
                    Stroke: null,
                    StrokeWidth: 0f,
                    IsClosed: true,
                    FillRule: PathFillRule.NonZero,
                    Start: new ShapePointSpec(0.20f, 0.20f),
                    Segments:
                    [
                        new ShapeSegmentSpec(ShapeSegmentKind.Line, 0.80f, 0.20f),
                        new ShapeSegmentSpec(ShapeSegmentKind.QuadraticBezier, 0.80f, 0.80f, Control1X: 0.95f, Control1Y: 0.50f),
                        new ShapeSegmentSpec(ShapeSegmentKind.CubicBezier, 0.20f, 0.80f, Control1X: 0.60f, Control1Y: 0.95f, Control2X: 0.40f, Control2Y: 0.95f),
                        new ShapeSegmentSpec(ShapeSegmentKind.Arc, 0.20f, 0.20f, RadiusX: 0.30f, RadiusY: 0.30f, RotationDegrees: 15f, IsLargeArc: true, SweepClockwise: false)
                    ])
            ]);

        string generatedCs = CSharpShapeAspectGenerator.GenerateStandalone(original, "ShapeLib");
        ShapeImportResult imported = CSharpShapeImporter.ImportFromSource(generatedCs, "ComplexBadgeAspect");

        Assert.True(imported.Succeeded, imported.Error);
        Assert.NotNull(imported.Shape);
        CustomShapeSpec shape = imported.Shape!;
        Assert.True(shape.PreserveAspectRatio);
        Assert.Equal(2, shape.EffectiveLayers.Count);

        ShapeLayerSpec ellipse = shape.EffectiveLayers[0];
        Assert.Equal(ShapeLayerKind.Ellipse, ellipse.Kind);
        Assert.Equal(0.10f, ellipse.EllipseX, 3);
        Assert.Equal(0.15f, ellipse.EllipseY, 3);
        Assert.Equal(0.80f, ellipse.EllipseWidth, 3);
        Assert.Equal(0.70f, ellipse.EllipseHeight, 3);
        Assert.Equal(2.5f, ellipse.StrokeWidth, 3);
        Assert.NotNull(ellipse.Fill);
        Assert.NotNull(ellipse.Stroke);

        ShapeLayerSpec path = shape.EffectiveLayers[1];
        Assert.Equal(ShapeLayerKind.Path, path.Kind);
        Assert.True(path.IsClosed);
        Assert.Equal(PathFillRule.NonZero, path.FillRule);
        Assert.Equal(0.20f, path.EffectiveStart.X, 3);
        Assert.Equal(0.20f, path.EffectiveStart.Y, 3);
        Assert.Equal(4, path.EffectiveSegments.Count);
        Assert.Equal(ShapeSegmentKind.Line, path.EffectiveSegments[0].Kind);
        Assert.Equal(ShapeSegmentKind.QuadraticBezier, path.EffectiveSegments[1].Kind);
        Assert.Equal(0.95f, path.EffectiveSegments[1].Control1X, 3);
        Assert.Equal(ShapeSegmentKind.CubicBezier, path.EffectiveSegments[2].Kind);
        Assert.Equal(0.40f, path.EffectiveSegments[2].Control2X, 3);
        Assert.Equal(ShapeSegmentKind.Arc, path.EffectiveSegments[3].Kind);
        Assert.True(path.EffectiveSegments[3].IsLargeArc);
        Assert.False(path.EffectiveSegments[3].SweepClockwise);
    }

    [Fact]
    public void AttachedProjectShape_PreviewsLiveAndCompilesInGeneratedScene()
    {
        CustomShapeSpec star = ShapePresets.CreateStarBadge("star-badge");
        string shapeSource = CSharpShapeAspectGenerator.GenerateStandalone(star, "ProjectShapes");

        byte[] shapeDllBytes = RoslynCompileHarness.CompileToBytes("ProjectShapesAsm", ("StarBadgeAspect.cs", shapeSource));
        using var liveHost = new LiveProjectAssemblyHost();
        Assert.True(liveHost.LoadFromBytes(shapeDllBytes, "in-memory:ProjectShapesAsm"));

        var doc = new SceneDocument
        {
            Name = "BadgeScene",
            Artboard = new ArtboardSpec(320, 200, new DrawColorSpec(0.08f, 0.10f, 0.14f)),
            RootNodes =
            [
                new SceneNode
                {
                    Id = "badge-box",
                    Layout = new LayoutSpec
                    {
                        Width = SizeSpec.Fixed(96),
                        Height = SizeSpec.Fixed(96)
                    },
                    Background = new BackgroundSpec(new DrawColorSpec(0.14f, 0.18f, 0.26f), 8),
                    ProjectShape = new ProjectShapeAttachmentSpec("StarBadgeAspect", "ProjectShapes", "Star Badge")
                }
            ]
        };

        // 1. Live preview renders the compiled PathCommand from StarBadgeAspectRenderer.
        var measurer = new RoslynCompileHarness.StubTextMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        ElementFrame shellFrame = BuildShellFrame(shellAdapter);
        using var composer = new PreviewComposer();

        ElementFrame presented = composer.PresentFrame(shellFrame, doc, measurer, liveAssemblyHost: liveHost);
        Assert.Null(composer.LastError);
        Assert.True(composer.LastLiveAspectCommandCount >= 1);
        Assert.Contains(presented.Commands, c => c is PathCommand);

        // Unloaded falls back to "[Shape] Star Badge" placeholder.
        liveHost.Unload();
        ElementFrame fallback = composer.PresentFrame(shellFrame, doc, measurer, liveAssemblyHost: liveHost);
        Assert.Contains(fallback.Commands.OfType<TextBoxCommand>(), t => t.Text == "[Shape] Star Badge");

        // 2. Generated C# emits using ProjectShapes; and PaintAspects = [new StarBadgeAspect()] and compiles cleanly.
        string sceneCode = CSharpSceneGenerator.Generate(doc, new CodeGenOptions("ConsumerApp", "BadgeScene"));
        Assert.Contains("using ProjectShapes;", sceneCode);
        Assert.Contains("PaintAspects = [new StarBadgeAspect()],", sceneCode);

        using CompiledAssemblyHandle compiled = RoslynCompileHarness.CompileAndLoad(
            "ProjectShapeSceneTest",
            ("StarBadgeAspect.cs", shapeSource),
            ("BadgeScene.cs", sceneCode));

        Type sceneType = compiled.GetRequiredType("ConsumerApp.BadgeScene");
        object sceneInstance = Activator.CreateInstance(sceneType)!;
        var ui = new UiBuilder();
        MethodInfo describe = sceneType.GetMethod("Describe", [typeof(UiBuilder), typeof(ITextLayoutMeasurer)])!;
        describe.Invoke(sceneInstance, [ui, measurer]);
        IReadOnlyList<ElementDescription> roots = ui.Complete();

        Assert.Single(roots);
        Assert.Single(roots[0].Options.PaintAspects);
        Assert.Equal("StarBadgeAspect", roots[0].Options.PaintAspects[0].GetType().Name);
    }

    [Fact]
    public void DesignerScene_ReopensProjectShapeInStudioAndAttachesToSelectedNode()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"sg-shaperoundtrip-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string csprojPath = Path.Combine(tempDir, "ShapeApp.csproj");
            File.WriteAllText(csprojPath, """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net11.0-windows</TargetFramework>
                  </PropertyGroup>
                  <ItemGroup>
                    <ProjectReference Include="..\ScratchGround.Ui\ScratchGround.Ui.csproj" />
                  </ItemGroup>
                </Project>
                """);

            ProjectWorkspace ws = ProjectWorkspaceLoader.LoadFromDirectory(csprojPath);
            ProjectWriteResult writeRes = ProjectWriter.CreateNewShape(ws, ShapePresets.CreateCircleGlyph("pulse-orb"));
            Assert.True(writeRes.Succeeded, writeRes.Error);

            using var scene = new DesignerScene();
            Assert.True(scene.OpenProject(csprojPath));
            Assert.NotEmpty(scene.ProjectWorkspace!.Shapes);

            Assert.True(scene.OpenProjectShapeInStudio(0));
            Assert.True(scene.ShowShapeStudio);
            Assert.Contains(scene.Document.Shapes, s => s.EffectiveLayers.Any(l => l.Kind == ShapeLayerKind.Ellipse));

            scene.NewBlankScene();
            Assert.True(scene.AttachProjectShape(0));
            Assert.NotNull(scene.SelectedNodePath);
            SceneNode? selected = SceneDocumentMutations.FindNodeByPath(scene.Document, scene.SelectedNodePath!);
            Assert.NotNull(selected?.ProjectShape);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private static ElementFrame BuildShellFrame(ClayLayoutAdapter adapter)
    {
        var ui = new UiBuilder();
        using (ui.OpenElement(PreviewComposer.ViewportElementId, new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Grow },
            Background = new ElementBackground(new DrawColor(0.05f, 0.06f, 0.09f))
        })) { }
        return adapter.Arrange(ui.Complete(), 480, 320);
    }
}
