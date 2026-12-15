using ScratchGround;
using ScratchGround.Visualiser.Analysis;

namespace ScratchGround.Visualiser.Graph;

internal readonly record struct GraphExpansion(SymbolId Method, CallDirection Direction);

internal sealed record AnalysisGraphBuildResult(GraphModel Graph, bool IsTruncated);

internal static class AnalysisGraphBuilder
{
    private const int MaximumNodes = 128;
    private const int MaximumEdges = 512;
    private static readonly DrawColor MethodAccent = new(.24f, .49f, .72f);
    private static readonly DrawColor ExternalAccent = new(.42f, .44f, .50f);
    private static readonly DrawColor UnresolvedAccent = new(.72f, .39f, .25f);

    internal static AnalysisGraphBuildResult Create(CodeIndex index, SymbolId root,
        IReadOnlyCollection<GraphExpansion> expansions)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(expansions);
        AnalysisNode rootNode = index.FindNode(root) ??
                                throw new ArgumentException("The source root is not in this index.", nameof(root));
        var sourceNodes = new Dictionary<SymbolId, AnalysisNode> { [root] = rootNode };
        var positions = new Dictionary<SymbolId, WorldPoint> { [root] = new(-160, -62) };
        var edges = new List<GraphEdge>();
        var addedCalls = new HashSet<CallSite>();
        var queue = new Queue<SymbolId>();
        var visited = new HashSet<SymbolId>();
        var expanded = expansions.ToHashSet();
        queue.Enqueue(root);
        bool truncated = false;

        while (queue.TryDequeue(out SymbolId methodId))
        {
            if (!visited.Add(methodId) || !sourceNodes.TryGetValue(methodId, out AnalysisNode? method) ||
                method.Kind != AnalysisNodeKind.Method)
            {
                continue;
            }

            foreach (CallDirection direction in Enum.GetValues<CallDirection>())
            {
                if (!expanded.Contains(new(methodId, direction)))
                {
                    continue;
                }

                CallSite[] relatedCalls = index.Calls.Select((call, ordinal) => (call, ordinal))
                    .Where(pair => direction == CallDirection.Callees
                        ? pair.call.Caller == methodId
                        : pair.call.Target == methodId)
                    .OrderBy(pair => pair.call.Location?.FilePath, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(pair => pair.call.Location?.Line ?? 0)
                    .ThenBy(pair => pair.call.Location?.Column ?? 0)
                    .ThenBy(pair => pair.ordinal)
                    .Select(pair => pair.call)
                    .ToArray();
                SymbolId[] neighbors = relatedCalls.Select(call =>
                        direction == CallDirection.Callees ? call.Target : call.Caller)
                    .Distinct()
                    .ToArray();
                double center = (neighbors.Length - 1) / 2d;
                for (int neighborIndex = 0; neighborIndex < neighbors.Length; neighborIndex++)
                {
                    SymbolId neighborId = neighbors[neighborIndex];
                    if (sourceNodes.ContainsKey(neighborId))
                    {
                        continue;
                    }

                    if (sourceNodes.Count >= MaximumNodes || index.FindNode(neighborId) is not { } target)
                    {
                        truncated = true;
                        continue;
                    }

                    sourceNodes.Add(neighborId, target);
                    double offset = (neighborIndex - center) * 170;
                    double x = positions[methodId].X + (direction == CallDirection.Callees ? 380 : -380);
                    positions.Add(neighborId, new(x, positions[methodId].Y + offset));
                    if (target.Kind == AnalysisNodeKind.Method && expanded.Any(item => item.Method == neighborId))
                    {
                        queue.Enqueue(neighborId);
                    }
                }

                foreach (CallSite call in relatedCalls)
                {
                    if (edges.Count >= MaximumEdges)
                    {
                        truncated = true;
                        break;
                    }

                    if (addedCalls.Add(call) && sourceNodes.ContainsKey(call.Caller) &&
                        sourceNodes.ContainsKey(call.Target))
                    {
                        edges.Add(new($"{call.Caller.Value}|{call.Target.Value}|{edges.Count}", call.Caller.Value,
                            call.Target.Value));
                    }
                }
            }
        }

        GraphNode[] graphNodes = sourceNodes.Values.Select(node => CreateNode(node, positions[node.Id])).ToArray();
        return new(new GraphModel(graphNodes, edges), truncated);
    }

    private static GraphNode CreateNode(AnalysisNode node, WorldPoint position)
    {
        DrawColor accent = node.Kind switch
        {
            AnalysisNodeKind.ExternalBoundary => ExternalAccent,
            AnalysisNodeKind.UnresolvedBoundary => UnresolvedAccent,
            _ => MethodAccent
        };
        return new(node.Id.Value, node.Title, node.Detail, position, 300, 112, accent);
    }
}