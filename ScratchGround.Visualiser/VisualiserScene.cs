using ScratchGround;
using ScratchGround.Visualiser.Canvas;
using ScratchGround.Visualiser.Graph;

namespace ScratchGround.Visualiser;

internal sealed class VisualiserScene
{
    private static readonly DrawColor Foreground = new(.93f, .95f, .99f);
    private static readonly DrawColor Muted = new(.66f, .72f, .82f);
    private static readonly DrawColor Surface = new(.07f, .09f, .14f);
    private static readonly DrawColor ViewportSurface = new(.035f, .045f, .075f);
    private static readonly DrawColor PanelBorder = new(.20f, .25f, .36f);
    private const double WheelPanDipsPerDetent = 40;
    private const double WheelZoomFactorPerDetent = 1.15;
    private static readonly TextStyle HeadingStyle = new("Segoe UI", 23, 600);
    private static readonly TextStyle BodyStyle = new("Segoe UI", 15);
    private static readonly TextStyle DetailStyle = new("Segoe UI", 12);
    private static readonly TextStyle ButtonStyle = new("Segoe UI", 13, 600);
    private readonly GraphModel graph = FixtureGraphs.CreateProgramFlow();
    private readonly CanvasCamera camera = new();
    private readonly CanvasInteraction interaction = new();
    private readonly GraphPresenter presenter = new();
    private string status = "FIXTURE DATA · static relationships only; no source project is loaded.";
    private string? selectedNodeId;
    private string? viewportPath;
    private DrawRect? viewportBounds;
    private double animationTimeSeconds;
    private bool initialFitPending = true;

    internal bool HasActiveAnimations => true;

    internal IReadOnlyList<ElementDescription> Describe(bool maximized)
    {
        var ui = new UiBuilder();
        using (ui.OpenElement("root", new()
               {
                   Layout = new(ElementDirection.Column, Padding: 18, Gap: 12)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow
                   },
                   Background = new(Surface, 18),
                   Border = new(PanelBorder, 1, 18)
               }))
        {
            using (ui.OpenElement("toolbar", new()
                   {
                       Layout = new(ElementDirection.Row, Gap: 8)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Fixed(48)
                       }
                   }))
            {
                Label(ui, "title", "Program Flow Visualiser", HeadingStyle, Foreground);
                Spacer(ui, "title-spacer");
                Button(ui, "fit", "Fit", "fit", new(.20f, .36f, .48f));
                Button(ui, "reset", "Reset", "reset", new(.20f, .24f, .32f));
                Button(ui, "load-source", "Load source…", "load-source", new(.22f, .43f, .68f));
                Button(ui, "minimize", "−", "minimize", new(.20f, .24f, .32f));
                Button(ui, "maximize", maximized ? "❐" : "□", "maximize", new(.20f, .24f, .32f));
                Button(ui, "close", "×", "close", new(.55f, .20f, .23f));
            }

            Label(ui, "status", status, DetailStyle, Muted, growWidth: true);

