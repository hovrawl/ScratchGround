using ScratchGround.Visualiser.Analysis;
using ScratchGround.Visualiser.Graph;

namespace ScratchGround.Tests;

public sealed class AnalysisGraphBuilderTests
{
    [Fact]
    public void ExpansionsKeepCyclesAndMergeSharedNodesWithoutCreatingDuplicateEdges()
    {
        var root = new SymbolId("root");
        var child = new SymbolId("child");
        var external = new SymbolId("external");
        var caller = new SymbolId("caller");
        var index = new CodeIndex("fixture", [
            Method(root, "Root"),
            Method(child, "Child"),
            Method(caller, "Caller"),
            new(external, "External", "External boundary", "Fixture", AnalysisNodeKind.ExternalBoundary, null)
        ], [
            new(root, child, new("Root.cs", 3, 5), "Child()", CallResolution.DeclaredTarget),
            new(child, root, new("Child.cs", 4, 5), "Root()", CallResolution.DeclaredTarget),
            new(child, external, new("Child.cs", 5, 5), "External()", CallResolution.ExternalBoundary),
            new(caller, child, new("Caller.cs", 6, 5), "Child()", CallResolution.DeclaredTarget)
        ], [], []);

        AnalysisGraphBuildResult result = AnalysisGraphBuilder.Create(index, root,
        [
            new(root, CallDirection.Callees), new(root, CallDirection.Callers),
            new(child, CallDirection.Callees), new(child, CallDirection.Callers),
            new(caller, CallDirection.Callees)
        ]);
        AnalysisGraphBuildResult repeated = AnalysisGraphBuilder.Create(index, root,
        [
            new(root, CallDirection.Callees), new(root, CallDirection.Callers),
            new(child, CallDirection.Callees), new(child, CallDirection.Callers),
            new(caller, CallDirection.Callees)
        ]);

        Assert.False(result.IsTruncated);
        Assert.Equal(4, result.Graph.Nodes.Count);
        Assert.Equal(4, result.Graph.Edges.Count);
        Assert.Equal(1, result.Graph.Nodes.Count(node => node.Id == child.Value));
        Assert.Contains(result.Graph.Edges, edge => edge.SourceId == child.Value && edge.TargetId == root.Value);
        Assert.Equal(result.Graph.Nodes.Select(node => node.Position),
            repeated.Graph.Nodes.Select(node => node.Position));
    }

    [Fact]
    public void EmptyExpansionShowsOnlyRootAndLargeNeighborhoodIsBounded()
    {
        var root = new SymbolId("root");
        var nodes = new List<AnalysisNode> { Method(root, "Root") };
        var calls = new List<CallSite>();
        for (int index = 0; index < 180; index++)
        {
            var child = new SymbolId($"child-{index}");
            nodes.Add(Method(child, $"Child{index}"));
            calls.Add(new(root, child, new("Root.cs", index + 1, 1), $"Child{index}()",
                CallResolution.DeclaredTarget));
        }

        var codeIndex = new CodeIndex("fixture", nodes, calls, [], []);
        AnalysisGraphBuildResult collapsed = AnalysisGraphBuilder.Create(codeIndex, root, []);
        AnalysisGraphBuildResult expanded = AnalysisGraphBuilder.Create(codeIndex, root,
            [new(root, CallDirection.Callees)]);

        Assert.Single(collapsed.Graph.Nodes);
        Assert.Empty(collapsed.Graph.Edges);
        Assert.True(expanded.IsTruncated);
        Assert.Equal(128, expanded.Graph.Nodes.Count);
        Assert.True(expanded.Graph.Edges.Count <= 512);
    }

    private static AnalysisNode Method(SymbolId id, string name) =>
        new(id, name, $"Fixture.{name}()", "Fixture", AnalysisNodeKind.Method, null);
}