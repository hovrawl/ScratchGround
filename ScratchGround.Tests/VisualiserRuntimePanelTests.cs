using System.Text.Json;
using System.Threading.Channels;
using ScratchGround;
using ScratchGround.Visualiser;
using ScratchGround.Visualiser.Analysis;
using ScratchGround.Visualiser.Runtime;

namespace ScratchGround.Tests;

public sealed class VisualiserRuntimePanelTests
{
    [Fact]
    public async Task ReviewsExplicitLaunchBeforeConsentAndKeepsObservedStackSeparateFromSimulate()
    {
        using var files = new RuntimePanelFixtureFiles();
        var index = new CodeIndex(files.WorkspacePath, [files.Method], [], [], [])
        {
            WorkspaceName = "Runtime fixture",
            Projects =
            [
                new("fixture-project", "Fixture", files.ProjectPath, "Fixture", true,
                    ["Debug"], ["net11.0-windows"], false)
            ]
        };
        using var analysis = new AnalysisSession(new ImmediateBackend(index));
        var factory = new FakeAdapterFactory(files.SourcePath);
        await using var runtime = new RuntimeSession(factory);
        var scene = new VisualiserScene(analysis, textMeasurer: new Measuring(), runtimeSession: runtime);
        scene.LoadSource(new(files.WorkspacePath));
        await WaitUntilAsync(() => analysis.HasPendingCompletion);
        using (scene)
        using (var adapter = new ClayLayoutAdapter(new Measuring()))
        {
            WaitUntilBlocking(() => analysis.HasPendingCompletion);
            ElementFrame loaded = Frame(scene, adapter);
            Assert.True(scene.Activate($"simulate:{files.Method.Id.Value}"));
            scene.SetDebuggerAdapterPath(files.AdapterPath);
            scene.SetRuntimeTargetPath(files.TargetPath);
            Assert.True(scene.Activate("toggle-real-panel"));
            Assert.True(scene.Activate("review-runtime-launch"));

            ElementFrame review = Frame(scene, adapter);
            string[] reviewText = review.Commands.OfType<TextBoxCommand>().Select(command => command.Text).ToArray();
            Assert.Contains("Review before launch", reviewText);
            Assert.Contains("Arguments: none · environment overrides: none", reviewText);
            Assert.Contains(review.Elements,
                element => element.Options.Interaction?.Action == "confirm-runtime-launch");
            Assert.Equal(0, factory.StartCount);

            Assert.True(scene.Activate("confirm-runtime-launch"));
            WaitUntilBlocking(() => runtime.Snapshot.State == RuntimeState.Running);
            FakeAdapterClient client = Assert.IsType<FakeAdapterClient>(factory.Client);
            client.Emit("process", new { systemProcessId = 9876, name = "Fixture app" });
            client.Emit("stopped", new { reason = "breakpoint", threadId = 5, allThreadsStopped = true });
            WaitUntilBlocking(() => runtime.Snapshot.State == RuntimeState.Paused && runtime.Snapshot.Stop is not null);
            client.EmitDiagnostic("adapter diagnostic fixture");

            ElementFrame paused = Frame(scene, adapter);
            string[] pausedText = paused.Commands.OfType<TextBoxCommand>().Select(command => command.Text).ToArray();
            Assert.Contains("Observed physical stack", pausedText);
            Assert.Contains("Hypothetical stack (assumed)", pausedText);
            Assert.Contains(pausedText, text => text.Contains("Static source candidate: Fixture.Main()",
                StringComparison.Ordinal));
            Assert.Contains(pausedText, text => text.Contains("Source/build/PDB identity is not verified",
                StringComparison.Ordinal));
            Assert.Contains(pausedText, text => text.Contains("adapter diagnostic fixture", StringComparison.Ordinal));
            string[] actions = paused.Elements.Select(element => element.Options.Interaction?.Action)
                .Where(action => action is not null).ToArray()!;
            Assert.True(actions.Contains($"runtime-select-thread:{runtime.Snapshot.Stop!.StopId}:5"),
                string.Join("; ", actions));
            Assert.Contains(paused.Elements, element => element.Options.Interaction?.Action == "runtime-step-in");
            Assert.Contains(paused.Elements, element => element.Options.Interaction?.Action == "runtime-continue");
            Assert.DoesNotContain("Observed physical stack",
                loaded.Commands.OfType<TextBoxCommand>().Select(command => command.Text));

            scene.LoadSource(new(files.WorkspacePath));
            WaitUntilBlocking(() => runtime.Snapshot.State == RuntimeState.Ended);
        }

        await runtime.StopAsync();
    }

