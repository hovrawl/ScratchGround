using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Persistence;
using ScratchGround.Designer.Preview;
using ScratchGround.Designer.Project;
using ScratchGround.Designer.Runtime;
using ScratchGround.Designer.Widgets;

namespace ScratchGround.Tests;

public sealed class DesignerRecursiveWidgetPreviewTests
{
    private const string NestedWidgetsSource = """
        using ScratchGround;

        namespace Demo.Widgets;

        public sealed record BadgeModel(string Label, bool Highlighted);

        public static class DemoWidgets
        {
            [UiWidget("Outer Panel")]
            public static void OuterPanel(UiBuilder ui, string title = "Default Title")
            {
                using (ui.OpenElement("outer-root", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Column, Padding: 8, Gap: 6)
                    {
                        Width = ElementSize.Fixed(260),
                        Height = ElementSize.Fixed(120)
                    },
                    Background = new ElementBackground(new DrawColor(0.10f, 0.14f, 0.22f), 8)
                }))
                {
                    using (ui.OpenElement("outer-title", new ElementOptions
                    {
                        Layout = new ElementLayout { Width = ElementSize.Fit, Height = ElementSize.Fit },
                        Text = new ElementText(title, new TextStyle("Segoe UI", 14, 700), new DrawColor(1f, 1f, 1f))
                    })) { }

                    MiddleCard(ui, "FromOuter");
                }
            }

            [UiWidget("Middle Card")]
            public static void MiddleCard(UiBuilder ui, string subtitle = "Default Sub")
            {
                using (ui.OpenElement("middle-root", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Row, Padding: 6, Gap: 6)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Fixed(48)
                    }
                }))
                {
                    using (ui.OpenElement("middle-sub", new ElementOptions
                    {
                        Layout = new ElementLayout { Width = ElementSize.Fit, Height = ElementSize.Fit },
                        Text = new ElementText(subtitle, new TextStyle("Segoe UI", 12), new DrawColor(0.8f, 0.9f, 1f))
                    })) { }

                    InnerBadge(ui, "NestedLeaf");
                }
            }

            [UiWidget("Inner Badge")]
            public static void InnerBadge(UiBuilder ui, string badgeText = "OK")
            {
                using (ui.OpenElement("inner-badge", new ElementOptions
                {
                    Layout = new ElementLayout { Width = ElementSize.Fixed(90), Height = ElementSize.Fixed(24) },
                    Text = new ElementText(badgeText, new TextStyle("Segoe UI", 11, 600), new DrawColor(0.9f, 1f, 0.9f))
                })) { }
            }
        }
        """;

    private const string CyclicWidgetsSource = """
        using ScratchGround;

        namespace Demo.Cyclic;

        public static class CyclicWidgets
        {
            [UiWidget("Widget A")]
            public static void WidgetA(UiBuilder ui)
            {
                using (ui.OpenElement("a-root", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Column)
                    {
                        Width = ElementSize.Fixed(120),
                        Height = ElementSize.Fixed(60)
                    },
                    Text = new ElementText("Alpha", new TextStyle("Segoe UI", 12), new DrawColor(1f, 1f, 1f))
                }))
                {
                    WidgetB(ui);
                }
            }

            [UiWidget("Widget B")]
            public static void WidgetB(UiBuilder ui)
            {
                using (ui.OpenElement("b-root", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Column)
                    {
                        Width = ElementSize.Fixed(100),
                        Height = ElementSize.Fixed(40)
                    },
                    Text = new ElementText("Beta", new TextStyle("Segoe UI", 12), new DrawColor(1f, 1f, 1f))
                }))
                {
                    WidgetA(ui);
                }
            }
        }
        """;

