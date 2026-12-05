using ScratchGround;
using ScratchGround.Visualiser.Analysis;

namespace ScratchGround.Visualiser.Runtime;

internal sealed class RuntimePanel
{
    private static readonly DrawColor Foreground = new(.93f, .95f, .99f);
    private static readonly DrawColor Muted = new(.66f, .72f, .82f);
    private static readonly DrawColor Panel = new(.07f, .09f, .14f);
    private static readonly DrawColor Border = new(.20f, .25f, .36f);
    private static readonly DrawColor Accent = new(.20f, .36f, .48f);
    private static readonly DrawColor Warning = new(.94f, .67f, .38f);
    private static readonly TextStyle HeadingStyle = new("Segoe UI", 17, 600);
    private static readonly TextStyle DetailStyle = new("Segoe UI", 12);
    private static readonly TextStyle ButtonStyle = new("Segoe UI", 12, 600);
    private readonly RuntimeSession? session;
    private readonly object stateGate = new();
    private RuntimeSessionSnapshot snapshot;
    private RuntimeLaunchRequest? reviewRequest;
    private string? adapterPath;
    private string? targetPath;
    private string? operationStatus;
    private string? operationError;
    private bool isOpen;
    private long operationGeneration;

    internal RuntimePanel(RuntimeSession? session)
    {
        this.session = session;
        snapshot = session?.Snapshot ?? RuntimeSessionSnapshot.Initial;
    }

    internal bool IsOpen => isOpen;

    internal RuntimeState State => snapshot.State;

    internal void ProcessPendingSnapshots()
    {
        if (session is null)
        {
            return;
        }

        while (session.TryDequeueSnapshot(out RuntimeSessionSnapshot next))
        {
            snapshot = next;
        }
    }

