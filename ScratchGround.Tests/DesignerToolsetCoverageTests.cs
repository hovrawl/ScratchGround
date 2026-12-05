using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.Animation;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Persistence;
using ScratchGround.Designer.Preview;
using ScratchGround.Designer.Runtime;

namespace ScratchGround.Tests;

public sealed class DesignerToolsetCoverageTests
{
    [Fact]
    public void EditableTextAndImageSpecsRenderPlaceholdersAndRoundTripJson()
    {
        SceneDocument doc = new()
        {
            Name = "AspectsScene",
            RootNodes =
            [
                new SceneNode
                {
                    Id = "root",
                    Layout = new LayoutSpec { Direction = ElementDirection.Column, Width = SizeSpec.Grow, Height = SizeSpec.Grow, Padding = 12, Gap = 8 },
                    Children =
                    [
                        new SceneNode
                        {
                            Id = "email-input",
                            Layout = new LayoutSpec { Width = SizeSpec.Fixed(220), Height = SizeSpec.Fixed(32), Padding = 6 },
                            Background = new BackgroundSpec(new DrawColorSpec(0.06f, 0.08f, 0.12f), 6),
                            EditableText = new EditableTextSpec(Placeholder: "user@example.com")
                        },
                        new SceneNode
                        {
                            Id = "hero-image",
                            Layout = new LayoutSpec { Width = SizeSpec.Fixed(180), Height = SizeSpec.Fixed(100) },
                            Image = new ImageSpec(SourcePath: "assets/banner.png", Radius: 8f, PlaceholderLabel: "Banner")
                        }
                    ]
                }
            ]
        };

        string json = SceneJsonSerializer.Serialize(doc);
        SceneLoadResult loaded = SceneJsonSerializer.Deserialize(json);
        Assert.True(loaded.Succeeded);
        Assert.Equal("user@example.com", loaded.Document!.RootNodes[0].Children[0].EditableText?.Placeholder);
        Assert.Equal("assets/banner.png", loaded.Document.RootNodes[0].Children[1].Image?.SourcePath);

        var measurer = new StubMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        using var scene = new DesignerScene(initialDocument: loaded.Document);
        ElementFrame shellFrame = shellAdapter.Arrange(scene.Describe(false, measurer), 1280, 780);
        ElementFrame presented = scene.PresentFrame(shellFrame);

        Assert.Null(scene.PreviewComposer.LastError);
        Assert.Contains(presented.Commands, cmd => cmd is TextBoxCommand { Text: "user@example.com" });
        Assert.Contains(presented.Commands, cmd => cmd is TextBoxCommand { Text: "banner.png" });
        // Caret line + image placeholder cross lines
        Assert.True(presented.Commands.Count(cmd => cmd is LineSegmentCommand) >= 3);
    }

    [Fact]
    public void BuiltInHoverAndPressedStatesResolvePerElementPath()
    {
        var normalBg = new BackgroundSpec(new DrawColorSpec(0.1f, 0.1f, 0.1f));
        var hoverBg = new BackgroundSpec(new DrawColorSpec(0.3f, 0.5f, 0.8f));
        var pressBg = new BackgroundSpec(new DrawColorSpec(0.9f, 0.2f, 0.2f));

        SceneNode button = new()
        {
            Id = "cta",
            Background = normalBg,
            Overrides =
            [
                new NodeStateOverride(new StateCondition(PreviewRuntimeState.HoverStateName, "true"), Background: hoverBg),
                new NodeStateOverride(new StateCondition(PreviewRuntimeState.PressedStateName, "true"), Background: pressBg)
            ]
        };

        var runtime = new PreviewRuntimeState();
        Assert.Equal(normalBg, runtime.ResolveNode(button, "root/cta").Background);

        runtime.HoveredElementPath = "root/cta";
        Assert.Equal(hoverBg, runtime.ResolveNode(button, "root/cta").Background);
        Assert.Equal(normalBg, runtime.ResolveNode(button, "root/other").Background);

        runtime.PressedElementPath = "root/cta";
        Assert.Equal(pressBg, runtime.ResolveNode(button, "root/cta").Background);
    }

