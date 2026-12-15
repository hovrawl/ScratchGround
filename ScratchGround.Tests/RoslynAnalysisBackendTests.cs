using ScratchGround.Visualiser.Analysis;

namespace ScratchGround.Tests;

[Collection("MSBuild workspace compatibility")]
public sealed class RoslynAnalysisBackendTests
{
    private readonly RoslynAnalysisBackend backend = new();

    [Fact]
    public async Task LibraryProjectOffersAnyMethodAsRootAndFindsDirectSourceCallee()
    {
        var progress = new List<AnalysisProgress>();
        CodeIndex index = await backend.LoadAsync(new(FixturePath("WorkspaceSpike", "AnalysisSpike.csproj")),
            new AnalysisProgressSink(value =>
            {
                lock (progress)
                {
                    progress.Add(value);
                }
            }), CancellationToken.None);

        Assert.Contains(progress, value => value.Stage.StartsWith("Workspace:") &&
                                           value.Item == "AnalysisSpike.csproj");
        Assert.Contains(progress, value => value.Stage == "Compiling source" && value.Item == "AnalysisSpike");
        Assert.Contains(progress, value => value.Stage == "Resolving call sites");
        Assert.Equal("Creating graph snapshot", progress.Last().Stage);

        Assert.Empty(index.EntryPoints);
        Assert.Equal("AnalysisSpike", index.WorkspaceName);
        Assert.Equal(2, index.SearchMethods("Calculator.Add", 10).Count);
        SourceProject project = Assert.Single(index.Projects);
        Assert.Equal("AnalysisSpike", project.Name);
        Assert.Contains("Debug", project.Configurations);
        Assert.Contains("Release", project.Configurations);
        Assert.Contains("net11.0", project.TargetFrameworks);
        AnalysisNode root = Assert.Single(index.SearchMethods("AnalysisSpike.Entry.Run", 10));
        Assert.Contains("Calculator.Add", root.SourceExcerpt);
        CallNeighborhood calls = await backend.GetCallsAsync(index, root.Id, CallDirection.Callees, 20,
            CancellationToken.None);
        CallSite call = Assert.Single(calls.Calls);
        AnalysisNode target = RequireNode(index, call.Target);

        Assert.Equal(CallResolution.DeclaredTarget, call.Resolution);
        Assert.Equal(AnalysisNodeKind.Method, target.Kind);
        Assert.Equal("AnalysisSpike", target.ProjectName);
        Assert.EndsWith("Caller.cs", call.Location!.FilePath, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(13, call.Location.Line);
    }

    [Theory]
    [InlineData("AnalysisSpike.sln")]
    [InlineData("AnalysisSpike.slnx")]
    public async Task SolutionBuildTypesPopulateConfigurationChoices(string solutionName)
    {
        CodeIndex index = await backend.LoadAsync(new(FixturePath("WorkspaceSpike", solutionName)),
            CancellationToken.None);

        Assert.Contains("Debug", index.Configurations);
        Assert.Contains("Release", index.Configurations);
    }

    [Fact]
    public async Task ProjectReferenceCallResolvesToReferencedSourceProject()
    {
        CodeIndex index = await backend.LoadAsync(new(FixturePath("CrossProject", "Client", "Client.csproj")),
            CancellationToken.None);
        AnalysisNode root = Assert.Single(index.SearchMethods("AnalysisClient.ClientEntry.Run", 10));
        CallNeighborhood calls = await backend.GetCallsAsync(index, root.Id, CallDirection.Callees, 20,
            CancellationToken.None);
        CallSite call = Assert.Single(calls.Calls);
        AnalysisNode target = RequireNode(index, call.Target);

        Assert.Equal(CallResolution.DeclaredTarget, call.Resolution);
        Assert.Equal(AnalysisNodeKind.Method, target.Kind);
        Assert.Equal("Dependency", target.ProjectName);
        Assert.Equal("Value", target.Title);
    }

    [Fact]
    public async Task TopLevelStatementsAreReportedAsAnExecutableEntryPoint()
    {
        CodeIndex index = await backend.LoadAsync(new(FixturePath("TopLevelSpike", "TopLevelSpike.csproj")),
            CancellationToken.None);
        EntryPoint entryPoint = Assert.Single(index.EntryPoints);
        AnalysisNode root = RequireNode(index, entryPoint.Method);
        CallNeighborhood calls = await backend.GetCallsAsync(index, root.Id, CallDirection.Callees, 20,
            CancellationToken.None);

        Assert.Equal(EntryPointKind.TopLevelStatements, entryPoint.Kind);
        Assert.Equal("Top-level statements", root.Title);
        Assert.Equal("Program.cs", Path.GetFileName(entryPoint.Location!.FilePath));
        Assert.Contains("TopLevelWorker.Run", root.SourceExcerpt);
        Assert.Contains(calls.Calls, call => index.FindNode(call.Target)?.Title == "Run");
        CallSite externalCall = Assert.Single(calls.Calls,
            call => call.Resolution == CallResolution.ExternalBoundary);
        Assert.Equal(AnalysisNodeKind.ExternalBoundary, RequireNode(index, externalCall.Target).Kind);
    }

    [Fact]
    public async Task WindowHookRegistrationAndHostDispatchRemainSeparateFlowLinks()
    {
        string projectPath = Path.Combine(RepositoryRoot(), "ScratchGround.Ui", "ScratchGround.Ui.csproj");
        CodeIndex index = await backend.LoadAsync(new(projectPath), CancellationToken.None);
        FlowLink registration = Assert.Single(index.FlowLinks, link =>
            link.Kind == FlowLinkKind.Registration && link.CallbackName == "Input");
        FlowLink dispatch = Assert.Single(index.FlowLinks, link =>
            link.Kind == FlowLinkKind.CallbackDispatch && link.CallbackName == "Input");
        AnalysisNode registrationSource = RequireNode(index, registration.Source);
        AnalysisNode callback = RequireNode(index, registration.Target);
        AnalysisNode dispatchSource = RequireNode(index, dispatch.Source);

        Assert.Equal("Run", registrationSource.Title);
        Assert.Equal("Input callback", callback.Title);
        Assert.Equal("DispatchInput", dispatchSource.Title);
        Assert.Equal(registration.Target, dispatch.Target);
        Assert.Contains("WindowsUiWindow", callback.Id.Value);
        Assert.Contains("OnInput", callback.Id.Value);
        Assert.Equal(CallResolution.CandidateTarget, registration.Resolution);

        string dockPath = Path.Combine(RepositoryRoot(), "Apps", "ScratchGround.Dock", "ScratchGround.Dock.csproj");
        CodeIndex dock = await backend.LoadAsync(new(dockPath), CancellationToken.None);
        AnalysisNode inputOverride = Assert.Single(dock.SearchMethods("DockWindow.OnInput", 10));
        AnalysisNode handleInput = Assert.Single(dock.SearchMethods("DockScene.HandleInput", 10));
        Assert.Contains(dock.Calls, call => call.Caller == inputOverride.Id && call.Target == handleInput.Id);
        Assert.Contains(dock.Branches, branch => branch.Method == handleInput.Id);
        Assert.Contains(dock.Calls, call => call.Caller == handleInput.Id && call.BranchId is not null);
    }

    [Fact]
    public async Task AwaitCreatesAContinuationBoundaryNotAnOrdinaryCallEdge()
    {
        CodeIndex index = await backend.LoadAsync(new(FixturePath("AsyncSpike", "AsyncSpike.csproj")),
            CancellationToken.None);
        AnalysisNode root = Assert.Single(index.SearchMethods("AnalysisAsync.Caller.RunAsync", 10));
        FlowLink continuation = Assert.Single(index.FlowLinks, link =>
            link.Kind == FlowLinkKind.Continuation && link.Source == root.Id);

        Assert.Equal(AnalysisNodeKind.UnresolvedBoundary, RequireNode(index, continuation.Target).Kind);
        Assert.Contains("logical continuation stack is not reconstructed", continuation.Evidence,
            StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(index.Calls, call => call.Target == continuation.Target);
    }

    [Fact]
    public async Task MultipleExecutableProjectsProduceDistinctEntryPoints()
    {
        CodeIndex index = await backend.LoadAsync(new(FixturePath("MultipleExecutables.slnx")),
            CancellationToken.None);

        Assert.Equal(2, index.EntryPoints.Count);
        Assert.Equal(2, index.EntryPoints.Select(entryPoint => entryPoint.Method).Distinct().Count());
        Assert.Contains(index.EntryPoints, entryPoint => entryPoint.ProjectName == "TopLevelSpike");
        Assert.Contains(index.EntryPoints, entryPoint => entryPoint.ProjectName == "SecondExecutable");
    }

    [Fact]
    public async Task UnresolvedCallRemainsAnExplicitBoundaryWithCompilerDiagnostic()
    {
        CodeIndex index = await backend.LoadAsync(new(FixturePath("UnresolvedSpike", "UnresolvedSpike.csproj")),
            CancellationToken.None);
        AnalysisNode root = Assert.Single(index.SearchMethods("AnalysisUnresolved.Caller.Run", 10));
        CallNeighborhood calls = await backend.GetCallsAsync(index, root.Id, CallDirection.Callees, 20,
            CancellationToken.None);
        CallSite call = Assert.Single(calls.Calls);

        Assert.Equal(CallResolution.Unresolved, call.Resolution);
        Assert.Equal(AnalysisNodeKind.UnresolvedBoundary, RequireNode(index, call.Target).Kind);
        Assert.Contains(index.Diagnostics, diagnostic => diagnostic.Severity == AnalysisDiagnosticSeverity.Error);
    }

    [Fact]
    public async Task MissingAssemblyReferenceLeavesPartialSourceIndexAndVisibleDiagnostic()
    {
        CodeIndex index = await backend.LoadAsync(
            new(FixturePath("MissingDependencySpike", "MissingDependencySpike.csproj")),
            CancellationToken.None);
        AnalysisNode root = Assert.Single(index.SearchMethods("MissingDependencySample.Caller.Run", 10));
        CallNeighborhood calls = await backend.GetCallsAsync(index, root.Id, CallDirection.Callees, 20,
            CancellationToken.None);

        Assert.NotEmpty(index.Diagnostics);
        Assert.Contains(index.Diagnostics, diagnostic =>
            diagnostic.Message.Contains("Missing", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(calls.Calls, call => call.Resolution == CallResolution.Unresolved);
    }

    [Fact]
    public async Task InvalidInputFailsWithAVisibleLoadError()
    {
        var exception = await Assert.ThrowsAsync<FileNotFoundException>(() =>
            backend.LoadAsync(new(FixturePath("missing.csproj")), CancellationToken.None));

        Assert.Contains("does not exist", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static string FixturePath(params string[] parts) =>
        Path.Combine(RepositoryRoot(), "ScratchGround.Tests", "AnalysisFixtures", Path.Combine(parts));

    private static string RepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ScratchGround.slnx")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new DirectoryNotFoundException("Could not find the ScratchGround solution root.");
        }

        return directory.FullName;
    }

    private static AnalysisNode RequireNode(CodeIndex index, SymbolId id) =>
        index.FindNode(id) ?? throw new InvalidOperationException($"Source node '{id}' was not indexed.");
}