    internal void SetAdapterPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        adapterPath = Path.GetFullPath(path);
        reviewRequest = null;
        SetLocalState("Debugger adapter selected; no adapter has been launched yet.", null);
    }

    internal void SetTargetPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        targetPath = Path.GetFullPath(path);
        reviewRequest = null;
        SetLocalState("Prebuilt target selected; no target has been launched.", null);
    }

    internal void StopForSourceChange()
    {
        reviewRequest = null;
        if (session?.Snapshot.State is RuntimeState.Starting or RuntimeState.Running or RuntimeState.Paused)
        {
            EndSession();
        }
    }

    internal bool HandleAction(string? action, AnalysisNode? selectedMethod, string? sourceIdentity)
    {
        switch (action)
        {
            case "toggle-real-panel":
                isOpen = !isOpen;
                return true;

            case "review-runtime-launch":
                return ReviewLaunch(selectedMethod, sourceIdentity);

            case "cancel-runtime-review":
                reviewRequest = null;
                SetLocalState("Launch review canceled; no target was started.", null);
                return true;

            case "confirm-runtime-launch":
                return ConfirmLaunch(selectedMethod, sourceIdentity);

            case "end-runtime-session":
                return EndSession();

            case "runtime-step-in":
                return Control("stepIn");

            case "runtime-step-over":
                return Control("next");

            case "runtime-step-out":
                return Control("stepOut");

            case "runtime-continue":
                return Control("continue");
        }

        if (action is not null && action.StartsWith("runtime-select-thread:", StringComparison.Ordinal))
        {
            string[] parts = action["runtime-select-thread:".Length..].Split(':');
            if (parts.Length == 2 && long.TryParse(parts[0], out long stopId) &&
                int.TryParse(parts[1], out int threadId))
            {
                return SelectThread(threadId, stopId);
            }
        }

        return false;
    }

    internal void Render(UiBuilder ui, AnalysisNode? selectedMethod, CodeIndex? index,
        string? currentSourceIdentity)
    {
        if (!isOpen)
        {
            return;
        }

        string? localStatus;
        string? localError;
        lock (stateGate)
        {
            localStatus = operationStatus;
            localError = operationError;
        }

        using (ui.OpenElement("runtime-panel", new()
               {
                   Layout = new(ElementDirection.Column, Padding: 8, Gap: 6)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fit
                   },
                   Background = new(Panel, 8),
                   Border = new(Border, 1, 8)
               }))
        {
            Label(ui, "runtime-panel-heading", "Real · observed", HeadingStyle, Foreground, true);
            Label(ui, "runtime-panel-explanation",
                "Launches a selected prebuilt target. Paused stacks are observations, not a complete call history.",
                DetailStyle, Muted, true, true);

            bool active = snapshot.State is RuntimeState.Starting or RuntimeState.Running or RuntimeState.Paused or
                RuntimeState.Stopping;
            if (snapshot.State == RuntimeState.Paused && snapshot.Stop is { } stop)
            {
                RenderObservedStop(ui, stop, snapshot.Threads, index, currentSourceIdentity);
            }

            if (active)
            {
                Button(ui, "runtime-end-session", snapshot.State == RuntimeState.Stopping
                    ? "Stopping…"
                    : "End session", "end-runtime-session", new(.55f, .20f, .23f), 32);
            }
            else
            {
                using (ui.OpenElement("runtime-path-actions", new()
                       {
                           Layout = new(ElementDirection.Row, Gap: 4)
                           {
                               Width = ElementSize.Grow,
                               Height = ElementSize.Fixed(32)
                           }
                       }))
                {
                    Button(ui, "runtime-pick-adapter", "Adapter…", "pick-debugger-adapter", Accent);
                    Button(ui, "runtime-pick-target", "Prebuilt target…", "pick-runtime-target", Accent);
                }

                Label(ui, "runtime-adapter-path", $"Adapter: {adapterPath ?? "Not selected"}", DetailStyle,
                    adapterPath is null ? Warning : Muted, true, true);
                Label(ui, "runtime-target-path", $"Target: {targetPath ?? "Not selected"}", DetailStyle,
                    targetPath is null ? Warning : Muted, true, true);
            }

            if (localStatus is { Length: > 0 } message)
            {
                Label(ui, "runtime-operation-status", message, DetailStyle, Muted, true, true);
            }

            if (localError is { Length: > 0 } operationFailure)
            {
                Label(ui, "runtime-operation-error", operationFailure, DetailStyle, Warning, true, true);
            }

            if (snapshot.Status is { Length: > 0 } status)
            {
                Label(ui, "runtime-session-status", $"{snapshot.State}: {status}", DetailStyle,
                    snapshot.State == RuntimeState.Failed ? Warning : Foreground, true, true);
            }

            if (snapshot.LaunchCommand is { Length: > 0 } command && snapshot.State != RuntimeState.Idle)
            {
                Label(ui, "runtime-launch-command", $"Target command: {command}", DetailStyle, Muted, true, true);
            }

            if (snapshot.Breakpoints.Count > 0)
            {
                foreach (RuntimeBreakpointSnapshot breakpoint in snapshot.Breakpoints)
                {
                    string verification = breakpoint.Verified ? "verified" : "unverified / pending";
                    string line = breakpoint.ActualLine is { } actualLine
                        ? $"line {actualLine}"
                        : $"requested line {breakpoint.RequestedLine}";
                    Label(ui, $"runtime-breakpoint-{breakpoint.RequestedLine}",
                        $"Breakpoint {verification}: {line}{FormatSuffix(breakpoint.Message)}", DetailStyle,
                        breakpoint.Verified ? Muted : Warning, true, true);
                }
            }

            if (reviewRequest is { } request)
            {
                RenderLaunchReview(ui, request);
            }
            else if (snapshot.State is RuntimeState.Idle or RuntimeState.Ended or RuntimeState.Failed)
            {
                Button(ui, "runtime-review-launch", "Review launch…", "review-runtime-launch", Accent, 34);
                if (selectedMethod is not { Kind: AnalysisNodeKind.Method, Location: not null })
                {
                    Label(ui, "runtime-breakpoint-selection-note",
                        "Select a source-backed method node to choose the startup or handler breakpoint.",
                        DetailStyle, Muted, true, true);
                }
            }

            if (snapshot.Output.Count > 0)
            {
                Label(ui, "runtime-output-heading", "Adapter / target output", DetailStyle, Foreground, true);
                RuntimeOutputSnapshot[] outputs = snapshot.Output.TakeLast(4).ToArray();
                for (int outputIndex = 0; outputIndex < outputs.Length; outputIndex++)
                {
                    RuntimeOutputSnapshot output = outputs[outputIndex];
                    Label(ui, $"runtime-output-{outputIndex}",
                        $"{output.Category}: {output.Text}", DetailStyle, Muted, true, true);
                }
            }
        }
    }

    private bool ReviewLaunch(AnalysisNode? selectedMethod, string? sourceIdentity)
    {
        if (session is null)
        {
            return SetError("Runtime session is unavailable.");
        }

        if (snapshot.State is not (RuntimeState.Idle or RuntimeState.Ended or RuntimeState.Failed))
        {
            return SetError("End the current debug session before reviewing another launch.");
        }

        if (string.IsNullOrWhiteSpace(adapterPath) || string.IsNullOrWhiteSpace(targetPath))
        {
            return SetError("Select both an external debugger adapter and a prebuilt target first.");
        }

        if (selectedMethod is not { Kind: AnalysisNodeKind.Method, Location: { } location })
        {
            return SetError("Select a source-backed method node before choosing a breakpoint.");
        }

        if (string.IsNullOrWhiteSpace(sourceIdentity))
        {
            return SetError("The loaded workspace has no stable source/configuration identity.");
        }

        string workingDirectory = Path.GetDirectoryName(targetPath) ?? Environment.CurrentDirectory;
        var proposed = new RuntimeLaunchRequest(adapterPath, targetPath, workingDirectory,
            location.FilePath, location.Line, sourceIdentity);
        try
        {
            reviewRequest = RuntimeRequestValidator.Validate(proposed);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or InvalidOperationException)
        {
            return SetError(exception.Message);
        }

        SetLocalState(null, null);
        return true;
    }

    private bool ConfirmLaunch(AnalysisNode? selectedMethod, string? sourceIdentity)
    {
        if (session is null || reviewRequest is not { } request)
        {
            return SetError("Review the launch request before consenting to launch.");
        }

        if (selectedMethod?.Location is not { } location ||
            !PathsEqual(location.FilePath, request.SourceFilePath) || location.Line != request.BreakpointLine ||
            !string.Equals(sourceIdentity, request.SourceIdentity, StringComparison.Ordinal))
        {
            return SetError("The selected source method or workspace changed; review the launch request again.");
        }

        reviewRequest = null;
        RunBackground(() => session.LaunchAsync(request, userConsented: true),
            "Consent recorded; launching the selected prebuilt target.");
        return true;
    }

    private bool EndSession()
    {
        if (session is null)
        {
            return SetError("Runtime session is unavailable.");
        }

        reviewRequest = null;
        RunBackground(session.StopAsync, "Stopping only the target launched by this CodeVis session.");
        return true;
    }

    private bool Control(string command)
    {
        if (session is null || snapshot.Stop is not { } stop)
        {
            return SetError("No current paused stop is available for this control.");
        }

        RunBackground(() => session.ControlAsync(command, stop.StopId), $"Sending {command} to the paused thread.");
        return true;
    }

    private bool SelectThread(int threadId, long stopId)
    {
        if (session is null)
        {
            return SetError("Runtime session is unavailable.");
        }

        RunBackground(() => session.SelectThreadAsync(threadId, stopId), "Loading the selected thread stack.");
        return true;
    }

    private void RunBackground(Func<Task> operation, string status)
    {
        long generation;
        lock (stateGate)
        {
            generation = ++operationGeneration;
            operationStatus = status;
            operationError = null;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await operation().ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                SetOperationResult(generation, "Operation canceled.", null);
            }
            catch (Exception exception)
            {
                SetOperationResult(generation, null, exception.Message);
            }
        });
    }

    private void SetOperationResult(long generation, string? status, string? error)
    {
        lock (stateGate)
        {
            if (generation == operationGeneration)
            {
                operationStatus = status;
                operationError = error;
            }
        }
    }

    private bool SetError(string message)
    {
        SetLocalState(null, message);
        return true;
    }

    private void SetLocalState(string? status, string? error)
    {
        lock (stateGate)
        {
            operationStatus = status;
            operationError = error;
        }
    }

    private static void RenderLaunchReview(UiBuilder ui, RuntimeLaunchRequest request)
    {
        Label(ui, "runtime-review-heading", "Review before launch", HeadingStyle, Warning, true);
        Label(ui, "runtime-review-warning",
            "CodeVis will start this executable only after you confirm. It will not build the project.",
            DetailStyle, Warning, true, true);
        Label(ui, "runtime-review-target", $"Target: {request.ExecutablePath}", DetailStyle, Foreground, true, true);
        Label(ui, "runtime-review-working-directory", $"Working directory: {request.WorkingDirectory}",
            DetailStyle, Muted, true, true);
        Label(ui, "runtime-review-arguments", request.Arguments.Count == 0
            ? "Arguments: none · environment overrides: none"
            : $"Arguments: {string.Join(' ', request.Arguments)}", DetailStyle, Muted, true, true);
        Label(ui, "runtime-review-breakpoint",
            $"Startup breakpoint: {request.SourceFilePath}:{request.BreakpointLine}", DetailStyle, Foreground,
            true, true);
        Label(ui, "runtime-review-pdb",
            $"Portable PDB: {Path.ChangeExtension(request.ExecutablePath, ".pdb")} (present; build match not verified)",
            DetailStyle, Muted, true, true);
        using (ui.OpenElement("runtime-review-actions", new()
               {
                   Layout = new(ElementDirection.Row, Gap: 4)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(34)
                   }
               }))
        {
            Button(ui, "runtime-launch-consent", "Launch with consent", "confirm-runtime-launch", Accent, 32);
            Button(ui, "runtime-cancel-review", "Cancel", "cancel-runtime-review", new(.20f, .24f, .32f), 32);
        }
    }

    private static void RenderObservedStop(UiBuilder ui, RuntimeStopSnapshot stop,
        IReadOnlyList<RuntimeThreadSnapshot> threads, CodeIndex? index, string? currentSourceIdentity)
    {
        Label(ui, "runtime-observed-heading", "Observed physical stack", HeadingStyle, Foreground, true);
        using (ui.OpenElement("runtime-control-actions", new()
               {
                   Layout = new(ElementDirection.Row, Gap: 4)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(30)
                   }
               }))
        {
            Button(ui, "runtime-step-in", "Into", "runtime-step-in", Accent, 28);
            Button(ui, "runtime-step-over", "Over", "runtime-step-over", new(.20f, .30f, .43f), 28);
            Button(ui, "runtime-step-out", "Out", "runtime-step-out", new(.20f, .30f, .43f), 28);
            Button(ui, "runtime-continue", "Continue", "runtime-continue", new(.20f, .43f, .32f), 28);
        }

        Label(ui, "runtime-thread-heading", $"Threads ({threads.Count}) · current: {stop.ThreadName}",
            DetailStyle, Foreground, true, true);
        using (ui.OpenElement("runtime-thread-actions", new()
               {
                   Layout = new(ElementDirection.Column, Gap: 3)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fit
                   }
               }))
        {
            foreach (RuntimeThreadSnapshot thread in threads)
            {
                string shortName = thread.Name.Length <= 20 ? thread.Name : thread.Name[..20] + "…";
                string label = thread.Id == stop.ThreadId
                    ? $"Current · {thread.Id} · {shortName}"
                    : $"Thread {thread.Id} · {shortName}";
                Button(ui, $"runtime-thread-{thread.Id}", label,
                    $"runtime-select-thread:{stop.StopId}:{thread.Id}", new(.20f, .30f, .43f), 28,
                    growWidth: true);
            }
        }

        Label(ui, "runtime-observation-identity",
            $"Session {stop.SessionId:N} · stop {stop.StopId} · process {stop.ProcessName ?? "unknown"} " +
            $"({stop.ProcessId?.ToString() ?? "?"}) · {stop.Timestamp.LocalDateTime:T}",
            DetailStyle, Muted, true, true);
        Label(ui, "runtime-observation-thread", $"Thread {stop.ThreadId}: {stop.ThreadName} · reason: {stop.Reason}",
            DetailStyle, Foreground, true, true);
        Label(ui, "runtime-source-identity-warning", "Source/build/PDB identity is not verified.",
            DetailStyle, Warning, true, true);

        RuntimeStopSnapshot mapped = RuntimeSymbolMapper.MapStop(stop, index, currentSourceIdentity);
        if (mapped.Frames.Count == 0)
        {
            Label(ui, "runtime-empty-stack", "The adapter returned no physical frames for this stop.",
                DetailStyle, Warning, true, true);
        }

        for (int indexInStack = 0; indexInStack < mapped.Frames.Count; indexInStack++)
        {
            RuntimeFrameSnapshot frame = mapped.Frames[indexInStack];
            Label(ui, $"runtime-frame-{indexInStack}", $"{indexInStack + 1}. {frame.Name}", DetailStyle,
                indexInStack == 0 ? Foreground : Muted, true, true);
            string location = frame.SourcePath is { Length: > 0 } sourcePath
                ? $"{sourcePath}{(frame.Line is { } line ? $":{line}" : string.Empty)}"
                : frame.SourceName ?? "[external/generated frame; source unavailable]";
            Label(ui, $"runtime-frame-location-{indexInStack}", location, DetailStyle, Muted, true, true);
            if (frame.StaticSymbolId is { } candidateId && index?.FindNode(new(candidateId)) is { } candidate)
            {
                Label(ui, $"runtime-frame-candidate-{indexInStack}",
                    $"Static source candidate: {candidate.Title} (path/line only)", DetailStyle, Warning, true, true);
            }

            if (frame.MatchDiagnostic is { Length: > 0 } diagnostic)
            {
                Label(ui, $"runtime-frame-match-{indexInStack}", diagnostic, DetailStyle, Warning, true, true);
            }
        }
    }

    private static string FormatSuffix(string? message) =>
        string.IsNullOrWhiteSpace(message) ? string.Empty : $" · {message}";

    private static bool PathsEqual(string first, string second) =>
        string.Equals(Path.GetFullPath(first), Path.GetFullPath(second), StringComparison.OrdinalIgnoreCase);

    private static void Button(UiBuilder ui, string id, string label, string action, DrawColor color,
        float? height = null, bool growWidth = false)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new(ElementDirection.Row, Padding: 8)
                   {
                       Width = growWidth ? ElementSize.Grow : ElementSize.Fit,
                       Height = height is { } fixedHeight ? ElementSize.Fixed(fixedHeight) : ElementSize.Grow
                   },
                   Background = new(color, 6),
                   Interaction = new(action, 6)
               }))
        {
            Label(ui, "label", label, ButtonStyle, Foreground);
        }
    }

    private const float WrappedLabelWidth = 198;

    private static void Label(UiBuilder ui, string id, string text, TextStyle style, DrawColor color,
        bool growWidth = false, bool wrap = false)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new()
                   {
                       Width = wrap
                           ? ElementSize.Fixed(WrappedLabelWidth)
                           : growWidth
                               ? ElementSize.Grow
                               : ElementSize.Fit
                   },
                   Text = new(text, style, color, wrap)
               }))
        {
        }
    }
}