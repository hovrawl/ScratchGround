using ScratchGround.Visualiser.Analysis;

namespace ScratchGround.Visualiser.Runtime;

internal static class RuntimeSymbolMapper
{
    internal static string CreateSourceIdentity(CodeIndex index, string? projectId, string configuration,
        string? targetFramework)
    {
        string inputPath = Path.GetFullPath(index.InputPath);
        return string.Join('|', inputPath, projectId ?? "<project-unknown>", configuration,
            targetFramework ?? "<tfm-auto>");
    }

    internal static RuntimeStopSnapshot MapStop(RuntimeStopSnapshot stop, CodeIndex? index,
        string? currentSourceIdentity)
    {
        if (index is null)
        {
            return stop with
            {
                Frames = Array.AsReadOnly(stop.Frames.Select(frame => frame with
                {
                    StaticSymbolId = null,
                    MatchKind = RuntimeFrameMatchKind.Unmatched,
                    MatchDiagnostic = "No source workspace is loaded; this observed frame remains unmatched."
                }).ToArray())
            };
        }

        if (!string.Equals(stop.SourceIdentity, currentSourceIdentity, StringComparison.Ordinal))
        {
            return stop with
            {
                Frames = Array.AsReadOnly(stop.Frames.Select(frame => frame with
                {
                    StaticSymbolId = null,
                    MatchKind = RuntimeFrameMatchKind.Unmatched,
                    MatchDiagnostic =
                    "Runtime source selection differs from the current workspace/configuration; no static match is claimed."
                }).ToArray())
            };
        }

        return stop with
        {
            Frames = Array.AsReadOnly(stop.Frames.Select(frame => MapFrame(frame, index)).ToArray())
        };
    }

    internal static RuntimeFrameSnapshot MapFrame(RuntimeFrameSnapshot frame, CodeIndex index)
    {
        if (frame.SourcePath is null || frame.Line is null)
        {
            return frame with
            {
                StaticSymbolId = null,
                MatchKind = RuntimeFrameMatchKind.Unmatched,
                MatchDiagnostic = "The adapter did not provide both a source path and line."
            };
        }

        AnalysisNode[] matches = index.Nodes.Where(node => node.Location is { } location &&
                                                           location.Line == frame.Line &&
                                                           PathsEqual(location.FilePath, frame.SourcePath))
            .ToArray();
        if (matches.Length == 1)
        {
            return frame with
            {
                StaticSymbolId = matches[0].Id.Value,
                MatchKind = RuntimeFrameMatchKind.SourcePathAndLineCandidate,
                MatchDiagnostic =
                "Source path and line match this static symbol; target module/PDB build identity is not verified."
            };
        }

        string diagnostic = matches.Length > 1
            ? $"Source path and line match {matches.Length} static symbols; the frame is ambiguous."
            : "Source path and line do not match the loaded index; this may be external, generated, or from another build.";
        return frame with
        {
            StaticSymbolId = null,
            MatchKind = RuntimeFrameMatchKind.Unmatched,
            MatchDiagnostic = diagnostic
        };
    }

    private static bool PathsEqual(string first, string second)
    {
        try
        {
            return string.Equals(Path.GetFullPath(first), Path.GetFullPath(second), StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
        catch (PathTooLongException)
        {
            return false;
        }
    }
}