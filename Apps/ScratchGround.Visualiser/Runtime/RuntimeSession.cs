using System.Collections.Concurrent;
using System.Text.Json;

namespace ScratchGround.Visualiser.Runtime;

internal sealed class RuntimeSession : IDisposable, IAsyncDisposable
{
    private const int MaximumStackFrames = 128;
    private const int MaximumOutputEntries = 100;
    private const int MaximumOutputCharacters = 64 * 1024;
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(3);
    private readonly object gate = new();
    private readonly SemaphoreSlim operationGate = new(1, 1);
    private readonly IDebugAdapterClientFactory clientFactory;
    private readonly ConcurrentQueue<RuntimeSessionSnapshot> pendingSnapshots = new();
    private RuntimeSessionSnapshot snapshot = RuntimeSessionSnapshot.Initial;
    private IDebugAdapterClient? client;
    private CancellationTokenSource? launchCancellation;
    private CancellationTokenSource? eventCancellation;
    private Task? eventPump;
    private Task? processMonitor;
    private TaskCompletionSource? initialized;
    private RuntimeLaunchRequest? activeRequest;
    private int? targetProcessId;
    private string? targetProcessName;
    private long nextGeneration;
    private long nextStopId;
    private bool disposed;

    internal RuntimeSession(IDebugAdapterClientFactory? clientFactory = null)
    {
        this.clientFactory = clientFactory ?? new DebugAdapterClientFactory();
    }

    internal RuntimeSessionSnapshot Snapshot
    {
        get
        {
            lock (gate)
            {
                return snapshot;
            }
        }
    }

    internal bool HasPendingSnapshot => !pendingSnapshots.IsEmpty;

    internal bool TryDequeueSnapshot(out RuntimeSessionSnapshot value) =>
        pendingSnapshots.TryDequeue(out value!);

    internal async Task LaunchAsync(RuntimeLaunchRequest request, bool userConsented,
        CancellationToken cancellationToken = default)
    {
        if (!userConsented)
        {
            throw new UnauthorizedAccessException("Launching a target requires explicit user consent.");
        }

        RuntimeLaunchRequest normalized = RuntimeRequestValidator.Validate(request);
        await operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            bool restart;
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                restart = snapshot.State is RuntimeState.Ended or RuntimeState.Failed;
                if (snapshot.State != RuntimeState.Idle && !restart)
                {
                    throw new InvalidOperationException("A debug target is already active in this runtime session.");
                }
            }

            if (restart)
            {
                await CleanupAdapterAsync().ConfigureAwait(false);
                launchCancellation?.Dispose();
                eventCancellation?.Dispose();
                launchCancellation = null;
                eventCancellation = null;
                eventPump = null;
                processMonitor = null;
            }

            CancellationTokenSource launchTokenSource;
            Guid sessionId = Guid.NewGuid();
            long generation;
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                if (snapshot.State is not (RuntimeState.Idle or RuntimeState.Ended or RuntimeState.Failed))
                {
                    throw new InvalidOperationException("A debug target is already active in this runtime session.");
                }

