using ScratchGround.Visualiser.Analysis;

namespace ScratchGround.Visualiser.Flow;

internal sealed record WalkthroughFrame(SymbolId Method, int NextCallOffset);

internal sealed record WalkthroughAssumption(string BranchId, string Predicate, string Alternative);

internal sealed record WalkthroughStep(string Action, SymbolId Method, CallSite? Call, string Summary);

internal sealed record WalkthroughSnapshot(
    IReadOnlyList<WalkthroughFrame> Frames,
    IReadOnlyList<WalkthroughStep> Steps,
    IReadOnlyList<WalkthroughAssumption> Assumptions,
    string? Status);

internal sealed record WalkthroughCallOption(string Id, int NextCallOffset, CallSite Call);

internal sealed record WalkthroughState(
    SymbolId ScenarioRoot,
    IReadOnlyList<WalkthroughFrame> Frames,
    IReadOnlyList<WalkthroughStep> Steps,
    IReadOnlyList<WalkthroughAssumption> Assumptions,
    FlowLink? Registration,
    IReadOnlyList<WalkthroughSnapshot> History,
    string? Status)
{
    internal const int MaximumDepth = 32;
    internal const int MaximumSteps = 200;

    internal SymbolId CurrentMethod => Frames.Count == 0 ? ScenarioRoot : Frames[^1].Method;

    internal IReadOnlyList<WalkthroughCallOption> GetAvailableCalls(CodeIndex index, int limit = 8) =>
        WalkthroughNavigator.GetAvailableCalls(index, this, limit);
}