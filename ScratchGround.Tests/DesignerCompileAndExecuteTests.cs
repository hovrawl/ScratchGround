using System.Reflection;
using ScratchGround;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Project;
using Xunit;

namespace ScratchGround.Tests;

public sealed class DesignerCompileAndExecuteTests
{
    [Fact]
    public void StarterSceneWithWindowWrapper_CompilesAndArrangesViaClay()
    {
        SceneDocument doc = SampleScenes.CreateStarterScene();
        string source = CSharpSceneGenerator.Generate(doc, new CodeGenOptions
        {
            NamespaceName = "CompiledDemo",
            ClassName = "StarterScene",
            IncludeWindowWrapper = true
        });

        using CompiledAssemblyHandle handle = RoslynCompileHarness.CompileAndLoad(
            "StarterCompileTest",
            ("StarterScene.cs", source));

        Type sceneType = handle.GetRequiredType("CompiledDemo.StarterScene");
        Type windowType = handle.GetRequiredType("CompiledDemo.StarterSceneWindow");
        Assert.True(typeof(WindowsUiWindow).IsAssignableFrom(windowType));

        object scene = Activator.CreateInstance(sceneType)!;
        var measurer = new RoslynCompileHarness.StubTextMeasurer();
        var elements = InvokeDescribe(sceneType, scene, measurer);
        Assert.NotEmpty(elements);

        using var clay = new ClayLayoutAdapter(measurer);
        ElementFrame frame = clay.Arrange(elements, doc.Artboard.Width, doc.Artboard.Height);
        Assert.NotEmpty(frame.Elements);
        Assert.NotEmpty(frame.Commands);

        bool changed = (bool)sceneType.GetMethod("Activate", [typeof(string), typeof(double)])!.Invoke(scene, ["toggle-menu", 0.0])!;
        Assert.True(changed);
        sceneType.GetMethod("AdvanceAnimations")!.Invoke(scene, [0.15]);
        var presented = (ElementFrame)sceneType.GetMethod("PresentFrame")!.Invoke(scene, [frame])!;
        Assert.NotEmpty(presented.Commands);
    }

    [Fact]
    public void PartialSplitScene_CompilesWithUserCompanionAndRunsHooks()
    {
        SceneDocument doc = SampleScenes.CreateStarterScene();
        GeneratedCodeBundle bundle = CSharpSceneGenerator.GenerateBundle(doc, new CodeGenOptions
        {
            NamespaceName = "PartialDemo",
            ClassName = "DashboardScene",
            UsePartialSplit = true,
            IncludeWindowWrapper = true
        });

        Assert.NotNull(bundle.CompanionFileName);
        Assert.NotNull(bundle.CompanionCode);

        // Replace companion with user-authored hook implementation to verify partial split extensibility.
        string customCompanion = """
            using ScratchGround;

            namespace PartialDemo;

            public sealed partial class DashboardScene
            {
                public bool InitializeRan { get; private set; }
                public string? LastAction { get; private set; }

                partial void OnInitialize()
                {
                    InitializeRan = true;
                }

                partial void OnAfterActivate(string? action, ref bool changed)
                {
                    LastAction = action;
                    if (action == "custom-ping")
                    {
                        changed = true;
                    }
                }
            }
            """;

        using CompiledAssemblyHandle handle = RoslynCompileHarness.CompileAndLoad(
            "PartialSplitCompileTest",
            (bundle.PrimaryFileName, bundle.PrimaryCode),
            (bundle.CompanionFileName!, customCompanion));

        Type sceneType = handle.GetRequiredType("PartialDemo.DashboardScene");
        object scene = Activator.CreateInstance(sceneType)!;
        Assert.True((bool)sceneType.GetProperty("InitializeRan")!.GetValue(scene)!);

        bool changed = (bool)sceneType.GetMethod("Activate", [typeof(string), typeof(double)])!.Invoke(scene, ["custom-ping", 0.0])!;
        Assert.True(changed);
        Assert.Equal("custom-ping", (string?)sceneType.GetProperty("LastAction")!.GetValue(scene));

        var measurer = new RoslynCompileHarness.StubTextMeasurer();
        var elements = InvokeDescribe(sceneType, scene, measurer);
        using var clay = new ClayLayoutAdapter(measurer);
        ElementFrame frame = clay.Arrange(elements, 640, 420);
        Assert.NotEmpty(frame.Elements);
    }

