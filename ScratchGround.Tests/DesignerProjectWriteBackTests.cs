using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using ScratchGround;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Project;

namespace ScratchGround.Tests;

public sealed class DesignerProjectWriteBackTests
{
    [Fact]
    public void ImportsRealDockSceneFromCSharpAst()
    {
        string repoRoot = FindRepoRoot();
        string dockProj = Path.Combine(repoRoot, "Fixtures", "ScratchGround.Dock", "ScratchGround.Dock.csproj");
        ProjectWorkspace ws = ProjectWorkspaceLoader.LoadFromProjectFile(dockProj);
        ProjectSceneDescriptor dockScene = Assert.Single(ws.Scenes, s => s.Name == "DockScene");

        SceneImportResult imported = CSharpSceneImporter.ImportScene(ws, dockScene);

        Assert.True(imported.Succeeded);
        Assert.False(imported.LoadedFromSidecar);
        Assert.NotNull(imported.Document);
        Assert.Equal("DockScene", imported.Document!.Name);
        Assert.Equal(1120f, imported.Document.Artboard.Width);
        Assert.Contains(imported.Document.RootNodes, n => n.Id == "panel");
        SceneNode panel = imported.Document.RootNodes.First(n => n.Id == "panel");
        Assert.Equal(24f, panel.Layout.Padding);
        Assert.Contains(panel.Children, c => c.Id == "header");
    }

    [Fact]
    public void ImportsModelBindingsAndConditionalVisibilityFromHandWrittenDescribe()
    {
        const string source = """
            using ScratchGround;

            namespace Demo.App;

            public sealed class ProfileScene
            {
                public ProfileModel? Model { get; set; }

                public IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout)
                {
                    var ui = new UiBuilder();
                    using (ui.OpenElement("root", new ElementOptions
                    {
                        Layout = new ElementLayout(ElementDirection.Column, Padding: 16, Gap: 8)
                        {
                            Width = ElementSize.Grow,
                            Height = ElementSize.Grow
                        }
                    }))
                    {
                        using (ui.OpenElement("name", new ElementOptions
                        {
                            Text = new ElementText(Model?.DisplayName ?? "Anonymous", new TextStyle("Segoe UI", 18, 700), new DrawColor(1f, 1f, 1f))
                        })) { }

                        using (ui.OpenElement("stats", new ElementOptions
                        {
                            Text = new ElementText($"Followers: {Model?.Followers}", new TextStyle("Segoe UI", 13, 400), new DrawColor(0.8f, 0.8f, 0.9f))
                        })) { }

                        if (Model?.IsVerified == true)
                        {
                            using (ui.OpenElement("verified", new ElementOptions
                            {
                                Text = new ElementText("Verified", new TextStyle("Segoe UI", 12, 600), new DrawColor(0.3f, 0.9f, 0.5f))
                            })) { }
                        }
                    }
                    return ui.Complete();
                }
            }
            """;

        SceneImportResult imported = CSharpSceneImporter.ImportFromSource(source, "ProfileScene");

        Assert.True(imported.Succeeded);
        SceneNode root = Assert.Single(imported.Document!.RootNodes);
        Assert.Equal("root", root.Id);
        Assert.Equal(3, root.Children.Count);
        Assert.Equal("DisplayName", root.Children[0].TextBindingProperty);
        Assert.Equal("Anonymous", root.Children[0].Text?.Content);
        Assert.Equal("Followers: {Followers}", root.Children[1].TextBindingProperty);
        Assert.Equal("$model.IsVerified", root.Children[2].VisibleWhen?.StateName);
        Assert.Equal("true", root.Children[2].VisibleWhen?.ExpectedValue);
    }