    [Fact]
    public void PreviewComposerRecursivelyExpandsMultiLevelWidgetsAndPropagatesCallSiteArgsAndMocks()
    {
        IReadOnlyList<WidgetDescriptor> widgets = WidgetCatalogScanner.ScanSource(NestedWidgetsSource, "DemoWidgets.cs");
        var resolver = new PreviewWidgetResolver(widgets, sourceProvider: _ => NestedWidgetsSource);

        var doc = new SceneDocument
        {
            Name = "HostScene",
            Artboard = new ArtboardSpec(400, 240, new DrawColorSpec(0.05f, 0.06f, 0.09f)),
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
                            Id = "panel-node",
                            Widget = new WidgetInvocationSpec(
                                "DemoWidgets",
                                "OuterPanel",
                                "Demo.Widgets",
                                "Outer Panel",
                                AcceptsUiBuilder: true,
                                AcceptsId: false,
                                Arguments: new Dictionary<string, string> { ["title"] = "\"Code Title\"" },
                                MockValues: new Dictionary<string, string> { ["title"] = "Mocked Title" })
                        }
                    ]
                }
            ]
        };

        IReadOnlyList<ElementDescription> descriptions = PreviewComposer.BuildDescriptions(
            doc,
            out IReadOnlyList<string> logicalPaths,
            runtimeState: new PreviewRuntimeState(doc),
            liveAssemblyHost: null,
            out HashSet<string> expandedPaths,
            widgetResolver: resolver);

        Assert.Contains("root/panel-node", expandedPaths);

        // Flatten all text elements emitted across Outer -> Middle -> Inner
        List<string> texts = CollectTexts(descriptions);
        Assert.Contains("Mocked Title", texts);   // MockValues overrides call-site Arguments
        Assert.Contains("FromOuter", texts);      // OuterPanel -> MiddleCard call-site arg
        Assert.Contains("NestedLeaf", texts);     // MiddleCard -> InnerBadge call-site arg

        // All elements expanded for panel-node map back to root/panel-node
        Assert.True(logicalPaths.Count(p => p == "root/panel-node") >= 5);

        // MockValues round-trips through JSON without polluting C# codegen
        string json = SceneJsonSerializer.Serialize(doc);
        SceneLoadResult loaded = SceneJsonSerializer.Deserialize(json);
        Assert.True(loaded.Succeeded);
        SceneNode roundTrippedWidget = loaded.Document!.RootNodes[0].Children[0];
        Assert.Equal("Mocked Title", roundTrippedWidget.Widget?.MockValues?["title"]);

        string csharp = CSharpSceneGenerator.Generate(loaded.Document, new CodeGenOptions("MyApp", "HostScene"));
        Assert.Contains("DemoWidgets.OuterPanel(ui, title: \"Code Title\");", csharp, StringComparison.Ordinal);
        Assert.DoesNotContain("Mocked Title", csharp, StringComparison.Ordinal);
    }

    [Fact]
    public void PreviewComposerStopsWidgetCyclesGracefully()
    {
        IReadOnlyList<WidgetDescriptor> widgets = WidgetCatalogScanner.ScanSource(CyclicWidgetsSource, "CyclicWidgets.cs");
        var resolver = new PreviewWidgetResolver(widgets, sourceProvider: _ => CyclicWidgetsSource);

        var doc = new SceneDocument
        {
            Name = "CycleHost",
            RootNodes =
            [
                new SceneNode
                {
                    Id = "cycle-a",
                    Widget = new WidgetInvocationSpec("CyclicWidgets", "WidgetA", "Demo.Cyclic", "Widget A", AcceptsUiBuilder: true, AcceptsId: false)
                }
            ]
        };

        IReadOnlyList<ElementDescription> descriptions = PreviewComposer.BuildDescriptions(
            doc,
            out _,
            runtimeState: new PreviewRuntimeState(doc),
            liveAssemblyHost: null,
            out HashSet<string> expandedPaths,
            widgetResolver: resolver);

        Assert.Contains("cycle-a", expandedPaths);
        List<string> texts = CollectTexts(descriptions);
        Assert.Contains("Alpha", texts);
        Assert.Contains("Beta", texts);
    }

    [Fact]
    public void UnresolvableWidgetStillShowsPlaceholderOverlay()
    {
        var doc = new SceneDocument
        {
            Name = "FallbackHost",
            Artboard = new ArtboardSpec(300, 160, new DrawColorSpec(0.05f, 0.06f, 0.09f)),
            RootNodes =
            [
                new SceneNode
                {
                    Id = "missing-widget",
                    Layout = new LayoutSpec { Width = SizeSpec.Fixed(160), Height = SizeSpec.Fixed(40) },
                    Widget = new WidgetInvocationSpec("UnknownType", "MissingWidget", null, "Missing Widget")
                }
            ]
        };

        var measurer = new StubMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        using var composer = new PreviewComposer();
        var shellBuilder = new UiBuilder();
        using (shellBuilder.OpenElement(PreviewComposer.ViewportElementId, new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Fixed(500), Height = ElementSize.Fixed(300) },
            Background = new ElementBackground(new DrawColor(0.04f, 0.05f, 0.08f))
        })) { }

        ElementFrame shellFrame = shellAdapter.Arrange(shellBuilder.Complete(), 500, 300);
        ElementFrame presented = composer.PresentFrame(shellFrame, doc, measurer, widgetResolver: new PreviewWidgetResolver());

        Assert.Equal(0, composer.LastLiveWidgetCount);
        Assert.Contains(presented.Commands, c => c is TextBoxCommand tb && tb.Text.Contains("[Widget] Missing Widget", StringComparison.Ordinal));
    }

    [Fact]
    public void ScratchLibrarySceneRecursivelyExpandsNestedBookCardWidgets()
    {
        string libraryCsproj = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Apps", "Scratch.Library", "Scratch.Library.csproj"));
        var measurer = new StubMeasurer();
        using var adapter = new ClayLayoutAdapter(measurer);
        using var scene = new DesignerScene();

        Assert.True(scene.OpenProject(libraryCsproj));
        Assert.True(scene.OpenProjectScene("LibraryWindow"));

        ElementFrame shellFrame = adapter.Arrange(scene.Describe(false, measurer), 1280, 780);
        ElementFrame presented = scene.PresentFrame(shellFrame);

        Assert.Null(scene.PreviewComposer.LastError);
        Assert.True(scene.PreviewComposer.LastLiveWidgetCount >= 1);
        Assert.DoesNotContain(presented.Commands, c => c is TextBoxCommand tb && tb.Text.Contains("[Widget] DescribeBookCards", StringComparison.Ordinal));
        Assert.DoesNotContain(presented.Commands, c => c is TextBoxCommand tb && tb.Text.Contains("[Widget] DescribeBookCard", StringComparison.Ordinal));
    }

    [Fact]
    public void DesignerSceneSupportsInlineMockDataEditingForSelectedWidgetAndSceneModel()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"sg-mock-ui-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string csPath = Path.Combine(tempDir, "DemoWidgets.cs");
            File.WriteAllText(csPath, NestedWidgetsSource);

            var measurer = new StubMeasurer();
            using var adapter = new ClayLayoutAdapter(measurer);
            using var scene = new DesignerScene();

            Assert.Equal(3, scene.ScanWidgetsFromPath(csPath));
            WidgetDescriptor outer = Assert.Single(scene.DiscoveredWidgets, w => w.MethodName == "OuterPanel");
            Assert.True(scene.InsertDiscoveredWidget(outer.Id));

            // WidgetData panel is available at root scene level when a widget node is selected
            Assert.False(scene.IsEditingWidget);
            Assert.True(scene.IsWidgetDataPanelAvailable);
            scene.Activate("dock-tab:WidgetData");
            Assert.Equal(DockPanelId.WidgetData, scene.ActiveRightDockPanel);

            ElementFrame frame = ArrangeAndPresent(scene, adapter, measurer);
            Assert.Contains(frame.Elements, e => e.Id == "wd-wmock-hdr");
            Assert.Contains(frame.Elements, e => e.Id == "wd-wmock-prop-0");

            // Editing mock field updates the selected node's MockValues and live preview text
            scene.ApplyInspectorField("widget-mock:title", "Custom Mock Heading");
            ElementFrame updatedFrame = ArrangeAndPresent(scene, adapter, measurer);
            Assert.Contains(updatedFrame.Commands, c => c is TextBoxCommand tb && tb.Text == "Custom Mock Heading");
            Assert.Contains(updatedFrame.Elements, e => e.Id == "wd-mock-reset");

            // Reset clears MockValues back to defaults/arguments
            scene.Activate("widget-mock-reset");
            ElementFrame resetFrame = ArrangeAndPresent(scene, adapter, measurer);
            Assert.DoesNotContain(resetFrame.Commands, c => c is TextBoxCommand tb && tb.Text == "Custom Mock Heading");
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private static ElementFrame ArrangeAndPresent(DesignerScene scene, ClayLayoutAdapter adapter, StubMeasurer measurer)
    {
        ElementFrame shell = adapter.Arrange(scene.Describe(false, measurer), 1280, 780);
        return scene.PresentFrame(shell);
    }

    private static List<string> CollectTexts(IReadOnlyList<ElementDescription> descriptions)
    {
        var texts = new List<string>();
        foreach (ElementDescription desc in descriptions)
        {
            if (!string.IsNullOrEmpty(desc.Options.Text?.Content))
            {
                texts.Add(desc.Options.Text.Value.Content);
            }

            if (desc.Children.Count > 0)
            {
                texts.AddRange(CollectTexts(desc.Children));
            }
        }

        return texts;
    }

    private sealed class StubMeasurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape) => Measure(text, style);
    }
}
