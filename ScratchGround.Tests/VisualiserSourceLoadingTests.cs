using ScratchGround;
using ScratchGround.Visualiser;
using ScratchGround.Visualiser.Analysis;

namespace ScratchGround.Tests;

public sealed class VisualiserSourceLoadingTests
{
    [Fact]
    public async Task PendingLoadAnimatesLoadingStateAndClearsItOnCompletion()
    {
        var backend = new PendingBackend();
        using var session = new AnalysisSession(backend);
        var scene = new VisualiserScene(session);

        scene.LoadSource(new("fixture.csproj"));
        IProgress<AnalysisProgress> progress = await backend.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        using var adapter = new ClayLayoutAdapter(new Measuring());
        progress.Report(new("Resolving call sites", "Fixture", 1, 2));
        ElementFrame first = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
        ArrangedElement firstMarker = Assert.Single(first.Elements, element => element.Id == "loading-marker");
        Assert.Contains(first.Elements, element => element.Options.Interaction?.Action == "cancel-load");
        Assert.Contains(first.Commands.OfType<TextBoxCommand>(), command =>
            command.Text.Contains("Resolving call sites · Fixture · 1/2 projects completed in this stage"));
        Assert.Contains(first.Commands.OfType<TextBoxCommand>(), command =>
            command.Text.Contains("overall progress indeterminate"));

        scene.AdvanceAnimations(1);
        ElementFrame second = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
        ArrangedElement secondMarker = Assert.Single(second.Elements, element => element.Id == "loading-marker");
        ArrangedElement track = Assert.Single(second.Elements, element => element.Id == "loading-track");
        Assert.NotEqual(firstMarker.Bounds.X, secondMarker.Bounds.X);
        Assert.True(secondMarker.Bounds.X >= track.Bounds.X);
        Assert.True(secondMarker.Bounds.X + secondMarker.Bounds.Width <= track.Bounds.X + track.Bounds.Width);
        Assert.Equal(second.Commands.Count, second.CommandSources.Count);
        Assert.Contains(second.Commands.OfType<TextBoxCommand>(), command => command.Text.Contains("1s elapsed"));

        backend.Result.SetResult(new("fixture.csproj", [], [], [], []));
        Assert.True(SpinWait.SpinUntil(() => session.HasPendingCompletion, TimeSpan.FromSeconds(5)));
        ElementFrame completed = adapter.Arrange(scene.Describe(false), 1120, 720);
        Assert.DoesNotContain(completed.Elements, element => element.Id == "loading-marker");
        Assert.DoesNotContain(completed.Elements, element => element.Options.Interaction?.Action == "cancel-load");
    }

    [Fact]
    public async Task CancelingLoadDiscardsEvenAnAlreadyQueuedCompletion()
    {
        var backend = new PendingBackend();
        using var session = new AnalysisSession(backend);
        var scene = new VisualiserScene(session);
        scene.LoadSource(new("fixture.csproj"));
        backend.Result.SetResult(new("fixture.csproj", [], [], [], []));
        await WaitUntilAsync(() => session.HasPendingCompletion);

        using var adapter = new ClayLayoutAdapter(new Measuring());

        Assert.True(scene.Activate("cancel-load"));
        ElementFrame canceled = adapter.Arrange(scene.Describe(false), 1120, 720);
        Assert.DoesNotContain(canceled.Elements, element => element.Id == "loading-marker");
        Assert.Contains(canceled.Commands.OfType<TextBoxCommand>(), command =>
            command.Text.StartsWith("Source loading canceled."));
        Assert.False(scene.Activate("cancel-load"));
    }

