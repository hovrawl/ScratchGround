using System.Reflection;
using ScratchGround;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Persistence;
using ScratchGround.Designer.Preview;
using ScratchGround.Designer.Runtime;
using Xunit;

namespace ScratchGround.Tests;

public sealed class DesignerRepeaterAndTemplateTests
{
    [Fact]
    public void PreviewComposer_RepeatsChildrenWithUniqueIdsAndResolvesItemAndModelTemplates()
    {
        var doc = CreateSampleRepeaterDocument();
        var runtime = new PreviewRuntimeState(doc);
        var measurer = new RoslynCompileHarness.StubTextMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        ElementFrame shellFrame = BuildShellFrame(shellAdapter);
        using var composer = new PreviewComposer();

        ElementFrame presented = composer.PresentFrame(
            shellFrame,
            doc,
            measurer,
            runtimeState: runtime);

        Assert.Null(composer.LastError);
        string[] texts = presented.Commands.OfType<TextBoxCommand>().Select(t => t.Text).ToArray();
        Assert.Contains("Sprint Board (3)", texts);
        Assert.Contains("#0: Alpha [Sprint Board]", texts);
        Assert.Contains("#1: Beta [Sprint Board]", texts);
        Assert.Contains("#2: Gamma [Sprint Board]", texts);

        // Verify unique sibling IDs were generated so Clay arranged all 3 repeated rows.
        Assert.NotNull(composer.LastPreviewFrame);
        Assert.Contains(composer.LastPreviewFrame!.Elements, e => e.Id == "row-0");
        Assert.Contains(composer.LastPreviewFrame.Elements, e => e.Id == "row-1");
        Assert.Contains(composer.LastPreviewFrame.Elements, e => e.Id == "row-2");
    }

    [Fact]
    public void PreviewRuntimeState_SynthesizesFallbackValuesWhenRepeaterHasNoSampleItems()
    {
        var doc = new SceneDocument
        {
            Name = "FallbackRepeater",
            RootNodes =
            [
                new SceneNode
                {
                    Id = "list",
                    Layout = new LayoutSpec { Direction = ElementDirection.Column, Width = SizeSpec.Grow, Height = SizeSpec.Grow },
                    Repeat = new RepeaterBindingSpec("Entries", "entry", PreviewCount: 2),
                    Children =
                    [
                        new SceneNode
                        {
                            Id = "item-row",
                            Layout = new LayoutSpec { Width = SizeSpec.Grow, Height = SizeSpec.Fixed(24) },
                            Text = new TextSpec("fallback", Color: new DrawColorSpec(1f, 1f, 1f)),
                            TextBindingProperty = "{entry.Label}"
                        }
                    ]
                }
            ]
        };

        var runtime = new PreviewRuntimeState(doc);
        IReadOnlyList<ElementDescription> descs = PreviewComposer.BuildDescriptions(doc, runtime);
        Assert.Single(descs);
        Assert.Equal(2, descs[0].Children.Count);
        Assert.Equal("Label 1", descs[0].Children[0].Options.Text?.Content);
        Assert.Equal("Label 2", descs[0].Children[1].Options.Text?.Content);
    }

    [Fact]
    public void GeneratedRepeaterAndTemplateScene_CompilesAndExecutesAgainstRealModel()
    {
        SceneDocument doc = CreateSampleRepeaterDocument();
        string generatedSceneCode = CSharpSceneGenerator.Generate(
            doc,
            new CodeGenOptions("RepeaterApp", "BoardScene"));

        Assert.Contains("foreach (var item in __items_0)", generatedSceneCode);
        Assert.Contains("$\"row-{__idx_0}\"", generatedSceneCode);
        Assert.Contains("$\"{Model?.Title} ({Model?.Count})\"", generatedSceneCode);
        Assert.Contains("$\"#{__idx_0}: {item.Name} [{Model?.Title}]\"", generatedSceneCode);

        const string modelSource = """
            namespace RepeaterApp;

            public sealed record TaskItem(string Name, bool Done);
            public sealed record BoardModel(string Title, int Count, IReadOnlyList<TaskItem> Items);
            """;

        using CompiledAssemblyHandle compiled = RoslynCompileHarness.CompileAndLoad(
            "RepeaterAppTest",
            ("Models.cs", modelSource),
            ("BoardScene.cs", generatedSceneCode));

        Type taskItemType = compiled.GetRequiredType("RepeaterApp.TaskItem");
        Type boardModelType = compiled.GetRequiredType("RepeaterApp.BoardModel");
        Type sceneType = compiled.GetRequiredType("RepeaterApp.BoardScene");

        object item0 = Activator.CreateInstance(taskItemType, "Build UI", true)!;
        object item1 = Activator.CreateInstance(taskItemType, "Run Tests", false)!;
        object item2 = Activator.CreateInstance(taskItemType, "Ship It", false)!;

        Array typedItems = Array.CreateInstance(taskItemType, 3);
        typedItems.SetValue(item0, 0);
        typedItems.SetValue(item1, 1);
        typedItems.SetValue(item2, 2);

        object model = Activator.CreateInstance(boardModelType, "Release 1.0", 3, typedItems)!;
        object scene = Activator.CreateInstance(sceneType)!;
        sceneType.GetProperty("Model")!.SetValue(scene, model);

        var measurer = new RoslynCompileHarness.StubTextMeasurer();
        var ui = new UiBuilder();
        MethodInfo describe = sceneType.GetMethod("Describe", [typeof(UiBuilder), typeof(ITextLayoutMeasurer)])!;
        describe.Invoke(scene, [ui, measurer]);
        IReadOnlyList<ElementDescription> roots = ui.Complete();

        using var adapter = new ClayLayoutAdapter(measurer);
        ElementFrame frame = adapter.Arrange(roots, 480, 320);

        string[] renderedTexts = frame.Commands.OfType<TextBoxCommand>().Select(t => t.Text).ToArray();
        Assert.Contains("Release 1.0 (3)", renderedTexts);
        Assert.Contains("#0: Build UI [Release 1.0]", renderedTexts);
        Assert.Contains("#1: Run Tests [Release 1.0]", renderedTexts);
        Assert.Contains("#2: Ship It [Release 1.0]", renderedTexts);
    }

