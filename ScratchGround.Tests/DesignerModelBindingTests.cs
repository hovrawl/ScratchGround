using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using ScratchGround;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Persistence;
using ScratchGround.Designer.Project;
using ScratchGround.Designer.Runtime;

namespace ScratchGround.Tests;

public sealed class DesignerModelBindingTests
{
    private static ProjectModelDescriptor CreateOrderModelSchema() => new(
        Name: "OrderModel",
        Namespace: "Shop.Models",
        FullName: "Shop.Models.OrderModel",
        FilePath: "OrderModel.cs",
        IsRecord: true,
        IsEnum: false,
        IsAttributeMarked: true,
        Properties:
        [
            new("Title", "string", false, ModelPropertyKind.String, [], "Order #100"),
            new("ItemCount", "int", false, ModelPropertyKind.Int, [], "3"),
            new("IsPriority", "bool", false, ModelPropertyKind.Bool, [], "false"),
            new("Status", "OrderStatus", false, ModelPropertyKind.Enum, ["Draft", "Paid", "Shipped"], "Draft")
        ],
        EnumValues: []);

    private static SceneDocument CreateBoundDocument() => new()
    {
        Name = "OrderCardScene",
        ModelBinding = new SceneModelBindingSpec(
            ModelTypeName: "OrderModel",
            ModelNamespace: "Shop.Models",
            PropertyName: "Model",
            SampleValues: new Dictionary<string, string>
            {
                ["Title"] = "Order #42",
                ["ItemCount"] = "5",
                ["IsPriority"] = "true",
                ["Status"] = "Shipped"
            }),
        RootNodes =
        [
            new SceneNode
            {
                Id = "card",
                Layout = new LayoutSpec { Direction = ElementDirection.Column, Width = SizeSpec.Grow, Height = SizeSpec.Grow, Padding = 12, Gap = 6 },
                Children =
                [
                    new SceneNode
                    {
                        Id = "title",
                        Text = new TextSpec("Fallback Title", Color: new DrawColorSpec(1, 1, 1)),
                        TextBindingProperty = "Title"
                    },
                    new SceneNode
                    {
                        Id = "summary",
                        Text = new TextSpec("Fallback Summary", Color: new DrawColorSpec(0.8f, 0.8f, 0.9f)),
                        TextBindingProperty = "Items: {ItemCount} ({Status})"
                    },
                    new SceneNode
                    {
                        Id = "priority-badge",
                        Text = new TextSpec("PRIORITY", Color: new DrawColorSpec(1, 0.8f, 0.2f)),
                        VisibleWhen = new StateCondition("$model.IsPriority", "true")
                    },
                    new SceneNode
                    {
                        Id = "shipped-note",
                        Text = new TextSpec("On the way", Color: new DrawColorSpec(0.4f, 0.9f, 0.6f)),
                        VisibleWhen = new StateCondition("$model.Status", "Shipped")
                    }
                ]
            }
        ]
    };

    [Fact]
    public void PreviewRuntimeStateResolvesBoundTextTemplatesAndModelConditions()
    {
        SceneDocument doc = CreateBoundDocument();
        var runtime = new PreviewRuntimeState(doc);
        runtime.SyncModelSchema(CreateOrderModelSchema());

        SceneNode card = doc.RootNodes[0];
        SceneNode resolvedTitle = runtime.ResolveNode(card.Children[0]);
        SceneNode resolvedSummary = runtime.ResolveNode(card.Children[1]);

        Assert.Equal("Order #42", resolvedTitle.Text?.Content);
        Assert.Equal("Items: 5 (Shipped)", resolvedSummary.Text?.Content);
        Assert.True(runtime.IsNodeVisible(card.Children[2]));
        Assert.True(runtime.IsNodeVisible(card.Children[3]));

        // Live edit of sample model values updates preview immediately
        runtime.SetModelValue("IsPriority", "false");
        runtime.SetModelValue("Status", "Draft");
        runtime.SetModelValue("Title", "Order #99");

        Assert.Equal("Order #99", runtime.ResolveNode(card.Children[0]).Text?.Content);
        Assert.Equal("Items: 5 (Draft)", runtime.ResolveNode(card.Children[1]).Text?.Content);
        Assert.False(runtime.IsNodeVisible(card.Children[2]));
        Assert.False(runtime.IsNodeVisible(card.Children[3]));
    }

    [Fact]
    public void JsonSerializerRoundTripsModelBindingAndTextBindings()
    {
        SceneDocument original = CreateBoundDocument();
        string json = SceneJsonSerializer.Serialize(original);
        SceneLoadResult loaded = SceneJsonSerializer.Deserialize(json);

        Assert.True(loaded.Succeeded);
        Assert.NotNull(loaded.Document?.ModelBinding);
        Assert.Equal("OrderModel", loaded.Document!.ModelBinding!.ModelTypeName);
        Assert.Equal("Shop.Models", loaded.Document.ModelBinding.ModelNamespace);
        Assert.Equal("Title", loaded.Document.RootNodes[0].Children[0].TextBindingProperty);
        Assert.Equal("Items: {ItemCount} ({Status})", loaded.Document.RootNodes[0].Children[1].TextBindingProperty);
    }

    [Fact]
    public void CSharpSceneGeneratorEmitsStronglyTypedModelBindingsWithZeroSyntaxErrors()
    {
        SceneDocument doc = CreateBoundDocument();
        ProjectModelDescriptor schema = CreateOrderModelSchema();

        GeneratedCodeBundle bundle = CSharpSceneGenerator.GenerateBundle(
            doc,
            new CodeGenOptions(
                NamespaceName: "Shop.Ui",
                ClassName: "OrderCardScene",
                UsePartialSplit: true,
                ModelSchema: schema,
                SidecarSourcePath: "OrderCardScene.sgscene.json"));

        Assert.Contains("using Shop.Models;", bundle.PrimaryCode);
        Assert.Contains("public OrderModel? Model { get; set; }", bundle.PrimaryCode);
        Assert.Contains("Model?.Title ?? \"Fallback Title\"", bundle.PrimaryCode);
        Assert.Contains("$\"Items: {Model?.ItemCount} ({Model?.Status})\"", bundle.PrimaryCode);
        Assert.Contains("if (Model?.IsPriority == true)", bundle.PrimaryCode);
        Assert.Contains("if (Model?.Status == OrderStatus.Shipped)", bundle.PrimaryCode);
        Assert.DoesNotContain("Order #42", bundle.PrimaryCode); // sample data stays out of runtime code

        Assert.NotNull(bundle.CompanionCode);
        Assert.Contains("[UiScene(\"OrderCardScene\", Model = typeof(OrderModel), Source = \"OrderCardScene.sgscene.json\")]", bundle.CompanionCode);

        SyntaxTree primaryTree = CSharpSyntaxTree.ParseText(bundle.PrimaryCode);
        SyntaxTree companionTree = CSharpSyntaxTree.ParseText(bundle.CompanionCode!);
        Assert.DoesNotContain(primaryTree.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        Assert.DoesNotContain(companionTree.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
    }
}
