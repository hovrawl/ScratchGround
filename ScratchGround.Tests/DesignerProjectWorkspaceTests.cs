using ScratchGround.Designer.Project;

namespace ScratchGround.Tests;

public sealed class DesignerProjectWorkspaceTests
{
    [Fact]
    public void LoadsRealDockProjectByConvention()
    {
        string repoRoot = FindRepoRoot();
        string dockProj = Path.Combine(repoRoot, "Fixtures", "ScratchGround.Dock", "ScratchGround.Dock.csproj");

        ProjectWorkspace workspace = ProjectWorkspaceLoader.LoadFromProjectFile(dockProj);

        Assert.Equal("ScratchGround.Dock", workspace.ProjectName);
        Assert.True(workspace.ReferencesScratchGroundUi);
        Assert.Contains(workspace.Windows, w => w.Name == "DockWindow" && w.ReferencedSceneTypeName == "DockScene");
        Assert.Contains(workspace.Scenes, s => s.Name == "DockScene" && s.HasDescribeMethod);
        Assert.NotEmpty(workspace.Animations);
    }

    [Fact]
    public void LoadsRealConsumerProjectAndDiscoversPaintAspectShapes()
    {
        string repoRoot = FindRepoRoot();
        string consumerProj = Path.Combine(repoRoot, "Fixtures", "ScratchGround.Consumer", "ScratchGround.Consumer.csproj");

        ProjectWorkspace workspace = ProjectWorkspaceLoader.LoadFromProjectFile(consumerProj);

        Assert.Equal("ScratchGround.Consumer", workspace.ProjectName);
        Assert.True(workspace.ReferencesScratchGroundUi);
        Assert.Contains(workspace.Shapes, s => s.Name == "AccentPaintAspect" && s.ImplementsPaintAspect);
        Assert.Contains(workspace.Shapes, s => s.Name == "AccentBorderRenderer");
    }

    [Fact]
    public void DiscoversAttributedScenesModelsWidgetsShapesAnimationsAndSidecars()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"sg-proj-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string csprojPath = Path.Combine(tempDir, "SampleApp.csproj");
            File.WriteAllText(csprojPath, """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net11.0-windows</TargetFramework>
                    <RootNamespace>Sample.App</RootNamespace>
                  </PropertyGroup>
                  <ItemGroup>
                    <ProjectReference Include="..\ScratchGround.Ui\ScratchGround.Ui.csproj" />
                  </ItemGroup>
                </Project>
                """);

            File.WriteAllText(Path.Combine(tempDir, "OrderModel.cs"), """
                using ScratchGround;

                namespace Sample.App;

                public enum OrderStatus { Draft, Paid, Shipped }

                [UiModel("Order")]
                public sealed record OrderModel(string Title, bool IsPriority, int ItemCount, OrderStatus Status);
                """);

            File.WriteAllText(Path.Combine(tempDir, "OrderScene.cs"), """
                using ScratchGround;

                namespace Sample.App;

                [UiScene("Order Overview", Model = typeof(OrderModel), Source = "OrderScene.sgscene.json")]
                public sealed partial class OrderScene
                {
                    public OrderModel Model { get; set; } = new("Order #1", false, 2, OrderStatus.Draft);

                    public IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout)
                    {
                        var ui = new UiBuilder();
                        return ui.Complete();
                    }

                    [UiWidget("Status Badge", Category = "Order")]
                    public static void StatusBadge(UiBuilder ui, string id, string label = "Draft") { }

                    [UiAnimation("Pop In")]
                    public static ScalarKeyframeCurve PopIn() => new(0, [new(1, 1, Easing.OutCubic)]);
                }

                [UiShape("Ribbon", Category = "Badges")]
                public sealed record RibbonAspect : IElementPaintAspect;
                """);

            string sidecarPath = Path.Combine(tempDir, "OrderScene.sgscene.json");
            File.WriteAllText(sidecarPath, "{}");

            ProjectWorkspace ws = ProjectWorkspaceLoader.LoadFromProjectFile(csprojPath);

            Assert.Equal("Sample.App", ws.RootNamespace);
            Assert.True(ws.ReferencesScratchGroundUi);

            ProjectSceneDescriptor scene = Assert.Single(ws.Scenes);
            Assert.Equal("OrderScene", scene.Name);
            Assert.Equal("Order Overview", scene.DisplayName);
            Assert.Equal("OrderModel", scene.ModelTypeName);
            Assert.Equal(Path.GetFullPath(sidecarPath), scene.SidecarJsonPath);
            Assert.True(scene.IsPartial);
            Assert.True(scene.IsAttributeMarked);

