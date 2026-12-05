using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Preview;
using ScratchGround.Designer.Project;
using ScratchGround.Designer.Runtime;
using Xunit;

namespace ScratchGround.Tests;

public sealed class DesignerLivePreviewAndWatcherTests
{
    private const string SampleLiveLibrarySource = """
        using ScratchGround;

        namespace LivePreviewApp;

        [UiShape("Glow Ring")]
        public sealed record GlowRingAspect(DrawColor RingColor) : IElementPaintAspect
        {
            public GlowRingAspect() : this(new DrawColor(0.20f, 0.90f, 0.60f)) { }
        }

        public sealed class LiveAspectRenderer : ElementAspectRenderer
        {
            public override IReadOnlyList<DrawCommand> CreateOverlayCommands(ArrangedElement element)
            {
                foreach (IElementPaintAspect aspect in element.Options.PaintAspects)
                {
                    if (aspect is GlowRingAspect ring)
                    {
                        return [new EllipseCommand(element.Bounds, Fill: null, Stroke: ring.RingColor, StrokeWidth: 2f)];
                    }
                }

                return base.CreateOverlayCommands(element);
            }
        }

        public static class LiveWidgets
        {
            [UiWidget("Status Pill", Category = "Indicators")]
            public static void StatusPill(UiBuilder ui, string id, string text = "Ready", int count = 3)
            {
                using (ui.OpenElement(id, new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Row, Padding: 8, Gap: 6)
                    {
                        Width = ElementSize.Fixed(180),
                        Height = ElementSize.Fixed(36)
                    },
                    Background = new ElementBackground(new DrawColor(0.14f, 0.24f, 0.38f), 8),
                    PaintAspects = [new GlowRingAspect()]
                }))
                {
                    using (ui.OpenElement("label", new ElementOptions
                    {
                        Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fit },
                        Text = new ElementText($"{text} ({count})", new TextStyle("Segoe UI", 13, 600), new DrawColor(0.95f, 0.98f, 1.0f))
                    })) { }
                }
            }
        }
        """;

    [Fact]
    public void LiveProjectAssemblyHost_ExecutesCompiledWidgetAndCustomAspectRendererInPreview()
    {
        byte[] peBytes = RoslynCompileHarness.CompileToBytes("LivePreviewApp", ("LiveWidgets.cs", SampleLiveLibrarySource));
        using var liveHost = new LiveProjectAssemblyHost();
        Assert.True(liveHost.LoadFromBytes(peBytes, "in-memory:LivePreviewApp"));
        Assert.True(liveHost.IsLoaded);
        Assert.Equal(1, liveHost.DiscoveredRendererCount);

        var widgetNode = new SceneNode
        {
            Id = "status-pill",
            Layout = new LayoutSpec
            {
                Width = SizeSpec.Fixed(180),
                Height = SizeSpec.Fixed(36)
            },
            Widget = new WidgetInvocationSpec(
                DeclaringType: "LiveWidgets",
                MethodName: "StatusPill",
                Namespace: "LivePreviewApp",
                DisplayName: "Status Pill",
                Arguments: new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["text"] = "Online",
                    ["count"] = "7"
                })
        };

        var doc = new SceneDocument
        {
            Name = "LiveWidgetScene",
            Artboard = new ArtboardSpec(400, 200, new DrawColorSpec(0.08f, 0.10f, 0.14f)),
            RootNodes =
            [
                new SceneNode
                {
                    Id = "root",
                    Layout = new LayoutSpec
                    {
                        Direction = ElementDirection.Column,
                        Padding = 12,
                        Gap = 8,
                        Width = SizeSpec.Grow,
                        Height = SizeSpec.Grow
                    },
                    Children = [widgetNode]
                }
            ]
        };

        var measurer = new RoslynCompileHarness.StubTextMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        ElementFrame shellFrame = BuildShellFrame(shellAdapter);
        using var composer = new PreviewComposer();

        ElementFrame presented = composer.PresentFrame(
            shellFrame,
            doc,
            measurer,
            liveAssemblyHost: liveHost);

        Assert.Null(composer.LastError);
        Assert.Equal(1, composer.LastLiveWidgetCount);
        Assert.True(composer.LastLiveAspectCommandCount >= 1);

