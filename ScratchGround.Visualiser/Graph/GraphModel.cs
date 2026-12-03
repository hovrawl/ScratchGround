using ScratchGround;

namespace ScratchGround.Visualiser.Graph;

internal readonly record struct WorldPoint(double X, double Y);

internal readonly record struct WorldRect(double X, double Y, double Width, double Height)
{
    internal double Right => X + Width;
    internal double Bottom => Y + Height;

    internal bool Contains(WorldPoint point) =>
        point.X >= X && point.X < Right && point.Y >= Y && point.Y < Bottom;
}

internal sealed record GraphNode(
    string Id,
    string Title,
    string Detail,
    WorldPoint Position,
    double Width,
    double Height,
    DrawColor Accent)
{
    internal WorldRect Bounds => new(Position.X, Position.Y, Width, Height);
}

internal sealed record GraphEdge(string Id, string SourceId, string TargetId);

internal sealed class GraphModel
{
    private readonly Dictionary<string, GraphNode> nodesById;

    internal GraphModel(IEnumerable<GraphNode> nodes, IEnumerable<GraphEdge> edges)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(edges);
        GraphNode[] nodeArray = nodes.ToArray();
        GraphEdge[] edgeArray = edges.ToArray();
        nodesById = new Dictionary<string, GraphNode>(StringComparer.Ordinal);
        foreach (GraphNode node in nodeArray)
        {
            ArgumentNullException.ThrowIfNull(node);
            if (string.IsNullOrWhiteSpace(node.Id) || !nodesById.TryAdd(node.Id, node))
            {
                throw new ArgumentException("Graph node identifiers must be non-empty and unique.", nameof(nodes));
            }

            if (string.IsNullOrWhiteSpace(node.Title) || string.IsNullOrWhiteSpace(node.Detail) ||
                !double.IsFinite(node.Position.X) || !double.IsFinite(node.Position.Y) ||
                !double.IsFinite(node.Width) || !double.IsFinite(node.Height) ||
                node.Width <= 0 || node.Height <= 0 ||
                !double.IsFinite(node.Position.X + node.Width) || !double.IsFinite(node.Position.Y + node.Height))
            {
                throw new ArgumentOutOfRangeException(nameof(nodes), node,
                    "Graph nodes require finite positions, positive finite sizes, and visible labels.");
            }
        }

        var edgeIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (GraphEdge edge in edgeArray)
        {
            ArgumentNullException.ThrowIfNull(edge);
            if (string.IsNullOrWhiteSpace(edge.Id) || !edgeIds.Add(edge.Id))
            {
                throw new ArgumentException("Graph edge identifiers must be non-empty and unique.", nameof(edges));
            }

            if (!nodesById.ContainsKey(edge.SourceId) || !nodesById.ContainsKey(edge.TargetId))
            {
                throw new ArgumentException($"Graph edge '{edge.Id}' refers to a missing endpoint.", nameof(edges));
            }
        }

        Nodes = Array.AsReadOnly(nodeArray);
        Edges = Array.AsReadOnly(edgeArray);
    }

    internal IReadOnlyList<GraphNode> Nodes { get; }
    internal IReadOnlyList<GraphEdge> Edges { get; }

    internal GraphNode? FindNode(string? id) =>
        id is not null && nodesById.TryGetValue(id, out GraphNode? node) ? node : null;
}
