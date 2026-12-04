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
        using var scene = new VisualiserScene(session, textMeasurer: new Measuring());

        scene.LoadSource(new("fixture.csproj"));
        IProgress<AnalysisProgress> progress = await backend.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        using var adapter = new ClayLayoutAdapter(new Measuring());
        progress.Report(new("Resolving call sites", "Fixture", 1, 2));
        ElementFrame first = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
        ArrangedElement firstMarker = Assert.Single(first.Elements, element => element.Id == "loading-marker");
        ArrangedElement loadingColumn = Assert.Single(first.Elements, element => element.Id == "loading-status-column");
        ArrangedElement loadingTrack = Assert.Single(first.Elements, element => element.Id == "loading-track");
        ArrangedElement cancel = Assert.Single(first.Elements,
            element => element.Options.Interaction?.Action == "cancel-load");
        Assert.True(loadingTrack.Bounds.X >= loadingColumn.Bounds.X &&
                    loadingTrack.Bounds.Right <= loadingColumn.Bounds.Right);
        Assert.True(cancel.Bounds.X >= loadingColumn.Bounds.Right);
        Assert.True(cancel.Bounds.Y >= loadingColumn.Bounds.Y && cancel.Bounds.Bottom <= loadingColumn.Bounds.Bottom);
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
        using var scene = new VisualiserScene(session, textMeasurer: new Measuring());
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
        using var scene = new VisualiserScene(session, textMeasurer: new Measuring());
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
        using var scene = new VisualiserScene(textMeasurer: new Measuring());
        using var adapter = new ClayLayoutAdapter(new Measuring());

        ElementFrame frame = adapter.Arrange(scene.Describe(maximized: false), 1120, 720);

        Assert.Contains(frame.Commands.OfType<TextBoxCommand>(), command =>
            command.Text.Contains("Only load trusted source", StringComparison.Ordinal));
        Assert.Contains(frame.Commands.OfType<TextBoxCommand>(), command =>
            command.Text.Contains("FIXTURE DATA", StringComparison.Ordinal));
        Assert.Contains(frame.Elements, element => element.Options.Interaction?.Action == "load-source");

        Assert.True(scene.Activate("load-source"));
        scene.AdvanceAnimations(.18);
        ElementFrame picker = adapter.Arrange(scene.Describe(maximized: false), 1120, 720);
        ElementFrame presentedPicker = scene.PresentFrame(picker);
        Assert.Contains(presentedPicker.Elements, element => element.Options.Interaction?.Action == "pick-source-file");
        Assert.Contains(presentedPicker.Elements,
            element => element.Options.Interaction?.Action == "pick-source-folder");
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
                    SourceExcerpt = string.Join(Environment.NewLine,
                        new[] { "public void SourceRoot() => SourceCallee();" }
                            .Concat(Enumerable.Range(1, 80).Select(line => $"// source line {line}")))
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
                new("other", "Other project with a longer display name", "other.csproj", "Other", false,
                    ["Debug", "Release"],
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
        using var scene = new VisualiserScene(session, textMeasurer: new Measuring());

        Assert.True(scene.LoadSource(new("fixture.csproj")));
        await WaitUntilAsync(() => session.HasPendingCompletion);

        using (var adapter = new ClayLayoutAdapter(new Measuring()))
        {
            ElementFrame arranged = adapter.Arrange(scene.Describe(maximized: false), 1120, 720);
            ElementFrame presented = scene.PresentFrame(arranged);
            foreach (string id in new[] { "root", "content", "details-panel", "graph-viewport" })
            {
                DrawRect bounds = Assert.Single(arranged.Elements, element => element.Id == id).Bounds;
                Assert.True(bounds.Bottom <= arranged.Viewport.Bottom,
                    $"{id} extends beyond client bounds: {bounds}, viewport={arranged.Viewport}");
            }

            string[] labels = presented.Commands.OfType<TextBoxCommand>().Select(command => command.Text).ToArray();
            ArrangedElement scrollViewport = Assert.Single(presented.Elements,
                element => element.Id == "details-scroll-content");
            ArrangedElement scrollBody = Assert.Single(presented.Elements,
                element => element.Id == "details-scroll-body");
            ArrangedElement excerptViewport = Assert.Single(presented.Elements,
                element => element.Id == "source-excerpt-viewport");
            ArrangedElement excerptBody = Assert.Single(presented.Elements,
                element => element.Id == "source-excerpt-body");

            Assert.Contains("SourceRoot", labels);
            Assert.Contains("SourceCallee", labels);
            Assert.Contains("public void SourceRoot() => SourceCallee();", labels);
            Assert.Contains("Static source relationships are possibilities,", labels);
            Assert.DoesNotContain("Program.Main", labels);
            float detailsContentBottom = presented.Elements
                .Where(element => element.Path.StartsWith(scrollBody.Path + "/", StringComparison.Ordinal))
                .Max(element => element.Bounds.Bottom);
            Assert.True(detailsContentBottom > scrollViewport.Bounds.Bottom,
                $"Expected overflowing details; content bottom={detailsContentBottom}, viewport={scrollViewport.Bounds}.");
            ArrangedElement finalExcerptLine = Assert.Single(presented.Elements,
                element => element.Id == "source-excerpt-line-80");
            Assert.True(finalExcerptLine.Bounds.Bottom > excerptViewport.Bounds.Bottom,
                $"Expected an independently overflowing excerpt; line={finalExcerptLine.Bounds}, viewport={excerptViewport.Bounds}.");
            ArrangedElement firstExcerptLine = Assert.Single(presented.Elements,
                element => element.Id == "source-excerpt-line-0");
            Assert.True(firstExcerptLine.Bounds.Right > excerptViewport.Bounds.Right,
                $"Expected horizontal overflow; line={firstExcerptLine.Bounds}, viewport={excerptViewport.Bounds}, " +
                $"body={excerptBody.Bounds}.");
            Assert.Contains(presented.Commands.OfType<PushClipCommand>(),
                command => command.Bounds == scrollViewport.Bounds);
            Assert.Contains(presented.Commands.OfType<PushClipCommand>(),
                command => command.Bounds == excerptViewport.Bounds);
            Assert.All(presented.Elements.Where(element =>
                    element.Path.StartsWith(scrollBody.Path + "/", StringComparison.Ordinal) &&
                    element.Options.Interaction is not null),
                element => Assert.True(element.Bounds.X >= scrollViewport.Bounds.X &&
                                       element.Bounds.Right <= scrollViewport.Bounds.Right &&
                                       element.Bounds.Y >= scrollViewport.Bounds.Y &&
                                       element.Bounds.Bottom <= scrollViewport.Bounds.Bottom));

            Assert.True(scene.HandleInput(new(WindowsUiInputKind.PointerWheel, presented, scrollViewport.Path, null,
                (int)scrollViewport.Bounds.X + 8, (int)scrollViewport.Bounds.Y + 8, 96, .1,
                WheelDelta: -120)));
            ElementFrame scrolled = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
            Assert.Equal(scrollBody.Bounds.Y - 44,
                Assert.Single(scrolled.Elements, element => element.Id == "details-scroll-body").Bounds.Y);

            ArrangedElement innerViewport = Assert.Single(scrolled.Elements,
                element => element.Id == "source-excerpt-viewport");
            ArrangedElement innerBody = Assert.Single(scrolled.Elements,
                element => element.Id == "source-excerpt-body");
            Assert.True(scene.HandleInput(new(WindowsUiInputKind.PointerWheel, scrolled, innerViewport.Path, null,
                (int)innerViewport.Bounds.X + 8, (int)innerViewport.Bounds.Y + 8, 96, .2,
                WheelDelta: -120)));
            ElementFrame innerScrolled = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
            Assert.Equal(innerBody.Bounds.Y - 44,
                Assert.Single(innerScrolled.Elements, element => element.Id == "source-excerpt-body").Bounds.Y);

            ArrangedElement horizontalViewport = Assert.Single(innerScrolled.Elements,
                element => element.Id == "source-excerpt-viewport");
            ArrangedElement sourceLine = Assert.Single(innerScrolled.Elements,
                element => element.Id == "source-excerpt-line-0");
            Assert.True(scene.HandleInput(new(WindowsUiInputKind.PointerWheel, innerScrolled,
                horizontalViewport.Path, null, (int)horizontalViewport.Bounds.X + 8,
                (int)horizontalViewport.Bounds.Y + 8, 96, .3, HorizontalWheel: true, WheelDelta: 120)));
            ElementFrame horizontallyScrolled = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
            Assert.Equal(sourceLine.Bounds.X - 44,
                Assert.Single(horizontallyScrolled.Elements, element => element.Id == "source-excerpt-line-0")
                    .Bounds.X);

            ArrangedElement handoffViewport = Assert.Single(horizontallyScrolled.Elements,
                element => element.Id == "source-excerpt-viewport");
            float outerBodyBeforeHandoff = Assert.Single(horizontallyScrolled.Elements,
                element => element.Id == "details-scroll-body").Bounds.Y;
            Assert.True(scene.HandleInput(new(WindowsUiInputKind.PointerWheel, horizontallyScrolled,
                handoffViewport.Path, null, (int)handoffViewport.Bounds.X + 8,
                (int)handoffViewport.Bounds.Y + 8, 96, .4, WheelDelta: -12000)));
            ElementFrame handedOff = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
            Assert.True(Assert.Single(handedOff.Elements, element => element.Id == "details-scroll-body").Bounds.Y <
                        outerBodyBeforeHandoff);
            ArrangedElement finalDetailsButton =
                Assert.Single(handedOff.Elements, element => element.Id == "callback-scenario-0");
            Assert.NotNull(finalDetailsButton.Options.Interaction);
            Assert.Equal(scrollViewport.Bounds.Bottom, finalDetailsButton.Bounds.Bottom, 2);

            Assert.True(scene.Activate("toggle-source-excerpt"));
            scene.AdvanceAnimations(.26);
            ElementFrame collapsedExcerpt = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
            Assert.DoesNotContain(collapsedExcerpt.Commands.OfType<TextBoxCommand>(), command =>
                command.Text == "public void SourceRoot() => SourceCallee();");
            Assert.True(scene.Activate("toggle-source-excerpt"));
            scene.AdvanceAnimations(.42);
            ElementFrame expandedExcerpt = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
            Assert.Contains(expandedExcerpt.Commands.OfType<TextBoxCommand>(), command =>
                command.Text == "public void SourceRoot() => SourceCallee();");

            ElementFrame reachable = expandedExcerpt;
            DrawRect detailsBounds =
                Assert.Single(reachable.Elements, element => element.Id == "details-scroll-content").Bounds;
            scene.HandleInput(new(WindowsUiInputKind.PointerWheel, reachable, scrollViewport.Path, null,
                (int)detailsBounds.X + 2, (int)detailsBounds.Y + 2, 96, .43, WheelDelta: 12000));
            reachable = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
            for (int attempt = 0;
                 attempt < 30 && !reachable.Elements.Any(element =>
                     element.Options.Interaction?.Action?.StartsWith("walk-callback:", StringComparison.Ordinal) ==
                     true);
                 attempt++)
            {
                Assert.True(scene.HandleInput(new(WindowsUiInputKind.PointerWheel, reachable, scrollViewport.Path, null,
                    (int)detailsBounds.X + 2, (int)detailsBounds.Y + 2, 96, .43, WheelDelta: -120)));
                reachable = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
            }

            ArrangedElement callbackButton = Assert.Single(reachable.Elements, element =>
                element.Options.Interaction?.Action?.StartsWith("walk-callback:", StringComparison.Ordinal) == true);
            Assert.True(scene.Activate(callbackButton.Options.Interaction?.Action));
            ElementFrame callbackScenario = adapter.Arrange(scene.Describe(maximized: false), 1120, 720);
            ElementFrame callbackPresented = scene.PresentFrame(callbackScenario);
            string[] callbackLabels = callbackPresented.Commands.OfType<TextBoxCommand>()
                .Select(command => command.Text).ToArray();
            Assert.Contains(callbackLabels, label => label.Contains("Separate event entry", StringComparison.Ordinal));
            Assert.Contains("Hypothetical stack (assumed)", callbackLabels);

            foreach (int height in new[] { 480, 720, 1040 })
            {
                ElementFrame bounded = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, height));
                Assert.Equal(bounded.Viewport, Assert.Single(bounded.Elements, element => element.Id == "root").Bounds);
                foreach (string id in new[] { "content", "details-panel", "graph-viewport", "details-scroll-content" })
                {
                    DrawRect bounds = Assert.Single(bounded.Elements, element => element.Id == id).Bounds;
                    Assert.True(bounds.Bottom <= height - 14, $"{id} overflows a {height}-DIP window: {bounds}");
                }

                Assert.Equal(bounded.Commands.Count, bounded.CommandSources.Count);
                Assert.Equal(bounded.Commands.OfType<PushClipCommand>().Count(),
                    bounded.Commands.OfType<PopClipCommand>().Count());
            }

            DrawRect initialViewportBounds = Assert.Single(callbackPresented.Elements,
                element => element.Id == "graph-viewport").Bounds;
            Assert.True(scene.Activate("toggle-project-options"));
            scene.AdvanceAnimations(.6);
            ElementFrame projectOptions = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
            Assert.Contains(projectOptions.Elements, element =>
                element.Options.Interaction?.Action == "select-project:other");
            DrawRect projectAnchor = Assert.Single(projectOptions.Elements, element => element.Id == "project-dropdown")
                .Bounds;
            DrawRect projectPopup = Assert.Single(projectOptions.Commands.OfType<RoundedBorderCommand>(),
                command => command.Radius == 8).Bounds;
            Assert.True(projectPopup.Width > projectAnchor.Width);
            Assert.Equal(new Measuring().Measure(index.Projects[1].Name, new("Segoe UI", 13, 600)).Width + 20,
                projectPopup.Width);
            Assert.Equal(initialViewportBounds,
                Assert.Single(projectOptions.Elements, element => element.Id == "graph-viewport").Bounds);

            Assert.True(scene.Activate("toggle-configuration-options"));
            scene.AdvanceAnimations(.8);
            scene.AdvanceAnimations(.98);
            ElementFrame configurationOptions = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
            Assert.Contains(configurationOptions.Elements, element =>
                element.Options.Interaction?.Action == "select-configuration:Release");
            Assert.Equal(
                Assert.Single(configurationOptions.Elements, element => element.Id == "configuration-dropdown").Bounds
                    .Width,
                Assert.Single(configurationOptions.Commands.OfType<RoundedBorderCommand>(),
                    command => command.Radius == 8).Bounds.Width);
            Assert.Equal(initialViewportBounds,
                Assert.Single(configurationOptions.Elements, element => element.Id == "graph-viewport").Bounds);

            Assert.True(scene.Activate("toggle-target-framework-options"));
            scene.AdvanceAnimations(1.16);
            scene.AdvanceAnimations(1.34);
            ElementFrame frameworkOptions = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
            Assert.Contains(frameworkOptions.Elements, element =>
                element.Options.Interaction?.Action == "select-target-framework:net11.0");
            Assert.Equal(initialViewportBounds,
                Assert.Single(frameworkOptions.Elements, element => element.Id == "graph-viewport").Bounds);

            Assert.True(scene.Activate("select-project:other"));
            ElementFrame selectedProject = adapter.Arrange(scene.Describe(maximized: false), 1120, 720);
            string[] selectedLabels = scene.PresentFrame(selectedProject).Commands.OfType<TextBoxCommand>()
                .Select(command => command.Text).ToArray();
            Assert.Contains("OtherRoot", selectedLabels);
        }

        scene.Dispose();
        Assert.True(scene.Activate("select-configuration:Release"));
        await WaitUntilAsync(() => session.HasPendingCompletion);
        scene.Describe(maximized: false);
        Assert.Equal("Release", backend.LastRequest?.Configuration);
    }

    [Fact]
    public void DetailsViewportUsesRemainingPanelHeightAtCompactWindowSizes()
    {
        using var scene = new VisualiserScene(textMeasurer: new Measuring());
        using var adapter = new ClayLayoutAdapter(new Measuring());

        ElementFrame frame = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 480));
        ArrangedElement panel = Assert.Single(frame.Elements, element => element.Id == "details-panel");
        ArrangedElement viewport = Assert.Single(frame.Elements, element => element.Id == "details-scroll-content");

        Assert.True(viewport.Bounds.Height < 340);
        Assert.True(viewport.Bounds.Bottom <= panel.Bounds.Bottom - 8,
            $"Details viewport {viewport.Bounds} should fit inside panel {panel.Bounds}.");
    }

    [Fact]
    public async Task FolderLoadPrefersItsSoleTopLevelSolution()
    {
        var index = new CodeIndex("fixture.slnx", [], [], [], []);
        var backend = new ImmediateBackend(index);
        using var session = new AnalysisSession(backend);
        using var scene = new VisualiserScene(session, textMeasurer: new Measuring());
        string folder = FixtureFolder(".");

        Assert.True(scene.AcceptPickerSelection(folder, isFolder: true));
        await WaitUntilAsync(() => session.HasPendingCompletion);

        Assert.Equal(Path.Combine(folder, "MultipleExecutables.slnx"), backend.LastRequest?.Path);
    }

    [Fact]
    public void FolderWithMultipleSolutionsRequiresAnExplicitWorkspaceChoice()
    {
        using var scene = new VisualiserScene(textMeasurer: new Measuring());
        using var adapter = new ClayLayoutAdapter(new Measuring());

        Assert.True(scene.AcceptPickerSelection(FixtureFolder("WorkspaceSpike"), isFolder: true));
        scene.AdvanceAnimations(.18);
        ElementFrame frame = scene.PresentFrame(adapter.Arrange(scene.Describe(maximized: false), 1120, 720));
        int candidates = frame.Elements.Count(element =>
            element.Options.Interaction?.Action?.StartsWith("choose-workspace:", StringComparison.Ordinal) == true);

        Assert.Equal(3, candidates);
    }

    private sealed class PendingBackend : IAnalysisBackend
    {
        internal TaskCompletionSource<CodeIndex> Result { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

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