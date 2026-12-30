using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Persistence;
using ScratchGround.Designer.Widgets;

namespace ScratchGround.Designer.Project;

public enum ProjectWriteBackMode
{
    PartialDesignerSplit,
    DirectAstRewrite
}

public sealed record ProjectWriteResult(
    bool Succeeded,
    IReadOnlyList<string> WrittenFiles,
    string Message,
    string? Error = null);

public static class ProjectWriter
{
    public static ProjectWriteResult SaveSceneToProject(
        ProjectWorkspace workspace,
        SceneDocument document,
        ProjectSceneDescriptor? existingScene,
        ProjectWriteBackMode mode,
        ProjectModelDescriptor? modelSchema = null,
        bool includeWindowWrapper = false)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(document);

        if (mode == ProjectWriteBackMode.DirectAstRewrite)
        {
            return SaveViaDirectAstRewrite(workspace, document, existingScene, modelSchema);
        }

        return SaveViaPartialSplit(workspace, document, existingScene, modelSchema, includeWindowWrapper);
    }

    private static ProjectWriteResult SaveViaPartialSplit(
        ProjectWorkspace workspace,
        SceneDocument document,
        ProjectSceneDescriptor? existingScene,
        ProjectModelDescriptor? modelSchema,
        bool includeWindowWrapper)
    {
        string targetDir = existingScene is not null && !string.IsNullOrWhiteSpace(existingScene.FilePath)
            ? (Path.GetDirectoryName(existingScene.FilePath) ?? workspace.ProjectDirectory)
            : Path.Combine(workspace.ProjectDirectory, "Scenes");
        Directory.CreateDirectory(targetDir);

        string ns = !string.IsNullOrWhiteSpace(existingScene?.Namespace)
            ? existingScene.Namespace
            : workspace.RootNamespace;
        bool isWindowTarget = existingScene?.IsWindow == true || document.TargetKind == ViewTargetKind.Window;
        string className = !string.IsNullOrWhiteSpace(existingScene?.Name)
            ? existingScene.Name
            : (isWindowTarget
                ? EnsureWindowSuffix(CSharpSceneGenerator.SanitizeTypeName(document.Name))
                : EnsureSceneSuffix(CSharpSceneGenerator.SanitizeTypeName(document.Name)));

        string sidecarPath = !string.IsNullOrWhiteSpace(existingScene?.SidecarJsonPath)
            ? existingScene.SidecarJsonPath
            : Path.Combine(targetDir, $"{className}.sgscene.json");
        string relativeSidecar = Path.GetRelativePath(workspace.ProjectDirectory, sidecarPath).Replace('\\', '/');

        GeneratedCodeBundle bundle = CSharpSceneGenerator.GenerateBundle(
            document,
            new CodeGenOptions(
                NamespaceName: ns,
                ClassName: className,
                IncludeWindowWrapper: includeWindowWrapper && !isWindowTarget,
                UsePartialSplit: true,
                ModelSchema: modelSchema,
                SidecarSourcePath: relativeSidecar,
                EmitAsWindowClass: isWindowTarget,
                HandlesOwnInput: HandlesInput(Path.Combine(targetDir, $"{className}.cs"))));
        bundle = bundle with { PrimaryCode = PaintedPiecesCode.Qualify(bundle.PrimaryCode, document, ns, workspace.RootNamespace) };

        if (!ValidateSyntax(bundle.PrimaryCode, out string? primaryErr))
        {
            return new ProjectWriteResult(false, Array.Empty<string>(), "Generated Designer.cs failed syntax check.", primaryErr);
        }

        var written = new List<string>();
        SceneJsonSerializer.SaveToFile(sidecarPath, document);
        written.Add(sidecarPath);

        string designerPath = Path.Combine(targetDir, bundle.PrimaryFileName);
        File.WriteAllText(designerPath, bundle.PrimaryCode);
        written.Add(designerPath);

        if (!string.IsNullOrWhiteSpace(bundle.CompanionFileName) && !string.IsNullOrWhiteSpace(bundle.CompanionCode))
        {
            string companionPath = Path.Combine(targetDir, bundle.CompanionFileName);
            if (!File.Exists(companionPath))
            {
                File.WriteAllText(companionPath, bundle.CompanionCode);
                written.Add(companionPath);
            }
        }

        return new ProjectWriteResult(
            true,
            written,
            $"Saved {className} ({written.Count} file(s) via Partial .Designer.cs + JSON).");
    }

    private static ProjectWriteResult SaveViaDirectAstRewrite(
        ProjectWorkspace workspace,
        SceneDocument document,
        ProjectSceneDescriptor? existingScene,
        ProjectModelDescriptor? modelSchema)
    {
        if (existingScene is null || string.IsNullOrWhiteSpace(existingScene.FilePath) || !File.Exists(existingScene.FilePath))
        {
            return new ProjectWriteResult(
                false,
                Array.Empty<string>(),
                "Direct AST Rewrite requires an existing .cs scene file.",
                "Select an existing C# scene or use Partial .Designer.cs mode to create a new one.");
        }

        string originalSource = File.ReadAllText(existingScene.FilePath);
        bool usesProvidedBuilder = ExistingDescribeTakesUiBuilder(originalSource, existingScene.Name);
        string describeBody = CSharpSceneGenerator.GenerateDescribeBody(
            document,
            new CodeGenOptions(
                NamespaceName: string.IsNullOrWhiteSpace(existingScene.Namespace) ? workspace.RootNamespace : existingScene.Namespace,
                ClassName: existingScene.Name,
                ModelSchema: modelSchema),
            usesProvidedBuilder: usesProvidedBuilder);
        describeBody = PaintedPiecesCode.Qualify(describeBody, document,
            string.IsNullOrWhiteSpace(existingScene.Namespace) ? workspace.RootNamespace : existingScene.Namespace, workspace.RootNamespace);

        string? rewritten = RewriteDescribeMethodInSource(originalSource, existingScene.Name, describeBody);
        if (rewritten is null)
        {
            return new ProjectWriteResult(
                false,
                Array.Empty<string>(),
                $"Could not locate Describe(...) in '{Path.GetFileName(existingScene.FilePath)}'.",
                "Target class or Describe method was not found.");
        }

        if (!ValidateSyntax(rewritten, out string? syntaxError))
        {
            return new ProjectWriteResult(
                false,
                Array.Empty<string>(),
                "Rewritten C# failed syntax validation; original file was not modified.",
                syntaxError);
        }

        File.WriteAllText(existingScene.FilePath, rewritten);
        return new ProjectWriteResult(
            true,
            [existingScene.FilePath],
            $"Rewrote {existingScene.Name}.Describe(...) directly in {Path.GetFileName(existingScene.FilePath)}.");
    }

    private static bool ExistingDescribeTakesUiBuilder(string source, string targetClassName)
    {
        SyntaxNode root = CSharpSyntaxTree.ParseText(source).GetRoot();
        foreach (TypeDeclarationSyntax typeDecl in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
        {
            if (!string.Equals(typeDecl.Identifier.Text, targetClassName, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (MethodDeclarationSyntax method in typeDecl.Members.OfType<MethodDeclarationSyntax>())
            {
                if (!string.Equals(method.Identifier.Text, "Describe", StringComparison.Ordinal))
                {
                    continue;
                }

                return method.ParameterList.Parameters.Any(p =>
                    p.Type is not null && p.Type.ToString().EndsWith("UiBuilder", StringComparison.Ordinal));
            }
        }

        return false;
    }

    public static string? RewriteDescribeMethodInSource(
        string originalSource,
        string targetClassName,
        string newDescribeBodyStatements)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(originalSource);
        SyntaxNode root = tree.GetRoot();

        string wrappedBlockCode = $"{{\r\n{newDescribeBodyStatements}    }}";
        BlockSyntax? replacementBlock = SyntaxFactory.ParseStatement(wrappedBlockCode) as BlockSyntax;
        if (replacementBlock is null)
        {
            return null;
        }

        var rewriter = new DescribeMethodBodyRewriter(targetClassName, replacementBlock);
        SyntaxNode updatedRoot = rewriter.Visit(root);
        if (!rewriter.RewroteMethod)
        {
            return null;
        }

        return updatedRoot.ToFullString();
    }

    public static ProjectWriteResult SaveWidgetToProject(
        ProjectWorkspace workspace,
        WidgetDescriptor widget,
        SceneDocument document,
        ProjectModelDescriptor? modelSchema = null,
        string? modelParameterName = null,
        bool promoteToUiWidgetAttribute = true)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(widget);
        ArgumentNullException.ThrowIfNull(document);

        if (string.IsNullOrWhiteSpace(widget.SourceFilePath) || !File.Exists(widget.SourceFilePath))
        {
            return new ProjectWriteResult(
                false,
                Array.Empty<string>(),
                $"Source file for widget '{widget.DisplayName}' not found.",
                "Widget source file is missing.");
        }

        string originalSource = File.ReadAllText(widget.SourceFilePath);
        string widgetBody = CSharpSceneGenerator.GenerateWidgetBody(
            document,
            new CodeGenOptions(
                NamespaceName: string.IsNullOrWhiteSpace(widget.Namespace) ? workspace.RootNamespace : widget.Namespace,
                ClassName: widget.DeclaringTypeName,
                ModelSchema: modelSchema),
            widget.UiBuilderParameterName,
            modelParameterName,
            widget.Parameters.Where(p => p.Name != modelParameterName).ToDictionary(p => p.Name, p => p.TypeName, StringComparer.Ordinal),
            widget.IdParameterName);
        widgetBody = PaintedPiecesCode.Qualify(widgetBody, document,
            string.IsNullOrWhiteSpace(widget.Namespace) ? workspace.RootNamespace : widget.Namespace, workspace.RootNamespace);

        int expectedNonUiParams = widget.Parameters.Count + (widget.AcceptsId ? 1 : 0);
        string? rewritten = RewriteWidgetMethodInSource(
            originalSource,
            widget.DeclaringTypeName,
            widget.MethodName,
            widgetBody,
            expectedNonUiParams,
            promoteToUiWidgetAttribute,
            [.. PointerLooks.All.Where(look => PointerLooks.UsedIn(document, look.State) && widget.Parameters.All(p => p.Name != look.Parameter))
                .Select(look => look.Parameter)]);

        if (rewritten is null)
        {
            return new ProjectWriteResult(
                false,
                Array.Empty<string>(),
                $"Could not locate {widget.DeclaringTypeName}.{widget.MethodName}(...) in '{Path.GetFileName(widget.SourceFilePath)}'.",
                "Target widget method was not found.");
        }

        if (!ValidateSyntax(rewritten, out string? syntaxError))
        {
            return new ProjectWriteResult(
                false,
                Array.Empty<string>(),
                "Rewritten widget C# failed syntax validation; original file was not modified.",
                syntaxError);
        }

        File.WriteAllText(widget.SourceFilePath, rewritten);
        string attrNote = promoteToUiWidgetAttribute && !widget.IsExplicitAttribute ? " (decorated with [UiWidget])" : string.Empty;
        return new ProjectWriteResult(
            true,
            [widget.SourceFilePath],
            $"Saved widget {widget.DeclaringTypeName}.{widget.MethodName}(...) in {Path.GetFileName(widget.SourceFilePath)}{attrNote}.");
    }

    // A window whose own file already takes its input passes it on itself.
    private static bool HandlesInput(string path) => File.Exists(path) && CSharpSyntaxTree.ParseText(File.ReadAllText(path)).GetRoot()
        .DescendantNodes().OfType<MethodDeclarationSyntax>().Any(method => method.Identifier.Text == "OnInput");

    /// <summary>Why an element can't be a widget of its own; null when it can.</summary>
    internal static string? WhyNotAWidget(SceneNode node)
    {
        // A widget is told whether it is hovered or pressed itself, and nothing else of the scene's.
        if (node.VisibleWhen is not null || node.Overrides.Any(look => look.Text is not null || !PointerLooks.IsState(look.When.StateName)))
        {
            return "It changes with the scene's state, which a widget can't see.";
        }

        if (node.Children.Any(child => PointerLooks.UsedIn(child)))
        {
            return "Something in it has a hover or pressed look of its own. Make that part a widget first.";
        }

        if (node.TextBindingProperty is not null || node.Repeat is not null)
        {
            return "It shows the scene's own data, which a widget can't see.";
        }

        return node.ShapeId is not null ? "It uses a shape kept in this scene." : node.Children.Select(WhyNotAWidget).FirstOrDefault(why => why is not null);
    }

    /// <summary>Writes an element as a widget of the project's own: a method in a new file, whose texts are parameters so
    /// each use can say something else.</summary>
    /// <param name="workspace">The project.</param>
    /// <param name="node">The element.</param>
    /// <param name="name">The method's name, or null to name it after the element.</param>
    /// <returns>The result, and the call that puts the same thing back in the scene.</returns>
    internal static (ProjectWriteResult Result, WidgetInvocationSpec? Call) CreateWidget(ProjectWorkspace workspace, SceneNode node, string? name = null)
    {
        string folder = Path.Combine(workspace.ProjectDirectory, "Widgets");
        string wanted = CSharpSceneGenerator.SanitizeTypeName(Pascal(string.IsNullOrWhiteSpace(name) ? node.Id ?? "Widget" : name)), method = wanted;
        for (int n = 2; File.Exists(Path.Combine(folder, method + "Widget.cs")) || workspace.Widgets.Any(w => w.MethodName == method); n++)
        {
            method = $"{wanted}{n}";
        }

        var parameters = new Dictionary<string, string>(StringComparer.Ordinal);
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        SceneNode Bind(SceneNode at)
        {
            if (at.Text is { } text)
            {
                string basis = CSharpSceneGenerator.SanitizeFieldName(Pascal(at.Id ?? "text")), parameter = basis;
                for (int n = 2; parameter is "ui" or "id" or "hovered" or "pressed" || parameters.ContainsKey(parameter); n++)
                {
                    parameter = $"{basis}{n}";
                }

                parameters[parameter] = "string";
                texts[parameter] = CSharpSceneGenerator.Quote(text.Content);
                at = at with { TextBindingProperty = parameter };
            }

            return at with { Children = [.. at.Children.Select(Bind)] };
        }

        SceneNode bound = Bind(node);
        string body = CSharpSceneGenerator.GenerateWidgetBody(new SceneDocument { Name = method, RootNodes = [bound] },
            new CodeGenOptions(workspace.RootNamespace, method + "Widget"), parameters: parameters, idParameterName: "id");
        (string State, string Parameter)[] pointer = [.. PointerLooks.All.Where(look => PointerLooks.Uses(node, look.State))];
        string signature = string.Concat(texts.Select(text => $",\n        string {text.Key} = {text.Value}")
            .Concat(pointer.Select(look => $",\n        bool {look.Parameter} = false")));
        // Using other widgets, or shapes of the project's, needs their namespaces.
        IEnumerable<string> namespaces = Everything(node).SelectMany(n => new[] { n.Widget?.Namespace, n.ProjectShape?.Namespace }).OfType<string>()
            .Where(ns => ns.Length > 0 && ns != workspace.RootNamespace && ns != "ScratchGround").Distinct().Order(StringComparer.Ordinal);
        string code = $$"""
            using ScratchGround;
            {{string.Concat(namespaces.Select(ns => $"using {ns};\n"))}}
            namespace {{workspace.RootNamespace}};

            public static class {{method}}Widget
            {
                [UiWidget]
                public static void {{method}}(UiBuilder ui, string id{{signature}})
                {
            {{body.TrimEnd()}}
                }
            }

            """.ReplaceLineEndings("\n");
        if (!ValidateSyntax(code, out string? error))
        {
            return (new ProjectWriteResult(false, [], "Couldn't write this element as a widget.", error), null);
        }

        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, method + "Widget.cs");
        File.WriteAllText(path, code);
        return (new ProjectWriteResult(true, [path], $"Saved {method} as a widget. Add more of it from Widgets."),
            new WidgetInvocationSpec(method + "Widget", method, workspace.RootNamespace, method, Arguments:
                texts.Concat(pointer.Select(look => KeyValuePair.Create(look.Parameter, look.State))).ToDictionary(StringComparer.Ordinal)));
    }

    private static IEnumerable<SceneNode> Everything(SceneNode node) => node.Children.SelectMany(Everything).Prepend(node);

    // "primary-card" is PrimaryCard.
    private static string Pascal(string id) => string.Concat(id.Split(['-', '_', ' ', '.'], StringSplitOptions.RemoveEmptyEntries)
        .Select(part => char.ToUpperInvariant(part[0]) + part[1..]));

    public static string? RewriteWidgetMethodInSource(
        string originalSource,
        string targetTypeName,
        string methodName,
        string newBodyStatements,
        int? expectedNonUiParamCount = null,
        bool promoteToUiWidgetAttribute = true,
        IReadOnlyList<string>? newFlags = null)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(originalSource);
        SyntaxNode root = tree.GetRoot();

        string wrappedBlockCode = $"{{\r\n{newBodyStatements}    }}";
        BlockSyntax? replacementBlock = SyntaxFactory.ParseStatement(wrappedBlockCode) as BlockSyntax;
        if (replacementBlock is null)
        {
            return null;
        }

        string simpleType = targetTypeName;
        int dot = simpleType.LastIndexOf('.');
        if (dot >= 0)
        {
            simpleType = simpleType[(dot + 1)..];
        }

        var rewriter = new WidgetMethodBodyRewriter(
            simpleType,
            methodName,
            expectedNonUiParamCount,
            replacementBlock,
            promoteToUiWidgetAttribute,
            newFlags ?? []);
        SyntaxNode updatedRoot = rewriter.Visit(root);
        if (!rewriter.RewroteMethod)
        {
            return null;
        }

        return updatedRoot.ToFullString();
    }

    public static ProjectWriteResult CreateNewWindow(
        ProjectWorkspace workspace,
        string windowName,
        string sceneClassName,
        float width = 960f,
        float height = 640f)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        string safeWindow = CSharpSceneGenerator.SanitizeTypeName(windowName);
        if (!safeWindow.EndsWith("Window", StringComparison.Ordinal))
        {
            safeWindow += "Window";
        }

        string safeScene = CSharpSceneGenerator.SanitizeTypeName(sceneClassName);
        string ns = workspace.RootNamespace;
        string code = $$"""
            using ScratchGround;

            namespace {{ns}};

            public sealed class {{safeWindow}} : WindowsUiWindow
            {
                private const float WindowWidth = {{width:0.##}}f;
                private const float WindowHeight = {{height:0.##}}f;
                private readonly {{safeScene}} scene = new();

                public {{safeWindow}}() : base(CreateOptions())
                {
                }

                protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout) =>
                    scene.Describe(ui, layout);

                protected override void OnActivate(ArrangedElement element) =>
                    scene.Activate(element.Options.Interaction?.Action);

                protected override bool HasActiveAnimations() => scene.HasActiveAnimations;

                protected override void AdvanceAnimations(double elapsedSeconds, double _) =>
                    scene.AdvanceAnimations(elapsedSeconds);

                protected override ElementFrame PresentFrame(ElementFrame frame) =>
                    scene.PresentFrame(frame);

                private static WindowsUiHostOptions CreateOptions()
                {
                    WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;
                    PixelSize size = WindowsUiGeometry.ToPixels(WindowWidth, WindowHeight, monitor.Dpi);
                    ScreenPixelRect bounds = WindowsUiGeometry.CenteredWithin(monitor.WorkArea, size);
                    return new WindowsUiHostOptions("{{safeWindow}}", bounds, topmost: false, showInTaskbar: true);
                }
            }
            """;

        string path = Path.Combine(workspace.ProjectDirectory, $"{safeWindow}.cs");
        File.WriteAllText(path, code);
        return new ProjectWriteResult(true, [path], $"Created window {safeWindow}.cs.");
    }

    public static ProjectWriteResult CreateNewShape(
        ProjectWorkspace workspace,
        CustomShapeSpec shape)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(shape);

        string shapesDir = Path.Combine(workspace.ProjectDirectory, "Shapes");
        Directory.CreateDirectory(shapesDir);

        string aspectClass = CSharpShapeAspectGenerator.GenerateAspectClassName(shape);
        string raw = CSharpShapeAspectGenerator.GenerateStandalone(shape, workspace.RootNamespace);
        string annotated = raw.Replace(
            $"public sealed record {aspectClass}",
            $"[UiShape(\"{shape.Name}\", Category = \"Custom\")]\r\npublic sealed record {aspectClass}",
            StringComparison.Ordinal);

        string path = Path.Combine(shapesDir, $"{aspectClass}.cs");
        File.WriteAllText(path, annotated);
        return new ProjectWriteResult(true, [path], $"Created shape aspect {aspectClass}.cs.");
    }

    public static ProjectWriteResult CreateNewAnimation(
        ProjectWorkspace workspace,
        AnimationTrackSpec track)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(track);

        string animDir = Path.Combine(workspace.ProjectDirectory, "Animations");
        Directory.CreateDirectory(animDir);

        string safeName = CSharpSceneGenerator.SanitizeTypeName(track.Id);
        if (!safeName.EndsWith("Animation", StringComparison.Ordinal))
        {
            safeName += "Animation";
        }

        string easing = $"Easing.{track.Easing}";
        double duration = double.IsFinite(track.DurationSeconds) && track.DurationSeconds > 0 ? track.DurationSeconds : 0.25;
        string code = $$"""
            using ScratchGround;

            namespace {{workspace.RootNamespace}};

            [UiAnimation("{{track.Id}}", Category = "Custom")]
            public static class {{safeName}}
            {
                [UiAnimation("{{track.Id}}")]
                public static ScalarTransition CreateTransition() =>
                    new(0f, {{duration:0.###}}, {{easing}});
            }
            """;

        string path = Path.Combine(animDir, $"{safeName}.cs");
        File.WriteAllText(path, code);
        return new ProjectWriteResult(true, [path], $"Created animation {safeName}.cs.");
    }

    /// <summary>Writes the class of a style's pieces into the project, where the scenes that use them can name them.</summary>
    /// <returns>The file, or null when it is as it should be already.</returns>
    /// <exception cref="IOException">The file is someone's own, not one the Designer wrote.</exception>
    internal static string? SavePieces(ProjectWorkspace workspace, string style, IReadOnlyList<ScratchGround.Style.StylePiece> pieces,
        ScratchGround.Style.StyleTheme theme)
    {
        string path = PiecesPath(workspace, style);
        string code = PaintedPiecesCode.Generate(workspace.RootNamespace, style, pieces, theme);
        string? now = File.Exists(path) ? File.ReadAllText(path) : null;
        if (now is not null && !PaintedPiecesCode.IsGenerated(now))
        {
            throw new IOException($"{Path.GetFileName(path)} is a file of your own, so it was left alone.");
        }

        if (now == code)
        {
            return null;
        }

        File.WriteAllText(path, code);
        return path;
    }

    internal static string PiecesPath(ProjectWorkspace workspace, string style) =>
        Path.Combine(workspace.ProjectDirectory, PaintedPiecesCode.ClassName(style) + ".cs");

    private static bool ValidateSyntax(string code, out string? error)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(code);
        Diagnostic? firstError = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        if (firstError is not null)
        {
            error = firstError.ToString();
            return false;
        }

        error = null;
        return true;
    }

    private static string EnsureSceneSuffix(string name) =>
        name.EndsWith("Scene", StringComparison.Ordinal) ? name : $"{name}Scene";

    private static string EnsureWindowSuffix(string name) =>
        name.EndsWith("Window", StringComparison.Ordinal) ? name : $"{name}Window";

    private sealed class DescribeMethodBodyRewriter(string targetClassName, BlockSyntax replacementBlock)
        : CSharpSyntaxRewriter
    {
        private bool insideTargetClass;
        public bool RewroteMethod { get; private set; }

        public override SyntaxNode? VisitClassDeclaration(ClassDeclarationSyntax node)
        {
            bool prev = insideTargetClass;
            if (string.Equals(node.Identifier.Text, targetClassName, StringComparison.Ordinal))
            {
                insideTargetClass = true;
            }

            SyntaxNode? visited = base.VisitClassDeclaration(node);
            insideTargetClass = prev;
            return visited;
        }

        public override SyntaxNode? VisitMethodDeclaration(MethodDeclarationSyntax node)
        {
            if (insideTargetClass &&
                !RewroteMethod &&
                string.Equals(node.Identifier.Text, "Describe", StringComparison.Ordinal) &&
                node.ReturnType.ToString().Contains("ElementDescription", StringComparison.Ordinal))
            {
                RewroteMethod = true;
                BlockSyntax formattedBlock = replacementBlock
                    .WithLeadingTrivia(SyntaxFactory.CarriageReturnLineFeed, SyntaxFactory.Whitespace("    "))
                    .WithTrailingTrivia(SyntaxFactory.CarriageReturnLineFeed);

                return node
                    .WithExpressionBody(null)
                    .WithSemicolonToken(default)
                    .WithBody(formattedBlock);
            }

            return base.VisitMethodDeclaration(node);
        }
    }

    private sealed class WidgetMethodBodyRewriter(
        string targetTypeName,
        string methodName,
        int? expectedNonUiParamCount,
        BlockSyntax replacementBlock,
        bool promoteToUiWidgetAttribute,
        IReadOnlyList<string> newFlags) : CSharpSyntaxRewriter
    {
        private bool insideTargetType;
        public bool RewroteMethod { get; private set; }

        public override SyntaxNode? VisitClassDeclaration(ClassDeclarationSyntax node)
        {
            bool prev = insideTargetType;
            if (string.Equals(node.Identifier.Text, targetTypeName, StringComparison.Ordinal))
            {
                insideTargetType = true;
            }

            SyntaxNode? visited = base.VisitClassDeclaration(node);
            insideTargetType = prev;
            return visited;
        }

        public override SyntaxNode? VisitStructDeclaration(StructDeclarationSyntax node)
        {
            bool prev = insideTargetType;
            if (string.Equals(node.Identifier.Text, targetTypeName, StringComparison.Ordinal))
            {
                insideTargetType = true;
            }

            SyntaxNode? visited = base.VisitStructDeclaration(node);
            insideTargetType = prev;
            return visited;
        }

        public override SyntaxNode? VisitMethodDeclaration(MethodDeclarationSyntax node)
        {
            if (insideTargetType &&
                !RewroteMethod &&
                string.Equals(node.Identifier.Text, methodName, StringComparison.Ordinal) &&
                (expectedNonUiParamCount is null ||
                 Math.Max(0, node.ParameterList.Parameters.Count - 1) == expectedNonUiParamCount.Value))
            {
                RewroteMethod = true;
                BlockSyntax formattedBlock = replacementBlock
                    .WithLeadingTrivia(SyntaxFactory.CarriageReturnLineFeed, SyntaxFactory.Whitespace("    "))
                    .WithTrailingTrivia(SyntaxFactory.CarriageReturnLineFeed);

                MethodDeclarationSyntax updated = node
                    .WithExpressionBody(null)
                    .WithSemicolonToken(default)
                    .WithBody(formattedBlock);
                foreach (string flag in newFlags)
                {
                    // Optional, so the widget's other uses stay as they are.
                    updated = updated.AddParameterListParameters(SyntaxFactory.Parameter(SyntaxFactory.Identifier(flag))
                        .WithType(SyntaxFactory.PredefinedType(SyntaxFactory.Token(SyntaxKind.BoolKeyword)).WithLeadingTrivia(SyntaxFactory.Space)
                            .WithTrailingTrivia(SyntaxFactory.Space))
                        .WithDefault(SyntaxFactory.EqualsValueClause(SyntaxFactory.Token(SyntaxKind.EqualsToken).WithLeadingTrivia(SyntaxFactory.Space)
                            .WithTrailingTrivia(SyntaxFactory.Space), SyntaxFactory.LiteralExpression(SyntaxKind.FalseLiteralExpression))));
                }

                if (promoteToUiWidgetAttribute && !HasUiWidgetAttribute(updated))
                {
                    SyntaxTriviaList leading = updated.GetLeadingTrivia();
                    string indent = ExtractIndent(leading);
                    AttributeListSyntax attrList = SyntaxFactory.AttributeList(
                            SyntaxFactory.SingletonSeparatedList(
                                SyntaxFactory.Attribute(SyntaxFactory.IdentifierName("UiWidget"))))
                        .WithLeadingTrivia(leading)
                        .WithTrailingTrivia(SyntaxFactory.CarriageReturnLineFeed);

                    updated = updated
                        .WithLeadingTrivia(SyntaxFactory.Whitespace(indent))
                        .WithAttributeLists(updated.AttributeLists.Insert(0, attrList));
                }

                return updated;
            }

            return base.VisitMethodDeclaration(node);
        }

        private static bool HasUiWidgetAttribute(MethodDeclarationSyntax method)
        {
            foreach (AttributeListSyntax list in method.AttributeLists)
            {
                foreach (AttributeSyntax attr in list.Attributes)
                {
                    string name = attr.Name.ToString();
                    int lastDot = name.LastIndexOf('.');
                    string simple = lastDot >= 0 ? name[(lastDot + 1)..] : name;
                    if (string.Equals(simple, "UiWidget", StringComparison.Ordinal) ||
                        string.Equals(simple, "UiWidgetAttribute", StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static string ExtractIndent(SyntaxTriviaList leading)
        {
            for (int i = leading.Count - 1; i >= 0; i--)
            {
                if (leading[i].IsKind(SyntaxKind.WhitespaceTrivia))
                {
                    return leading[i].ToFullString();
                }

                if (leading[i].IsKind(SyntaxKind.EndOfLineTrivia))
                {
                    break;
                }
            }

            return "    ";
        }
    }
}
