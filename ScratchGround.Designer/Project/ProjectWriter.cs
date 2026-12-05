using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Persistence;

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
                EmitAsWindowClass: isWindowTarget));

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
        string describeBody = CSharpSceneGenerator.GenerateDescribeBody(
            document,
            new CodeGenOptions(
                NamespaceName: string.IsNullOrWhiteSpace(existingScene.Namespace) ? workspace.RootNamespace : existingScene.Namespace,
                ClassName: existingScene.Name,
                ModelSchema: modelSchema));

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

                protected override IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout) =>
                    scene.Describe(layout);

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
}