    [Fact]
    public void SceneJsonSerializer_RoundTripsRepeaterAndTemplates()
    {
        SceneDocument original = CreateSampleRepeaterDocument();
        string json = SceneJsonSerializer.Serialize(original);
        SceneLoadResult loaded = SceneJsonSerializer.Deserialize(json);

        Assert.True(loaded.Succeeded);
        Assert.NotNull(loaded.Document);
        SceneNode listNode = loaded.Document!.RootNodes[0].Children[1];
        Assert.NotNull(listNode.Repeat);
        Assert.Equal("Items", listNode.Repeat!.CollectionProperty);
        Assert.Equal("item", listNode.Repeat.ItemVariableName);
        Assert.Equal(3, listNode.Repeat.PreviewCount);
        Assert.Equal("#{index}: {item.Name} [{Title}]", listNode.Children[0].TextBindingProperty);
    }

    private static SceneDocument CreateSampleRepeaterDocument() => new()
    {
        Name = "BoardScene",
        Artboard = new ArtboardSpec(480, 320, new DrawColorSpec(0.08f, 0.10f, 0.14f)),
        ModelBinding = new SceneModelBindingSpec(
            ModelTypeName: "BoardModel",
            ModelNamespace: "RepeaterApp",
            PropertyName: "Model",
            SampleValues: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Title"] = "Sprint Board",
                ["Count"] = "3"
            }),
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
                Children =
                [
                    new SceneNode
                    {
                        Id = "header",
                        Layout = new LayoutSpec { Width = SizeSpec.Grow, Height = SizeSpec.Fixed(28) },
                        Text = new TextSpec("Board", Color: new DrawColorSpec(0.95f, 0.97f, 1f)),
                        TextBindingProperty = "{Title} ({Count})"
                    },
                    new SceneNode
                    {
                        Id = "items-list",
                        Layout = new LayoutSpec
                        {
                            Direction = ElementDirection.Column,
                            Gap = 6,
                            Width = SizeSpec.Grow,
                            Height = SizeSpec.Grow
                        },
                        Repeat = new RepeaterBindingSpec(
                            CollectionProperty: "Items",
                            ItemVariableName: "item",
                            PreviewCount: 3,
                            SampleItems:
                            [
                                new Dictionary<string, string>(StringComparer.Ordinal) { ["Name"] = "Alpha" },
                                new Dictionary<string, string>(StringComparer.Ordinal) { ["Name"] = "Beta" },
                                new Dictionary<string, string>(StringComparer.Ordinal) { ["Name"] = "Gamma" }
                            ]),
                        Children =
                        [
                            new SceneNode
                            {
                                Id = "row",
                                Layout = new LayoutSpec { Width = SizeSpec.Grow, Height = SizeSpec.Fixed(26) },
                                Background = new BackgroundSpec(new DrawColorSpec(0.14f, 0.18f, 0.26f), 4),
                                Text = new TextSpec("Item", Color: new DrawColorSpec(0.90f, 0.94f, 0.99f)),
                                TextBindingProperty = "#{index}: {item.Name} [{Title}]"
                            }
                        ]
                    }
                ]
            }
        ]
    };

    private static ElementFrame BuildShellFrame(ClayLayoutAdapter adapter)
    {
        var ui = new UiBuilder();
        using (ui.OpenElement(PreviewComposer.ViewportElementId, new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Grow },
            Background = new ElementBackground(new DrawColor(0.05f, 0.06f, 0.09f))
        })) { }
        return adapter.Arrange(ui.Complete(), 640, 420);
    }
}
