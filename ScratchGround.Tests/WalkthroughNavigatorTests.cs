using ScratchGround.Visualiser.Analysis;
using ScratchGround.Visualiser.Flow;

namespace ScratchGround.Tests;

public sealed class WalkthroughNavigatorTests
{
    [Fact]
    public void CallbackScenarioStartsAtHandlerAndKeepsRegistrationSeparate()
    {
        CodeIndex index = CreateIndex();
        FlowLink registration = Assert.Single(index.FlowLinks, link => link.Kind == FlowLinkKind.Registration);

        WalkthroughState state = WalkthroughNavigator.Start(index, registration.Target, registration);

        Assert.Equal(registration.Target, state.ScenarioRoot);
        Assert.Single(state.Frames);
        Assert.Equal("handler", state.CurrentMethod.Value);
        Assert.Same(registration, state.Registration);
        Assert.Contains("Separate callback scenario", state.Status);
    }

    [Fact]
    public void BranchAssumptionsFilterAlternativesAndRecursiveCallsRemainRepeatedFrames()
    {
        CodeIndex index = CreateIndex();
        var root = new SymbolId("root");
        WalkthroughState state = WalkthroughNavigator.Start(index, root);
        BranchSite branch = Assert.Single(WalkthroughNavigator.GetAvailableBranches(index, state));

        state = WalkthroughNavigator.AssumeBranch(index, state, branch.Id, "true");
        WalkthroughCallOption rootCall = Assert.Single(state.GetAvailableCalls(index));
        state = WalkthroughNavigator.StepInto(index, state, rootCall.Id);
        Assert.Equal(2, state.Frames.Count);
        Assert.Equal(new SymbolId("handler"), state.CurrentMethod);
        Assert.Equal("true", Assert.Single(state.Assumptions).Alternative);
        Assert.Contains("hypothetical", state.Status, StringComparison.OrdinalIgnoreCase);

        WalkthroughCallOption recursiveCall = Assert.Single(state.GetAvailableCalls(index));
        state = WalkthroughNavigator.StepInto(index, state, recursiveCall.Id);
        Assert.Equal(3, state.Frames.Count);
        Assert.Equal(root, state.Frames[^1].Method);

        state = WalkthroughNavigator.Back(state);
        Assert.Equal(2, state.Frames.Count);
        state = WalkthroughNavigator.StepOut(state);
        Assert.Single(state.Frames);
    }

    [Fact]
    public void ExternalCallCanBeSteppedOverButNotEntered()
    {
        CodeIndex index = CreateIndex();
        WalkthroughState state = WalkthroughNavigator.Start(index, new("root"));
        BranchSite branch = Assert.Single(WalkthroughNavigator.GetAvailableBranches(index, state));
        state = WalkthroughNavigator.AssumeBranch(index, state, branch.Id, "false");

        WalkthroughCallOption externalCall = Assert.Single(state.GetAvailableCalls(index));
        WalkthroughState rejected = WalkthroughNavigator.StepInto(index, state, externalCall.Id);
        Assert.Equal(state.Frames.Count, rejected.Frames.Count);
        Assert.Contains("external or unresolved", rejected.Status, StringComparison.OrdinalIgnoreCase);

        state = WalkthroughNavigator.StepOver(index, state, externalCall.Id);
        Assert.Single(state.Frames);
        Assert.Equal("false", Assert.Single(state.Assumptions).Alternative);
        Assert.Equal("Step over", Assert.Single(state.Steps).Action);
    }

    private static CodeIndex CreateIndex()
    {
        var root = new SymbolId("root");
        var handler = new SymbolId("handler");
        var external = new SymbolId("external");
        const string branchId = "branch-root";
        FlowLink registration = new("registration", new("startup"), handler, FlowLinkKind.Registration,
            CallResolution.DeclaredTarget, new("Program.cs", 8, 3), "Handler registered", "Input");
        return new CodeIndex("fixture", [
            new(root, "Root", "Sample.Root()", "Sample", AnalysisNodeKind.Method,
                new("Root.cs", 1, 1)),
            new(handler, "Handler", "Sample.Handler()", "Sample", AnalysisNodeKind.Method,
                new("Handler.cs", 1, 1)),
            new(external, "External API", "External boundary", "External", AnalysisNodeKind.ExternalBoundary,
                null)
        ], [
            new(root, handler, new("Root.cs", 5, 9), "Handler()", CallResolution.DeclaredTarget,
                "ready", "true", branchId),
            new(root, external, new("Root.cs", 9, 9), "ExternalApi()", CallResolution.ExternalBoundary,
                "ready", "false", branchId),
            new(handler, root, new("Handler.cs", 4, 9), "Root()", CallResolution.DeclaredTarget)
        ], [], [])
        {
            FlowLinks = [registration],
            Branches = [new(branchId, root, new("Root.cs", 4, 1), "ready", ["true", "false"])]
        };
    }
}