using System.Reflection;
using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Project;
using Xunit;

namespace ScratchGround.Tests;

public sealed class DesignerActionsAndWindowViewTests
{
    private sealed record SampleItem(string Id, string Label);
    private sealed record LaunchPayload(SampleItem Item, bool NewWindow);

    private static class SampleActions
    {
        [UiAction]
        public const string TogglePin = "toggle-pin";

        [UiAction(typeof(LaunchPayload))]
        public const string LaunchItem = "launch-item";
    }

    [Fact]
    public void UiActionSupportsBackwardCompatibleStringsAndTuplePatternMatching()
    {
        var legacy = new ElementInteraction("save", 4f);
        Assert.Equal("save", legacy.Action);
        Assert.Null(legacy.Payload);
        Assert.Equal("save", legacy.Command.Name);

        var item = new SampleItem("doc-1", "Readme");
        var typed = new ElementInteraction(new UiAction(SampleActions.LaunchItem, new LaunchPayload(item, true)), 6f);
        Assert.Equal("launch-item", typed.Action);

        string? matched = typed.Command switch
        {
            (SampleActions.TogglePin, _) => "pin",
            (SampleActions.LaunchItem, LaunchPayload(var launched, true)) => $"launch-new:{launched.Id}",
            _ => null
        };
        Assert.Equal("launch-new:doc-1", matched);

        UiAction fromRecord = UiAction.For(new LaunchPayload(item, false));
        Assert.Equal(nameof(LaunchPayload), fromRecord.Name);
        Assert.IsType<LaunchPayload>(fromRecord.Payload);
    }

    [Fact]
    public void ProjectWorkspaceDiscoversInlineWindowsUiWindowDescribeInScratchLibrary()
    {
        string repoRoot = FindRepoRoot();
        string libraryCsproj = Path.Combine(repoRoot, "ScratchGround.Tests", "DesignerFixtures", "Scratch.Library", "Scratch.Library.csproj");
        Assert.True(File.Exists(libraryCsproj), $"Expected {libraryCsproj}");

        ProjectWorkspace workspace = ProjectWorkspaceLoader.LoadFromProjectFile(libraryCsproj);
        ProjectSceneDescriptor? libraryView = workspace.Scenes.FirstOrDefault(s => s.Name == "LibraryWindow");
        Assert.NotNull(libraryView);
        Assert.True(libraryView!.IsWindow);
        Assert.True(libraryView.HasDescribeMethod);

        SceneImportResult import = CSharpSceneImporter.ImportScene(workspace, libraryView);
        Assert.True(import.Succeeded, import.Error);
        Assert.NotNull(import.Document);
        Assert.Equal(ViewTargetKind.Window, import.Document!.TargetKind);
        Assert.NotEmpty(import.Document.RootNodes);

        // Also confirm delegating windows (DockWindow -> DockScene) stay clean without duplicating DockWindow as a scene
        string dockCsproj = Path.Combine(repoRoot, "Fixtures", "ScratchGround.Dock", "ScratchGround.Dock.csproj");
        ProjectWorkspace dockWorkspace = ProjectWorkspaceLoader.LoadFromProjectFile(dockCsproj);
        Assert.Contains(dockWorkspace.Scenes, s => s.Name == "DockScene" && !s.IsWindow);
        Assert.DoesNotContain(dockWorkspace.Scenes, s => s.Name == "DockWindow");
    }

