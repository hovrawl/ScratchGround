namespace ScratchGround.Visualiser.Analysis;

internal enum AnalysisNodeKind
{
    Method,
    ExternalBoundary,
    UnresolvedBoundary
}

internal enum CallResolution
{
    DeclaredTarget,
    CandidateTarget,
    ExternalBoundary,
    Unresolved
}

internal enum CallDirection
{
    Callees,
    Callers
}

internal enum EntryPointKind
{
    Declared,
    TopLevelStatements
}

internal enum FlowLinkKind
{
    Call,
    Registration,
    CallbackDispatch,
    Continuation
}

internal enum AnalysisDiagnosticSeverity
{
    Information,
    Warning,
    Error
}

internal readonly record struct SymbolId(string Value)
{
    public override string ToString() => Value;
}

internal sealed record SourceLocation(string FilePath, int Line, int Column);

internal sealed record AnalysisNode(
    SymbolId Id,
    string Title,
    string Detail,
    string ProjectName,
    AnalysisNodeKind Kind,
    SourceLocation? Location)
{
    internal string? SourceProjectId { get; init; }

    internal string? SourceExcerpt { get; init; }
}

internal sealed record CallSite(
    SymbolId Caller,
    SymbolId Target,
    SourceLocation? Location,
    string Expression,
    CallResolution Resolution,
    string? BranchPredicate = null,
    string? BranchArm = null,
    string? BranchId = null);

internal sealed record FlowLink(
    string Id,
    SymbolId Source,
    SymbolId Target,
    FlowLinkKind Kind,
    CallResolution Resolution,
    SourceLocation? Location,
    string Evidence,
    string? CallbackName = null,
    string? BranchId = null,
    string? BranchPredicate = null,
    string? BranchArm = null);

internal sealed record BranchSite(
    string Id,
    SymbolId Method,
    SourceLocation? Location,
    string Predicate,
    IReadOnlyList<string> Alternatives);

internal sealed record EntryPoint(
    SymbolId Method,
    string ProjectName,
    SourceLocation? Location,
    EntryPointKind Kind)
{
    internal string ProjectId { get; init; } = string.Empty;
}

internal sealed record SourceProject(
    string Id,
    string Name,
    string FilePath,
    string? AssemblyName,
    bool IsExecutable,
    IReadOnlyList<string> Configurations,
    IReadOnlyList<string> TargetFrameworks,
    bool UsesConfigurationFallback);

internal sealed record AnalysisDiagnostic(
    AnalysisDiagnosticSeverity Severity,
    string Message,
    SourceLocation? Location = null);

internal sealed record LoadRequest(string Path, string Configuration = "Debug", string? TargetFramework = null);

internal sealed record AnalysisProgress(string Stage, string? Item = null, int? Completed = null, int? Total = null);

internal sealed class AnalysisProgressSink(Action<AnalysisProgress> report) : IProgress<AnalysisProgress>
{
    public void Report(AnalysisProgress value) => report(value);
}

internal sealed record CallNeighborhood(
    SymbolId Root,
    IReadOnlyList<AnalysisNode> Nodes,
    IReadOnlyList<CallSite> Calls,
    bool IsTruncated);

internal sealed record CodeIndex(
    string InputPath,
    IReadOnlyList<AnalysisNode> Nodes,
    IReadOnlyList<CallSite> Calls,
    IReadOnlyList<EntryPoint> EntryPoints,
    IReadOnlyList<AnalysisDiagnostic> Diagnostics)
{
    internal string WorkspaceName { get; init; } = string.Empty;

    internal IReadOnlyList<SourceProject> Projects { get; init; } = Array.Empty<SourceProject>();

    internal IReadOnlyList<string> Configurations { get; init; } = Array.Empty<string>();

    internal IReadOnlyList<FlowLink> FlowLinks { get; init; } = Array.Empty<FlowLink>();

    internal IReadOnlyList<BranchSite> Branches { get; init; } = Array.Empty<BranchSite>();

    internal AnalysisNode? FindNode(SymbolId id) => Nodes.FirstOrDefault(node => node.Id == id);

    internal IReadOnlyList<AnalysisNode> SearchMethods(string query, int limit, string? sourceProjectId = null)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (limit < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(limit));
        }

        return Nodes.Where(node => node.Kind == AnalysisNodeKind.Method &&
                                   (sourceProjectId is null || node.SourceProjectId == sourceProjectId) &&
                                   (query.Length == 0 ||
                                    node.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                                    node.Detail.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                                    node.ProjectName.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(node => node.ProjectName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(node => node.Detail, StringComparer.OrdinalIgnoreCase)
            .ThenBy(node => node.Title, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .ToArray();
    }

    internal CallNeighborhood GetNeighborhood(SymbolId root, CallDirection direction, int limit)
    {
        if (limit < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(limit));
        }

        AnalysisNode rootNode = FindNode(root) ??
                                throw new ArgumentException("The root is not part of this source index.", nameof(root));
        IOrderedEnumerable<CallSite> ordered = Calls
            .Where(call => direction == CallDirection.Callees ? call.Caller == root : call.Target == root)
            .OrderBy(call => call.Location?.FilePath, StringComparer.OrdinalIgnoreCase)
            .ThenBy(call => call.Location?.Line ?? 0)
            .ThenBy(call => call.Location?.Column ?? 0);
        CallSite[] selectedCalls = ordered.Take(limit).ToArray();
        bool truncated = ordered.Skip(limit).Any();
        var nodeIds = selectedCalls.Select(call => direction == CallDirection.Callees ? call.Target : call.Caller)
            .Append(root)
            .ToHashSet();
        AnalysisNode[] nodes = Nodes.Where(node => nodeIds.Contains(node.Id)).ToArray();
        return new(root, Array.AsReadOnly(nodes), Array.AsReadOnly(selectedCalls), truncated);
    }
}

internal interface IAnalysisBackend
{
    Task<CodeIndex> LoadAsync(LoadRequest request, CancellationToken cancellationToken);

    Task<CodeIndex> LoadAsync(LoadRequest request, IProgress<AnalysisProgress>? progress,
        CancellationToken cancellationToken) => LoadAsync(request, cancellationToken);

    Task<CallNeighborhood> GetCallsAsync(CodeIndex index, SymbolId root, CallDirection direction, int limit,
        CancellationToken cancellationToken);
}