using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using ScratchGround.Visualiser.Runtime;

namespace ScratchGround.Tests;

public sealed class RuntimeSessionTests
{
    [Fact]
    public async Task RequiresConsentAndValidPrebuiltTargetBeforeStartingAdapter()
    {
        using var files = new RuntimeFixtureFiles();
        var factory = new FakeAdapterFactory();
        await using var session = new RuntimeSession(factory);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => session.LaunchAsync(files.Request, false));
        Assert.Equal(0, factory.StartCount);

        File.Delete(files.SymbolsPath);
        await Assert.ThrowsAsync<FileNotFoundException>(() => session.LaunchAsync(files.Request, true));
        Assert.Equal(0, factory.StartCount);
        Assert.Equal(RuntimeState.Idle, session.Snapshot.State);
    }

    [Fact]
    public async Task LaunchesWithVerifiedBreakpointCapturesObservedStackAndStopsOwnedSession()
    {
        using var files = new RuntimeFixtureFiles();
        var factory = new FakeAdapterFactory();
        await using var session = new RuntimeSession(factory);

        await session.LaunchAsync(files.Request, true);
        FakeAdapterClient adapter = Assert.IsType<FakeAdapterClient>(factory.Client);
        Assert.Equal(RuntimeState.Running, session.Snapshot.State);
        Assert.Equal("\"" + files.ExecutablePath + "\"", session.Snapshot.LaunchCommand);
        Assert.Contains("initialize", adapter.Commands);
        Assert.Contains("launch", adapter.Commands);
        Assert.Contains("setBreakpoints", adapter.Commands);
        Assert.Contains("configurationDone", adapter.Commands);
        Assert.Single(session.Snapshot.Breakpoints);
        Assert.True(session.Snapshot.Breakpoints[0].Verified);

        adapter.Emit("process", new { systemProcessId = 4321, name = "Fixture target" });
        adapter.Emit("stopped", new { reason = "breakpoint", threadId = 7, allThreadsStopped = true });
        await WaitUntilAsync(() => session.Snapshot.State == RuntimeState.Paused && session.Snapshot.Stop is not null);

        RuntimeStopSnapshot stop = Assert.IsType<RuntimeStopSnapshot>(session.Snapshot.Stop);
        Assert.Equal(4321, stop.ProcessId);
        Assert.Equal(7, stop.ThreadId);
        Assert.Equal("Fixture target", stop.ProcessName);
        Assert.Equal("breakpoint", stop.Reason);
        Assert.Equal(files.SourceIdentity, stop.SourceIdentity);
        Assert.Contains("has not been verified", stop.SourceMatchDiagnostic, StringComparison.Ordinal);
        Assert.Collection(stop.Frames,
            frame =>
            {
                Assert.Equal("Fixture.Main()", frame.Name);
                Assert.EndsWith("fixture.cs", frame.SourcePath, StringComparison.OrdinalIgnoreCase);
                Assert.Equal(14, frame.Line);
            },
            frame => Assert.Equal("Runtime entry", frame.Name));

        await session.SelectThreadAsync(8, stop.StopId);
        RuntimeStopSnapshot workerStop = Assert.IsType<RuntimeStopSnapshot>(session.Snapshot.Stop);
        Assert.Equal(stop.StopId, workerStop.StopId);
        Assert.Equal(8, workerStop.ThreadId);
        Assert.Contains("Worker", workerStop.Frames[0].Name, StringComparison.Ordinal);

        await session.ControlAsync("next", workerStop.StopId);
        await WaitUntilAsync(() => session.Snapshot.State == RuntimeState.Paused &&
                                   session.Snapshot.Stop?.StopId > workerStop.StopId);
        RuntimeStopSnapshot nextStop = Assert.IsType<RuntimeStopSnapshot>(session.Snapshot.Stop);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            session.ControlAsync("continue", workerStop.StopId));
        await session.ControlAsync("continue", nextStop.StopId);
        await WaitUntilAsync(() => session.Snapshot.State == RuntimeState.Running);
        Assert.Null(session.Snapshot.Stop);

        await Assert.ThrowsAsync<InvalidOperationException>(() => session.LaunchAsync(files.Request, true));
        await session.StopAsync();
        Assert.Equal(RuntimeState.Ended, session.Snapshot.State);
        Assert.Contains("disconnect", adapter.Commands);
        Assert.True(adapter.TerminatedDebuggee);
        Assert.True(adapter.HasExited);

        long previousGeneration = session.Snapshot.Generation;
        Guid previousSession = Assert.IsType<Guid>(session.Snapshot.SessionId);
        await session.LaunchAsync(files.Request, true);
        Assert.Equal(RuntimeState.Running, session.Snapshot.State);
        Assert.True(session.Snapshot.Generation > previousGeneration);
        Assert.NotEqual(previousSession, session.Snapshot.SessionId);
        await session.StopAsync();
    }

    [Fact]
    public async Task UnverifiedBreakpointIsVisibleAndOutputRemainsBounded()
    {
        using var files = new RuntimeFixtureFiles();
        var factory = new FakeAdapterFactory(verifyBreakpoint: false);
        await using var session = new RuntimeSession(factory);
        await session.LaunchAsync(files.Request, true);
        FakeAdapterClient adapter = Assert.IsType<FakeAdapterClient>(factory.Client);

        Assert.False(Assert.Single(session.Snapshot.Breakpoints).Verified);
        Assert.Contains("unverified", session.Snapshot.Status, StringComparison.Ordinal);
        adapter.Emit("breakpoint", new
        {
            reason = "changed",
            breakpoint = new { id = 42, verified = true, line = 14 }
        });
        await WaitUntilAsync(() => Assert.Single(session.Snapshot.Breakpoints).Verified);
        Assert.Contains("verified", session.Snapshot.Status, StringComparison.Ordinal);
        for (int index = 0; index < 130; index++)
        {
            adapter.Emit("output", new { category = "stdout", output = new string('x', 5000) });
        }

        await WaitUntilAsync(() => session.Snapshot.Output.Count == 15 &&
                                   session.Snapshot.Output.Sum(entry => entry.Text.Length) > 60 * 1024);
        Assert.True(session.Snapshot.Output.Sum(entry => entry.Text.Length) <= 64 * 1024);
        Assert.All(session.Snapshot.Output, entry => Assert.True(entry.Text.Length <= 4110));
        await session.StopAsync();
    }

    [Fact]
    public async Task StopDuringLaunchCancelsStartupAndCleansUpAdapter()
    {
        using var files = new RuntimeFixtureFiles();
        var factory = new FakeAdapterFactory(signalInitialized: false);
        await using var session = new RuntimeSession(factory);
        using var cancellation = new CancellationTokenSource();
        Task launch = session.LaunchAsync(files.Request, true, cancellation.Token);
        await WaitUntilAsync(() => factory.Client is not null && factory.Client.Commands.Contains("launch"));
        Task stop = session.StopAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await launch);
        await stop;

        Assert.Equal(RuntimeState.Ended, session.Snapshot.State);
        Assert.True(factory.Client?.HasExited);
    }

    [Fact]
    public async Task AdapterRequestFailureIsSurfacedAndTheOwnedProcessIsDisconnected()
    {
        using var files = new RuntimeFixtureFiles();
        var factory = new FakeAdapterFactory(rejectCommand: "launch");
        await using var session = new RuntimeSession(factory);

        DapProtocolException failure =
            await Assert.ThrowsAsync<DapProtocolException>(() => session.LaunchAsync(files.Request, true));

        Assert.Contains("launch rejected", failure.Message, StringComparison.Ordinal);
        Assert.Equal(RuntimeState.Failed, session.Snapshot.State);
        Assert.Contains("launch rejected", session.Snapshot.Error, StringComparison.Ordinal);
        FakeAdapterClient adapter = Assert.IsType<FakeAdapterClient>(factory.Client);
        Assert.Contains("disconnect", adapter.Commands);
        Assert.True(adapter.TerminatedDebuggee);
        Assert.True(adapter.HasExited);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    private sealed class RuntimeFixtureFiles : IDisposable
    {
        private readonly string directory = Path.Combine(Path.GetTempPath(), "CodeVis-Runtime-" + Guid.NewGuid());

        internal RuntimeFixtureFiles()
        {
            Directory.CreateDirectory(directory);
            AdapterPath = Path.Combine(directory, "netcoredbg.exe");
            ExecutablePath = Path.Combine(directory, "Fixture.dll");
            SymbolsPath = Path.ChangeExtension(ExecutablePath, ".pdb");
            SourcePath = Path.Combine(directory, "Program.cs");
            File.WriteAllText(AdapterPath, "fake adapter file");
            File.WriteAllText(ExecutablePath, "prebuilt target");
            File.WriteAllText(SymbolsPath, "portable pdb");
            File.WriteAllText(SourcePath, "class Fixture { static void Main() { } }");
            Request = new(AdapterPath, ExecutablePath, directory, SourcePath, 14, SourceIdentity);
        }

        internal string AdapterPath { get; }
        internal string ExecutablePath { get; }
        internal string SymbolsPath { get; }
        internal string SourcePath { get; }
        internal string SourceIdentity { get; } = "fixture-source-build";
        internal RuntimeLaunchRequest Request { get; }

        public void Dispose() => Directory.Delete(directory, recursive: true);
    }

    private sealed class FakeAdapterFactory(
        bool verifyBreakpoint = true,
        bool signalInitialized = true,
        string? rejectCommand = null)
        : IDebugAdapterClientFactory
    {
        public int StartCount { get; private set; }
        public FakeAdapterClient? Client { get; private set; }

        public Task<IDebugAdapterClient> StartAsync(string adapterPath, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            StartCount++;
            Client = new(verifyBreakpoint, signalInitialized, rejectCommand);
            return Task.FromResult<IDebugAdapterClient>(Client);
        }
    }

    private sealed class FakeAdapterClient(bool verifyBreakpoint, bool signalInitialized, string? rejectCommand)
        : IDebugAdapterClient
    {
        private readonly Channel<DapEvent> events = Channel.CreateUnbounded<DapEvent>();
        private readonly TaskCompletionSource exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int hasExited;

        internal ConcurrentQueue<string> CommandQueue { get; } = new();

        internal string[] Commands => CommandQueue.ToArray();

        internal bool TerminatedDebuggee { get; private set; }

        public bool HasExited => Volatile.Read(ref hasExited) != 0;

        public event Action<string>? DiagnosticReceived;

        internal void EmitDiagnostic(string text) => DiagnosticReceived?.Invoke(text);

        public Task<JsonElement> RequestAsync(string command, object arguments, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CommandQueue.Enqueue(command);
            if (command == rejectCommand)
            {
                throw new DapProtocolException($"{command} rejected");
            }

            JsonElement request = JsonSerializer.SerializeToElement(arguments);
            object response = command switch
            {
                "launch" => LaunchResponse(),
                "setBreakpoints" => new
                {
                    breakpoints = new[]
                    {
                        new
                        {
                            id = 42,
                            verified = verifyBreakpoint,
                            line = 14,
                            message = verifyBreakpoint ? null : "No executable code at requested line."
                        }
                    }
                },
                "threads" => new
                {
                    threads = new[]
                    {
                        new { id = 7, name = "Main thread" },
                        new { id = 8, name = "Worker thread" }
                    }
                },
                "stackTrace" => StackTraceResponse(request),
                "next" or "stepIn" or "stepOut" => StepResponse(),
                "continue" => ContinueResponse(),
                "disconnect" => DisconnectResponse(request),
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
            if (signalInitialized)
            {
                Emit("initialized", new { });
            }

            return new { };
        }

        private object StackTraceResponse(JsonElement request)
        {
            bool worker = request.TryGetProperty("threadId", out JsonElement threadId) &&
                          threadId.GetInt32() == 8;
            return new
            {
                stackFrames = new object[]
                {
                    new
                    {
                        id = worker ? 201 : 101,
                        name = worker ? "Fixture.Worker()" : "Fixture.Main()",
                        source = new { path = Path.Combine(Path.GetTempPath(), "fixture.cs") },
                        line = worker ? 30 : 14,
                        column = 9
                    },
                    new { id = 102, name = "Runtime entry", source = new { name = "[External Code]" } }
                }
            };
        }

        private object StepResponse()
        {
            Emit("continued", new { threadId = 8, allThreadsContinued = true });
            Emit("stopped", new { reason = "step", threadId = 8, allThreadsStopped = true });
            return new { };
        }

        private object ContinueResponse()
        {
            Emit("continued", new { threadId = 8, allThreadsContinued = true });
            return new { };
        }

        private object DisconnectResponse(JsonElement request)
        {
            TerminatedDebuggee = request.TryGetProperty("terminateDebuggee", out JsonElement terminate) &&
                                 terminate.ValueKind == JsonValueKind.True;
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