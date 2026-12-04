using System.Xml.Linq;
using Microsoft.Build.Locator;
using Microsoft.Build.Construction;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.MSBuild;
using EvaluationProject = Microsoft.Build.Evaluation.Project;
using EvaluationProjectCollection = Microsoft.Build.Evaluation.ProjectCollection;

namespace ScratchGround.Visualiser.Analysis;

internal static class MsBuildRegistration
{
    private static readonly object Gate = new();

    internal static void EnsureRegistered()
    {
        lock (Gate)
        {
            if (!MSBuildLocator.IsRegistered)
            {
                MSBuildLocator.RegisterDefaults();
            }
        }
    }
}

internal sealed class RoslynAnalysisBackend : IAnalysisBackend
{
    private const int MaximumDiagnostics = 100;
    private const int MaximumSourceExcerptLines = 12;
    private const int MaximumSourceExcerptCharacters = 1600;

    private sealed record SyntaxContext(SyntaxTree Tree, SyntaxNode Root, SemanticModel SemanticModel);

    private sealed record ProjectContext(
        Project Project,
        Compilation Compilation,
        IReadOnlyList<SyntaxContext> SyntaxTrees);

    private sealed record ProjectMetadata(
        IReadOnlyList<string> Configurations,
        IReadOnlyList<string> TargetFrameworks,
        bool UsesConfigurationFallback);

    private sealed record BranchContext(string Id, string Predicate, string Arm);

    private sealed record BranchDescription(string Predicate, IReadOnlyList<string> Alternatives);

    public Task<CodeIndex> LoadAsync(LoadRequest request, CancellationToken cancellationToken) =>
        LoadAsync(request, null, cancellationToken);

    public async Task<CodeIndex> LoadAsync(LoadRequest request, IProgress<AnalysisProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        string path = Path.GetFullPath(request.Path);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("The selected project or solution does not exist.", path);
        }

        string extension = Path.GetExtension(path);
        if (!extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".sln", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".slnx", StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException("Choose a C# project (.csproj) or solution (.sln or .slnx).");
        }