                generation = ++nextGeneration;
                activeRequest = normalized;
                targetProcessId = null;
                targetProcessName = null;
                initialized = new(TaskCreationOptions.RunContinuationsAsynchronously);
                launchTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                launchCancellation = launchTokenSource;
                eventCancellation = new();
                snapshot = new(RuntimeState.Starting, generation, sessionId, FormatLaunchCommand(normalized),
                    "Starting debugger adapter…", null, Array.Empty<RuntimeBreakpointSnapshot>(),
                    Array.Empty<RuntimeThreadSnapshot>(), null, Array.Empty<RuntimeOutputSnapshot>());
                QueueSnapshot(snapshot);
            }

            try
            {
                IDebugAdapterClient startedClient = await clientFactory
                    .StartAsync(normalized.AdapterPath, launchTokenSource.Token).ConfigureAwait(false);
                lock (gate)
                {
                    client = startedClient;
                }

                startedClient.DiagnosticReceived += OnAdapterDiagnostic;
                eventPump = Task.Run(() => ReadEventsAsync(startedClient, eventCancellation!.Token));
                processMonitor = Task.Run(() => MonitorAdapterAsync(startedClient, eventCancellation!.Token));
                await InitializeAndLaunchAsync(startedClient, normalized, launchTokenSource.Token)
                    .ConfigureAwait(false);

                lock (gate)
                {
                    if (snapshot.State == RuntimeState.Starting)
                    {
                        bool breakpointVerified = snapshot.Breakpoints.Any(breakpoint => breakpoint.Verified);
                        snapshot = snapshot with
                        {
                            State = RuntimeState.Running,
                            Status = breakpointVerified
                                ? "Target is running; source breakpoint verified."
                                : "Target is running; selected breakpoint is unverified."
                        };
                        QueueSnapshot(snapshot);
                    }
                }
            }
            catch (OperationCanceledException) when (launchTokenSource.IsCancellationRequested)
            {
                await CleanupAdapterAsync().ConfigureAwait(false);
                UpdateSnapshot(current => current with
                {
                    State = RuntimeState.Ended,
                    Status = "Launch canceled.",
                    Error = null,
                    Stop = null
                });
                throw;
            }
            catch (Exception exception)
            {
                await CleanupAdapterAsync().ConfigureAwait(false);
                UpdateSnapshot(current => current with
                {
                    State = RuntimeState.Failed,
                    Status = "Debugger session failed.",
                    Error = exception.Message,
                    Stop = null
                });
                throw;
            }
        }
        finally
        {
            operationGate.Release();
        }
    }

    internal async Task StopAsync()
    {
        lock (gate)
        {
            if (snapshot.State is RuntimeState.Starting or RuntimeState.Running or RuntimeState.Paused)
            {
                snapshot = snapshot with { State = RuntimeState.Stopping, Status = "Stopping owned debug session…" };
                QueueSnapshot(snapshot);
                launchCancellation?.Cancel();
            }
        }

        await operationGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await CleanupAdapterAsync().ConfigureAwait(false);
            UpdateSnapshot(current => current.State == RuntimeState.Stopping
                ? current with { State = RuntimeState.Ended, Status = "Debug session ended.", Stop = null }
                : current);
        }
        finally
        {
            operationGate.Release();
        }
    }

    internal async Task SelectThreadAsync(int threadId, long stopId, CancellationToken cancellationToken = default)
    {
        await operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            IDebugAdapterClient adapter;
            CancellationToken sessionToken;
            lock (gate)
            {
                if (snapshot.State != RuntimeState.Paused || snapshot.Stop is not { } stop ||
                    stop.StopId != stopId || !snapshot.Threads.Any(thread => thread.Id == threadId))
                {
                    return;
                }

                adapter = client ?? throw new InvalidOperationException("The debugger adapter is unavailable.");
                sessionToken = launchCancellation?.Token ?? CancellationToken.None;
            }

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, sessionToken);
            JsonElement stackResponse = await adapter.RequestAsync("stackTrace", new
            {
                threadId,
                startFrame = 0,
                levels = MaximumStackFrames
            }, linked.Token).ConfigureAwait(false);
            RuntimeFrameSnapshot[] frames = ReadFrames(stackResponse);
            RuntimeThreadSnapshot selectedThread = Snapshot.Threads.Single(thread => thread.Id == threadId);
            UpdateSnapshot(current => current.State == RuntimeState.Paused && current.Stop?.StopId == stopId
                ? current with
                {
                    Status = $"Paused on {selectedThread.Name}; target UI remains blocked.",
                    Stop = current.Stop with
                    {
                        ThreadId = selectedThread.Id,
                        ThreadName = selectedThread.Name,
                        Frames = Array.AsReadOnly(frames),
                        Timestamp = DateTimeOffset.UtcNow
                    }
                }
                : current);
        }
        finally
        {
            operationGate.Release();
        }
    }

    internal async Task ControlAsync(string command, long stopId, CancellationToken cancellationToken = default)
    {
        string dapCommand = command switch
        {
            "stepIn" or "next" or "stepOut" or "continue" => command,
            _ => throw new ArgumentOutOfRangeException(nameof(command), command, "Unsupported debugger control.")
        };
        await operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            IDebugAdapterClient adapter;
            RuntimeStopSnapshot stop;
            CancellationToken sessionToken;
            lock (gate)
            {
                if (snapshot.State != RuntimeState.Paused || snapshot.Stop is not { } currentStop ||
                    currentStop.StopId != stopId)
                {
                    throw new InvalidOperationException("The selected stop is no longer current.");
                }

                stop = currentStop;
                adapter = client ?? throw new InvalidOperationException("The debugger adapter is unavailable.");
                sessionToken = launchCancellation?.Token ?? CancellationToken.None;
            }

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, sessionToken);
            object arguments = dapCommand == "continue"
                ? new { threadId = stop.ThreadId, singleThread = false }
                : new { threadId = stop.ThreadId, singleThread = false, granularity = "line" };
            await adapter.RequestAsync(dapCommand, arguments, linked.Token).ConfigureAwait(false);
            UpdateSnapshot(current => current.State == RuntimeState.Paused && current.Stop?.StopId == stopId
                ? current with
                {
                    State = RuntimeState.Running,
                    Status = dapCommand == "continue" ? "Target continued." : $"Target stepping ({dapCommand}).",
                    Stop = null
                }
                : current);
        }
        finally
        {
            operationGate.Release();
        }
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    public async ValueTask DisposeAsync()
    {
        lock (gate)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
        }

        await StopAsync().ConfigureAwait(false);
        launchCancellation?.Dispose();
        eventCancellation?.Dispose();
        operationGate.Dispose();
    }

    private async Task InitializeAndLaunchAsync(IDebugAdapterClient adapter, RuntimeLaunchRequest request,
        CancellationToken cancellationToken)
    {
        await adapter.RequestAsync("initialize", new
        {
            clientID = "CodeVis",
            adapterID = "coreclr",
            pathFormat = "path",
            linesStartAt1 = true,
            columnsStartAt1 = true,
            supportsRunInTerminalRequest = false,
            supportsVariableType = false,
            supportsVariablePaging = false,
            locale = "en-US"
        }, cancellationToken).ConfigureAwait(false);

        await adapter.RequestAsync("launch", new
        {
            program = request.ExecutablePath,
            cwd = request.WorkingDirectory,
            args = request.Arguments,
            env = request.Environment,
            stopAtEntry = false,
            console = "internalConsole"
        }, cancellationToken).ConfigureAwait(false);

        await initialized!.Task.WaitAsync(StartupTimeout, cancellationToken).ConfigureAwait(false);
        JsonElement breakpointResponse = await adapter.RequestAsync("setBreakpoints", new
        {
            source = new { path = request.SourceFilePath },
            breakpoints = new[] { new { line = request.BreakpointLine } },
            sourceModified = false
        }, cancellationToken).ConfigureAwait(false);
        RuntimeBreakpointSnapshot[] breakpoints = ReadBreakpoints(breakpointResponse, request.BreakpointLine);
        UpdateSnapshot(current =>
        {
            RuntimeBreakpointSnapshot[] effective = current.Breakpoints.Any(breakpoint => breakpoint.Verified)
                ? current.Breakpoints.ToArray()
                : breakpoints;
            bool verified = effective.Any(breakpoint => breakpoint.Verified);
            return current with
            {
                Breakpoints = Array.AsReadOnly(effective),
                Status = verified
                    ? "Source breakpoint verified; starting target."
                    : "Source breakpoint is pending or unverified; target will still launch."
            };
        });

        await adapter.RequestAsync("configurationDone", new { }, cancellationToken).ConfigureAwait(false);
    }

    private async Task ReadEventsAsync(IDebugAdapterClient adapter, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (DapEvent dapEvent in adapter.ReadEventsAsync(cancellationToken).ConfigureAwait(false))
            {
                switch (dapEvent.Name)
                {
                    case "initialized":
                        initialized?.TrySetResult();
                        break;

                    case "process":
                        ReadProcessIdentity(dapEvent.Body);
                        break;

                    case "breakpoint":
                        ReadBreakpointChange(dapEvent.Body);
                        break;

                    case "stopped":
                        await CaptureStopAsync(adapter, dapEvent.Body, cancellationToken).ConfigureAwait(false);
                        break;

                    case "continued":
                        UpdateSnapshot(current => current.State == RuntimeState.Stopping
                            ? current
                            : current with
                            {
                                State = RuntimeState.Running,
                                Status = "Target resumed; previous stop handles are no longer valid.",
                                Stop = null
                            });
                        break;

                    case "output":
                        ReadOutput(dapEvent.Body);
                        break;

                    case "exited":
                    case "terminated":
                        UpdateSnapshot(current => current with
                        {
                            State = RuntimeState.Ended,
                            Status = "Target exited.",
                            Error = null,
                            Stop = null
                        });
                        break;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            initialized?.TrySetException(exception);
            UpdateSnapshot(current => current.State is RuntimeState.Stopping or RuntimeState.Ended
                ? current
                : current with
                {
                    State = RuntimeState.Failed,
                    Status = "Debugger adapter communication failed.",
                    Error = exception.Message,
                    Stop = null
                });
        }
    }

    private async Task CaptureStopAsync(IDebugAdapterClient adapter, JsonElement body,
        CancellationToken cancellationToken)
    {
        if (Snapshot.State == RuntimeState.Stopping)
        {
            return;
        }

        int requestedThreadId = body.TryGetProperty("threadId", out JsonElement threadElement) &&
                                threadElement.TryGetInt32(out int parsedThreadId)
            ? parsedThreadId
            : 0;
        JsonElement threadsResponse = await adapter.RequestAsync("threads", new { }, cancellationToken)
            .ConfigureAwait(false);
        RuntimeThreadSnapshot[] threads = ReadThreads(threadsResponse);
        RuntimeThreadSnapshot? thread = threads.FirstOrDefault(candidate => candidate.Id == requestedThreadId) ??
                                        threads.FirstOrDefault();
        if (thread is null)
        {
            UpdateSnapshot(current => current.State is RuntimeState.Stopping or RuntimeState.Ended
                ? current
                : current with
                {
                    State = RuntimeState.Paused,
                    Status = "Target paused, but the adapter returned no threads.",
                    Threads = Array.AsReadOnly(threads),
                    Stop = null
                });
            return;
        }

        JsonElement stackResponse = await adapter.RequestAsync("stackTrace", new
        {
            threadId = thread.Id,
            startFrame = 0,
            levels = MaximumStackFrames
        }, cancellationToken).ConfigureAwait(false);
        RuntimeFrameSnapshot[] frames = ReadFrames(stackResponse);
        Guid sessionId = Snapshot.SessionId ?? Guid.Empty;
        long stopId = Interlocked.Increment(ref nextStopId);
        RuntimeLaunchRequest request = activeRequest ?? throw new InvalidOperationException("No launch is active.");
        var stop = new RuntimeStopSnapshot(sessionId, stopId, targetProcessId, targetProcessName, thread.Id,
            thread.Name, ReadString(body, "reason") ?? "pause", DateTimeOffset.UtcNow,
            Array.AsReadOnly(frames), request.SourceIdentity,
            "Adapter source paths are shown, but source/build/PDB identity has not been verified.");
        UpdateSnapshot(current => current.State is RuntimeState.Stopping or RuntimeState.Ended
            ? current
            : current with
            {
                State = RuntimeState.Paused,
                Status = "Target paused; its own UI is blocked until continued.",
                Threads = Array.AsReadOnly(threads),
                Stop = stop
            });
    }

    private async Task MonitorAdapterAsync(IDebugAdapterClient adapter, CancellationToken cancellationToken)
    {
        try
        {
            await adapter.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            UpdateSnapshot(current =>
                current.State is RuntimeState.Stopping or RuntimeState.Ended or RuntimeState.Failed
                    ? current
                    : current with
                    {
                        State = RuntimeState.Failed,
                        Status = "Debugger adapter exited unexpectedly.",
                        Error = "The owned adapter process exited before reporting target termination.",
                        Stop = null
                    });
            initialized?.TrySetException(new EndOfStreamException("The debugger adapter exited during startup."));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private async Task CleanupAdapterAsync()
    {
        IDebugAdapterClient? current;
        lock (gate)
        {
            current = client;
        }

        if (current is null)
        {
            return;
        }

        if (!current.HasExited)
        {
            try
            {
                using var disconnectTimeout = new CancellationTokenSource(ShutdownTimeout);
                await current.RequestAsync("disconnect", new { terminateDebuggee = true, restart = false },
                    disconnectTimeout.Token).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                AppendOutput("adapter", $"Graceful disconnect failed: {exception.Message}");
            }

            try
            {
                current.CloseRequestStream();
            }
            catch (Exception exception)
            {
                AppendOutput("adapter", $"Could not close the adapter request stream: {exception.Message}");
            }

            try
            {
                using var waitTimeout = new CancellationTokenSource(ShutdownTimeout);
                await current.WaitForExitAsync(waitTimeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    using var killTimeout = new CancellationTokenSource(ShutdownTimeout);
                    await current.KillOwnedProcessTreeAsync(killTimeout.Token).ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    AppendOutput("adapter", $"Adapter shutdown fallback failed: {exception.Message}");
                }
            }
        }

        eventCancellation?.Cancel();
        try
        {
            if (eventPump is not null)
            {
                await eventPump.WaitAsync(ShutdownTimeout).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is TimeoutException or OperationCanceledException)
        {
        }

        try
        {
            if (processMonitor is not null)
            {
                await processMonitor.WaitAsync(ShutdownTimeout).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is TimeoutException or OperationCanceledException)
        {
        }

        current.DiagnosticReceived -= OnAdapterDiagnostic;
        await current.DisposeAsync().ConfigureAwait(false);
        lock (gate)
        {
            if (ReferenceEquals(client, current))
            {
                client = null;
            }
        }
    }

    private void ReadProcessIdentity(JsonElement body)
    {
        lock (gate)
        {
            if (body.TryGetProperty("systemProcessId", out JsonElement processElement) &&
                processElement.TryGetInt32(out int processId))
            {
                targetProcessId = processId;
            }

            targetProcessName = ReadString(body, "name");
        }
    }

    private void ReadBreakpointChange(JsonElement body)
    {
        if (!body.TryGetProperty("breakpoint", out JsonElement breakpoint))
        {
            return;
        }

        int? adapterId = breakpoint.TryGetProperty("id", out JsonElement idValue) &&
                         idValue.TryGetInt32(out int parsedId)
            ? parsedId
            : null;
        int? actualLine = breakpoint.TryGetProperty("line", out JsonElement lineValue) &&
                          lineValue.TryGetInt32(out int parsedLine)
            ? parsedLine
            : null;
        bool removed = ReadString(body, "reason") == "removed";
        bool verified = !removed && breakpoint.TryGetProperty("verified", out JsonElement verifiedValue) &&
                        verifiedValue.ValueKind == JsonValueKind.True;
        string? message = removed ? "The adapter removed this breakpoint." : ReadString(breakpoint, "message");
        UpdateSnapshot(current =>
        {
            RuntimeBreakpointSnapshot[] breakpoints = current.Breakpoints.ToArray();
            int index = Array.FindIndex(breakpoints, value => adapterId is not null && value.AdapterId == adapterId);
            if (index < 0 && actualLine is not null)
            {
                index = Array.FindIndex(breakpoints,
                    value => value.RequestedLine == actualLine || value.ActualLine == actualLine);
            }

            if (index < 0 && breakpoints.Length == 1)
            {
                index = 0;
            }

            if (index < 0)
            {
                return current;
            }

            RuntimeBreakpointSnapshot previous = breakpoints[index];
            breakpoints[index] = previous with
            {
                Verified = verified,
                ActualLine = actualLine ?? previous.ActualLine,
                Message = message ?? previous.Message,
                AdapterId = adapterId ?? previous.AdapterId
            };
            string? status = current.State switch
            {
                RuntimeState.Starting => verified ? "Source breakpoint verified; starting target." : message,
                RuntimeState.Running => verified
                    ? "Target is running; source breakpoint verified."
                    : "Target is running; selected breakpoint is unverified.",
                _ => current.Status
            };
            return current with { Breakpoints = Array.AsReadOnly(breakpoints), Status = status };
        });
    }

    private void ReadOutput(JsonElement body)
    {
        string? text = ReadString(body, "output");
        if (text is not null)
        {
            AppendOutput(ReadString(body, "category") ?? "console", text);
        }
    }

    private void OnAdapterDiagnostic(string line) => AppendOutput("adapter", line);

    private void AppendOutput(string category, string text)
    {
        const int maximumEntryCharacters = 4096;
        string boundedText = text.Length <= maximumEntryCharacters
            ? text
            : text[..maximumEntryCharacters] + " … [truncated]";
        UpdateSnapshot(current =>
        {
            var output = current.Output.Append(new RuntimeOutputSnapshot(category, boundedText, DateTimeOffset.UtcNow))
                .TakeLast(MaximumOutputEntries).ToList();
            int totalCharacters = output.Sum(entry => entry.Text.Length);
            while (totalCharacters > MaximumOutputCharacters && output.Count > 1)
            {
                totalCharacters -= output[0].Text.Length;
                output.RemoveAt(0);
            }

            return current with { Output = output.AsReadOnly() };
        });
    }

    private void UpdateSnapshot(Func<RuntimeSessionSnapshot, RuntimeSessionSnapshot> update)
    {
        lock (gate)
        {
            snapshot = update(snapshot);
            QueueSnapshot(snapshot);
        }
    }

    private void QueueSnapshot(RuntimeSessionSnapshot value)
    {
        while (pendingSnapshots.TryDequeue(out _))
        {
        }

        pendingSnapshots.Enqueue(value);
    }

    private static RuntimeBreakpointSnapshot[] ReadBreakpoints(JsonElement response, int requestedLine)
    {
        if (!response.TryGetProperty("breakpoints", out JsonElement values) || values.ValueKind != JsonValueKind.Array)
        {
            return [new(false, requestedLine, null, "The adapter did not return breakpoint verification.")];
        }

        return values.EnumerateArray().Select(value =>
        {
            bool verified = value.TryGetProperty("verified", out JsonElement verifiedValue) &&
                            verifiedValue.ValueKind == JsonValueKind.True;
            int? actualLine = value.TryGetProperty("line", out JsonElement lineValue) &&
                              lineValue.TryGetInt32(out int line)
                ? line
                : null;
            int? adapterId = value.TryGetProperty("id", out JsonElement idValue) &&
                             idValue.TryGetInt32(out int parsedId)
                ? parsedId
                : null;
            return new RuntimeBreakpointSnapshot(verified, requestedLine, actualLine, ReadString(value, "message"),
                adapterId);
        }).ToArray();
    }

    private static RuntimeThreadSnapshot[] ReadThreads(JsonElement response)
    {
        if (!response.TryGetProperty("threads", out JsonElement values) || values.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return values.EnumerateArray().Take(64)
            .Where(value => value.TryGetProperty("id", out JsonElement id) && id.TryGetInt32(out _))
            .Select(value => new RuntimeThreadSnapshot(value.GetProperty("id").GetInt32(),
                ReadString(value, "name") ?? "Thread"))
            .ToArray();
    }

    private static RuntimeFrameSnapshot[] ReadFrames(JsonElement response)
    {
        if (!response.TryGetProperty("stackFrames", out JsonElement values) || values.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return values.EnumerateArray().Take(MaximumStackFrames).Select(value =>
        {
            JsonElement source = value.TryGetProperty("source", out JsonElement sourceValue)
                ? sourceValue
                : default;
            string? path = ReadString(source, "path");
            int? line = value.TryGetProperty("line", out JsonElement lineValue) &&
                        lineValue.TryGetInt32(out int parsedLine)
                ? parsedLine
                : null;
            int? column = value.TryGetProperty("column", out JsonElement columnValue) &&
                          columnValue.TryGetInt32(out int parsedColumn)
                ? parsedColumn
                : null;
            int frameId = value.TryGetProperty("id", out JsonElement idValue) && idValue.TryGetInt32(out int parsedId)
                ? parsedId
                : 0;
            return new RuntimeFrameSnapshot(frameId, ReadString(value, "name") ?? "<unknown frame>", path, line,
                column, ReadString(source, "name"));
        }).ToArray();
    }

    private static string? ReadString(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(propertyName, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string FormatLaunchCommand(RuntimeLaunchRequest request)
    {
        string[] commandParts = [request.ExecutablePath, .. request.Arguments];
        return string.Join(' ', commandParts.Select(QuoteCommandArgument));
    }

    private static string QuoteCommandArgument(string value) =>
        '"' + value.Replace("\"", "\\\"", StringComparison.Ordinal) + '"';
}

internal static class RuntimeRequestValidator
{
    internal static RuntimeLaunchRequest Validate(RuntimeLaunchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        string adapter = ExistingFile(request.AdapterPath, "debugger adapter");
        string executable = ExistingFile(request.ExecutablePath, "prebuilt target");
        string source = ExistingFile(request.SourceFilePath, "source file");
        string workingDirectory = Path.GetFullPath(request.WorkingDirectory);
        if (!Directory.Exists(workingDirectory))
        {
            throw new DirectoryNotFoundException($"The target working directory does not exist: {workingDirectory}");
        }

        if (request.BreakpointLine < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(request),
                "Breakpoint lines are one-based and must be positive.");
        }

        if (string.IsNullOrWhiteSpace(request.SourceIdentity))
        {
            throw new ArgumentException("A source/build identity is required for the runtime snapshot.",
                nameof(request));
        }

        string symbols = Path.ChangeExtension(executable, ".pdb");
        if (!File.Exists(symbols))
        {
            throw new FileNotFoundException("The selected prebuilt target has no adjacent PDB file.", symbols);
        }

        string? currentExecutable = Environment.ProcessPath;
        if (currentExecutable is not null && PathsEqual(executable, currentExecutable))
        {
            throw new InvalidOperationException("CodeVis cannot launch itself as its debug target.");
        }

        string[] arguments = request.Arguments?.ToArray() ?? [];
        if (arguments.Any(argument => argument is null))
        {
            throw new ArgumentException("Target arguments cannot contain null values.", nameof(request));
        }

        var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, string value) in request.Environment ?? new Dictionary<string, string>())
        {
            if (string.IsNullOrWhiteSpace(key) || key.Contains('=') || value is null)
            {
                throw new ArgumentException("Target environment entries must have non-empty keys and non-null values.",
                    nameof(request));
            }

            environment.Add(key, value);
        }

        return request with
        {
            AdapterPath = adapter,
            ExecutablePath = executable,
            WorkingDirectory = workingDirectory,
            Arguments = Array.AsReadOnly(arguments),
            Environment = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(environment),
            SourceFilePath = source
        };
    }

    private static string ExistingFile(string path, string description)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException($"Select a {description}.", nameof(path));
        }

        string fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"The selected {description} does not exist.", fullPath);
        }

        return fullPath;
    }

    private static bool PathsEqual(string first, string second) =>
        string.Equals(Path.GetFullPath(first), Path.GetFullPath(second), StringComparison.OrdinalIgnoreCase);
}