    [Fact]
    public void DomainModelBoundScene_CompilesAgainstRealRecordAndRendersLiveModelValues()
    {
        const string modelSource = """
            using ScratchGround;

            namespace ModelDemo.Domain;

            public enum ServerMode
            {
                Idle,
                Running
            }

            [UiModel("Server Status")]
            public sealed record ServerModel(string Title, bool IsHealthy, ServerMode Mode);
            """;

        var modelSchema = new ProjectModelDescriptor(
            Name: "ServerModel",
            Namespace: "ModelDemo.Domain",
            FullName: "ModelDemo.Domain.ServerModel",
            FilePath: "ServerModel.cs",
            IsRecord: true,
            IsEnum: false,
            IsAttributeMarked: true,
            Properties:
            [
                new ProjectModelProperty("Title", "string", false, ModelPropertyKind.String, Array.Empty<string>(), "Demo"),
                new ProjectModelProperty("IsHealthy", "bool", false, ModelPropertyKind.Bool, Array.Empty<string>(), "true"),
                new ProjectModelProperty("Mode", "ServerMode", false, ModelPropertyKind.Enum, ["Idle", "Running"], "Running")
            ],
            EnumValues: Array.Empty<string>());

        var doc = new SceneDocument
        {
            Name = "StatusPanel",
            ModelBinding = new SceneModelBindingSpec("ServerModel", "ModelDemo.Domain", "Model"),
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
                            Id = "title",
                            Layout = new LayoutSpec { Width = SizeSpec.Fit, Height = SizeSpec.Fit },
                            Text = new TextSpec("Fallback"),
                            TextBindingProperty = "Title"
                        },
                        new SceneNode
                        {
                            Id = "healthy-badge",
                            Layout = new LayoutSpec { Width = SizeSpec.Fixed(80), Height = SizeSpec.Fixed(24) },
                            VisibleWhen = new StateCondition("$model.IsHealthy", "true"),
                            Text = new TextSpec("OK")
                        },
                        new SceneNode
                        {
                            Id = "running-badge",
                            Layout = new LayoutSpec { Width = SizeSpec.Fixed(90), Height = SizeSpec.Fixed(24) },
                            VisibleWhen = new StateCondition("$model.Mode", "Running"),
                            Text = new TextSpec("LIVE")
                        }
                    ]
                }
            ]
        };

        string sceneSource = CSharpSceneGenerator.Generate(doc, new CodeGenOptions
        {
            NamespaceName = "ModelDemo.Ui",
            ClassName = "StatusPanelScene",
            ModelSchema = modelSchema
        });

        using CompiledAssemblyHandle handle = RoslynCompileHarness.CompileAndLoad(
            "ModelBindingCompileTest",
            ("ServerModel.cs", modelSource),
            ("StatusPanelScene.cs", sceneSource));

        Type modeType = handle.GetRequiredType("ModelDemo.Domain.ServerMode");
        Type modelType = handle.GetRequiredType("ModelDemo.Domain.ServerModel");
        Type sceneType = handle.GetRequiredType("ModelDemo.Ui.StatusPanelScene");

        object runningEnum = Enum.Parse(modeType, "Running");
        object model = Activator.CreateInstance(modelType, "Prod-EU-1", true, runningEnum)!;
        object scene = Activator.CreateInstance(sceneType)!;
        sceneType.GetProperty("Model")!.SetValue(scene, model);

        var measurer = new RoslynCompileHarness.StubTextMeasurer();
        var elements = InvokeDescribe(sceneType, scene, measurer);
        using var clay = new ClayLayoutAdapter(measurer);
        ElementFrame frame = clay.Arrange(elements, 400, 300);

        ArrangedElement? titleEl = frame.Elements.FirstOrDefault(e => e.Id == "title");
        Assert.NotNull(titleEl);
        Assert.Equal("Prod-EU-1", titleEl!.Options.Text?.Content);
        Assert.Contains(frame.Elements, e => e.Id == "healthy-badge");
        Assert.Contains(frame.Elements, e => e.Id == "running-badge");
    }

    [Fact]
    public void CustomShapeAndAspectRenderer_CompilesAndEmitsVectorDrawCommands()
    {
        CustomShapeSpec badge = ShapePresets.CreateStarBadge("star-badge");
        CustomShapeSpec circle = ShapePresets.CreateCircleGlyph("circle-glyph");
        var doc = new SceneDocument
        {
            Name = "VectorShowcase",
            Shapes = [badge, circle],
            RootNodes =
            [
                new SceneNode
                {
                    Id = "root",
                    Layout = new LayoutSpec { Direction = ElementDirection.Row, Width = SizeSpec.Grow, Height = SizeSpec.Grow, Gap = 8 },
                    Children =
                    [
                        new SceneNode
                        {
                            Id = "star-box",
                            Layout = new LayoutSpec { Width = SizeSpec.Fixed(64), Height = SizeSpec.Fixed(64) },
                            ShapeId = "star-badge"
                        },
                        new SceneNode
                        {
                            Id = "oval-box",
                            Layout = new LayoutSpec { Width = SizeSpec.Fixed(64), Height = SizeSpec.Fixed(64) },
                            ShapeId = "circle-glyph"
                        }
                    ]
                }
            ]
        };

        string sceneSource = CSharpSceneGenerator.Generate(doc, new CodeGenOptions
        {
            NamespaceName = "ShapeDemo",
            ClassName = "VectorShowcaseScene"
        });

        using CompiledAssemblyHandle handle = RoslynCompileHarness.CompileAndLoad(
            "ShapeCompileTest",
            ("VectorShowcaseScene.cs", sceneSource));

        Type sceneType = handle.GetRequiredType("ShapeDemo.VectorShowcaseScene");
        Type rendererType = handle.GetRequiredType("ShapeDemo.VectorShowcaseSceneAspectRenderer");

        object scene = Activator.CreateInstance(sceneType)!;
        var aspectRenderer = (ElementAspectRenderer)Activator.CreateInstance(rendererType)!;

        var measurer = new RoslynCompileHarness.StubTextMeasurer();
        var elements = InvokeDescribe(sceneType, scene, measurer);
        using var clay = new ClayLayoutAdapter(measurer, aspectRenderer);
        ElementFrame frame = clay.Arrange(elements, 300, 120);

        Assert.Contains(frame.Commands, c => c is PathCommand);
        Assert.Contains(frame.Commands, c => c is EllipseCommand);
    }

    [Fact]
    public void WidgetInvocationScene_CompilesAgainstRealUiWidgetAndRendersIt()
    {
        const string widgetSource = """
            using ScratchGround;

            namespace WidgetDemo.Controls;

            public static class DemoWidgets
            {
                [UiWidget("Status Pill", Category = "Indicators")]
                public static void StatusPill(UiBuilder ui, string id, string label = "Ready")
                {
                    using (ui.OpenElement(id, new ElementOptions
                    {
                        Layout = new ElementLayout { Width = ElementSize.Fixed(120), Height = ElementSize.Fixed(28) },
                        Background = new ElementBackground(new DrawColor(0.2f, 0.5f, 0.3f), 6f),
                        Text = new ElementText(label, new TextStyle("Segoe UI", 13), new DrawColor(1f, 1f, 1f))
                    })) { }
                }
            }
            """;

        var doc = new SceneDocument
        {
            Name = "WidgetHost",
            RootNodes =
            [
                new SceneNode
                {
                    Id = "root",
                    Layout = new LayoutSpec { Direction = ElementDirection.Column, Width = SizeSpec.Grow, Height = SizeSpec.Grow },
                    Children =
                    [
                        new SceneNode
                        {
                            Id = "pill-1",
                            Widget = new WidgetInvocationSpec(
                                DeclaringType: "DemoWidgets",
                                MethodName: "StatusPill",
                                Namespace: "WidgetDemo.Controls",
                                DisplayName: "Status Pill",
                                AcceptsUiBuilder: true,
                                AcceptsId: true,
                                Arguments: new Dictionary<string, string> { ["label"] = "\"Online\"" })
                        }
                    ]
                }
            ]
        };

        string sceneSource = CSharpSceneGenerator.Generate(doc, new CodeGenOptions
        {
            NamespaceName = "WidgetDemo.Scenes",
            ClassName = "WidgetHostScene"
        });

        using CompiledAssemblyHandle handle = RoslynCompileHarness.CompileAndLoad(
            "WidgetCompileTest",
            ("DemoWidgets.cs", widgetSource),
            ("WidgetHostScene.cs", sceneSource));

        Type sceneType = handle.GetRequiredType("WidgetDemo.Scenes.WidgetHostScene");
        object scene = Activator.CreateInstance(sceneType)!;
        var measurer = new RoslynCompileHarness.StubTextMeasurer();
        var elements = InvokeDescribe(sceneType, scene, measurer);

        using var clay = new ClayLayoutAdapter(measurer);
        ElementFrame frame = clay.Arrange(elements, 320, 120);
        ArrangedElement? pill = frame.Elements.FirstOrDefault(e => e.Id == "pill-1");
        Assert.NotNull(pill);
        Assert.Equal("Online", pill!.Options.Text?.Content);
    }

    [Fact]
    public void AnimationsAndCustomUiAnimation_CompileAdvanceAndTransformFrame()
    {
        const string animSource = """
            using ScratchGround;

            namespace MotionDemo.Effects;

            public static class MotionEffects
            {
                [UiAnimation("Pop Curve")]
                public static readonly ScalarKeyframeCurve PopCurve = new(0f,
                [
                    new ScalarKeyframe(0.5f, 1.15f, t => Easing.OutBack(t)),
                    new ScalarKeyframe(1.0f, 1.0f, Easing.OutCubic)
                ]);

                [UiAnimation("Window Summon")]
                public static WindowsUiSurfaceAnimation CreateSummon(double startSeconds)
                {
                    var p = new WindowsUiSurfacePresentation(0, 0, 1, 1, 1, isVisible: true, acceptsInput: true);
                    var t = new WindowsUiAnimationTrack([new(0.0, 0f), new(0.2, 0f)]);
                    var one = new WindowsUiAnimationTrack([new(0.0, 1f), new(0.2, 1f)]);
                    return new WindowsUiSurfaceAnimation(startSeconds, p, p, t, t, one, one, one);
                }
            }
            """;

        var doc = new SceneDocument
        {
            Name = "MotionView",
            States = [new SceneStateVariable("expanded", StateValueKind.Bool, "false", ["false", "true"])],
            Rules = [new InteractionRule("toggle", "expanded", StateMutationKind.Toggle)],
            Animations =
            [
                new AnimationTrackSpec(
                    Id: "slide-card",
                    TargetPath: "root/card",
                    Kind: AnimationKind.Translate,
                    ActiveWhen: new StateCondition("expanded", "true"),
                    DurationSeconds: 0.4,
                    Easing: EasingKind.OutCubic,
                    FromX: 0f,
                    FromY: 0f,
                    ToX: 40f,
                    ToY: 0f,
                    Keyframes:
                    [
                        new KeyframePointSpec(0.5f, 0.8f, EasingKind.OutBack),
                        new KeyframePointSpec(1.0f, 1.0f, EasingKind.OutCubic)
                    ])
            ],
            SurfaceAnimations = [new SurfaceAnimationSpec("summon-card", DurationSeconds: 0.3)],
            CustomAnimations =
            [
                new CustomAnimationAttachmentSpec(
                    Id: "pop-badge",
                    TargetPath: "root/badge",
                    DeclaringType: "MotionEffects",
                    MemberName: "PopCurve",
                    Namespace: "MotionDemo.Effects",
                    Kind: "KeyframeCurve",
                    ActiveWhen: new StateCondition("expanded", "true"),
                    DurationSeconds: 0.4,
                    FromX: 0f,
                    FromY: 0f,
                    ToX: 0f,
                    ToY: 20f),
                new CustomAnimationAttachmentSpec(
                    Id: "win-summon",
                    TargetPath: "$window",
                    DeclaringType: "MotionEffects",
                    MemberName: "CreateSummon",
                    Namespace: "MotionDemo.Effects",
                    Kind: "Surface")
            ],
            RootNodes =
            [
                new SceneNode
                {
                    Id = "root",
                    Layout = new LayoutSpec { Direction = ElementDirection.Column, Width = SizeSpec.Grow, Height = SizeSpec.Grow },
                    Children =
                    [
                        new SceneNode { Id = "card", Layout = new LayoutSpec { Width = SizeSpec.Fixed(120), Height = SizeSpec.Fixed(60) } },
                        new SceneNode { Id = "badge", Layout = new LayoutSpec { Width = SizeSpec.Fixed(80), Height = SizeSpec.Fixed(30) } }
                    ]
                }
            ]
        };

        string sceneSource = CSharpSceneGenerator.Generate(doc, new CodeGenOptions
        {
            NamespaceName = "MotionDemo.Scenes",
            ClassName = "MotionViewScene"
        });

        using CompiledAssemblyHandle handle = RoslynCompileHarness.CompileAndLoad(
            "MotionCompileTest",
            ("MotionEffects.cs", animSource),
            ("MotionViewScene.cs", sceneSource));

        Type sceneType = handle.GetRequiredType("MotionDemo.Scenes.MotionViewScene");
        object scene = Activator.CreateInstance(sceneType)!;
        var measurer = new RoslynCompileHarness.StubTextMeasurer();
        var elements = InvokeDescribe(sceneType, scene, measurer);
        using var clay = new ClayLayoutAdapter(measurer);
        ElementFrame restFrame = clay.Arrange(elements, 320, 200);
        float restCardX = restFrame.Elements.First(e => e.Id == "card").Bounds.X;
        float restBadgeY = restFrame.Elements.First(e => e.Id == "badge").Bounds.Y;

        Assert.False((bool)sceneType.GetProperty("HasActiveAnimations")!.GetValue(scene)!);
        Assert.True((bool)sceneType.GetMethod("Activate", [typeof(string), typeof(double)])!.Invoke(scene, ["toggle", 0.0])!);
        Assert.True((bool)sceneType.GetProperty("HasActiveAnimations")!.GetValue(scene)!);

        sceneType.GetMethod("AdvanceAnimations")!.Invoke(scene, [0.4]);
        Assert.False((bool)sceneType.GetProperty("HasActiveAnimations")!.GetValue(scene)!);

        var movedFrame = (ElementFrame)sceneType.GetMethod("PresentFrame")!.Invoke(scene, [restFrame])!;
        float movedCardX = movedFrame.Elements.First(e => e.Id == "card").Bounds.X;
        float movedBadgeY = movedFrame.Elements.First(e => e.Id == "badge").Bounds.Y;

        Assert.Equal(restCardX + 40f, movedCardX, 1);
        Assert.Equal(restBadgeY + 20f, movedBadgeY, 1);

        // Verify both built-in and custom surface animation factories return valid WindowsUiSurfaceAnimation instances
        MethodInfo builtInSurf = sceneType.GetMethod("CreateSurfaceAnimation_summonCard")!;
        Assert.IsType<WindowsUiSurfaceAnimation>(builtInSurf.Invoke(null, [0.0]));

        MethodInfo customSurf = sceneType.GetMethod("CreateCustomSurface_WinSummon")!;
        Assert.IsType<WindowsUiSurfaceAnimation>(customSurf.Invoke(null, [0.0]));
    }

    [Fact]
    public void DirectAstRewrite_ProducesCompilableAndExecutableScene()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"sg-ast-compile-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string csprojPath = Path.Combine(tempDir, "AstApp.csproj");
            File.WriteAllText(csprojPath, """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net11.0-windows</TargetFramework>
                    <RootNamespace>AstApp</RootNamespace>
                  </PropertyGroup>
                  <ItemGroup>
                    <ProjectReference Include="..\ScratchGround.Ui\ScratchGround.Ui.csproj" />
                  </ItemGroup>
                </Project>
                """);

            string scenePath = Path.Combine(tempDir, "HandWrittenScene.cs");
            File.WriteAllText(scenePath, """
                using ScratchGround;

                namespace AstApp;

                public sealed class HandWrittenScene
                {
                    public string CustomHelper() => "preserved";

                    public IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout)
                    {
                        var ui = new UiBuilder();
                        using (ui.OpenElement("old-root", new ElementOptions
                        {
                            Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Grow }
                        })) { }
                        return ui.Complete();
                    }
                }
                """);

            ProjectWorkspace ws = ProjectWorkspaceLoader.LoadFromProjectFile(csprojPath);
            ProjectSceneDescriptor targetScene = ws.FindScene("HandWrittenScene")!;

            var editedDoc = new SceneDocument
            {
                Name = "HandWrittenScene",
                RootNodes =
                [
                    new SceneNode
                    {
                        Id = "rewritten-root",
                        Layout = new LayoutSpec { Direction = ElementDirection.Column, Width = SizeSpec.Grow, Height = SizeSpec.Grow, Padding = 8 },
                        Children =
                        [
                            new SceneNode
                            {
                                Id = "rewritten-label",
                                Layout = new LayoutSpec { Width = SizeSpec.Fit, Height = SizeSpec.Fit },
                                Text = new TextSpec("Hello From Direct AST")
                            }
                        ]
                    }
                ]
            };

            ProjectWriteResult writeResult = ProjectWriter.SaveSceneToProject(
                ws,
                editedDoc,
                targetScene,
                ProjectWriteBackMode.DirectAstRewrite);
            Assert.True(writeResult.Succeeded, writeResult.Message);

            string rewrittenSource = File.ReadAllText(scenePath);
            using CompiledAssemblyHandle handle = RoslynCompileHarness.CompileAndLoad(
                "DirectAstCompileTest",
                ("HandWrittenScene.cs", rewrittenSource));

            Type sceneType = handle.GetRequiredType("AstApp.HandWrittenScene");
            object scene = Activator.CreateInstance(sceneType)!;
            Assert.Equal("preserved", (string?)sceneType.GetMethod("CustomHelper")!.Invoke(scene, null));

            var measurer = new RoslynCompileHarness.StubTextMeasurer();
            var elements = InvokeDescribe(sceneType, scene, measurer);
            using var clay = new ClayLayoutAdapter(measurer);
            ElementFrame frame = clay.Arrange(elements, 320, 160);

            ArrangedElement? label = frame.Elements.FirstOrDefault(e => e.Id == "rewritten-label");
            Assert.NotNull(label);
            Assert.Equal("Hello From Direct AST", label!.Options.Text?.Content);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private static IReadOnlyList<ElementDescription> InvokeDescribe(
        Type sceneType,
        object scene,
        ITextLayoutMeasurer measurer)
    {
        if (sceneType.GetMethod("Describe", [typeof(UiBuilder), typeof(ITextLayoutMeasurer)]) is { } withBuilder)
        {
            var ui = new UiBuilder();
            withBuilder.Invoke(scene, [ui, measurer]);
            return ui.Complete();
        }

        return (IReadOnlyList<ElementDescription>)sceneType
            .GetMethod("Describe", [typeof(ITextLayoutMeasurer)])!
            .Invoke(scene, [measurer])!;
    }
}