    [Fact]
    public void ProjectWorkspaceDiscoversUiViewUiModelFieldsAndUiActionRecords()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"sg-actions-ws-{Guid.NewGuid():N}");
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

            File.WriteAllText(Path.Combine(tempDir, "AppWindow.cs"), """
                using ScratchGround;

                namespace DemoApp;

                public sealed record AppState(string Title, int Count);

                public static class AppActions
                {
                    [UiAction]
                    public const string Refresh = "refresh";

                    [UiAction(typeof(OpenItemArgs))]
                    public const string OpenItem = "open-item";

                    public sealed record OpenItemArgs(string Id, bool Focus);
                }

                [UiView("Main Window")]
                public sealed class AppWindow : WindowsUiWindow
                {
                    [UiModel]
                    private readonly AppState state = new("Hello", 3);

                    public AppWindow() : base(new WindowsUiHostOptions("Demo", new ScreenPixelRect(0, 0, 800, 600))) { }

                    protected override IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout)
                    {
                        var ui = new UiBuilder();
                        using (ui.OpenElement("root", new ElementOptions
                        {
                            Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Grow }
                        })) { }
                        return ui.Complete();
                    }
                }
                """);

            ProjectWorkspace ws = ProjectWorkspaceLoader.LoadFromProjectFile(csprojPath);
            ProjectSceneDescriptor view = Assert.Single(ws.Scenes, s => s.Name == "AppWindow");
            Assert.True(view.IsWindow);
            Assert.True(view.IsAttributeMarked);
            Assert.Equal("AppState", view.ModelTypeName);

            ProjectActionDescriptor refresh = Assert.Single(ws.EffectiveActions, a => a.Name == "Refresh");
            Assert.Equal("refresh", refresh.ActionKey);
            Assert.Empty(refresh.PayloadArgs);

            ProjectActionDescriptor openItem = Assert.Single(ws.EffectiveActions, a => a.Name == "OpenItem");
            Assert.Equal("open-item", openItem.ActionKey);
            Assert.Equal("OpenItemArgs", openItem.PayloadTypeName);
            Assert.Equal(2, openItem.PayloadArgs.Count);
            Assert.Equal("Id", openItem.PayloadArgs[0].Name);
            Assert.Equal("string", openItem.PayloadArgs[0].TypeName);
            Assert.Equal("Focus", openItem.PayloadArgs[1].Name);
            Assert.Equal("bool", openItem.PayloadArgs[1].TypeName);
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
    public void GeneratedActionsRecordsAndDirectWindowViewCompileAndExecuteAgainstScratchGroundUi()
    {
        SceneDocument doc = new()
        {
            Name = "Inbox",
            TargetKind = ViewTargetKind.Window,
            States =
            [
                new SceneStateVariable("expanded", StateValueKind.Bool, "false", ["false", "true"])
            ],
            Actions =
            [
                new ActionDefinitionSpec("ToggleExpand", "toggle-expand"),
                new ActionDefinitionSpec(
                    "OpenMessage",
                    "open-message",
                    [
                        new ActionArgumentSpec("MessageId", "string"),
                        new ActionArgumentSpec("Priority", "int")
                    ])
            ],
            Rules =
            [
                new InteractionRule("toggle-expand", "expanded", StateMutationKind.Toggle)
            ],
            RootNodes =
            [
                new SceneNode
                {
                    Id = "root",
                    Layout = new LayoutSpec
                    {
                        Direction = ElementDirection.Column,
                        Width = SizeSpec.Grow,
                        Height = SizeSpec.Grow,
                        Padding = 12,
                        Gap = 8
                    },
                    Children =
                    [
                        new SceneNode
                        {
                            Id = "btn-toggle",
                            Layout = new LayoutSpec { Width = SizeSpec.Fixed(140), Height = SizeSpec.Fixed(32) },
                            Text = new TextSpec("Toggle", Color: new DrawColorSpec(1f, 1f, 1f)),
                            Interaction = new InteractionSpec("toggle-expand", 6f)
                        },
                        new SceneNode
                        {
                            Id = "btn-open",
                            Layout = new LayoutSpec { Width = SizeSpec.Fixed(140), Height = SizeSpec.Fixed(32) },
                            Text = new TextSpec("Open", Color: new DrawColorSpec(1f, 1f, 1f)),
                            Interaction = new InteractionSpec(
                                "open-message",
                                6f,
                                new Dictionary<string, string>
                                {
                                    ["MessageId"] = "msg-42",
                                    ["Priority"] = "2"
                                })
                        }
                    ]
                }
            ]
        };

        // 1. Direct WindowsUiWindow partial split compiles cleanly against ScratchGround.Ui
        GeneratedCodeBundle windowBundle = CSharpSceneGenerator.GenerateBundle(
            doc,
            new CodeGenOptions("DemoInbox", "InboxWindow", UsePartialSplit: true, EmitAsWindowClass: true));

        Assert.Equal("InboxWindow.Designer.cs", windowBundle.PrimaryFileName);
        Assert.Contains("public sealed partial class InboxWindow : WindowsUiWindow", windowBundle.PrimaryCode);
        Assert.Contains("public static class InboxActions", windowBundle.PrimaryCode);
        Assert.Contains("public sealed record OpenMessageArgs(string MessageId, int Priority);", windowBundle.PrimaryCode);
        Assert.Contains("new UiAction(InboxActions.OpenMessage, new InboxActions.OpenMessageArgs(\"msg-42\", 2))", windowBundle.PrimaryCode);

        using CompiledAssemblyHandle compiledWindow = RoslynCompileHarness.CompileAndLoad(
            "DemoInboxWindowTests",
            (windowBundle.PrimaryFileName, windowBundle.PrimaryCode),
            (windowBundle.CompanionFileName!, windowBundle.CompanionCode!));
        Type windowType = compiledWindow.GetRequiredType("DemoInbox.InboxWindow");
        Assert.True(typeof(WindowsUiWindow).IsAssignableFrom(windowType));

        // 2. Standalone Scene with typed actions compiles and executes Describe + Activate(UiAction)
        GeneratedCodeBundle sceneBundle = CSharpSceneGenerator.GenerateBundle(
            doc with { TargetKind = ViewTargetKind.Scene },
            new CodeGenOptions("DemoInbox", "InboxScene", EmitAsWindowClass: false));

        using CompiledAssemblyHandle compiledScene = RoslynCompileHarness.CompileAndLoad(
            "DemoInboxSceneTests",
            (sceneBundle.PrimaryFileName, sceneBundle.PrimaryCode));
        Type sceneType = compiledScene.GetRequiredType("DemoInbox.InboxScene");
        object sceneInstance = Activator.CreateInstance(sceneType)!;

        var measurer = new RoslynCompileHarness.StubTextMeasurer();
        var ui = new UiBuilder();
        MethodInfo describeMethod = sceneType.GetMethod("Describe", [typeof(UiBuilder), typeof(ITextLayoutMeasurer)])!;
        describeMethod.Invoke(sceneInstance, [ui, measurer]);
        IReadOnlyList<ElementDescription> roots = ui.Complete();
        ElementDescription openBtn = roots[0].Children[1];
        Assert.Equal("open-message", openBtn.Options.Interaction?.Action);
        Assert.NotNull(openBtn.Options.Interaction?.Payload);
        Type payloadType = openBtn.Options.Interaction!.Value.Payload!.GetType();
        Assert.Equal("OpenMessageArgs", payloadType.Name);
        Assert.Equal("msg-42", payloadType.GetProperty("MessageId")!.GetValue(openBtn.Options.Interaction.Value.Payload));
        Assert.Equal(2, payloadType.GetProperty("Priority")!.GetValue(openBtn.Options.Interaction.Value.Payload));

        MethodInfo activateUiAction = sceneType.GetMethod("Activate", [typeof(UiAction), typeof(double)])!;
        bool changed = (bool)activateUiAction.Invoke(sceneInstance, [new UiAction("toggle-expand"), 0.0])!;
        Assert.True(changed);
    }

    [Fact]
    public void DesignerSceneActionsPanelSearchablePickerAndQuickCreateArrangeCleanly()
    {
        var measurer = new RoslynCompileHarness.StubTextMeasurer();
        using var shellAdapter = new UiLayout(measurer);
        using var scene = new DesignerScene();

        // Open Actions panel, create an action, add a typed arg, and verify UiLayout arranges with no errors
        scene.Activate("actions-toggle");
        Assert.True(scene.ShowActionsPanel);

        ActionDefinitionSpec created = scene.CreateActionDefinition("LaunchItem", assignToSelected: false);
        Assert.Equal("LaunchItem", created.Name);
        Assert.Equal("launch-item", created.ActionKey);

        scene.ApplyInspectorField("action-arg-name", "ItemId");
        scene.ApplyInspectorField("action-arg-type", "int");
        scene.Activate("action-add-arg");

        ActionDefinitionSpec updated = Assert.Single(scene.Document.Actions, a => a.ActionKey == "launch-item");
        Assert.Single(updated.EffectiveArguments);
        Assert.Equal("ItemId", updated.EffectiveArguments[0].Name);
        Assert.Equal("int", updated.EffectiveArguments[0].TypeName);

        // Arrange Actions panel cleanly
        ElementFrame actionsFrame = shellAdapter.Arrange(scene.Describe(isMaximized: false, measurer), 1280, 760);
        Assert.NotEmpty(actionsFrame.Elements);

        // Close Actions panel, search & quick-create an action directly from the Element Inspector
        scene.Activate("actions-toggle");
        Assert.False(scene.ShowActionsPanel);

        scene.Activate("prop-toggle-interaction");
        IReadOnlyList<ActionDefinitionSpec> matches = scene.SearchAvailableActions("launch");
        Assert.Single(matches);
        Assert.Equal("launch-item", matches[0].ActionKey);

        scene.ApplyInspectorField("action-search", "SaveDraft");
        scene.Activate("action-quick-create");
        Assert.Contains(scene.Document.Actions, a => a.Name == "SaveDraft" && a.ActionKey == "save-draft");

        SceneNode? selected = SceneDocumentMutations.FindNodeByPath(scene.Document, scene.SelectedNodePath);
        Assert.Equal("save-draft", selected?.Interaction?.Action);

        // Assign parameterized action and bind its argument
        scene.Activate("assign-action:launch-item");
        scene.ApplyInspectorField("action-bind:ItemId", "7");
        selected = SceneDocumentMutations.FindNodeByPath(scene.Document, scene.SelectedNodePath);
        Assert.Equal("7", selected?.Interaction?.ArgumentBindings?["ItemId"]);

        // Arrange Inspector with searchable picker & argument binding rows cleanly
        ElementFrame inspectorFrame = shellAdapter.Arrange(scene.Describe(isMaximized: false, measurer), 1280, 760);
        Assert.Contains(inspectorFrame.Elements, e => e.Id == "btn-act-quick");
    }

    private static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir, "ScratchGround.slnx")))
            {
                return dir;
            }
            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new DirectoryNotFoundException("Could not locate ScratchGround.slnx.");
    }
}