            ProjectModelDescriptor? model = ws.ResolveModelForScene(scene);
            Assert.NotNull(model);
            Assert.Equal("OrderModel", model!.Name);
            Assert.True(model.IsRecord);
            Assert.True(model.IsAttributeMarked);
            Assert.Equal(4, model.Properties.Count);

            ProjectModelProperty statusProp = Assert.Single(model.Properties, p => p.Name == "Status");
            Assert.Equal(ModelPropertyKind.Enum, statusProp.Kind);
            Assert.Equal(["Draft", "Paid", "Shipped"], statusProp.EnumValues);

            Assert.Contains(ws.Widgets, w => w.DisplayName == "Status Badge" && w.Category == "Order");
            Assert.Contains(ws.Shapes, s => s.DisplayName == "Ribbon" && s.Category == "Badges" && s.IsAttributeMarked);
            Assert.Contains(ws.Animations, a => a.DisplayName == "Pop In" && a.Kind == "KeyframeCurve" && a.IsAttributeMarked);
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
    public void OpenProject_StartsWithNoSceneWhenZeroOrMultipleScenes_AndAutoOpensSingleScene()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), $"sg-open-scene-{Guid.NewGuid():N}");
        string singleDir = Path.Combine(tempRoot, "SingleSceneApp");
        string multiDir = Path.Combine(tempRoot, "MultiSceneApp");
        string emptyDir = Path.Combine(tempRoot, "EmptySceneApp");
        Directory.CreateDirectory(singleDir);
        Directory.CreateDirectory(multiDir);
        Directory.CreateDirectory(emptyDir);

        try
        {
            string csproj = "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0-windows</TargetFramework></PropertyGroup></Project>";
            string singleProj = Path.Combine(singleDir, "SingleSceneApp.csproj");
            File.WriteAllText(singleProj, csproj);
            File.WriteAllText(Path.Combine(singleDir, "OnlyScene.cs"), """
                using ScratchGround;
                namespace SingleSceneApp;
                public sealed class OnlyScene
                {
                    public ElementDescription Describe()
                    {
                        var ui = new UiBuilder();
                        using (ui.OpenElement("root", new ElementOptions { Text = new ElementText("Hello", new TextStyle("Segoe UI", 14), new DrawColor(1, 1, 1)) })) { }
                        return ui.Complete();
                    }
                }
                """);

            string multiProj = Path.Combine(multiDir, "MultiSceneApp.csproj");
            File.WriteAllText(multiProj, csproj);
            File.WriteAllText(Path.Combine(multiDir, "FirstScene.cs"), """
                using ScratchGround;
                namespace MultiSceneApp;
                public sealed class FirstScene
                {
                    public ElementDescription Describe() { var ui = new UiBuilder(); using (ui.OpenElement("a", new ElementOptions())) { } return ui.Complete(); }
                }
                """);
            File.WriteAllText(Path.Combine(multiDir, "SecondScene.cs"), """
                using ScratchGround;
                namespace MultiSceneApp;
                public sealed class SecondScene
                {
                    public ElementDescription Describe() { var ui = new UiBuilder(); using (ui.OpenElement("b", new ElementOptions())) { } return ui.Complete(); }
                }
                """);

            string emptyProj = Path.Combine(emptyDir, "EmptySceneApp.csproj");
            File.WriteAllText(emptyProj, csproj);

            using var designer = new ScratchGround.Designer.DesignerScene();

            // 1) Single-scene project auto-opens its only scene
            Assert.True(designer.OpenProject(singleProj));
            Assert.True(designer.HasOpenScene);
            Assert.Equal("OnlyScene", designer.ActiveProjectScene?.Name);
            Assert.Equal("OnlyScene", designer.Document.Name);

            // 2) Switching to a multi-scene project clears the previous project's scene and leaves no scene open
            Assert.True(designer.OpenProject(multiProj));
            Assert.False(designer.HasOpenScene);
            Assert.Null(designer.ActiveProjectScene);
            Assert.Empty(designer.Document.RootNodes);
            Assert.Null(designer.SelectedNodePath);

            // 3) Opening a 0-scene project also starts with no scene open (never falls back to starter scene)
            designer.OpenStarterSample();
            Assert.True(designer.HasOpenScene);
            Assert.True(designer.OpenProject(emptyProj));
            Assert.False(designer.HasOpenScene);
            Assert.Null(designer.ActiveProjectScene);
            Assert.Empty(designer.Document.RootNodes);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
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

        throw new InvalidOperationException("Could not locate ScratchGround.slnx from test output directory.");
    }
}
