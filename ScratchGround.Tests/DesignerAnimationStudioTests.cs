using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.Animation;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Persistence;
using ScratchGround.Designer.Runtime;
using Xunit;

namespace ScratchGround.Tests;

public sealed class DesignerAnimationStudioTests
{
    [Fact]
    public void KeyframeHelpers_AddUpdateCycleAndRemoveMaintainSortedOrder()
    {
        var track = new AnimationTrackSpec(
            Id: "pop",
            TargetPath: "root/card",
            Kind: AnimationKind.Translate,
            ActiveWhen: null,
            DurationSeconds: 0.4,
            Easing: EasingKind.OutCubic,
            FromX: 0f,
            FromY: 20f,
            ToX: 0f,
            ToY: 0f);

        (AnimationTrackSpec withFirst, int idx1) = AnimationStudioGraph.AddKeyframe(track, 0.4f, 1.15f, EasingKind.OutBack);
        Assert.NotNull(withFirst.Keyframes);
        Assert.Equal(2, withFirst.Keyframes!.Count);
        Assert.Equal(0, idx1);
        Assert.Equal(0.4f, withFirst.Keyframes[0].Progress, 2);
        Assert.Equal(1.0f, withFirst.Keyframes[1].Progress, 2);

        (AnimationTrackSpec moved, int movedIdx) = AnimationStudioGraph.UpdateKeyframe(withFirst, idx1, 0.75f, 0.9f);
        Assert.Equal(0, movedIdx);
        Assert.Equal(0.75f, moved.Keyframes![0].Progress, 2);
        Assert.Equal(0.9f, moved.Keyframes[0].Value, 2);

        AnimationTrackSpec cycled = AnimationStudioGraph.CycleKeyframeEasing(moved, movedIdx);
        Assert.NotEqual(moved.Keyframes[movedIdx].Easing, cycled.Keyframes![movedIdx].Easing);

        AnimationTrackSpec afterRemove1 = AnimationStudioGraph.RemoveKeyframe(cycled, 0);
        Assert.Single(afterRemove1.Keyframes!);
        AnimationTrackSpec afterRemove2 = AnimationStudioGraph.RemoveKeyframe(afterRemove1, 0);
        Assert.Null(afterRemove2.Keyframes);
    }

    [Fact]
    public void AnimationStudioController_DragsKeyframeHandleAndScrubsTimeline()
    {
        var track1 = new AnimationTrackSpec(
            Id: "track-a",
            TargetPath: "root/a",
            Kind: AnimationKind.Translate,
            ActiveWhen: null,
            DurationSeconds: 0.5,
            Easing: EasingKind.OutCubic,
            FromX: 0f,
            FromY: 16f,
            ToX: 0f,
            ToY: 0f,
            Keyframes:
            [
                new KeyframePointSpec(0.5f, 0.8f, EasingKind.OutCubic),
                new KeyframePointSpec(1.0f, 1.0f, EasingKind.OutCubic)
            ]);
        var track2 = track1 with { Id = "track-b", DurationSeconds = 1.0, Keyframes = null };
        SceneDocument doc = SampleScenes.CreateStarterScene() with { Animations = [track1, track2] };

        var controller = new AnimationStudioController
        {
            LastGraphBounds = new DrawRect(100, 100, 220, 120),
            LastTimelineBounds = new DrawRect(100, 240, 220, 60)
        };

        DrawRect plot = AnimationStudioController.GetPlotRect(controller.LastGraphBounds);
        float kf0X = plot.X + plot.Width * 0.5f;
        float kf0Y = AnimationStudioGraph.MapY(plot, 0.8f);

        AnimationStudioPointerResult down = controller.BeginPointer(doc, track1, null, 1.0, kf0X, kf0Y);
        Assert.True(down.Handled);
        Assert.Equal(0, controller.SelectedKeyframeIndex);
        Assert.Equal(0, controller.DraggingKeyframeIndex);

        AnimationStudioPointerResult drag = controller.DragPointer(track1, null, 1.0, plot.X + plot.Width * 0.25f, AnimationStudioGraph.MapY(plot, 1.1f));
        Assert.True(drag.Handled);
        Assert.NotNull(drag.UpdatedTrack);
        Assert.Equal(0.25f, drag.UpdatedTrack!.Keyframes![0].Progress, 2);
        Assert.Equal(1.1f, drag.UpdatedTrack.Keyframes[0].Value, 2);

        controller.EndPointer();
        Assert.False(controller.IsDragging);

        // Clicking row 1 of the multi-track timeline selects track-b and scrubs time
        DrawRect tlPlot = AnimationStudioController.GetTimelinePlotRect(controller.LastTimelineBounds);
        AnimationStudioPointerResult tlHit = controller.BeginPointer(doc, track1, null, 1.0, tlPlot.X + tlPlot.Width * 0.5f, tlPlot.Y + 24f);
        Assert.True(tlHit.Handled);
        Assert.Equal("track-b", tlHit.SelectedTrackId);
        Assert.NotNull(tlHit.NewScrubTimeSeconds);
        Assert.InRange(tlHit.NewScrubTimeSeconds!.Value, 0.45, 0.55);
    }

