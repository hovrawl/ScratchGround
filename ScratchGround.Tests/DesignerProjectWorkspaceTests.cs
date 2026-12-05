using ScratchGround.Designer.Project;

namespace ScratchGround.Tests;

public sealed class DesignerProjectWorkspaceTests
{
    [Fact]
    public void LoadsRealDockProjectByConvention()
    {
        string repoRoot = FindRepoRoot();
        string dockProj = Path.Combine(repoRoot, "ScratchGround.Dock", "ScratchGround.Dock.csproj");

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
        string consumerProj = Path.Combine(repoRoot, "ScratchGround.Consumer", "ScratchGround.Consumer.csproj");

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
