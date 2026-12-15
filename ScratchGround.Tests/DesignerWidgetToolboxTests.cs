using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Persistence;
using ScratchGround.Designer.Project;
using ScratchGround.Designer.Widgets;

namespace ScratchGround.Tests;

public sealed class DesignerWidgetToolboxTests
{
    private const string SampleWidgetSource = """
        using ScratchGround;

        namespace Contoso.App.Widgets;

        public static class AppWidgets
        {
            [UiWidget("Status Pill", Category = "Indicators", Description = "Shows a status badge.")]
            public static void StatusPill(UiBuilder ui, string id, string text = "Ready", bool active = true)
            {
                using (ui.OpenElement(id, new ElementOptions())) { }
            }

            [ScratchGround.UiWidgetAttribute("Metric Tile", Category = "Dashboard")]
            public static void MetricTile(UiBuilder ui, string label = "CPU", int value = 42)
            {
                using (ui.OpenElement("metric", new ElementOptions())) { }
            }

            public static void NotAWidget(UiBuilder ui) { }
        }
        """;

    [Fact]
    public void ScannerDiscoversUiWidgetMethodsMetadataAndParameters()
    {
        IReadOnlyList<WidgetDescriptor> widgets = WidgetCatalogScanner.ScanSource(SampleWidgetSource, "AppWidgets.cs");

        Assert.Equal(2, widgets.Count);

        WidgetDescriptor pill = widgets[0];
        Assert.Equal("Status Pill", pill.DisplayName);
        Assert.Equal("Indicators", pill.Category);
        Assert.Equal("Shows a status badge.", pill.Description);
        Assert.Equal("Contoso.App.Widgets", pill.Namespace);
        Assert.Equal("AppWidgets", pill.DeclaringTypeName);
        Assert.Equal("StatusPill", pill.MethodName);
        Assert.True(pill.AcceptsUiBuilder);
        Assert.True(pill.AcceptsId);
        Assert.Equal(2, pill.Parameters.Count);
        Assert.Equal("text", pill.Parameters[0].Name);
        Assert.Equal("\"Ready\"", pill.Parameters[0].DefaultValueLiteral);
        Assert.Equal("active", pill.Parameters[1].Name);
        Assert.Equal("true", pill.Parameters[1].DefaultValueLiteral);

        WidgetDescriptor tile = widgets[1];
        Assert.Equal("Metric Tile", tile.DisplayName);
        Assert.Equal("Dashboard", tile.Category);
        Assert.True(tile.AcceptsUiBuilder);
        Assert.False(tile.AcceptsId);
        Assert.Equal(2, tile.Parameters.Count);
    }

    [Fact]
    public void ScannerReadsDirectoryAndDesignerInsertsWidgetWithValidCSharpCodegen()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"sg-widgets-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string csPath = Path.Combine(tempDir, "AppWidgets.cs");
            File.WriteAllText(csPath, SampleWidgetSource);

            using var scene = new DesignerScene();
            int count = scene.ScanWidgetsFromPath(csPath);
            Assert.Equal(2, count);

            WidgetDescriptor pill = scene.DiscoveredWidgets.Single(w => w.MethodName == "StatusPill");
            Assert.True(scene.InsertDiscoveredWidget(pill.Id));

            // JSON round-trip preserves WidgetInvocationSpec
            string json = SceneJsonSerializer.Serialize(scene.Document);
            SceneLoadResult loaded = SceneJsonSerializer.Deserialize(json);
            Assert.True(loaded.Succeeded);

            // Live preview expands the discovered widget AST without error (no [Widget] placeholder fallback)
            var measurer = new StubMeasurer();
            using var shellAdapter = new ClayLayoutAdapter(measurer);
            ElementFrame shellFrame = shellAdapter.Arrange(scene.Describe(false, measurer), 1280, 780);
            ElementFrame presented = scene.PresentFrame(shellFrame);
            Assert.Null(scene.PreviewComposer.LastError);
            Assert.True(scene.PreviewComposer.LastLiveWidgetCount >= 1);
            Assert.DoesNotContain(presented.Commands, c => c is TextBoxCommand tb && tb.Text.Contains("[Widget] Status Pill", StringComparison.Ordinal));