    [Fact]
    public void BuildTimelineCommands_RendersBuiltInCustomAndSurfaceLanes()
    {
        SceneDocument doc = SampleScenes.CreateStarterScene() with
        {
            SurfaceAnimations = [new SurfaceAnimationSpec("summon", DurationSeconds: 0.4)],
            CustomAnimations =
            [
                new CustomAnimationAttachmentSpec(
                    Id: "custom-pop",
                    TargetPath: "root/card",
                    DeclaringType: "AppAnimations",
                    MemberName: "PopCurve",
                    Namespace: "MyApp.Animations",
                    Kind: "ScalarKeyframeCurve",
                    DurationSeconds: 0.35)
            ]
        };

        IReadOnlyList<DrawCommand> commands = AnimationStudioGraph.BuildTimelineCommands(
            new DrawRect(0, 0, 240, 90),
            doc,
            doc.Animations.FirstOrDefault()?.Id,
            scrubTimeSeconds: 0.15,
            maxDurationSeconds: 0.4);

        Assert.True(commands.Count >= 10);
        Assert.Contains(commands, c => c is PushClipCommand);
        Assert.Contains(commands, c => c is PopClipCommand);
        Assert.Contains(commands, c => c is RoundedRectangleCommand);
    }

    [Fact]
    public void CustomAnimationAttachment_RoundTripsJsonAndGeneratesValidCSharp()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"sg-anim-studio-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string csprojPath = Path.Combine(tempDir, "DemoApp.csproj");
            File.WriteAllText(csprojPath, """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net11.0-windows</TargetFramework>
                    <RootNamespace>DemoApp</RootNamespace>
                  </PropertyGroup>
                  <ItemGroup>
                    <ProjectReference Include="..\ScratchGround.Ui\ScratchGround.Ui.csproj" />
                  </ItemGroup>
                </Project>
                """);

            File.WriteAllText(Path.Combine(tempDir, "AppAnimations.cs"), """
                using ScratchGround;

                namespace DemoApp.Motion;

                public static class AppAnimations
                {
                    [UiAnimation("Pop Curve")]
                    public static readonly ScalarKeyframeCurve PopCurve = new(0f, [new ScalarKeyframe(1f, 1f, Easing.OutBack)]);

                    [UiAnimation("Window Summon")]
                    public static WindowsUiSurfaceAnimation CreateSummon(double startSeconds) =>
                        new(startSeconds, new WindowsUiSurfacePresentation(0, 0, 1, 1, 1, true, true), []);
                }
                """);

            using var scene = new DesignerScene();
            Assert.True(scene.OpenProject(csprojPath));
            Assert.NotNull(scene.ProjectWorkspace);
            Assert.True(scene.ProjectWorkspace!.Animations.Count >= 2);

            Assert.True(scene.AttachProjectAnimation(0));
            Assert.True(scene.AttachProjectAnimation(1));
            Assert.Equal(2, scene.Document.CustomAnimations.Count);

            // JSON round-trip
            string json = SceneJsonSerializer.Serialize(scene.Document);
            SceneLoadResult loadResult = SceneJsonSerializer.Deserialize(json);
            Assert.True(loadResult.Succeeded);
            SceneDocument loaded = loadResult.Document!;
            Assert.Equal(2, loaded.CustomAnimations.Count);

            // Codegen emits usings, fields, and valid C# syntax
            string code = CSharpSceneGenerator.Generate(loaded, new CodeGenOptions { NamespaceName = "DemoApp" });
            Assert.Contains("using DemoApp.Motion;", code);
            Assert.Contains("AppAnimations.PopCurve.Evaluate", code);
            Assert.Contains("AppAnimations.CreateSummon(startTimeSeconds)", code);

            SyntaxTree tree = CSharpSyntaxTree.ParseText(code);
            Diagnostic[] errors = tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
            Assert.Empty(errors);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
