using ScratchGround.Visualiser.Analysis;
using ScratchGround.Visualiser.Runtime;

namespace ScratchGround.Tests;

public sealed class RuntimeSymbolMapperTests
{
    [Fact]
    public void MapsExactSourcePathAndLineOnlyAsAnUnverifiedCandidate()
    {
        string source = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "RuntimeMapper", "Program.cs"));
        AnalysisNode method = Node("Project.Main", source, 21);
        CodeIndex index = Index([method]);
        var frame = new RuntimeFrameSnapshot(10, "Unrelated runtime frame name", source, 21, 1, "Program.cs");

        RuntimeFrameSnapshot mapped = RuntimeSymbolMapper.MapFrame(frame, index);

        Assert.Equal(RuntimeFrameMatchKind.SourcePathAndLineCandidate, mapped.MatchKind);
        Assert.Equal(method.Id.Value, mapped.StaticSymbolId);
        Assert.Contains("build identity is not verified", mapped.MatchDiagnostic, StringComparison.Ordinal);
    }

    [Fact]
    public void DoesNotGuessByMethodNameAndLeavesExternalFramesVisible()
    {
        string source = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "RuntimeMapper", "Program.cs"));
        CodeIndex index = Index([Node("Project.Main", source, 21)]);
        var differentFile = new RuntimeFrameSnapshot(11, "Project.Main", Path.Combine(Path.GetTempPath(), "Else.cs"),
            21, 1, "Else.cs");
        var external = new RuntimeFrameSnapshot(12, "System.Runtime.Entry", null, null, null, "[External Code]");

        RuntimeFrameSnapshot unmatched = RuntimeSymbolMapper.MapFrame(differentFile, index);
        RuntimeFrameSnapshot externalFrame = RuntimeSymbolMapper.MapFrame(external, index);

        Assert.Equal(RuntimeFrameMatchKind.Unmatched, unmatched.MatchKind);
        Assert.Null(unmatched.StaticSymbolId);
        Assert.Contains("do not match", unmatched.MatchDiagnostic, StringComparison.Ordinal);
        Assert.Equal("System.Runtime.Entry", externalFrame.Name);
        Assert.Equal("[External Code]", externalFrame.SourceName);
        Assert.Contains("did not provide", externalFrame.MatchDiagnostic, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsAmbiguousLinesAndMismatchedWorkspaceIdentity()
    {
        string input = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "RuntimeMapper", "Sample.slnx"));
        string source = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "RuntimeMapper", "Program.cs"));
        AnalysisNode[] methods = [Node("Project.Main", source, 21), Node("Library.Other", source, 21)];
        CodeIndex index = Index(methods, input);
        var frame = new RuntimeFrameSnapshot(13, "Main", source, 21, 1, null);
        var stop = new RuntimeStopSnapshot(Guid.NewGuid(), 1, 123, "sample", 1, "Main", "breakpoint",
            DateTimeOffset.UtcNow, [frame], "loaded-source-id", "identity not verified");

        RuntimeFrameSnapshot ambiguous = RuntimeSymbolMapper.MapFrame(frame, index);
        RuntimeStopSnapshot stale = RuntimeSymbolMapper.MapStop(stop, index, "different-workspace-id");

        Assert.Equal(RuntimeFrameMatchKind.Unmatched, ambiguous.MatchKind);
        Assert.Contains("ambiguous", ambiguous.MatchDiagnostic, StringComparison.Ordinal);
        Assert.All(stale.Frames, candidate =>
        {
            Assert.Null(candidate.StaticSymbolId);
            Assert.Contains("differs", candidate.MatchDiagnostic, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void SourceIdentityIncludesWorkspaceProjectConfigurationAndFramework()
    {
        CodeIndex index = Index([],
            Path.Combine(Path.GetTempPath(), "RuntimeMapper", "Sample.slnx"));
        string debug = RuntimeSymbolMapper.CreateSourceIdentity(index, "Project.A", "Debug", "net11.0-windows");
        string release = RuntimeSymbolMapper.CreateSourceIdentity(index, "Project.A", "Release", "net11.0-windows");
        string otherProject = RuntimeSymbolMapper.CreateSourceIdentity(index, "Project.B", "Debug", "net11.0-windows");

        Assert.NotEqual(debug, release);
        Assert.NotEqual(debug, otherProject);
    }

    private static AnalysisNode Node(string id, string path, int line) =>
        new(new(id), id, id, "Project", AnalysisNodeKind.Method, new(path, line, 1));

    private static CodeIndex Index(IReadOnlyList<AnalysisNode> nodes, string? input = null) =>
        new(input ?? Path.Combine(Path.GetTempPath(), "RuntimeMapper", "Sample.slnx"), nodes, [], [], []);
}