            // C# codegen emits using directive and exact widget call
            string generated = CSharpSceneGenerator.Generate(
                loaded.Document!,
                new CodeGenOptions("MyApp.Views", "WidgetHost"));
            Assert.Contains("using Contoso.App.Widgets;", generated, StringComparison.Ordinal);
            Assert.Contains("AppWidgets.StatusPill(ui, \"status-pill\", text: \"Ready\", active: true);", generated, StringComparison.Ordinal);

            SyntaxTree tree = CSharpSyntaxTree.ParseText(generated);
            List<Diagnostic> errors = tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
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

    [Fact]
    public void RealScratchLibraryDiscoversConventionWidgetsAndSimulatesBookCardWithTestValues()
    {
        string repoRoot = FindRepoRoot();
        string libraryCsproj = Path.Combine(repoRoot, "Apps", "Scratch.Library", "Scratch.Library.csproj");
        Assert.True(File.Exists(libraryCsproj), $"Expected {libraryCsproj} to exist.");

        using var scene = new DesignerScene();
        Assert.True(scene.OpenProject(libraryCsproj));

        // Convention UiBuilder helpers from LibraryWindow now appear in DiscoveredWidgets (Widgets panel)
        Assert.Contains(scene.DiscoveredWidgets, w => w.MethodName == "DescribeBookCards" && !w.IsExplicitAttribute);
        Assert.Contains(scene.DiscoveredWidgets, w => w.MethodName == "DescribeBookCard" && !w.IsExplicitAttribute);
        Assert.Contains(scene.DiscoveredWidgets, w => w.MethodName == "Spacer" && !w.IsExplicitAttribute);

        // Open LibraryWindow scene first
        Assert.True(scene.OpenProjectScene("LibraryWindow"));
        Assert.Equal("LibraryWindow", scene.Document.Name);

        // Open DescribeBookCard widget for editing
        WidgetDescriptor bookCard = scene.DiscoveredWidgets.Single(w => w.MethodName == "DescribeBookCard");
        Assert.True(scene.OpenWidgetForEditing(bookCard.Id));
        Assert.True(scene.IsEditingWidget);
        Assert.Equal("DescribeBookCard", scene.Document.Name);
        Assert.NotNull(scene.ActiveProjectModel);
        Assert.Equal("Book", scene.ActiveProjectModel!.Name);
        Assert.Equal("book", scene.ActiveWidgetModelParameterName);
        Assert.True(scene.ShowWidgetDataPanel);

        // Put in custom test values for Book and verify the live preview renders them
        scene.SetModelSampleValue("Title", "Dune");
        scene.SetModelSampleValue("Authors", "Frank Herbert");
        scene.SetModelSampleValue("ManualGroup", "Sci-Fi");

        var measurer = new StubMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        ElementFrame shellFrame = shellAdapter.Arrange(scene.Describe(false, measurer), 1280, 780);
        ElementFrame presented = scene.PresentFrame(shellFrame);
        Assert.Null(scene.PreviewComposer.LastError);

        Assert.Contains(presented.Commands, c => c is TextBoxCommand tb && tb.Text.Contains("Dune", StringComparison.Ordinal));
        Assert.Contains(presented.Commands, c => c is TextBoxCommand tb && tb.Text.Contains("Author: Frank Herbert", StringComparison.Ordinal));
        Assert.Contains(presented.Commands, c => c is TextBoxCommand tb && tb.Text.Contains("Group: Sci-Fi", StringComparison.Ordinal));

        // Close without saving returns cleanly to LibraryWindow
        Assert.True(scene.CloseWidgetEditorWithoutSaving());
        Assert.False(scene.IsEditingWidget);
        Assert.Equal("LibraryWindow", scene.Document.Name);
    }

