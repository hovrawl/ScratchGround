using ScratchGround;

namespace ScratchGround.Visualiser.Graph;

internal static class FixtureGraphs
{
    private const double NodeWidth = 270;
    private const double NodeHeight = 92;

    internal static GraphModel CreateProgramFlow()
    {
        GraphNode[] nodes =
        [
            Node("entry", "Program.Main", "fixture · application entry", 0, 0, new(.26f, .52f, .88f)),
            Node("scene", "DockScene", "fixture · create scene", 330, 0, new(.34f, .66f, .56f)),
            Node("host", "WindowsUiHost.Run", "fixture · message loop", 660, 0, new(.34f, .66f, .56f)),
            Node("render", "RenderFrame", "fixture · presentation", 0, 180, new(.34f, .66f, .56f)),
            Node("click", "HandleInput", "fixture · callback entry", 330, 180, new(.84f, .56f, .32f)),
            Node("draw", "DockScene.Describe", "fixture · draw description", 660, 180, new(.84f, .56f, .32f)),
            Node("shared", "DrawLabel", "fixture · shared callee", 0, 360, new(.62f, .46f, .82f)),
            Node("recursive", "VisitChildren", "fixture · recursion", 330, 360, new(.62f, .46f, .82f)),
            Node("cycle-a", "UpdateLayout", "fixture · cycle A", 660, 360, new(.70f, .40f, .46f)),
            Node("cycle-b", "MeasureText", "fixture · cycle B", 0, 540, new(.70f, .40f, .46f)),
            Node("isolated", "UnusedHelper", "fixture · disconnected", 330, 540, new(.42f, .50f, .60f))
        ];
        GraphEdge[] edges =
        [
            new("entry-scene", "entry", "scene"),
            new("scene-host", "scene", "host"),
            new("host-render", "host", "render"),
            new("scene-click", "scene", "click"),
            new("scene-draw", "scene", "draw"),
            new("click-shared", "click", "shared"),
            new("draw-shared", "draw", "shared"),
            new("render-shared", "render", "shared"),
            new("recursive-self", "recursive", "recursive"),
            new("cycle-a-b", "cycle-a", "cycle-b"),
            new("cycle-b-a", "cycle-b", "cycle-a")
        ];
        return new GraphModel(nodes, edges);
    }

    internal static GraphModel CreateLargeCoordinateGraph() => new(
    [
        Node("negative", "Negative", "fixture · signed coordinate", -1_000_000_000, -750_000_000,
            new(.30f, .62f, .88f)),
        Node("positive", "Positive", "fixture · signed coordinate", 1_000_000_000, 750_000_000,
            new(.36f, .72f, .52f))
    ],
    [new("signed-span", "negative", "positive")]);

    private static GraphNode Node(string id, string title, string detail, double x, double y, DrawColor accent) =>
        new(id, title, detail, new(x, y), NodeWidth, NodeHeight, accent);
}