            using (ui.OpenElement("content", new()
                   {
                       Layout = new(ElementDirection.Row, Gap: 12)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Grow
                       }
                   }))
            {
                using (ui.OpenElement("graph-viewport", new()
                       {
                           Layout = new()
                           {
                               Width = ElementSize.Grow,
                               Height = ElementSize.Grow
                           },
                           Background = new(ViewportSurface, 12),
                           Border = new(PanelBorder, 1, 12),
                           Interaction = new("canvas", 12)
                       }))
                {
                }

                using (ui.OpenElement("details-panel", new()
                       {
                           Layout = new(ElementDirection.Column, Padding: 16, Gap: 10)
                           {
                               Width = ElementSize.Fixed(246),
                               Height = ElementSize.Grow
                           },
                           Background = new(Surface, 10),
                           Border = new(PanelBorder, 1, 10)
                       }))
                {
                    Label(ui, "details-heading", "Selection", HeadingStyle, Foreground);
                    if (graph.FindNode(selectedNodeId) is { } selected)
                    {
                        Label(ui, "selected-title", selected.Title, BodyStyle, Foreground, growWidth: true,
                            wrap: false);
                        Label(ui, "selected-detail", selected.Detail, DetailStyle, selected.Accent,
                            growWidth: true);
                    }
                    else
                    {
                        Label(ui, "selection-prompt", "Select a fixture node to see its label.", BodyStyle,
                            Muted, growWidth: true);
                    }

                    Spacer(ui, "details-spacer", growHeight: true);
                    Label(ui, "fixture-warning-first", "Fixture edges are cues,", DetailStyle, Muted,
                        growWidth: true);
                    Label(ui, "fixture-warning-second", "not observed calls or runtime.", DetailStyle, Muted,
                        growWidth: true);
                }
            }
        }

        return ui.Complete();
    }

    internal ElementFrame PresentFrame(ElementFrame frame)
    {
        ArrangedElement? viewport = frame.Elements.SingleOrDefault(element => element.Id == "graph-viewport");
        if (viewport is null)
        {
            return frame;
        }

        viewportPath = viewport.Path;
        viewportBounds = viewport.Bounds;
        if (initialFitPending && camera.FitToBounds(GraphLayout.Bounds(graph), viewport.Bounds))
        {
            initialFitPending = false;
        }

        return presenter.PresentFrame(frame, graph, camera, selectedNodeId, animationTimeSeconds);
    }

    internal bool HandleInput(WindowsUiInputEvent input)
    {
        DrawRect? viewport = viewportBounds;
        if (input.Kind is WindowsUiInputKind.PointerCaptureLost or WindowsUiInputKind.FocusLost)
        {
            return interaction.Cancel();
        }

        if (viewport is null || viewportPath is null)
        {
            return false;
        }

        switch (input.Kind)
        {
            case WindowsUiInputKind.PointerDown when input.ElementPath == viewportPath:
            {
                LogicalPoint point = PointerDips(input);
                GraphNode? node = presenter.HitTestNode(graph, camera, viewport.Value, point.X, point.Y);
                if (node is not null)
                {
                    bool changed = selectedNodeId != node.Id;
                    selectedNodeId = node.Id;
                    return changed;
                }

                interaction.BeginPan(point.X, point.Y);
                return false;
            }

            case WindowsUiInputKind.PointerMoved when interaction.IsPanning:
            {
                LogicalPoint point = PointerDips(input);
                return interaction.UpdatePan(point.X, point.Y, camera);
            }

            case WindowsUiInputKind.PointerUp:
                return interaction.EndPan();

            case WindowsUiInputKind.PointerWheel when input.ElementPath == viewportPath:
            {
                LogicalPoint point = PointerDips(input);
                if (!PresenterPointInside(viewport.Value, point))
                {
                    return false;
                }

                double detents = input.WheelDelta / 120d;
                if (input.Control)
                {
                    double factor = Math.Pow(WheelZoomFactorPerDetent, detents);
                    return camera.ZoomAt(factor, point.X, point.Y, viewport.Value);
                }

                double panDips = detents * WheelPanDipsPerDetent;
                return input.HorizontalWheel || input.Shift
                    ? camera.PanBy(input.HorizontalWheel ? -panDips : panDips, 0)
                    : camera.PanBy(0, panDips);
            }

            default:
                return false;
        }
    }

    internal bool Activate(string? action)
    {
        switch (action)
        {
            case "load-source":
                status = "Source loading is planned for the next checkpoint; no code has been loaded.";
                return true;

            case "fit" when viewportBounds is { } bounds:
                return camera.FitToBounds(GraphLayout.Bounds(graph), bounds);

            case "reset":
                camera.Reset();
                return true;

            default:
                return false;
        }
    }

    internal void AdvanceAnimations(double nowSeconds)
    {
        if (double.IsFinite(nowSeconds) && nowSeconds >= animationTimeSeconds)
        {
            animationTimeSeconds = nowSeconds;
        }
    }

    private static LogicalPoint PointerDips(WindowsUiInputEvent input) =>
        WindowsUiGeometry.ClientPixelsToDips(input.ClientX, input.ClientY, input.Dpi);

    private static bool PresenterPointInside(DrawRect bounds, LogicalPoint point) =>
        point.X >= bounds.X && point.X < bounds.Right && point.Y >= bounds.Y && point.Y < bounds.Bottom;

    private static void Button(UiBuilder ui, string id, string label, string action, DrawColor color)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new(ElementDirection.Row, Padding: 10)
                   {
                       Width = ElementSize.Fit,
                       Height = ElementSize.Grow
                   },
                   Background = new(color, 7),
                   Interaction = new(action, 7)
               }))
        {
            Label(ui, "label", label, ButtonStyle, Foreground);
        }
    }

    private static void Label(UiBuilder ui, string id, string content, TextStyle style, DrawColor color,
        bool growWidth = false, bool wrap = false)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new() { Width = growWidth ? ElementSize.Grow : ElementSize.Fit },
                   Text = new(content, style, color, wrap)
               }))
        {
        }
    }

    private static void Spacer(UiBuilder ui, string id, bool growHeight = false)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new()
                   {
                       Width = growHeight ? ElementSize.Fit : ElementSize.Grow,
                       Height = growHeight ? ElementSize.Grow : ElementSize.Fit
                   }
               }))
        {
        }
    }
}