    private static ElementFrame Frame(VisualiserScene scene, ClayLayoutAdapter adapter) =>
        scene.PresentFrame(adapter.Arrange(scene.Describe(maximized: false), 1120, 720));

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    private static void WaitUntilBlocking(Func<bool> condition)
    {
        Assert.True(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(5)),
            "The runtime or analysis did not progress.");
    }

    private sealed class RuntimePanelFixtureFiles : IDisposable
    {
        private readonly string directory = Path.Combine(Path.GetTempPath(), "CodeVis-Panel-" + Guid.NewGuid());

        internal RuntimePanelFixtureFiles()
        {
            Directory.CreateDirectory(directory);
            WorkspacePath = Path.Combine(directory, "Fixture.slnx");
            ProjectPath = Path.Combine(directory, "Fixture.csproj");
            SourcePath = Path.Combine(directory, "Program.cs");
            AdapterPath = Path.Combine(directory, "netcoredbg.exe");
            TargetPath = Path.Combine(directory, "Fixture.dll");
            File.WriteAllText(WorkspacePath, "<Solution />");
            File.WriteAllText(ProjectPath, "<Project />");
            File.WriteAllText(SourcePath, "class Fixture { static void Main() { } }");
            File.WriteAllText(AdapterPath, "fake adapter");
            File.WriteAllText(TargetPath, "prebuilt target");
            File.WriteAllText(Path.ChangeExtension(TargetPath, ".pdb"), "portable pdb");
            Method = new(new("fixture-project:Fixture.Main"), "Fixture.Main()", "static void Main()",
                    "Fixture", AnalysisNodeKind.Method, new(SourcePath, 1, 1))
                { SourceProjectId = "fixture-project" };
        }

        internal string WorkspacePath { get; }
        internal string ProjectPath { get; }
        internal string SourcePath { get; }
        internal string AdapterPath { get; }
        internal string TargetPath { get; }
        internal AnalysisNode Method { get; }

        public void Dispose() => Directory.Delete(directory, recursive: true);
    }

    private sealed class ImmediateBackend(CodeIndex index) : IAnalysisBackend
    {
        public Task<CodeIndex> LoadAsync(LoadRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(index with { InputPath = request.Path });
        }

        public Task<CallNeighborhood> GetCallsAsync(CodeIndex loadedIndex, SymbolId root, CallDirection direction,
            int limit, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new CallNeighborhood(root, [filesNode(loadedIndex, root)], [], false));

            static AnalysisNode filesNode(CodeIndex sourceIndex, SymbolId symbol) =>
                sourceIndex.FindNode(symbol) ?? throw new ArgumentException("Unknown fixture method.", nameof(symbol));
        }
    }

    private sealed class Measuring : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 7, 22);

        public TextSize Measure(string text, TextStyle style, TextShape shape) =>
            new(MathF.Min(text.Length * 7, shape.MaxWidth), 22);
    }

    private sealed class FakeAdapterFactory(string sourcePath) : IDebugAdapterClientFactory
    {
        internal int StartCount { get; private set; }
        internal FakeAdapterClient? Client { get; private set; }

        public Task<IDebugAdapterClient> StartAsync(string adapterPath, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            StartCount++;
            Client = new(sourcePath);
            return Task.FromResult<IDebugAdapterClient>(Client);
        }
    }

    private sealed class FakeAdapterClient(string sourcePath) : IDebugAdapterClient
    {
        private readonly Channel<DapEvent> events = Channel.CreateUnbounded<DapEvent>();
        private readonly TaskCompletionSource exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int hasExited;

        public bool HasExited => Volatile.Read(ref hasExited) != 0;

        public event Action<string>? DiagnosticReceived;

        internal void EmitDiagnostic(string value) => DiagnosticReceived?.Invoke(value);

        public Task<JsonElement> RequestAsync(string command, object arguments, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            object response = command switch
            {
                "launch" => LaunchResponse(),
                "setBreakpoints" => new
                {
                    breakpoints = new[] { new { id = 19, verified = true, line = 1 } }
                },
                "threads" => new { threads = new[] { new { id = 5, name = "Main thread" } } },
                "stackTrace" => new
                {
                    stackFrames = new[]
                    {
                        new
                        {
                            id = 101,
                            name = "Fixture.Main()",
                            source = new { path = sourcePath },
                            line = 1,
                            column = 1
                        }
                    }
                },
                "disconnect" => DisconnectResponse(),
                _ => new { }
            };
            return Task.FromResult(JsonSerializer.SerializeToElement(response));
        }

        public IAsyncEnumerable<DapEvent> ReadEventsAsync(CancellationToken cancellationToken) =>
            events.Reader.ReadAllAsync(cancellationToken);

        public Task WaitForExitAsync(CancellationToken cancellationToken) => exited.Task.WaitAsync(cancellationToken);

        public void CloseRequestStream()
        {
        }

        public Task KillOwnedProcessTreeAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Exit();
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            Exit();
            return ValueTask.CompletedTask;
        }

        internal void Emit(string name, object body) =>
            events.Writer.TryWrite(new(name, JsonSerializer.SerializeToElement(body)));

        private object LaunchResponse()
        {
            Emit("initialized", new { });
            return new { };
        }

        private object DisconnectResponse()
        {
            Exit();
            return new { };
        }

        private void Exit()
        {
            if (Interlocked.Exchange(ref hasExited, 1) == 0)
            {
                exited.TrySetResult();
                events.Writer.TryComplete();
            }
        }
    }
}