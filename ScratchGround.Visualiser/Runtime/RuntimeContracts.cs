namespace ScratchGround.Visualiser.Runtime;

internal enum RuntimeState
{
    Idle,
    Starting,
    Running,
    Paused,
    Stopping,
    Ended,
    Failed
}

internal sealed record RuntimeLaunchRequest(
    string AdapterPath,
    string ExecutablePath,
    string WorkingDirectory,
    IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string> Environment,
    string SourceFilePath,
    int BreakpointLine,
    string SourceIdentity)
{
    internal RuntimeLaunchRequest(string adapterPath, string executablePath, string workingDirectory,
        string sourceFilePath, int breakpointLine, string sourceIdentity)
        : this(adapterPath, executablePath, workingDirectory, Array.Empty<string>(),
            new Dictionary<string, string>(), sourceFilePath, breakpointLine, sourceIdentity)
    {
    }
}

internal sealed record RuntimeBreakpointSnapshot(
    bool Verified,
    int? RequestedLine,
    int? ActualLine,
    string? Message,
    int? AdapterId = null);

internal sealed record RuntimeThreadSnapshot(int Id, string Name);

internal enum RuntimeFrameMatchKind
{
    Unmatched,
    SourcePathAndLineCandidate
}

internal sealed record RuntimeFrameSnapshot(
    int AdapterFrameId,
    string Name,
    string? SourcePath,
    int? Line,
    int? Column,
    string? SourceName,
    string? StaticSymbolId = null,
    RuntimeFrameMatchKind MatchKind = RuntimeFrameMatchKind.Unmatched,
    string? MatchDiagnostic = null);

internal sealed record RuntimeStopSnapshot(
    Guid SessionId,
    long StopId,
    int? ProcessId,
    string? ProcessName,
    int ThreadId,
    string ThreadName,
    string Reason,
    DateTimeOffset Timestamp,
    IReadOnlyList<RuntimeFrameSnapshot> Frames,
    string SourceIdentity,
    string SourceMatchDiagnostic);

internal sealed record RuntimeOutputSnapshot(string Category, string Text, DateTimeOffset Timestamp);

internal sealed record RuntimeSessionSnapshot(
    RuntimeState State,
    long Generation,
    Guid? SessionId,
    string? LaunchCommand,
    string? Status,
    string? Error,
    IReadOnlyList<RuntimeBreakpointSnapshot> Breakpoints,
    IReadOnlyList<RuntimeThreadSnapshot> Threads,
    RuntimeStopSnapshot? Stop,
    IReadOnlyList<RuntimeOutputSnapshot> Output)
{
    internal static RuntimeSessionSnapshot Initial { get; } = new(
        RuntimeState.Idle, 0, null, null, null, null, Array.Empty<RuntimeBreakpointSnapshot>(),
        Array.Empty<RuntimeThreadSnapshot>(), null, Array.Empty<RuntimeOutputSnapshot>());
}