        progress?.Report(new("Locating MSBuild"));
        MsBuildRegistration.EnsureRegistered();
        var properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Configuration"] = request.Configuration
        };
        if (!string.IsNullOrWhiteSpace(request.TargetFramework))
        {
            properties["TargetFramework"] = request.TargetFramework;
        }

        var diagnostics = new List<AnalysisDiagnostic>();
        using MSBuildWorkspace workspace = MSBuildWorkspace.Create(properties);
        workspace.RegisterWorkspaceFailedHandler(diagnostic =>
        {
            AnalysisDiagnosticSeverity severity = diagnostic.Diagnostic.Kind == WorkspaceDiagnosticKind.Failure
                ? AnalysisDiagnosticSeverity.Error
                : AnalysisDiagnosticSeverity.Warning;
            AddDiagnostic(diagnostics, new(severity, diagnostic.Diagnostic.Message));
        });

        Solution solution;
        ProjectId? selectedProjectId = null;
        var workspaceProgress = new WorkspaceProgress(progress);
        progress?.Report(new("Opening workspace", Path.GetFileName(path)));
        if (extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            Project rootProject = await workspace.OpenProjectAsync(path, progress: workspaceProgress,
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            selectedProjectId = rootProject.Id;
            solution = rootProject.Solution;
        }
        else
        {
            solution = await workspace.OpenSolutionAsync(path, progress: workspaceProgress,
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        progress?.Report(new("Reading solution configurations"));
        string[] solutionConfigurations = [];
        if (!extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                solutionConfigurations = await ReadSolutionConfigurationsAsync(path, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                AddDiagnostic(diagnostics, new(AnalysisDiagnosticSeverity.Warning,
                    $"Could not read solution configurations: {exception.Message}"));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var projectContexts = new List<ProjectContext>();
        int csharpProjectCount = solution.Projects.Count(project => project.Language == LanguageNames.CSharp);
        foreach (Project project in
                 solution.Projects.OrderBy(project => project.Name, StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!string.Equals(project.Language, LanguageNames.CSharp, StringComparison.Ordinal))
            {
                continue;
            }

            progress?.Report(new("Compiling source", project.Name, projectContexts.Count, csharpProjectCount));
            Compilation? compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);
            if (compilation is null)
            {
                AddDiagnostic(diagnostics, new(AnalysisDiagnosticSeverity.Error,
                    $"Could not create a C# compilation for project '{project.Name}'."));
                continue;
            }

            var syntaxTrees = new List<SyntaxContext>();
            foreach (SyntaxTree tree in compilation.SyntaxTrees)
            {
                cancellationToken.ThrowIfCancellationRequested();
                SyntaxNode root = await tree.GetRootAsync(cancellationToken).ConfigureAwait(false);
                syntaxTrees.Add(new(tree, root, compilation.GetSemanticModel(tree)));
            }

            projectContexts.Add(new(project, compilation, Array.AsReadOnly(syntaxTrees.ToArray())));
            AddCompilerDiagnostics(compilation, diagnostics, cancellationToken);
        }

        var nodes = new List<AnalysisNode>();
        var nodesById = new Dictionary<SymbolId, AnalysisNode>();
        var entryPoints = new List<EntryPoint>();
        foreach (ProjectContext context in projectContexts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new("Indexing methods", context.Project.Name));
            foreach (SyntaxContext syntax in context.SyntaxTrees)
            {
                foreach (SyntaxNode syntaxNode in syntax.Root.DescendantNodesAndSelf())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    IMethodSymbol? method = GetDeclaredMethod(syntax.SemanticModel, syntaxNode, cancellationToken);
                    if (method is not null)
                    {
                        AddMethodNode(context.Project, method, GetLocation(syntaxNode.GetLocation()), nodes, nodesById);
                    }
                }
            }

            IMethodSymbol? entryPoint = context.Compilation.GetEntryPoint(cancellationToken);
            if (entryPoint is null)
            {
                continue;
            }

            bool isTopLevel = IsTopLevelEntryPoint(context);
            SourceLocation? location = isTopLevel
                ? FindTopLevelLocation(context)
                : GetLocation(entryPoint.Locations.FirstOrDefault(source => source.IsInSource));
            AnalysisNode entryNode = AddMethodNode(context.Project, entryPoint, location, nodes, nodesById,
                isTopLevel ? "Top-level statements" : null,
                isTopLevel ? GetTopLevelExcerpt(context) : null);
            entryPoints.Add(new(entryNode.Id, context.Project.Name, location,
                isTopLevel ? EntryPointKind.TopLevelStatements : EntryPointKind.Declared)
            {
                ProjectId = context.Project.Id.Id.ToString("N")
            });
        }

        var calls = new List<CallSite>();
        foreach (ProjectContext context in projectContexts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new("Resolving call sites", context.Project.Name));
            foreach (SyntaxContext syntax in context.SyntaxTrees)
            {
                foreach (SyntaxNode callSyntax in syntax.Root.DescendantNodesAndSelf().Where(IsCallSyntax))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (syntax.SemanticModel.GetEnclosingSymbol(callSyntax.SpanStart, cancellationToken) is not
                        IMethodSymbol caller)
                    {
                        continue;
                    }

                    AnalysisNode callerNode = AddMethodNode(context.Project, caller,
                        GetLocation(caller.Locations.FirstOrDefault(source => source.IsInSource)), nodes, nodesById);
                    SymbolInfo symbolInfo = syntax.SemanticModel.GetSymbolInfo(callSyntax, cancellationToken);
                    BranchContext? branch = GetCallBranch(context.Project, caller, callSyntax);
                    if (symbolInfo.Symbol is IMethodSymbol target && target.MethodKind != MethodKind.DelegateInvoke)
                    {
                        AddResolvedCall(target, callerNode.Id, callSyntax, projectContexts, nodes, nodesById, calls,
                            branch: branch);
                    }
                    else if (symbolInfo.CandidateSymbols.OfType<IMethodSymbol>().Any())
                    {
                        foreach (IMethodSymbol candidate in symbolInfo.CandidateSymbols.OfType<IMethodSymbol>().Take(8))
                        {
                            AddResolvedCall(candidate, callerNode.Id, callSyntax, projectContexts, nodes, nodesById,
                                calls, CallResolution.CandidateTarget, branch);
                        }
                    }
                    else
                    {
                        AddUnresolvedCall(context.Project, callerNode.Id, callSyntax, nodes, nodesById, calls, branch);
                    }
                }
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (projectContexts.Count == 0)
        {
            AddDiagnostic(diagnostics, new(AnalysisDiagnosticSeverity.Error,
                "The selected input did not contain a loadable C# project."));
        }

        var branches = new List<BranchSite>();
        foreach (ProjectContext context in projectContexts)
        {
            progress?.Report(new("Indexing branch choices", context.Project.Name));
            foreach (SyntaxContext syntax in context.SyntaxTrees)
            {
                foreach (SyntaxNode branchSyntax in syntax.Root.DescendantNodesAndSelf().Where(IsBranchSyntax))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (syntax.SemanticModel.GetEnclosingSymbol(branchSyntax.SpanStart, cancellationToken) is not
                            IMethodSymbol method || GetBranchDescription(branchSyntax) is not { } description)
                    {
                        continue;
                    }

                    SymbolId methodId = CreateMethodId(context.Project, method.OriginalDefinition);
                    SourceLocation? location = GetLocation(branchSyntax.GetLocation());
                    string id = CreateBranchId(methodId, branchSyntax.GetLocation());
                    branches.Add(new(id, methodId, location, description.Predicate,
                        Array.AsReadOnly(description.Alternatives.ToArray())));
                }
            }
        }

        progress?.Report(new("Resolving callback registrations"));
        List<FlowLink> callbackLinks = BuildCallbackFlowLinks(projectContexts, nodes, nodesById,
            cancellationToken);
        progress?.Report(new("Indexing continuation boundaries"));
        List<FlowLink> continuationLinks = BuildContinuationFlowLinks(projectContexts, nodes, nodesById,
            cancellationToken);

        var sourceProjects = new List<SourceProject>(projectContexts.Count);
        foreach (ProjectContext context in projectContexts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new("Reading project configurations", context.Project.Name,
                sourceProjects.Count, projectContexts.Count));
            ProjectMetadata metadata = ReadProjectMetadata(context.Project.FilePath ?? path, request, diagnostics,
                cancellationToken);
            IReadOnlyList<string> availableConfigurations = solutionConfigurations.Length > 0
                ? Array.AsReadOnly(solutionConfigurations)
                : metadata.Configurations;
            sourceProjects.Add(new SourceProject(context.Project.Id.Id.ToString("N"), context.Project.Name,
                context.Project.FilePath ?? path, context.Project.AssemblyName,
                context.Compilation.Options.OutputKind is OutputKind.ConsoleApplication or OutputKind.WindowsApplication
                    or OutputKind.WindowsRuntimeApplication,
                Array.AsReadOnly(availableConfigurations.ToArray()),
                Array.AsReadOnly(metadata.TargetFrameworks.ToArray()),
                solutionConfigurations.Length == 0 && metadata.UsesConfigurationFallback));
        }

        string? selectedProjectKey = selectedProjectId is { } projectId ? projectId.Id.ToString("N") : null;
        SourceProject? selectedProject = selectedProjectKey is null
            ? null
            : sourceProjects.FirstOrDefault(project => project.Id == selectedProjectKey);
        string[] configurations = solutionConfigurations.Length > 0
            ? solutionConfigurations
            : selectedProject?.Configurations.ToArray() ??
              sourceProjects.FirstOrDefault()?.Configurations.ToArray() ?? [];

        AnalysisDiagnostic[] finalDiagnosticSnapshot;
        lock (diagnostics)
        {
            finalDiagnosticSnapshot = diagnostics.ToArray();
        }

        progress?.Report(new("Creating graph snapshot"));
        FlowLink[] callLinks = calls.Select((call, index) => new FlowLink(
            CreateCallLinkId(call, index), call.Caller, call.Target, FlowLinkKind.Call, call.Resolution,
            call.Location, call.Expression, BranchId: call.BranchId, BranchPredicate: call.BranchPredicate,
            BranchArm: call.BranchArm)).ToArray();
        return new CodeIndex(path, Array.AsReadOnly(nodes.ToArray()), Array.AsReadOnly(calls.ToArray()),
            Array.AsReadOnly(entryPoints.ToArray()), Array.AsReadOnly(finalDiagnosticSnapshot))
        {
            WorkspaceName = Path.GetFileNameWithoutExtension(path),
            Projects = Array.AsReadOnly(sourceProjects.ToArray()),
            Configurations = Array.AsReadOnly(configurations),
            FlowLinks = Array.AsReadOnly(callLinks.Concat(callbackLinks).Concat(continuationLinks).ToArray()),
            Branches = Array.AsReadOnly(branches.ToArray())
        };
    }

    public Task<CallNeighborhood> GetCallsAsync(CodeIndex index, SymbolId root, CallDirection direction, int limit,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(index);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.Run(() => index.GetNeighborhood(root, direction, limit), cancellationToken);
    }

    private sealed class WorkspaceProgress(IProgress<AnalysisProgress>? progress) : IProgress<ProjectLoadProgress>
    {
        public void Report(ProjectLoadProgress value) => progress?.Report(new(
            $"Workspace: {value.Operation}", Path.GetFileName(value.FilePath)));
    }

    private static IMethodSymbol? GetDeclaredMethod(SemanticModel model, SyntaxNode node,
        CancellationToken cancellationToken) => node switch
    {
        BaseMethodDeclarationSyntax method => model.GetDeclaredSymbol(method, cancellationToken),
        AccessorDeclarationSyntax accessor => model.GetDeclaredSymbol(accessor, cancellationToken),
        LocalFunctionStatementSyntax localFunction => model.GetDeclaredSymbol(localFunction, cancellationToken),
        _ => null
    };

    private static bool IsCallSyntax(SyntaxNode node) => node is InvocationExpressionSyntax or
        ObjectCreationExpressionSyntax or ImplicitObjectCreationExpressionSyntax or ConstructorInitializerSyntax;

    private static void AddResolvedCall(IMethodSymbol target, SymbolId caller,
        SyntaxNode callSyntax, IReadOnlyList<ProjectContext> projects, ICollection<AnalysisNode> nodes,
        IDictionary<SymbolId, AnalysisNode> nodesById, ICollection<CallSite> calls,
        CallResolution? forcedResolution = null, BranchContext? branch = null)
    {
        IMethodSymbol definition = target.OriginalDefinition;
        string assemblyName = definition.ContainingAssembly?.Identity.Name ?? "External";
        ProjectContext[] matchingProjects = projects.Where(project =>
                string.Equals(project.Project.AssemblyName, assemblyName, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (matchingProjects.Length == 1)
        {
            ProjectContext targetContext = matchingProjects[0];
            AnalysisNode targetNode = AddMethodNode(targetContext.Project, definition,
                GetLocation(definition.Locations.FirstOrDefault(source => source.IsInSource)), nodes, nodesById);
            CallResolution resolution = forcedResolution ??
                                        (IsVirtualDispatch(definition)
                                            ? CallResolution.CandidateTarget
                                            : CallResolution.DeclaredTarget);
            calls.Add(CreateCallSite(caller, targetNode.Id, callSyntax, resolution, branch));
            return;
        }

        if (matchingProjects.Length > 1)
        {
            foreach (ProjectContext targetContext in matchingProjects)
            {
                AnalysisNode targetNode = AddMethodNode(targetContext.Project, definition,
                    GetLocation(definition.Locations.FirstOrDefault(source => source.IsInSource)), nodes, nodesById);
                calls.Add(CreateCallSite(caller, targetNode.Id, callSyntax, CallResolution.CandidateTarget, branch));
            }

            return;
        }

        SymbolId externalId = CreateExternalId(definition);
        string signature = FormatMethod(definition);
        AddNode(new(externalId, definition.Name, $"External boundary · {assemblyName}\n{signature}", assemblyName,
                AnalysisNodeKind.ExternalBoundary,
                GetLocation(definition.Locations.FirstOrDefault(source => source.IsInSource))),
            nodes, nodesById);
        calls.Add(CreateCallSite(caller, externalId, callSyntax,
            forcedResolution ?? CallResolution.ExternalBoundary, branch));
    }

    private static void AddUnresolvedCall(Project project, SymbolId caller, SyntaxNode callSyntax,
        ICollection<AnalysisNode> nodes, IDictionary<SymbolId, AnalysisNode> nodesById, ICollection<CallSite> calls,
        BranchContext? branch)
    {
        SourceLocation? location = GetLocation(callSyntax.GetLocation());
        string expression = callSyntax.ToString();
        string siteKey = location is null
            ? expression
            : $"{location.FilePath}|{location.Line}|{location.Column}|{expression}";
        var id = new SymbolId($"unresolved|{caller.Value}|{siteKey}");
        AddNode(new(id, "Unresolved call", expression, project.Name, AnalysisNodeKind.UnresolvedBoundary, location),
            nodes, nodesById);
        calls.Add(new(caller, id, location, expression, CallResolution.Unresolved,
            branch?.Predicate, branch?.Arm, branch?.Id));
    }

    private static CallSite CreateCallSite(SymbolId caller, SymbolId target, SyntaxNode syntax,
        CallResolution resolution, BranchContext? branch) =>
        new(caller, target, GetLocation(syntax.GetLocation()), syntax.ToString(), resolution,
            branch?.Predicate, branch?.Arm, branch?.Id);

    private static BranchContext? GetCallBranch(Project project, IMethodSymbol method, SyntaxNode callSyntax)
    {
        foreach (SyntaxNode ancestor in callSyntax.AncestorsAndSelf())
        {
            if (GetBranchDescription(ancestor) is not { } description ||
                GetBranchArm(ancestor, callSyntax) is not { } arm)
            {
                continue;
            }

            string id = CreateBranchId(CreateMethodId(project, method.OriginalDefinition), ancestor.GetLocation());
            return new(id, description.Predicate, arm);
        }

        return null;
    }

    private static string? GetBranchArm(SyntaxNode branchSyntax, SyntaxNode callSyntax)
    {
        switch (branchSyntax)
        {
            case IfStatementSyntax conditional when conditional.Statement.Span.Contains(callSyntax.Span):
                return "true";
            case IfStatementSyntax conditional when conditional.Else?.Statement.Span.Contains(callSyntax.Span) == true:
                return "false";
            case ConditionalExpressionSyntax conditional when conditional.WhenTrue.Span.Contains(callSyntax.Span):
                return "true";
            case ConditionalExpressionSyntax conditional when conditional.WhenFalse.Span.Contains(callSyntax.Span):
                return "false";
            case SwitchStatementSyntax switchStatement:
            {
                SwitchSectionSyntax? section = callSyntax.AncestorsAndSelf().OfType<SwitchSectionSyntax>()
                    .FirstOrDefault(candidate => candidate.Parent == switchStatement);
                return section is null ? null : string.Join(" | ", section.Labels.Select(label => label.ToString()));
            }
            case SwitchExpressionSyntax switchExpression:
            {
                SwitchExpressionArmSyntax? arm = callSyntax.AncestorsAndSelf().OfType<SwitchExpressionArmSyntax>()
                    .FirstOrDefault(candidate => candidate.Parent == switchExpression);
                return arm is null ? null : arm.Pattern.ToString();
            }
            case WhileStatementSyntax loop when loop.Statement.Span.Contains(callSyntax.Span):
                return "body once";
            case ForStatementSyntax loop when loop.Statement.Span.Contains(callSyntax.Span):
                return "body once";
            case ForEachStatementSyntax loop when loop.Statement.Span.Contains(callSyntax.Span):
                return "body once";
            case DoStatementSyntax loop when loop.Statement.Span.Contains(callSyntax.Span):
                return "body once";
            default:
                return null;
        }
    }

    private static BranchDescription? GetBranchDescription(SyntaxNode syntax) => syntax switch
    {
        IfStatementSyntax conditional => new(conditional.Condition.ToString(), ["true", "false"]),
        ConditionalExpressionSyntax conditional => new(conditional.Condition.ToString(), ["true", "false"]),
        SwitchStatementSyntax switchStatement => new(switchStatement.Expression.ToString(),
            switchStatement.Sections
                .Select(section => string.Join(" | ", section.Labels.Select(label => label.ToString())))
                .Distinct(StringComparer.Ordinal).ToArray()),
        SwitchExpressionSyntax switchExpression => new(switchExpression.GoverningExpression.ToString(),
            switchExpression.Arms.Select(arm => arm.Pattern.ToString()).Distinct(StringComparer.Ordinal).ToArray()),
        WhileStatementSyntax loop => new(loop.Condition.ToString(), ["body once", "exit"]),
        ForStatementSyntax loop => new(loop.Condition?.ToString() ?? "for-loop condition", ["body once", "exit"]),
        ForEachStatementSyntax loop => new($"{loop.Identifier} in {loop.Expression}", ["body once", "exit"]),
        DoStatementSyntax loop => new(loop.Condition.ToString(), ["body once", "stop"]),
        _ => null
    };

    private static bool IsBranchSyntax(SyntaxNode syntax) => GetBranchDescription(syntax) is not null;

    private static string CreateBranchId(SymbolId method, Location location) =>
        $"{method.Value}|branch|{location.SourceTree?.FilePath}|{location.SourceSpan.Start}";

    private static string CreateCallLinkId(CallSite call, int index) =>
        $"call|{call.Caller.Value}|{call.Target.Value}|{call.Location?.FilePath}|{call.Location?.Line}|{index}";

    private static List<FlowLink> BuildCallbackFlowLinks(IReadOnlyList<ProjectContext> projects,
        ICollection<AnalysisNode> nodes, IDictionary<SymbolId, AnalysisNode> nodesById,
        CancellationToken cancellationToken)
    {
        var registrations = new List<FlowLink>();
        foreach (ProjectContext context in projects)
        {
            foreach (SyntaxContext syntax in context.SyntaxTrees)
            {
                foreach (InvocationExpressionSyntax invocation in
                         syntax.Root.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (syntax.SemanticModel.GetSymbolInfo(invocation, cancellationToken).Symbol is not
                            IMethodSymbol { Name: "Run", ContainingType.Name: "WindowsUiHost" } runMethod ||
                        syntax.SemanticModel.GetEnclosingSymbol(invocation.SpanStart, cancellationToken) is not
                            IMethodSymbol registrationOwner)
                    {
                        continue;
                    }

                    AnalysisNode ownerNode = AddMethodNode(context.Project, registrationOwner,
                        GetLocation(registrationOwner.Locations.FirstOrDefault(location => location.IsInSource)),
                        nodes, nodesById);
                    for (int argumentIndex = 0;
                         argumentIndex < invocation.ArgumentList.Arguments.Count;
                         argumentIndex++)
                    {
                        ArgumentSyntax argument = invocation.ArgumentList.Arguments[argumentIndex];
                        IParameterSymbol? parameter = GetArgumentParameter(runMethod, argument, argumentIndex);
                        if (parameter?.Type.TypeKind == TypeKind.Delegate)
                        {
                            AddCallbackRegistration(context, ownerNode.Id, parameter.Name, argument.Expression,
                                argument, projects, nodes, nodesById, registrations, cancellationToken);
                            continue;
                        }

                        if (syntax.SemanticModel.GetSymbolInfo(argument.Expression, cancellationToken).Symbol is
                                IMethodSymbol factory && factory.ReturnType.Name == "WindowsUiHostCallbacks")
                        {
                            foreach (SyntaxReference reference in factory.DeclaringSyntaxReferences)
                            {
                                if (reference.GetSyntax(cancellationToken) is not MethodDeclarationSyntax
                                    {
                                        ExpressionBody.Expression: BaseObjectCreationExpressionSyntax
                                        factoryCreation
                                    } ||
                                    factoryCreation.Initializer is null)
                                {
                                    continue;
                                }

                                foreach (AssignmentExpressionSyntax assignment in factoryCreation.Initializer
                                             .Expressions
                                             .OfType<AssignmentExpressionSyntax>())
                                {
                                    if (GetSimpleName(assignment.Left) is { } callbackName)
                                    {
                                        AddCallbackRegistration(context, ownerNode.Id, callbackName, assignment.Right,
                                            assignment, projects, nodes, nodesById, registrations, cancellationToken);
                                    }
                                }
                            }

                            continue;
                        }

                        if (syntax.SemanticModel.GetSymbolInfo(argument.Expression, cancellationToken).Symbol is
                            not ILocalSymbol local)
                        {
                            continue;
                        }

                        foreach (SyntaxReference reference in local.DeclaringSyntaxReferences)
                        {
                            if (reference.GetSyntax(cancellationToken) is not VariableDeclaratorSyntax variable ||
                                variable.Initializer?.Value is not ObjectCreationExpressionSyntax creation ||
                                syntax.SemanticModel.GetTypeInfo(creation, cancellationToken).Type is not
                                    INamedTypeSymbol { Name: "WindowsUiHostCallbacks" } ||
                                creation.Initializer is null)
                            {
                                continue;
                            }

                            foreach (AssignmentExpressionSyntax assignment in creation.Initializer.Expressions
                                         .OfType<AssignmentExpressionSyntax>())
                            {
                                string? callbackName = syntax.SemanticModel.GetSymbolInfo(assignment.Left,
                                    cancellationToken).Symbol?.Name ?? GetSimpleName(assignment.Left);
                                if (callbackName is not null)
                                {
                                    AddCallbackRegistration(context, ownerNode.Id, callbackName, assignment.Right,
                                        assignment, projects, nodes, nodesById, registrations, cancellationToken);
                                }
                            }
                        }
                    }
                }
            }
        }

        var dispatches = new List<FlowLink>();
        foreach (ProjectContext context in projects)
        {
            foreach (SyntaxContext syntax in context.SyntaxTrees)
            {
                foreach (InvocationExpressionSyntax invocation in
                         syntax.Root.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (syntax.SemanticModel.GetSymbolInfo(invocation, cancellationToken).Symbol is not
                            IMethodSymbol { MethodKind: MethodKind.DelegateInvoke } ||
                        syntax.SemanticModel.GetEnclosingSymbol(invocation.SpanStart, cancellationToken) is not
                            IMethodSymbol dispatchMethod || dispatchMethod.ContainingType?.Name != "WindowsUiHost" ||
                        GetCallbackName(invocation) is not { } callbackName)
                    {
                        continue;
                    }

                    AnalysisNode dispatchNode = AddMethodNode(context.Project, dispatchMethod,
                        GetLocation(dispatchMethod.Locations.FirstOrDefault(location => location.IsInSource)),
                        nodes, nodesById);
                    foreach (FlowLink registration in registrations.Where(link =>
                                 string.Equals(link.CallbackName, callbackName, StringComparison.OrdinalIgnoreCase)))
                    {
                        dispatches.Add(new(
                            $"dispatch|{dispatchNode.Id.Value}|{callbackName}|{registration.Target.Value}|{invocation.SpanStart}",
                            dispatchNode.Id, registration.Target, FlowLinkKind.CallbackDispatch,
                            CallResolution.CandidateTarget, GetLocation(invocation.GetLocation()),
                            $"WindowsUiHost later dispatches the registered '{callbackName}' callback.", callbackName));
                    }
                }
            }
        }

        registrations.AddRange(dispatches);
        return registrations;
    }

    private static IParameterSymbol? GetArgumentParameter(IMethodSymbol method, ArgumentSyntax argument, int index)
    {
        string? namedParameter = argument.NameColon?.Name.Identifier.ValueText;
        return namedParameter is null
            ? index < method.Parameters.Length ? method.Parameters[index] : null
            : method.Parameters.FirstOrDefault(parameter => parameter.Name == namedParameter);
    }

    private static string? GetSimpleName(ExpressionSyntax expression) => expression switch
    {
        IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
        MemberAccessExpressionSyntax memberAccess => memberAccess.Name.Identifier.ValueText,
        _ => null
    };

    private static IMethodSymbol? GetCallbackMethod(SemanticModel semanticModel, ExpressionSyntax expression,
        CancellationToken cancellationToken)
    {
        if (semanticModel.GetSymbolInfo(expression, cancellationToken).Symbol is IMethodSymbol method)
        {
            return method;
        }

        if (expression is AnonymousFunctionExpressionSyntax lambda)
        {
            return semanticModel.GetEnclosingSymbol(lambda.Body.SpanStart, cancellationToken) as IMethodSymbol;
        }

        return null;
    }

    private static void AddCallbackRegistration(ProjectContext ownerContext, SymbolId owner, string callbackName,
        ExpressionSyntax callbackExpression, SyntaxNode registrationSyntax, IReadOnlyList<ProjectContext> projects,
        ICollection<AnalysisNode> nodes, IDictionary<SymbolId, AnalysisNode> nodesById,
        ICollection<FlowLink> registrations, CancellationToken cancellationToken)
    {
        ProjectContext? syntaxContext = projects.FirstOrDefault(context =>
            context.SyntaxTrees.Any(syntax => syntax.Tree == callbackExpression.SyntaxTree));
        if (syntaxContext is null)
        {
            return;
        }

        SemanticModel semanticModel = syntaxContext.Compilation.GetSemanticModel(callbackExpression.SyntaxTree);
        IMethodSymbol? callbackMethod = GetCallbackMethod(semanticModel, callbackExpression, cancellationToken);
        SourceLocation? location = GetLocation(registrationSyntax.GetLocation());
        if (callbackMethod is null)
        {
            SymbolId unresolved = new($"unresolved-callback|{owner.Value}|{callbackName}|{location?.Line}");
            AddNode(new(unresolved, $"Unresolved {callbackName} callback", registrationSyntax.ToString(),
                ownerContext.Project.Name, AnalysisNodeKind.UnresolvedBoundary, location), nodes, nodesById);
            registrations.Add(new($"registration|{owner.Value}|{callbackName}|unresolved", owner, unresolved,
                FlowLinkKind.Registration, CallResolution.Unresolved, location,
                "The source-visible delegate registration could not be resolved to a unique method.", callbackName));
            return;
        }

        string assemblyName = callbackMethod.ContainingAssembly?.Identity.Name ?? string.Empty;
        ProjectContext? targetContext = projects.FirstOrDefault(context =>
            string.Equals(context.Project.AssemblyName, assemblyName, StringComparison.OrdinalIgnoreCase));
        if (targetContext is null)
        {
            return;
        }

        SourceLocation? targetLocation =
            GetLocation(callbackMethod.Locations.FirstOrDefault(source => source.IsInSource))
            ?? GetLocation(callbackExpression.GetLocation());
        AnalysisNode callbackNode = AddMethodNode(targetContext.Project, callbackMethod, targetLocation,
            nodes, nodesById, $"{callbackName} callback");
        CallResolution resolution = IsVirtualDispatch(callbackMethod)
            ? CallResolution.CandidateTarget
            : CallResolution.DeclaredTarget;
        registrations.Add(new(
            $"registration|{owner.Value}|{callbackName}|{callbackNode.Id.Value}|{location?.FilePath}|{location?.Line}",
            owner, callbackNode.Id, FlowLinkKind.Registration, resolution, location,
            $"'{callbackName}' is assigned a source-visible delegate target: {registrationSyntax}.", callbackName));
    }

    private static string? GetCallbackName(InvocationExpressionSyntax invocation)
    {
        string expression = invocation.AncestorsAndSelf().OfType<ConditionalAccessExpressionSyntax>()
            .OrderByDescending(conditional => conditional.Span.Length)
            .FirstOrDefault()?.ToString() ?? invocation.Expression.ToString();
        int invokeIndex = expression.LastIndexOf(".Invoke", StringComparison.Ordinal);
        string receiver = invokeIndex >= 0 ? expression[..invokeIndex] : expression;
        string[] names = receiver.Split(['.', '?'],
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return names.Length == 0 ? null : names[^1];
    }

    private static List<FlowLink> BuildContinuationFlowLinks(IReadOnlyList<ProjectContext> projects,
        ICollection<AnalysisNode> nodes, IDictionary<SymbolId, AnalysisNode> nodesById,
        CancellationToken cancellationToken)
    {
        var links = new List<FlowLink>();
        foreach (ProjectContext context in projects)
        {
            foreach (SyntaxContext syntax in context.SyntaxTrees)
            {
                foreach (AwaitExpressionSyntax awaitExpression in
                         syntax.Root.DescendantNodesAndSelf().OfType<AwaitExpressionSyntax>())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (syntax.SemanticModel.GetEnclosingSymbol(awaitExpression.SpanStart, cancellationToken) is not
                        IMethodSymbol caller)
                    {
                        continue;
                    }

                    AnalysisNode callerNode = AddMethodNode(context.Project, caller,
                        GetLocation(caller.Locations.FirstOrDefault(location => location.IsInSource)), nodes,
                        nodesById);
                    SourceLocation? location = GetLocation(awaitExpression.GetLocation());
                    SymbolId boundaryId = CreateContinuationId(callerNode.Id, awaitExpression.GetLocation());
                    string expression = awaitExpression.Expression.ToString();
                    AddNode(new(boundaryId, "Async continuation boundary",
                        $"Awaited expression: {expression}\nThe logical continuation stack is not reconstructed.",
                        context.Project.Name, AnalysisNodeKind.UnresolvedBoundary, location), nodes, nodesById);
                    links.Add(new($"continuation|{boundaryId.Value}", callerNode.Id, boundaryId,
                        FlowLinkKind.Continuation, CallResolution.Unresolved, location,
                        "Await schedules a later continuation; the logical continuation stack is not reconstructed."));
                }
            }
        }

        return links;
    }

    private static SymbolId CreateContinuationId(SymbolId method, Location location) =>
        new($"continuation|{method.Value}|{location.SourceTree?.FilePath}|{location.SourceSpan.Start}");

    private static AnalysisNode AddMethodNode(Project project, IMethodSymbol method, SourceLocation? location,
        ICollection<AnalysisNode> nodes, IDictionary<SymbolId, AnalysisNode> nodesById, string? titleOverride = null,
        string? sourceExcerptOverride = null)
    {
        IMethodSymbol definition = method.OriginalDefinition;
        SymbolId id = CreateMethodId(project, definition);
        string? sourceExcerpt = sourceExcerptOverride ?? GetSourceExcerpt(definition);
        if (nodesById.TryGetValue(id, out AnalysisNode? existing))
        {
            if ((existing.Location is null && location is not null) ||
                (titleOverride is not null && existing.Title != titleOverride) ||
                (existing.SourceExcerpt is null && sourceExcerpt is not null))
            {
                var enriched = existing with
                {
                    Location = existing.Location ?? location,
                    Title = titleOverride ?? existing.Title,
                    SourceExcerpt = existing.SourceExcerpt ?? sourceExcerpt
                };
                nodesById[id] = enriched;
                ReplaceNode(nodes, existing, enriched);
                return enriched;
            }

            return existing;
        }

        string containingType = definition.ContainingType?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)
                                ?? "Top-level statements";
        AnalysisNode node = new(id, titleOverride ?? definition.Name,
            $"{project.Name} · {containingType}\n{FormatMethod(definition)}", project.Name,
            AnalysisNodeKind.Method,
            location ?? GetLocation(definition.Locations.FirstOrDefault(source => source.IsInSource)))
        {
            SourceProjectId = project.Id.Id.ToString("N"),
            SourceExcerpt = sourceExcerpt
        };
        AddNode(node, nodes, nodesById);
        return node;
    }

    private static SymbolId CreateMethodId(Project project, IMethodSymbol method)
    {
        if (method.MethodKind == MethodKind.AnonymousFunction &&
            method.Locations.FirstOrDefault(location => location.IsInSource) is { } lambdaLocation)
        {
            return new(
                $"{project.Id.Id:N}|lambda|{lambdaLocation.SourceTree?.FilePath}|{lambdaLocation.SourceSpan.Start}");
        }

        string symbol = method.GetDocumentationCommentId() ??
                        method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        return new($"{project.Id.Id:N}|{symbol}");
    }

    private static SymbolId CreateExternalId(IMethodSymbol method)
    {
        string assembly = method.ContainingAssembly?.Identity.ToString() ?? "unknown";
        string symbol = method.GetDocumentationCommentId() ??
                        method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        return new($"external|{assembly}|{symbol}");
    }

    private static bool IsVirtualDispatch(IMethodSymbol method) =>
        method.IsVirtual || method.IsOverride || method.IsAbstract ||
        method.ContainingType?.TypeKind == TypeKind.Interface;

    private static bool IsTopLevelEntryPoint(ProjectContext context) =>
        context.SyntaxTrees.Any(syntax =>
            syntax.Root is CompilationUnitSyntax compilationUnit &&
            compilationUnit.Members.OfType<GlobalStatementSyntax>().Any());

    private static SourceLocation? FindTopLevelLocation(ProjectContext context)
    {
        GlobalStatementSyntax? firstStatement = context.SyntaxTrees
            .SelectMany(syntax => (syntax.Root as CompilationUnitSyntax)?.Members.OfType<GlobalStatementSyntax>() ?? [])
            .FirstOrDefault();
        return firstStatement is null ? null : GetLocation(firstStatement.GetLocation());
    }

    private static string FormatMethod(IMethodSymbol method) =>
        method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);

    private static string? GetSourceExcerpt(IMethodSymbol method)
    {
        if (method.DeclaringSyntaxReferences.Length == 0)
        {
            return null;
        }

        return LimitSourceExcerpt(method.DeclaringSyntaxReferences[0].GetSyntax().ToFullString());
    }

    private static string? GetTopLevelExcerpt(ProjectContext context)
    {
        string source = string.Concat(context.SyntaxTrees
            .SelectMany(syntax => (syntax.Root as CompilationUnitSyntax)?.Members.OfType<GlobalStatementSyntax>() ?? [])
            .Take(MaximumSourceExcerptLines)
            .Select(statement => statement.ToFullString()));
        return LimitSourceExcerpt(source);
    }

    private static string? LimitSourceExcerpt(string source)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return null;
        }

        string[] lines = source.Split(["\r\n", "\n", "\r"], StringSplitOptions.None);
        bool truncated = lines.Length > MaximumSourceExcerptLines || source.Length > MaximumSourceExcerptCharacters;
        string excerpt = string.Join(Environment.NewLine, lines.Take(MaximumSourceExcerptLines));
        if (excerpt.Length > MaximumSourceExcerptCharacters)
        {
            excerpt = excerpt[..MaximumSourceExcerptCharacters];
            truncated = true;
        }

        return excerpt.TrimEnd() + (truncated ? Environment.NewLine + "…" : string.Empty);
    }

    private static Task<string[]> ReadSolutionConfigurationsAsync(string path,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Path.GetExtension(path).Equals(".sln", StringComparison.OrdinalIgnoreCase))
        {
            SolutionFile solution = SolutionFile.Parse(path);
            string[] configurations = solution.SolutionConfigurations
                .Select(configuration => configuration.ConfigurationName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            return Task.FromResult(configurations);
        }

        string[] values = XDocument.Load(path).Descendants()
            .Where(element => element.Name.LocalName == "BuildType")
            .Select(element => (string?)element.Attribute("Name"))
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return Task.FromResult(values);
    }

    private static ProjectMetadata ReadProjectMetadata(string path, LoadRequest request,
        ICollection<AnalysisDiagnostic> diagnostics, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var globalProperties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Configuration"] = request.Configuration
            };
            if (!string.IsNullOrWhiteSpace(request.TargetFramework))
            {
                globalProperties["TargetFramework"] = request.TargetFramework;
            }

            using var collection = new EvaluationProjectCollection(globalProperties);
            EvaluationProject evaluatedProject = collection.LoadProject(path);
            var configurations = new List<string>();
            AddSeparatedValues(evaluatedProject.GetPropertyValue("Configurations"), configurations);
            if (evaluatedProject.ConditionedProperties.TryGetValue("Configuration", out var conditionedValues))
            {
                configurations.AddRange(conditionedValues);
            }

            var targetFrameworks = new List<string>();
            AddSeparatedValues(evaluatedProject.GetPropertyValue("TargetFrameworks"), targetFrameworks);
            AddSeparatedValues(evaluatedProject.GetPropertyValue("TargetFramework"), targetFrameworks);
            string[] distinctConfigurations = configurations
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            string[] distinctTargetFrameworks = targetFrameworks
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            bool usesFallback = distinctConfigurations.Length == 0;
            if (usesFallback)
            {
                distinctConfigurations =
                [
                    string.IsNullOrWhiteSpace(request.Configuration)
                        ? "Debug"
                        : request.Configuration
                ];
            }

            cancellationToken.ThrowIfCancellationRequested();
            collection.UnloadProject(evaluatedProject);
            return new(Array.AsReadOnly(distinctConfigurations), Array.AsReadOnly(distinctTargetFrameworks),
                usesFallback);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            AddDiagnostic(diagnostics, new(AnalysisDiagnosticSeverity.Warning,
                $"Could not evaluate project properties for '{Path.GetFileName(path)}': {exception.Message}"));
            return new([string.IsNullOrWhiteSpace(request.Configuration) ? "Debug" : request.Configuration], [], true);
        }
    }

    private static void AddSeparatedValues(string value, ICollection<string> destination)
    {
        foreach (string item in value.Split(';',
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            destination.Add(item);
        }
    }

    private static SourceLocation? GetLocation(Location? location)
    {
        if (location is null || !location.IsInSource)
        {
            return null;
        }

        FileLinePositionSpan line = location.GetLineSpan();
        return new(line.Path, line.StartLinePosition.Line + 1, line.StartLinePosition.Character + 1);
    }

    private static void AddNode(AnalysisNode node, ICollection<AnalysisNode> nodes,
        IDictionary<SymbolId, AnalysisNode> nodesById)
    {
        if (nodesById.TryAdd(node.Id, node))
        {
            nodes.Add(node);
        }
    }

    private static void ReplaceNode(ICollection<AnalysisNode> nodes, AnalysisNode oldNode, AnalysisNode newNode)
    {
        if (nodes is List<AnalysisNode> list)
        {
            int index = list.IndexOf(oldNode);
            if (index >= 0)
            {
                list[index] = newNode;
            }
        }
    }

    private static void AddCompilerDiagnostics(Compilation compilation, ICollection<AnalysisDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        foreach (Diagnostic diagnostic in compilation.GetDiagnostics(cancellationToken)
                     .Where(diagnostic => diagnostic.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning)
                     .Take(MaximumDiagnostics))
        {
            AnalysisDiagnosticSeverity severity = diagnostic.Severity == DiagnosticSeverity.Error
                ? AnalysisDiagnosticSeverity.Error
                : AnalysisDiagnosticSeverity.Warning;
            AddDiagnostic(diagnostics, new(severity, diagnostic.GetMessage(), GetLocation(diagnostic.Location)));
        }
    }

    private static void AddDiagnostic(ICollection<AnalysisDiagnostic> diagnostics, AnalysisDiagnostic diagnostic)
    {
        lock (diagnostics)
        {
            if (diagnostics.Count < MaximumDiagnostics)
            {
                diagnostics.Add(diagnostic);
            }
        }
    }
}