        // Live widget text rendered ("Online (7)") instead of "[Widget] Status Pill" placeholder.
        Assert.Contains(presented.Commands.OfType<TextBoxCommand>(), t => t.Text == "Online (7)");
        Assert.DoesNotContain(presented.Commands.OfType<TextBoxCommand>(), t => t.Text.StartsWith("[Widget]", StringComparison.Ordinal));
        // Custom ElementAspectRenderer emitted the EllipseCommand for GlowRingAspect.
        Assert.Contains(presented.Commands, c => c is EllipseCommand);

        // Unloading falls back cleanly to the static placeholder.
        liveHost.Unload();
        ElementFrame fallback = composer.PresentFrame(shellFrame, doc, measurer, liveAssemblyHost: liveHost);
        Assert.Equal(0, composer.LastLiveWidgetCount);
        Assert.Contains(fallback.Commands.OfType<TextBoxCommand>(), t => t.Text == "[Widget] Status Pill");
    }

    [Fact]
    public void LiveProjectAssemblyHost_ShadowCopiesDllWithoutLockingFileOnDisk()
    {
        byte[] peBytes = RoslynCompileHarness.CompileToBytes("ShadowCopyApp", ("LiveWidgets.cs", SampleLiveLibrarySource));
        string tempDir = Path.Combine(Path.GetTempPath(), $"sg-shadow-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string dllPath = Path.Combine(tempDir, "ShadowCopyApp.dll");
            File.WriteAllBytes(dllPath, peBytes);

            using var liveHost = new LiveProjectAssemblyHost();
            Assert.True(liveHost.LoadFromFile(dllPath));
            Assert.True(liveHost.IsLoaded);

            // Because bytes are shadow-copied into memory, overwriting and deleting the file on disk must succeed while loaded.
            File.WriteAllBytes(dllPath, peBytes);
            File.Delete(dllPath);
            Assert.False(File.Exists(dllPath));
            Assert.True(liveHost.IsLoaded);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void ProjectFileWatcher_DebouncesChangesAndAutoRefreshesDesignerScene()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"sg-watch-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string csprojPath = Path.Combine(tempDir, "WatchedApp.csproj");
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

            string modelPath = Path.Combine(tempDir, "AppModel.cs");
            File.WriteAllText(modelPath, """
                using ScratchGround;
                namespace WatchedApp;
                [UiModel]
                public sealed record AppModel(string Title);
                """);

            using var watcher = new ProjectFileWatcher(tempDir, "WatchedApp", debounceMilliseconds: 50);
            Assert.True(watcher.ShouldTrackPath(modelPath));
            Assert.True(watcher.ShouldTrackPath(Path.Combine(tempDir, "bin", "Debug", "WatchedApp.dll")));
            Assert.False(watcher.ShouldTrackPath(Path.Combine(tempDir, "obj", "Debug", "WatchedApp.dll")));
            Assert.False(watcher.ShouldTrackPath(Path.Combine(tempDir, "notes.txt")));

            using var settled = new ManualResetEventSlim(false);
            watcher.DebouncedChange += _ => settled.Set();

            // Rapid burst of edits should coalesce.
            File.WriteAllText(modelPath, """
                using ScratchGround;
                namespace WatchedApp;
                [UiModel]
                public sealed record AppModel(string Title, int Count);
                """);
            File.AppendAllText(modelPath, Environment.NewLine + "// touch");

            Assert.True(settled.Wait(TimeSpan.FromSeconds(5)), "Watcher did not fire debounced change in time.");
            Assert.True(watcher.HasPendingReload);
            Assert.True(watcher.ConsumePendingReload(out string? changedPath));
            Assert.NotNull(changedPath);
            Assert.False(watcher.HasPendingReload);

            // Verify DesignerScene picks up the updated model when refreshing/watching.
            using var scene = new DesignerScene();
            Assert.True(scene.OpenProject(csprojPath));
            ProjectModelDescriptor? model = scene.ProjectWorkspace!.FindModel("AppModel");
            Assert.NotNull(model);
            Assert.Contains(model!.Properties, p => p.Name == "Count");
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
        return adapter.Arrange(ui.Complete(), 600, 400);
    }
}