    [Fact]
    public async Task FailedLoadReplacesLoadingIndicatorWithDiagnostic()
    {
        var backend = new PendingBackend();
        using var session = new AnalysisSession(backend);
        var scene = new VisualiserScene(session);
        scene.LoadSource(new("fixture.csproj"));
        backend.Result.SetException(new InvalidOperationException("fixture failure"));
        await WaitUntilAsync(() => session.HasPendingCompletion);

        using var adapter = new ClayLayoutAdapter(new Measuring());

        ElementFrame failed = adapter.Arrange(scene.Describe(false), 1120, 720);
        Assert.DoesNotContain(failed.Elements, element => element.Id == "loading-marker");
        Assert.Contains(failed.Commands.OfType<TextBoxCommand>(), command =>
            command.Text == "Source load failed: fixture failure");
    }
    [Fact]
    public void TrustedLoaderShowsFileAndFolderSelectionBeforeLoading()
    {
        var scene = new VisualiserScene();
        using var adapter = new ClayLayoutAdapter(new Measuring());

        ElementFrame frame = adapter.Arrange(scene.Describe(maximized: false), 1120, 720);

        Assert.Contains(frame.Commands.OfType<TextBoxCommand>(), command =>
            command.Text.Contains("Only load trusted source", StringComparison.Ordinal));
        Assert.Contains(frame.Commands.OfType<TextBoxCommand>(), command =>
            command.Text.Contains("FIXTURE DATA", StringComparison.Ordinal));
        Assert.Contains(frame.Elements, element => element.Options.Interaction?.Action == "load-source");

        Assert.True(scene.Activate("load-source"));
        ElementFrame picker = adapter.Arrange(scene.Describe(maximized: false), 1120, 720);
        Assert.Contains(picker.Elements, element => element.Options.Interaction?.Action == "pick-source-file");
        Assert.Contains(picker.Elements, element => element.Options.Interaction?.Action == "pick-source-folder");
    }

    [Fact]
    public async Task MatchingAnalysisCompletionReplacesFixtureGraphOnPresentedFrame()
    {
        var index = new CodeIndex("fixture.csproj",
            [
                new(new("source-root"), "SourceRoot", "Sample.Root.SourceRoot()", "Sample", AnalysisNodeKind.Method,
                    new("Root.cs", 3, 5))
                {
                    SourceProjectId = "sample",
                    SourceExcerpt = "public void SourceRoot() => SourceCallee();"
                },
                new(new("source-callee"), "SourceCallee", "Sample.Callee.SourceCallee()", "Sample",
                    AnalysisNodeKind.Method, new("Callee.cs", 8, 9)) { SourceProjectId = "sample" },
                new(new("other-root"), "OtherRoot", "Other.Root.Run()", "Other", AnalysisNodeKind.Method,
                    new("Other.cs", 2, 1)) { SourceProjectId = "other" }
            ],
            [
                new(new("source-root"), new("source-callee"), new("Root.cs", 5, 9), "SourceCallee()",
                    CallResolution.DeclaredTarget)
            ],
            [
                new(new("source-root"), "Sample", new("Root.cs", 3, 5), EntryPointKind.Declared)
                {
                    ProjectId = "sample"
                }
            ],
            [])
        {
            WorkspaceName = "Fixture workspace",
            Projects =
            [
                new("sample", "Sample", "sample.csproj", "Sample", true, ["Debug", "Release"],
                    ["net11.0"], false),
                new("other", "Other", "other.csproj", "Other", false, ["Debug", "Release"],
                    ["net11.0"], false)
            ],
            Configurations = ["Debug", "Release"],
            FlowLinks =
            [
                new("registration", new("source-root"), new("source-callee"), FlowLinkKind.Registration,
                    CallResolution.DeclaredTarget, new("Root.cs", 3, 5), "Input callback registration", "Input")
            ]
        };
        var backend = new ImmediateBackend(index);
        using var session = new AnalysisSession(backend);
        var scene = new VisualiserScene(session);

        Assert.True(scene.LoadSource(new("fixture.csproj")));
        await WaitUntilAsync(() => session.HasPendingCompletion);

        using (var adapter = new ClayLayoutAdapter(new Measuring()))
        {
            ElementFrame arranged = adapter.Arrange(scene.Describe(maximized: false), 1120, 720);
            ElementFrame presented = scene.PresentFrame(arranged);
            string[] labels = presented.Commands.OfType<TextBoxCommand>().Select(command => command.Text).ToArray();

            Assert.Contains("SourceRoot", labels);
            Assert.Contains("SourceCallee", labels);
            Assert.Contains("public void SourceRoot() => SourceCallee();", labels);
            Assert.Contains("Static source relationships are possibilities,", labels);
            Assert.DoesNotContain("Program.Main", labels);
            ArrangedElement callbackButton = Assert.Single(arranged.Elements, element =>
                element.Options.Interaction?.Action?.StartsWith("walk-callback:", StringComparison.Ordinal) == true);
            Assert.True(scene.Activate(callbackButton.Options.Interaction?.Action));
            ElementFrame callbackScenario = adapter.Arrange(scene.Describe(maximized: false), 1120, 720);
            string[] callbackLabels = scene.PresentFrame(callbackScenario).Commands.OfType<TextBoxCommand>()
                .Select(command => command.Text).ToArray();
            Assert.Contains(callbackLabels, label => label.Contains("Separate event entry", StringComparison.Ordinal));
            Assert.Contains("Hypothetical stack (assumed)", callbackLabels);

            Assert.True(scene.Activate("select-project:other"));
            ElementFrame selectedProject = adapter.Arrange(scene.Describe(maximized: false), 1120, 720);
            string[] selectedLabels = scene.PresentFrame(selectedProject).Commands.OfType<TextBoxCommand>()
                .Select(command => command.Text).ToArray();
            Assert.Contains("OtherRoot", selectedLabels);
        }

        Assert.True(scene.Activate("select-configuration:Release"));
        await WaitUntilAsync(() => session.HasPendingCompletion);
        scene.Describe(maximized: false);
        Assert.Equal("Release", backend.LastRequest?.Configuration);
    }