    [Fact]
    public void EditingAndSavingInferredWidgetWritesBackValidCSharpPromotesUiWidgetAndReturnsToScene()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"sg-widget-edit-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            File.WriteAllText(Path.Combine(tempDir, "BookApp.csproj"), """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net11.0-windows</TargetFramework>
                    <RootNamespace>BookApp</RootNamespace>
                  </PropertyGroup>
                  <ItemGroup>
                    <ProjectReference Include="..\ScratchGround.Ui\ScratchGround.Ui.csproj" />
                  </ItemGroup>
                </Project>
                """);

            File.WriteAllText(Path.Combine(tempDir, "Book.cs"), """
                namespace BookApp;

                public sealed record Book(string Key, string Title, string? Authors = null, bool Downloaded = false);
                """);

            string windowPath = Path.Combine(tempDir, "BookWindow.cs");
            File.WriteAllText(windowPath, """
                using ScratchGround;

                namespace BookApp;

                public sealed class BookWindow : WindowsUiWindow
                {
                    public BookWindow() : base(default!) { }

                    protected override IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout)
                    {
                        var ui = new UiBuilder();
                        using (ui.OpenElement("root", new ElementOptions
                        {
                            Layout = new ElementLayout(ElementDirection.Column, Padding: 12, Gap: 8)
                            {
                                Width = ElementSize.Grow,
                                Height = ElementSize.Grow
                            }
                        }))
                        {
                            DescribeBookCard(ui, new Book("1", "Starter"));
                        }
                        return ui.Complete();
                    }