    [Fact]
    public void PartialSplitWriteBackPreservesUserCompanionAndReloadsViaSidecar()
    {
        string tempDir = CreateTempProject("SplitApp");
        try
        {
            ProjectWorkspace ws = ProjectWorkspaceLoader.LoadFromProjectFile(Path.Combine(tempDir, "SplitApp.csproj"));
            SceneDocument doc = new()
            {
                Name = "DashboardScene",
                RootNodes =
                [
                    new SceneNode
                    {
                        Id = "root",
                        Layout = new LayoutSpec { Width = SizeSpec.Grow, Height = SizeSpec.Grow },
                        Text = new TextSpec("Hello v1", Color: new DrawColorSpec(1, 1, 1))
                    }
                ]
            };

            ProjectWriteResult firstSave = ProjectWriter.SaveSceneToProject(
                ws, doc, existingScene: null, ProjectWriteBackMode.PartialDesignerSplit);

            Assert.True(firstSave.Succeeded);
            string companionPath = Path.Combine(tempDir, "Scenes", "DashboardScene.cs");
            string designerPath = Path.Combine(tempDir, "Scenes", "DashboardScene.Designer.cs");
            string sidecarPath = Path.Combine(tempDir, "Scenes", "DashboardScene.sgscene.json");
            Assert.True(File.Exists(companionPath));
            Assert.True(File.Exists(designerPath));
            Assert.True(File.Exists(sidecarPath));

            // User adds custom logic to DashboardScene.cs
            const string customMarker = "// USER_CUSTOM_LOGIC_MUST_SURVIVE";
            File.AppendAllText(companionPath, "\r\n" + customMarker + "\r\n");

            // Re-save updated design
            ProjectWorkspace reloaded = ProjectWorkspaceLoader.LoadFromProjectFile(Path.Combine(tempDir, "SplitApp.csproj"));
            ProjectSceneDescriptor discovered = Assert.Single(reloaded.Scenes, s => s.Name == "DashboardScene");
            SceneDocument docV2 = doc with
            {
                RootNodes = [doc.RootNodes[0] with { Text = new TextSpec("Hello v2", Color: new DrawColorSpec(1, 1, 1)) }]
            };

            ProjectWriteResult secondSave = ProjectWriter.SaveSceneToProject(
                reloaded, docV2, discovered, ProjectWriteBackMode.PartialDesignerSplit);

            Assert.True(secondSave.Succeeded);
            Assert.Contains(customMarker, File.ReadAllText(companionPath));
            Assert.Contains("Hello v2", File.ReadAllText(designerPath));

            // Importing again loads losslessly from sidecar
            SceneImportResult reimported = CSharpSceneImporter.ImportScene(reloaded, discovered);
            Assert.True(reimported.Succeeded);
            Assert.True(reimported.LoadedFromSidecar);
            Assert.Equal("Hello v2", reimported.Document!.RootNodes[0].Text?.Content);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void DirectAstRewriteUpdatesDescribeInPlaceAndPreservesSurroundingLogic()
    {
        string tempDir = CreateTempProject("AstApp");
        try
        {
            string scenePath = Path.Combine(tempDir, "MainScene.cs");
            File.WriteAllText(scenePath, """
                using ScratchGround;

                namespace AstApp;

                public sealed class MainScene
                {
                    private int customCounter = 42;

                    // Keep this custom helper intact!
                    public int IncrementCounter() => ++customCounter;

                    public IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout)
                    {
                        var ui = new UiBuilder();
                        using (ui.OpenElement("old-root", new ElementOptions())) { }
                        return ui.Complete();
                    }
                }
                """);

            ProjectWorkspace ws = ProjectWorkspaceLoader.LoadFromProjectFile(Path.Combine(tempDir, "AstApp.csproj"));
            ProjectSceneDescriptor scene = Assert.Single(ws.Scenes, s => s.Name == "MainScene");

            SceneDocument edited = new()
            {
                Name = "MainScene",
                RootNodes =
                [
                    new SceneNode
                    {
                        Id = "new-root",
                        Layout = new LayoutSpec { Direction = ElementDirection.Row, Width = SizeSpec.Grow, Height = SizeSpec.Grow, Padding = 12 },
                        Text = new TextSpec("Updated via AST", Color: new DrawColorSpec(0.95f, 0.97f, 1f))
                    }
                ]
            };

            ProjectWriteResult writeResult = ProjectWriter.SaveSceneToProject(
                ws, edited, scene, ProjectWriteBackMode.DirectAstRewrite);

            Assert.True(writeResult.Succeeded);
            string updatedSource = File.ReadAllText(scenePath);
            Assert.Contains("private int customCounter = 42;", updatedSource);
            Assert.Contains("public int IncrementCounter() => ++customCounter;", updatedSource);
            Assert.Contains("// Keep this custom helper intact!", updatedSource);
            Assert.Contains("\"new-root\"", updatedSource);
            Assert.Contains("Updated via AST", updatedSource);
            Assert.DoesNotContain("\"old-root\"", updatedSource);

            SyntaxTree parsed = CSharpSyntaxTree.ParseText(updatedSource);
            Assert.DoesNotContain(parsed.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void CreatesNewWindowShapeAndAnimationDiscoveredOnReload()
    {
        string tempDir = CreateTempProject("ScaffoldApp");
        try
        {
            string csproj = Path.Combine(tempDir, "ScaffoldApp.csproj");
            ProjectWorkspace ws = ProjectWorkspaceLoader.LoadFromProjectFile(csproj);

            ProjectWriteResult winRes = ProjectWriter.CreateNewWindow(ws, "Settings", "SettingsScene", 800, 520);
            ProjectWriteResult shapeRes = ProjectWriter.CreateNewShape(ws, ShapePresets.CreateStarBadge());
            ProjectWriteResult animRes = ProjectWriter.CreateNewAnimation(ws, new AnimationTrackSpec(
                "slide-in", "root", AnimationKind.Translate, null, 0.3, EasingKind.OutCubic, 0, 20, 0, 0));

            Assert.True(winRes.Succeeded);
            Assert.True(shapeRes.Succeeded);
            Assert.True(animRes.Succeeded);

            ProjectWorkspace reloaded = ProjectWorkspaceLoader.LoadFromProjectFile(csproj);
            Assert.Contains(reloaded.Windows, w => w.Name == "SettingsWindow" && w.ReferencedSceneTypeName == "SettingsScene");
            Assert.Contains(reloaded.Shapes, s => s.IsAttributeMarked && s.ImplementsPaintAspect);
            Assert.Contains(reloaded.Animations, a => a.IsAttributeMarked && a.Kind == "ScalarTransition");
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void DesignerSceneEndToEndProjectOpenBindSampleCycleAndSaveBack()
    {
        string tempDir = CreateTempProject("EndToEndApp");
        try
        {
            File.WriteAllText(Path.Combine(tempDir, "TaskItem.cs"), """
                using ScratchGround;

                namespace EndToEndApp;

                [UiModel]
                public sealed record TaskItem(string Title, bool IsDone);
                """);

            File.WriteAllText(Path.Combine(tempDir, "TaskScene.cs"), """
                using ScratchGround;

                namespace EndToEndApp;

                [UiScene("Tasks", Model = typeof(TaskItem))]
                public sealed partial class TaskScene
                {
                    public IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout)
                    {
                        var ui = new UiBuilder();
                        using (ui.OpenElement("task-root", new ElementOptions
                        {
                            Layout = new ElementLayout(ElementDirection.Column, Padding: 10)
                            {
                                Width = ElementSize.Grow,
                                Height = ElementSize.Grow
                            },
                            Text = new ElementText("Placeholder", new TextStyle("Segoe UI", 14, 600), new DrawColor(1f, 1f, 1f))
                        })) { }
                        return ui.Complete();
                    }
                }
                """);

            using var designer = new ScratchGround.Designer.DesignerScene();
            Assert.True(designer.OpenProject(Path.Combine(tempDir, "EndToEndApp.csproj")));
            Assert.True(designer.ShowProjectPanel);
            Assert.True(designer.OpenProjectScene("TaskScene"));
            Assert.Equal("TaskItem", designer.ActiveProjectModel?.Name);

            // Bind selected node to Title and cycle IsDone sample
            designer.Activate("project-bind-prop:Title");
            designer.Activate("project-sample-cycle:IsDone");
            Assert.Equal("Title", designer.Document.RootNodes[0].TextBindingProperty);
            Assert.Equal("true", designer.RuntimeState.GetModelValue("IsDone"));

            // Save via Partial .Designer.cs + JSON
            Assert.True(designer.SaveActiveSceneToProject());
            string designerFile = Path.Combine(tempDir, "TaskScene.Designer.cs");
            Assert.True(File.Exists(designerFile));
            Assert.Contains("Model?.Title", File.ReadAllText(designerFile));

            // Toggle to Direct AST Rewrite mode and save back directly to TaskScene.cs
            designer.Activate("project-toggle-mode");
            Assert.Equal(ProjectWriteBackMode.DirectAstRewrite, designer.WriteBackMode);
            Assert.True(designer.SaveActiveSceneToProject());
            Assert.Contains("Model?.Title", File.ReadAllText(Path.Combine(tempDir, "TaskScene.cs")));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    private static string CreateTempProject(string name)
    {
        string dir = Path.Combine(Path.GetTempPath(), $"sg-writeback-{name}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, $"{name}.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0-windows</TargetFramework>
                <RootNamespace>{name}</RootNamespace>
              </PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="..\ScratchGround.Ui\ScratchGround.Ui.csproj" />
              </ItemGroup>
            </Project>
            """);
        return dir;
    }

    private static string FindRepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ScratchGround.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate ScratchGround.slnx.");
    }
}