    [Fact]
    public async Task FolderLoadPrefersItsSoleTopLevelSolution()
    {
        var index = new CodeIndex("fixture.slnx", [], [], [], []);
        var backend = new ImmediateBackend(index);
        using var session = new AnalysisSession(backend);
        var scene = new VisualiserScene(session);
        string folder = FixtureFolder(".");

        Assert.True(scene.AcceptPickerSelection(folder, isFolder: true));
        await WaitUntilAsync(() => session.HasPendingCompletion);

        Assert.Equal(Path.Combine(folder, "MultipleExecutables.slnx"), backend.LastRequest?.Path);
    }

    [Fact]
    public void FolderWithMultipleSolutionsRequiresAnExplicitWorkspaceChoice()
    {
        var scene = new VisualiserScene();
        using var adapter = new ClayLayoutAdapter(new Measuring());

        Assert.True(scene.AcceptPickerSelection(FixtureFolder("WorkspaceSpike"), isFolder: true));
        ElementFrame frame = adapter.Arrange(scene.Describe(maximized: false), 1120, 720);
        int candidates = frame.Elements.Count(element =>
            element.Options.Interaction?.Action?.StartsWith("choose-workspace:", StringComparison.Ordinal) == true);

        Assert.Equal(3, candidates);
    }

    private sealed class PendingBackend : IAnalysisBackend
    {
        internal TaskCompletionSource<CodeIndex> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<IProgress<AnalysisProgress>> Started { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<CodeIndex> LoadAsync(LoadRequest request, IProgress<AnalysisProgress>? progress,
            CancellationToken cancellationToken)
        {
            Started.TrySetResult(progress!);
            return LoadAsync(request, cancellationToken);
        }

        public Task<CodeIndex> LoadAsync(LoadRequest request, CancellationToken cancellationToken) =>
            Result.Task.WaitAsync(cancellationToken);

        public Task<CallNeighborhood> GetCallsAsync(CodeIndex sourceIndex, SymbolId root, CallDirection direction,
            int limit, CancellationToken cancellationToken) =>
            Task.FromResult(sourceIndex.GetNeighborhood(root, direction, limit));
    }

    private sealed class ImmediateBackend(CodeIndex index) : IAnalysisBackend
    {
        internal LoadRequest? LastRequest { get; private set; }

        public Task<CodeIndex> LoadAsync(LoadRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LastRequest = request;
            return Task.FromResult(index);
        }

        public Task<CallNeighborhood> GetCallsAsync(CodeIndex sourceIndex, SymbolId root, CallDirection direction,
            int limit, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(sourceIndex.GetNeighborhood(root, direction, limit));
        }
    }

    private sealed class Measuring : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => Measure(text, style, TextShape.SingleLine);

        public TextSize Measure(string text, TextStyle style, TextShape shape) =>
            new(MathF.Min(text.Length * 7, shape.MaxWidth), 22);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(5, timeout.Token);
        }
    }

    private static string FixtureFolder(params string[] path) =>
        Path.Combine(RepositoryRoot(), "ScratchGround.Tests", "AnalysisFixtures", Path.Combine(path));

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "ScratchGround.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("Could not find the ScratchGround solution root.");
    }
}