                    private void DescribeBookCard(UiBuilder ui, Book book)
                    {
                        using (ui.OpenElement("book-card", new ElementOptions
                        {
                            Layout = new ElementLayout(ElementDirection.Column, Padding: 10, Gap: 6)
                            {
                                Width = ElementSize.Fixed(300),
                                Height = ElementSize.Fixed(120)
                            }
                        }))
                        {
                            using (ui.OpenElement("book-title", new ElementOptions
                            {
                                Layout = new ElementLayout { Width = ElementSize.Fit, Height = ElementSize.Fit },
                                Text = new ElementText(book.Title, new TextStyle("Segoe UI", 14, 600), new DrawColor(1f, 1f, 1f))
                            })) { }
                        }
                    }
                }
                """);

            using var scene = new DesignerScene();
            Assert.True(scene.OpenProject(Path.Combine(tempDir, "BookApp.csproj")));
            Assert.True(scene.OpenProjectScene("BookWindow"));

            // Select the DescribeBookCard widget node in the hierarchy and open via "Edit Widget"
            SceneNode widgetNode = scene.Document.RootNodes[0].Children.Single(c => c.Widget?.MethodName == "DescribeBookCard");
            string widgetPath = $"root/{widgetNode.Id}";
            scene.Activate($"select-node:{widgetPath}");
            Assert.True(scene.OpenSelectedWidgetForEditing());
            Assert.True(scene.IsEditingWidget);
            Assert.Equal("Book", scene.ActiveProjectModel?.Name);
            Assert.Equal("book", scene.ActiveWidgetModelParameterName);

            // Simulate a test value and mutate the widget hierarchy (add a badge child)
            scene.SetModelSampleValue("Title", "Hyperion");
            MutationResult added = SceneDocumentMutations.AddChild(
                scene.Document,
                "book-card",
                new SceneNode
                {
                    Id = "edition-badge",
                    Layout = new LayoutSpec { Width = SizeSpec.Fit, Height = SizeSpec.Fit },
                    Text = new TextSpec("Hardcover", "Segoe UI", 11f, 500, new DrawColorSpec(0.7f, 0.8f, 1f))
                });
            Assert.True(added.Succeeded);
            scene.ApplyInspectorField("artboard-w", "480");
            // Add via scene action to keep it realistic
            scene.Activate("node-add-child");

            // Save & Close back to BookWindow
            Assert.True(scene.SaveAndCloseWidgetEditor(promoteToUiWidgetAttribute: true));
            Assert.False(scene.IsEditingWidget);
            Assert.Equal("BookWindow", scene.Document.Name);

            string updatedSource = File.ReadAllText(windowPath);
            Assert.Contains("[UiWidget]", updatedSource, StringComparison.Ordinal);
            Assert.Contains("book?.Title", updatedSource, StringComparison.Ordinal);

            // Verify zero Roslyn syntax errors in the rewritten file
            SyntaxTree rewrittenTree = CSharpSyntaxTree.ParseText(updatedSource);
            Assert.DoesNotContain(rewrittenTree.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);

            // After refresh, DescribeBookCard is now marked IsExplicitAttribute = true
            WidgetDescriptor refreshedWidget = scene.DiscoveredWidgets.Single(w => w.MethodName == "DescribeBookCard");
            Assert.True(refreshedWidget.IsExplicitAttribute);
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
    public void NestedWidgetEditingSupportsBreadcrumbsJumpBackSkipToRootAndCycleGuard()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"sg-nested-widget-nav-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string windowPath = CreateNestedWidgetTestProject(tempDir);
            string originalSource = File.ReadAllText(windowPath);

            using var scene = new DesignerScene();
            Assert.True(scene.OpenProject(Path.Combine(tempDir, "NestedApp.csproj")));
            Assert.True(scene.OpenProjectScene("BookWindow"));

            // Drill 3 levels deep: BookWindow -> DescribeBookShelf -> DescribeBookCard -> DescribeCardCover
            SelectAndOpenWidget(scene, "DescribeBookShelf");
            Assert.Equal(1, scene.WidgetEditDepth);

            SelectAndOpenWidget(scene, "DescribeBookCard");
            Assert.Equal(2, scene.WidgetEditDepth);

            SelectAndOpenWidget(scene, "DescribeCardCover");
            Assert.Equal(3, scene.WidgetEditDepth);

            // Breadcrumbs reflect all 4 levels in root -> leaf order
            var crumbs = scene.GetWidgetBreadcrumbs();
            Assert.Equal(4, crumbs.Count);
            Assert.Equal(["BookWindow", "DescribeBookShelf", "DescribeBookCard", "DescribeCardCover"], crumbs.Select(c => c.Label).ToArray());
            Assert.True(crumbs[3].IsCurrent);
            Assert.All(crumbs, c => Assert.False(c.IsDirty));

            // Breadcrumb bar arranges cleanly through ClayLayoutAdapter
            var measurer = new StubMeasurer();
            using var layout = new ClayLayoutAdapter(measurer);
            ElementFrame frame = layout.Arrange(scene.Describe(isMaximized: false, measurer), 1280f, 800f);
            Assert.Contains(frame.Elements, e => e.Id == "widget-breadcrumbs");
            Assert.Contains(frame.Elements, e => e.Options.Interaction?.Action == "widget-crumb:0");
            Assert.Contains(frame.Elements, e => e.Options.Interaction?.Action == "widget-crumb:2");
            Assert.Contains(frame.Elements, e => e.Options.Interaction?.Action == "widget-root");
            Assert.Contains(frame.Elements, e => e.Options.Interaction?.Action == "widget-save-all");

            // Cycle guard: re-opening the active widget is a no-op
            string coverWidgetId = scene.ActiveEditedWidget!.Id;
            Assert.False(scene.OpenWidgetForEditing(coverWidgetId));
            Assert.Equal(3, scene.WidgetEditDepth);

            // Cycle guard: opening an ancestor when children are dirty is blocked so edits aren't lost
            scene.Activate("node-add-child");
            Assert.True(scene.GetWidgetBreadcrumbs()[3].IsDirty);
            string shelfWidgetId = scene.DiscoveredWidgets.Single(w => w.MethodName == "DescribeBookShelf").Id;
            Assert.False(scene.OpenWidgetForEditing(shelfWidgetId));
            Assert.Equal(3, scene.WidgetEditDepth);

            // Back pops 1 level without saving (DescribeCardCover -> DescribeBookCard)
            scene.Activate("widget-close");
            Assert.Equal(2, scene.WidgetEditDepth);
            Assert.Equal("DescribeBookCard", scene.ActiveEditedWidget?.MethodName);

            // Re-open DescribeCardCover (clean), then jump directly to level 1 via breadcrumb click
            SelectAndOpenWidget(scene, "DescribeCardCover");
            Assert.Equal(3, scene.WidgetEditDepth);
            scene.Activate("widget-crumb:1");
            Assert.Equal(1, scene.WidgetEditDepth);
            Assert.Equal("DescribeBookShelf", scene.ActiveEditedWidget?.MethodName);

            // Drill back down and Skip to Root without saving
            SelectAndOpenWidget(scene, "DescribeBookCard");
            SelectAndOpenWidget(scene, "DescribeCardCover");
            Assert.Equal(3, scene.WidgetEditDepth);

            scene.Activate("widget-root");
            Assert.False(scene.IsEditingWidget);
            Assert.Equal(0, scene.WidgetEditDepth);
            Assert.Equal("BookWindow", scene.Document.Name);

            // Nothing was written to disk
            Assert.Equal(originalSource, File.ReadAllText(windowPath));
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
    public void NestedWidgetSavePerLevelAndSaveAllPreserveMultiMethodEditsInSameFile()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"sg-nested-widget-save-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string windowPath = CreateNestedWidgetTestProject(tempDir);

            using var scene = new DesignerScene();
            Assert.True(scene.OpenProject(Path.Combine(tempDir, "NestedApp.csproj")));
            Assert.True(scene.OpenProjectScene("BookWindow"));

            // Drill down: BookWindow -> DescribeBookShelf -> DescribeBookCard -> DescribeCardCover
            SelectAndOpenWidget(scene, "DescribeBookShelf");
            SelectAndOpenWidget(scene, "DescribeBookCard");

            // Edit level 2 (DescribeBookCard) so it is dirty
            scene.Activate("node-add-child");

            // Drill into level 3 (DescribeCardCover) and edit it too
            SelectAndOpenWidget(scene, "DescribeCardCover");
            scene.Activate("node-add-child");

            var crumbs = scene.GetWidgetBreadcrumbs();
            Assert.False(crumbs[0].IsDirty);
            Assert.False(crumbs[1].IsDirty);
            Assert.True(crumbs[2].IsDirty);
            Assert.True(crumbs[3].IsDirty);

            // Save & Back on level 3 only: saves DescribeCardCover and returns to dirty DescribeBookCard
            Assert.True(scene.SaveAndCloseWidgetEditor(promoteToUiWidgetAttribute: true));
            Assert.Equal(2, scene.WidgetEditDepth);
            Assert.Equal("DescribeBookCard", scene.ActiveEditedWidget?.MethodName);
            Assert.True(scene.IsDirty);

            // Now drill back into DescribeCardCover, edit again, and Save All -> Root
            SelectAndOpenWidget(scene, "DescribeCardCover");
            scene.Activate("node-add-child");
            Assert.True(scene.SaveAllWidgetsAndReturnToRoot(promoteToUiWidgetAttribute: true));

            Assert.False(scene.IsEditingWidget);
            Assert.Equal(0, scene.WidgetEditDepth);
            Assert.Equal("BookWindow", scene.Document.Name);

            string updatedSource = File.ReadAllText(windowPath);
            // Both dirty methods were promoted to [UiWidget], while untouched DescribeBookShelf was not rewritten
            WidgetDescriptor refreshedCard = scene.DiscoveredWidgets.Single(w => w.MethodName == "DescribeBookCard");
            WidgetDescriptor refreshedCover = scene.DiscoveredWidgets.Single(w => w.MethodName == "DescribeCardCover");
            WidgetDescriptor refreshedShelf = scene.DiscoveredWidgets.Single(w => w.MethodName == "DescribeBookShelf");
            Assert.True(refreshedCard.IsExplicitAttribute);
            Assert.True(refreshedCover.IsExplicitAttribute);
            Assert.False(refreshedShelf.IsExplicitAttribute);

            // Zero Roslyn syntax errors after multi-method AST rewrite in the same file
            SyntaxTree rewrittenTree = CSharpSyntaxTree.ParseText(updatedSource);
            Assert.DoesNotContain(rewrittenTree.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private static void SelectAndOpenWidget(DesignerScene scene, string methodName)
    {
        string? widgetPath = FindWidgetNodePath(scene.Document.RootNodes, string.Empty, methodName);
        Assert.NotNull(widgetPath);
        scene.Activate($"select-node:{widgetPath}");
        Assert.True(scene.OpenSelectedWidgetForEditing());
    }

    private static string? FindWidgetNodePath(IReadOnlyList<SceneNode> nodes, string parentPath, string methodName)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            SceneNode node = nodes[i];
            string segment = SceneDocumentMutations.GetSegment(node, i);
            string path = string.IsNullOrEmpty(parentPath) ? segment : $"{parentPath}/{segment}";
            if (string.Equals(node.Widget?.MethodName, methodName, StringComparison.Ordinal))
            {
                return path;
            }

            string? childMatch = FindWidgetNodePath(node.Children, path, methodName);
            if (childMatch is not null)
            {
                return childMatch;
            }
        }

        return null;
    }

    private static string CreateNestedWidgetTestProject(string tempDir)
    {
        File.WriteAllText(
            Path.Combine(tempDir, "NestedApp.csproj"),
            """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0-windows</TargetFramework>
                <RootNamespace>NestedApp</RootNamespace>
              </PropertyGroup>
            </Project>
            """);

        File.WriteAllText(
            Path.Combine(tempDir, "Book.cs"),
            """
            namespace NestedApp;
            public sealed record Book(string Id, string Title, string CoverText = "CV");
            """);

        string windowPath = Path.Combine(tempDir, "BookWindow.cs");
        File.WriteAllText(
            windowPath,
            """
            using ScratchGround;

            namespace NestedApp;

            public sealed class BookWindow : WindowsUiWindow
            {
                public BookWindow() : base(default!) { }

                protected override IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout)
                {
                    var ui = new UiBuilder();
                    using (ui.OpenElement("root", new ElementOptions
                    {
                        Layout = new ElementLayout(ElementDirection.Column, Padding: 12, Gap: 8)
                        {
                            Width = ElementSize.Grow,
                            Height = ElementSize.Grow
                        }
                    }))
                    {
                        DescribeBookShelf(ui, new Book("1", "Dune"));
                    }
                    return ui.Complete();
                }

                private void DescribeBookShelf(UiBuilder ui, Book book)
                {
                    using (ui.OpenElement("book-shelf", new ElementOptions
                    {
                        Layout = new ElementLayout(ElementDirection.Column, Padding: 8, Gap: 8)
                        {
                            Width = ElementSize.Fixed(340),
                            Height = ElementSize.Fixed(180)
                        }
                    }))
                    {
                        DescribeBookCard(ui, book);
                    }
                }

                private void DescribeBookCard(UiBuilder ui, Book book)
                {
                    using (ui.OpenElement("book-card", new ElementOptions
                    {
                        Layout = new ElementLayout(ElementDirection.Row, Padding: 8, Gap: 8)
                        {
                            Width = ElementSize.Fixed(300),
                            Height = ElementSize.Fixed(120)
                        }
                    }))
                    {
                        DescribeCardCover(ui, book);
                        using (ui.OpenElement("book-title", new ElementOptions
                        {
                            Layout = new ElementLayout { Width = ElementSize.Fit, Height = ElementSize.Fit },
                            Text = new ElementText(book.Title, new TextStyle("Segoe UI", 14, 600), new DrawColor(1f, 1f, 1f))
                        })) { }
                    }
                }

                private void DescribeCardCover(UiBuilder ui, Book book)
                {
                    using (ui.OpenElement("book-cover", new ElementOptions
                    {
                        Layout = new ElementLayout(ElementDirection.Column, Padding: 6)
                        {
                            Width = ElementSize.Fixed(64),
                            Height = ElementSize.Fixed(96)
                        }
                    }))
                    {
                        using (ui.OpenElement("cover-label", new ElementOptions
                        {
                            Layout = new ElementLayout { Width = ElementSize.Fit, Height = ElementSize.Fit },
                            Text = new ElementText(book.CoverText, new TextStyle("Segoe UI", 12, 700), new DrawColor(1f, 1f, 1f))
                        })) { }
                    }
                }
            }
            """);

        return windowPath;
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

        throw new DirectoryNotFoundException("Could not locate ScratchGround.slnx.");
    }

    private sealed class StubMeasurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape) => Measure(text, style);
    }
}