    [Fact]
    public void KeyframeCurveAndSurfaceAnimationEvaluateAndPreviewOnArtboard()
    {
        AnimationTrackSpec track = new(
            Id: "bounce-slide",
            TargetPath: "root",
            Kind: AnimationKind.Translate,
            ActiveWhen: null,
            DurationSeconds: 0.4,
            Easing: EasingKind.Linear,
            FromX: 0f,
            FromY: 0f,
            ToX: 100f,
            ToY: 0f,
            Keyframes:
            [
                new KeyframePointSpec(0.5f, 1.2f, EasingKind.Linear),
                new KeyframePointSpec(1.0f, 1.0f, EasingKind.Linear)
            ]);

        SurfaceAnimationSpec surface = new(
            Id: "summon",
            DurationSeconds: 0.4,
            Easing: EasingKind.OutCubic,
            FromOffsetX: 0f,
            FromOffsetY: 20f,
            FromScaleX: 0.8f,
            FromScaleY: 0.8f,
            FromOpacity: 0f);

        SceneDocument doc = SampleScenes.CreateStarterScene() with
        {
            Animations = [track],
            SurfaceAnimations = [surface]
        };

        ScalarKeyframeCurve? curve = PreviewAnimationEngine.BuildKeyframeCurve(track);
        Assert.NotNull(curve);
        Assert.Equal(1.2f, curve!.Evaluate(0.5f), precision: 3);

        var engine = new PreviewAnimationEngine();
        engine.SetScrubTime(0.2, doc);
        (float ox, _, _, _) = engine.SampleTrack(track);
        Assert.Equal(120f, ox, precision: 2);

        WindowsUiSurfaceAnimation builtSurface = PreviewAnimationEngine.BuildSurfaceAnimation(surface);
        Assert.Equal(0.4, builtSurface.DurationSeconds, precision: 4);
        Assert.Equal(0.8f, builtSurface.Evaluate(0.0).ScaleX, precision: 3);
        Assert.Equal(1.0f, builtSurface.Evaluate(0.4).ScaleX, precision: 3);

        var measurer = new StubMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        using var scene = new DesignerScene(initialDocument: doc);
        scene.Activate("studio-toggle");
        scene.AnimationEngine.SetScrubTime(0.0, doc);

        ElementFrame shellFrame = shellAdapter.Arrange(scene.Describe(false, measurer), 1280, 780);
        ElementFrame presented = scene.PresentFrame(shellFrame);

        Assert.NotNull(scene.PreviewComposer.LastSurfacePresentation);
        Assert.Equal(0.8f, scene.PreviewComposer.LastSurfacePresentation!.ScaleX, precision: 3);
        // Animation Studio curve graph should have spliced line segments into the frame
        Assert.Contains(presented.Commands, cmd => cmd is LineSegmentCommand);
        Assert.Equal(presented.Commands.Count, presented.CommandSources.Count);
    }

    [Fact]
    public void CodeGenEmitsValidSyntaxForKeyframesSurfaceAnimationsAndPointerStates()
    {
        SceneDocument doc = new()
        {
            Name = "FullToolset",
            RootNodes =
            [
                new SceneNode
                {
                    Id = "root",
                    Layout = new LayoutSpec { Width = SizeSpec.Grow, Height = SizeSpec.Grow },
                    EditableText = new EditableTextSpec(Placeholder: "Search..."),
                    Image = new ImageSpec(SourcePath: "logo.png"),
                    Overrides =
                    [
                        new NodeStateOverride(new StateCondition("$hover", "true"), Background: new BackgroundSpec(new DrawColorSpec(0.2f, 0.3f, 0.5f)))
                    ]
                }
            ],
            Animations =
            [
                new AnimationTrackSpec(
                    "slide",
                    "root",
                    AnimationKind.Translate,
                    null,
                    0.3,
                    EasingKind.OutCubic,
                    0f, 10f, 0f, 0f,
                    Keyframes: [new KeyframePointSpec(0.5f, 1.1f, EasingKind.OutBack), new KeyframePointSpec(1f, 1f, EasingKind.OutCubic)])
            ],
            SurfaceAnimations = [new SurfaceAnimationSpec("summon")]
        };

        string code = CSharpSceneGenerator.Generate(doc, new CodeGenOptions("MyApp", "FullToolset", IncludeWindowWrapper: true));

        Assert.Contains("HoveredElementId", code, StringComparison.Ordinal);
        Assert.Contains("ScalarKeyframeCurve", code, StringComparison.Ordinal);
        Assert.Contains("CreateSurfaceAnimation_summon", code, StringComparison.Ordinal);
        Assert.Contains("WindowsUiSurfaceAnimation", code, StringComparison.Ordinal);

        SyntaxTree tree = CSharpSyntaxTree.ParseText(code);
        List<Diagnostic> errors = tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.Empty(errors);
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
