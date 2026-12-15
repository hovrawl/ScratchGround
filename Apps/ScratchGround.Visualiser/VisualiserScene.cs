using ScratchGround;
using ScratchGround.Visualiser.Analysis;
using ScratchGround.Visualiser.Canvas;
using ScratchGround.Visualiser.Flow;
using ScratchGround.Visualiser.Graph;
using ScratchGround.Visualiser.Runtime;

namespace ScratchGround.Visualiser;

internal sealed class VisualiserScene : IDisposable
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
    private const int DirectCallLimit = 64;
    private const int MaximumFolderCandidates = 12;
    private const int SelectionOptionPageSize = 6;
    private const float DetailsPanelWidth = 246;
    private const float DetailsPanelPadding = 16;
    private const double OverlayAnimationSeconds = .18;
    private const double SourceExcerptAnimationSeconds = .16;
    private const float MaximumSourceExcerptViewportHeight = 126;
    private const double ScrollDipsPerDetent = 44;
    private readonly AnalysisSession? analysisSession;
    private readonly VisualiserEditing editing;
    private readonly CanvasCamera camera = new();
    private readonly CanvasInteraction interaction = new();
    private readonly GraphPresenter presenter = new();
    private readonly Func<int, int, bool>? moveWindowByPixels;
    private readonly RuntimePanel runtimePanel;
    private readonly HashSet<GraphExpansion> graphExpansions = [];
    private GraphModel graph;
    private CodeIndex? codeIndex;
    private SymbolId? graphRootId;
    private WalkthroughState? walkthrough;
    private bool graphTruncated;
    private LoadRequest? activeRequest;
    private string? selectedProjectId;
    private string? selectedProjectPath;
    private string selectedConfiguration = "Debug";
    private string? selectedTargetFramework;
    private string workspaceName = "No workspace selected";
    private string[] workspaceCandidates = [];
    private string? activeOverlay;
    private string? pendingOverlay;
    private DrawRect? overlayAnchorBounds;
    private float? overlayWidth;
    private ITextMeasurer? textMeasurer;
    private ClayLayoutAdapter? detailsLayout;
    private ElementDescription? detailsDescription;
    private double overlayProgress;
    private double overlayStartProgress;
    private double overlayStartSeconds;
    private double overlayTargetProgress;
    private int projectOptionsPage;
    private int configurationOptionsPage;
    private int targetFrameworkOptionsPage;
    private string status = "FIXTURE DATA · static relationships only; no source project is loaded.";
    private string? selectedNodeId;
    private string? viewportPath;
    private DrawRect? viewportBounds;
    private double animationTimeSeconds;
    private bool isLoading;
    private double loadingStartedSeconds;
    private AnalysisProgress? loadingProgress;
    private long activeGeneration;
    private bool initialFitPending = true;
    private DrawRect? detailsScrollBounds;
    private double detailsScrollOffset;
    private double detailsScrollMaximum;
    private DrawRect? sourceExcerptScrollBounds;
    private double sourceExcerptScrollOffsetX;
    private double sourceExcerptScrollOffsetY;
    private double sourceExcerptScrollMaximumX;
    private double sourceExcerptScrollMaximumY;
    private bool sourceExcerptExpanded = true;
    private double sourceExcerptProgress = 1;
    private double sourceExcerptStartProgress = 1;
    private double sourceExcerptStartSeconds;
    private double sourceExcerptTargetProgress = 1;
    private string? pressedElementPath;
    private string? feedbackElementPath;
    private string? headerDragPath;
    private ElementFrame? currentPresentedFrame;
    private double buttonPressStartSeconds;
    private double buttonReleaseStartSeconds = double.NegativeInfinity;
    private bool draggingWindow;
    private int lastDragX;
    private int lastDragY;

    internal VisualiserScene(AnalysisSession? analysisSession = null, ITextClipboard? clipboard = null,
        Func<int, int, bool>? moveWindowByPixels = null, ITextMeasurer? textMeasurer = null,
        RuntimeSession? runtimeSession = null)
    {
        this.analysisSession = analysisSession;
        editing = new VisualiserEditing(clipboard);
        this.moveWindowByPixels = moveWindowByPixels;
        this.textMeasurer = textMeasurer;
        runtimePanel = new(runtimeSession);
        graph = FixtureGraphs.CreateProgramFlow();
    }

    public void Dispose()
    {
        detailsLayout?.Dispose();
        detailsLayout = null;
    }

    internal void SetDebuggerAdapterPath(string? path) => runtimePanel.SetAdapterPath(path);

    internal void SetRuntimeTargetPath(string? path) => runtimePanel.SetTargetPath(path);

    internal bool HasActiveAnimations => true;

    internal bool HasFocusedTextEditor => editing.HasFocusedEditor;

    internal IReadOnlyList<ElementDescription> Describe(bool maximized, ITextEditorLayout? editorLayout = null)
    {
        ProcessAnalysisCompletions();
        ProcessRuntimeCompletions();
        if (editorLayout is not null)
        {
            editing.SetLayout(editorLayout);
            textMeasurer = editorLayout;
        }

        var ui = new UiBuilder();
        using (ui.OpenElement("root", new()
               {
                   Layout = new(ElementDirection.Column, Padding: 14, Gap: 8)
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
                           Height = ElementSize.Fixed(40)
                       }
                   }))
            {
                using (ui.OpenElement("header-drag-region", new()
                       {
                           Layout = new(ElementDirection.Row)
                           {
                               Width = ElementSize.Grow,
                               Height = ElementSize.Grow
                           },
                           Interaction = new("drag-window")
                       }))
                {
                    Label(ui, "title", "CodeVis", HeadingStyle, Foreground);
                    Spacer(ui, "title-spacer");
                }

                Button(ui, "minimize", "−", "minimize", new(.20f, .24f, .32f), 36);
                Button(ui, "maximize", maximized ? "❐" : "□", "maximize", new(.20f, .24f, .32f), 36);
                Button(ui, "close", "×", "close", new(.55f, .20f, .23f), 36);
            }

            using (ui.OpenElement("source-controls", new()
                   {
                       Layout = new(ElementDirection.Row, Gap: 8)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Fixed(40)
                       }
                   }))
            {
                Button(ui, "workspace-button", string.IsNullOrWhiteSpace(workspaceName) ||
                                               workspaceName == "No workspace selected"
                        ? "No Workspace ▾"
                        : $"{workspaceName} ▾",
                    "load-source", new(.20f, .30f, .43f), 36);
                Spacer(ui, "workspace-spacer");
                if (codeIndex is not null)
                {
                    Button(ui, "project-dropdown", $"Project: {CurrentProjectName()} ▾", "toggle-project-options",
                        new(.20f, .30f, .43f), 36);
                    string configurationLabel = UsesConfigurationFallback()
                        ? $"Config: {selectedConfiguration} (fallback) ▾"
                        : $"Config: {selectedConfiguration} ▾";
                    Button(ui, "configuration-dropdown", configurationLabel, "toggle-configuration-options",
                        new(.20f, .30f, .43f), 36);
                    Button(ui, "target-framework-dropdown", $"TFM: {selectedTargetFramework ?? "Auto"} ▾",
                        "toggle-target-framework-options", new(.20f, .30f, .43f), 36);
                }
            }

            Label(ui, "trust-warning",
                "Only load trusted source: MSBuild evaluation or generators may run; the target is not launched.",
                DetailStyle, new(.94f, .67f, .38f), growWidth: true);

            if (isLoading)
            {
                using (ui.OpenElement("loading-controls", new()
                       {
                           Layout = new(ElementDirection.Row, Gap: 12)
                           {
                               Width = ElementSize.Grow,
                               Height = ElementSize.Fixed(44)
                           }
                       }))
                {
                    using (ui.OpenElement("loading-status-column", new()
                           {
                               Layout = new(ElementDirection.Column, Gap: 5)
                               {
                                   Width = ElementSize.Grow,
                                   Height = ElementSize.Grow
                               }
                           }))
                    {
                        Label(ui, "status", LoadingStatus(), DetailStyle, Muted, growWidth: true, wrap: false);
                        using (ui.OpenElement("loading-track", new()
                               {
                                   Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fixed(4) },
                                   Background = new(PanelBorder, 2)
                               }))
                        {
                            using (ui.OpenElement("loading-marker", new()
                                   {
                                       Layout = new() { Width = ElementSize.Fixed(48), Height = ElementSize.Fixed(4) },
                                       Background = new(new(.35f, .66f, .94f), 2)
                                   }))
                            {
                            }
                        }
                    }

                    Button(ui, "cancel-load", "Cancel loading", "cancel-load", new(.20f, .24f, .32f), 36);
                }
            }
            else
            {
                Label(ui, "status", status, DetailStyle, Muted, growWidth: true, wrap: false);
            }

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
                           Layout = new(ElementDirection.Column, Padding: DetailsPanelPadding, Gap: 10)
                           {
                               Width = ElementSize.Fixed(DetailsPanelWidth),
                               Height = ElementSize.Grow
                           },
                           Background = new(Surface, 10),
                           Border = new(PanelBorder, 1, 10)
                       }))
                {
                    using (ui.OpenElement("details-heading-row", new()
                           {
                               Layout = new(ElementDirection.Row, Gap: 4)
                               {
                                   Width = ElementSize.Grow,
                                   Height = ElementSize.Fixed(34)
                               }
                           }))
                    {
                        Label(ui, "details-heading", "Selection", HeadingStyle, Foreground, growWidth: true);
                        string realLabel = runtimePanel.State == RuntimeState.Idle
                            ? "Real"
                            : $"Real · {runtimePanel.State}";
                        Button(ui, "real-panel-toggle", realLabel, "toggle-real-panel", new(.20f, .30f, .43f), 30);
                    }

                    using (ui.OpenElement("details-scroll-content", new()
                           {
                               Layout = new(ElementDirection.Column)
                               {
                                   Width = ElementSize.Grow,
                                   Height = ElementSize.Grow
                               },
                               Interaction = new("details-scroll")
                           }))
                    {
                        using (ui.OpenElement("details-scroll-body", new()
                               {
                                   Layout = new(ElementDirection.Column, Gap: 8)
                                   {
                                       Width = ElementSize.Grow,
                                       Height = ElementSize.Fixed(0)
                                   }
                               }))
                        {
                            AnalysisNode? selectedSourceNode = GetSelectedSourceNode();
                            runtimePanel.Render(ui, selectedSourceNode, codeIndex,
                                CurrentRuntimeSourceIdentity(selectedSourceNode));

                            if (graph.FindNode(selectedNodeId) is { } selected)
                            {
                                Label(ui, "selected-title", selected.Title, BodyStyle, Foreground, growWidth: true,
                                    wrap: false);
                                Label(ui, "selected-detail", selected.Detail, DetailStyle, selected.Accent,
                                    growWidth: true);
                                if (codeIndex?.FindNode(new SymbolId(selected.Id)) is { } sourceNode)
                                {
                                    if (sourceNode.Location is { } location)
                                    {
                                        Label(ui, "source-location", $"{location.FilePath}:{location.Line}",
                                            DetailStyle,
                                            Muted, growWidth: true);
                                    }

                                    if (sourceNode.SourceExcerpt is { Length: > 0 } sourceExcerpt)
                                    {
                                        Button(ui, "source-excerpt-toggle",
                                            sourceExcerptExpanded ? "Source excerpt ▾" : "Source excerpt ▸",
                                            "toggle-source-excerpt", new(.20f, .24f, .32f), 30);
                                        string[] excerptLines = sourceExcerpt.Split(
                                            ["\r\n", "\n", "\r"], StringSplitOptions.RemoveEmptyEntries);
                                        float excerptHeight = Math.Min(MaximumSourceExcerptViewportHeight,
                                            excerptLines.Length * 20f) * (float)sourceExcerptProgress;
                                        using (ui.OpenElement("source-excerpt-viewport", new()
                                               {
                                                   Layout = new()
                                                   {
                                                       Width = ElementSize.Fixed(DetailsPanelWidth -
                                                           DetailsPanelPadding * 2),
                                                       Height = ElementSize.Fixed(excerptHeight)
                                                   },
                                                   Interaction = new("details-scroll")
                                               }))
                                        {
                                            using (ui.OpenElement("source-excerpt-body", new()
                                                   {
                                                       Layout = new(ElementDirection.Column)
                                                       {
                                                           Width = ElementSize.Fit,
                                                           Height = ElementSize.Fixed(0)
                                                       }
                                                   }))
                                            {
                                                int visibleLines =
                                                    (int)Math.Ceiling(excerptLines.Length * sourceExcerptProgress);
                                                for (int lineIndex = 0; lineIndex < visibleLines; lineIndex++)
                                                {
                                                    string line = excerptLines[lineIndex];
                                                    Label(ui, $"source-excerpt-line-{lineIndex}",
                                                        line, DetailStyle, Muted, wrap: false,
                                                        fixedWidth: line.Length * DetailStyle.Size * .68f);
                                                }
                                            }
                                        }
                                    }

                                    CallSite[] allOutgoing = codeIndex.Calls.Where(call => call.Caller == sourceNode.Id)
                                        .ToArray();
                                    CallSite[] outgoing = allOutgoing.Take(6).ToArray();
                                    Label(ui, "call-sites-heading", "Outgoing call sites", DetailStyle, Foreground,
                                        growWidth: true);
                                    if (outgoing.Length == 0)
                                    {
                                        Label(ui, "no-call-sites", "No direct calls indexed.", DetailStyle, Muted,
                                            growWidth: true);
                                    }

                                    for (int index = 0; index < outgoing.Length; index++)
                                    {
                                        CallSite call = outgoing[index];
                                        AnalysisNode? target = codeIndex.FindNode(call.Target);
                                        string line = call.Location is { } callLocation
                                            ? $":{callLocation.Line}"
                                            : string.Empty;
                                        string classification = call.Resolution switch
                                        {
                                            CallResolution.CandidateTarget => "candidate",
                                            CallResolution.ExternalBoundary => "external boundary",
                                            CallResolution.Unresolved => "unresolved",
                                            _ => "declared"
                                        };
                                        Label(ui, $"call-site-{index}",
                                            $"{line}  {classification}: {target?.Title ?? call.Expression}",
                                            DetailStyle,
                                            call.Resolution == CallResolution.DeclaredTarget
                                                ? Muted
                                                : new(.94f, .67f, .38f),
                                            growWidth: true);
                                    }

                                    if (allOutgoing.Length > outgoing.Length)
                                    {
                                        Label(ui, "more-call-sites",
                                            $"{allOutgoing.Length - outgoing.Length} more call site(s).",
                                            DetailStyle, Muted, growWidth: true);
                                    }

                                    if (sourceNode.Kind != AnalysisNodeKind.Method)
                                    {
                                        Label(ui, "boundary-note", "External / unresolved boundary", DetailStyle,
                                            new(.94f, .67f, .38f), growWidth: true);
                                    }
                                    else
                                    {
                                        using (ui.OpenElement("source-actions", new()
                                               {
                                                   Layout = new(ElementDirection.Row, Gap: 4)
                                                   {
                                                       Width = ElementSize.Grow,
                                                       Height = ElementSize.Fixed(34)
                                                   }
                                               }))
                                        {
                                            Button(ui, "simulate-selected", "Simulate",
                                                $"simulate:{sourceNode.Id.Value}",
                                                new(.22f, .43f, .68f));
                                            Button(ui, "expand-callers", "Callers", "expand-callers",
                                                new(.20f, .30f, .43f));
                                            Button(ui, "expand-callees", "Callees", "expand-callees",
                                                new(.20f, .30f, .43f));
                                        }

                                        using (ui.OpenElement("graph-actions", new()
                                               {
                                                   Layout = new(ElementDirection.Row, Gap: 4)
                                                   {
                                                       Width = ElementSize.Grow,
                                                       Height = ElementSize.Fixed(32)
                                                   }
                                               }))
                                        {
                                            Button(ui, "collapse-selection", "Collapse", "collapse-selection",
                                                new(.20f, .24f, .32f));
                                            Button(ui, "reset-graph", "Reset graph", "reset-graph",
                                                new(.20f, .24f, .32f));
                                        }

                                        FlowLink[] relatedLinks = codeIndex.FlowLinks.Where(link =>
                                                link.Kind != FlowLinkKind.Call &&
                                                (link.Source == sourceNode.Id || link.Target == sourceNode.Id))
                                            .Take(6).ToArray();
                                        if (relatedLinks.Length > 0)
                                        {
                                            Label(ui, "flow-links-heading", "Registration / dispatch boundaries",
                                                DetailStyle,
                                                Foreground, growWidth: true);
                                            for (int index = 0; index < relatedLinks.Length; index++)
                                            {
                                                FlowLink link = relatedLinks[index];
                                                AnalysisNode? source = codeIndex.FindNode(link.Source);
                                                AnalysisNode? target = codeIndex.FindNode(link.Target);
                                                string linkLabel = link.Kind switch
                                                {
                                                    FlowLinkKind.Registration =>
                                                        $"Registration {link.CallbackName}: {source?.Title} → {target?.Title}",
                                                    FlowLinkKind.CallbackDispatch =>
                                                        $"Later dispatch {link.CallbackName}: {source?.Title} → {target?.Title}",
                                                    FlowLinkKind.Continuation =>
                                                        $"Async boundary: {link.Evidence}",
                                                    _ => link.Evidence
                                                };

                                                if (link.Kind == FlowLinkKind.Registration &&
                                                    link.Source == sourceNode.Id)
                                                {
                                                    Button(ui, $"callback-scenario-{index}",
                                                        $"Scenario: {link.CallbackName}",
                                                        $"walk-callback:{Uri.EscapeDataString(link.Id)}",
                                                        new(.22f, .36f, .48f));
                                                }
                                                else
                                                {
                                                    Label(ui, $"flow-link-{index}", linkLabel, DetailStyle,
                                                        link.Resolution == CallResolution.DeclaredTarget
                                                            ? Muted
                                                            : new(.94f, .67f, .38f),
                                                        growWidth: true);
                                                }
                                            }
                                        }

                                        CallSite[] incoming = codeIndex.Calls
                                            .Where(call => call.Target == sourceNode.Id)
                                            .Take(4).ToArray();
                                        if (incoming.Length > 0)
                                        {
                                            Label(ui, "incoming-call-sites-heading", "Incoming call sites", DetailStyle,
                                                Foreground, growWidth: true);
                                            for (int index = 0; index < incoming.Length; index++)
                                            {
                                                CallSite call = incoming[index];
                                                AnalysisNode? caller = codeIndex.FindNode(call.Caller);
                                                string line = call.Location is { } callLocation
                                                    ? $":{callLocation.Line}"
                                                    : string.Empty;
                                                Label(ui, $"incoming-call-site-{index}",
                                                    $"{line}  {caller?.Title ?? call.Expression}", DetailStyle, Muted,
                                                    growWidth: true);
                                            }
                                        }
                                    }
                                }
                            }
                            else
                            {
                                Label(ui, "selection-prompt", codeIndex is null
                                        ? isLoading
                                            ? "Analyzing source in the background. The graph appears when loading completes."
                                            : "Load source or select a fixture node to see its label."
                                        : "Select a source node to see its location and call sites.", BodyStyle,
                                    Muted, growWidth: true);
                            }

                            if (codeIndex is not null && walkthrough is not null)
                            {
                                RenderWalkthroughDetails(ui);
                            }

                            if (codeIndex is { Diagnostics.Count: > 0 } loadedIndex)
                            {
                                Label(ui, "diagnostics-heading", "Load diagnostics", DetailStyle, Foreground,
                                    growWidth: true);
                                int visibleDiagnostics = Math.Min(3, loadedIndex.Diagnostics.Count);
                                for (int index = 0; index < visibleDiagnostics; index++)
                                {
                                    AnalysisDiagnostic diagnostic = loadedIndex.Diagnostics[index];
                                    string severity = diagnostic.Severity.ToString();
                                    Label(ui, $"diagnostic-{index}", $"{severity}: {diagnostic.Message}", DetailStyle,
                                        diagnostic.Severity == AnalysisDiagnosticSeverity.Error
                                            ? new(.95f, .40f, .35f)
                                            : new(.94f, .67f, .38f),
                                        growWidth: true);
                                }

                                if (loadedIndex.Diagnostics.Count > visibleDiagnostics)
                                {
                                    Label(ui, "more-diagnostics",
                                        $"{loadedIndex.Diagnostics.Count - visibleDiagnostics} more diagnostic(s).",
                                        DetailStyle, Muted, growWidth: true);
                                }
                            }
                        }
                    }

                    Label(ui, "evidence-warning-first",
                        codeIndex is null
                            ? "Fixture edges are cues,"
                            : "Static source relationships are possibilities,", DetailStyle, Muted, growWidth: true);
                    Label(ui, "evidence-warning-second", "not observed calls or runtime.", DetailStyle, Muted,
                        growWidth: true);
                }
            }
        }

        ElementDescription? detachedDetails = null;

        ElementDescription DetachDetails(ElementDescription element)
        {
            var children = new List<ElementDescription>();
            foreach (ElementDescription child in element.Children)
            {
                if (child.Id == "details-scroll-body")
                {
                    detachedDetails = child with
                    {
                        Options = child.Options with
                        {
                            Layout = child.Options.Layout with
                            {
                                Width = ElementSize.Fixed(DetailsPanelWidth - DetailsPanelPadding * 2),
                                Height = ElementSize.Fit
                            }
                        }
                    };
                }
                else
                {
                    children.Add(DetachDetails(child));
                }
            }

            return element with { Children = children.AsReadOnly() };
        }

        ElementDescription[] roots = ui.Complete().Select(DetachDetails).ToArray();
        detailsDescription = detachedDetails;
        return roots;
    }

    internal ElementFrame PresentFrame(ElementFrame frame)
    {
        frame = editing.UpdateFrame(frame);
        if (isLoading && frame.Elements.FirstOrDefault(element => element.Id == "loading-track") is { } track &&
            frame.Elements.FirstOrDefault(element => element.Id == "loading-marker") is { } marker)
        {
            double elapsed = Math.Max(0, animationTimeSeconds - loadingStartedSeconds);
            float travel = Math.Max(0, track.Bounds.Width - marker.Bounds.Width);
            float offset = travel * (float)((1 - Math.Cos(elapsed * 2)) / 2);
            frame = ElementPresentation.TranslateSubtree(frame, marker.Path, offset, 0);
        }

        ArrangedElement? detailsScroll =
            frame.Elements.SingleOrDefault(element => element.Id == "details-scroll-content");
        if (detailsScroll is not null && detailsDescription is not null)
        {
            detailsLayout ??= new ClayLayoutAdapter(textMeasurer ??
                                                    throw new InvalidOperationException(
                                                        "Supply text measurement before presenting selection details."));
            ElementFrame detailsFrame = detailsLayout.Arrange([detailsDescription],
                DetailsPanelWidth - DetailsPanelPadding * 2, Math.Max(1, frame.Viewport.Height));
            frame = frame with
            {
                Commands = Array.AsReadOnly(frame.Commands.Concat(detailsFrame.Commands).ToArray()),
                CommandSources = Array.AsReadOnly(frame.CommandSources.Concat(detailsFrame.CommandSources).ToArray()),
                Elements = Array.AsReadOnly(frame.Elements.Concat(detailsFrame.Elements).ToArray())
            };
        }

        ArrangedElement? detailsBody = frame.Elements.SingleOrDefault(element => element.Id == "details-scroll-body");
        DrawRect? detailsViewportClip = detailsScroll is null ? null : Intersect(detailsScroll.Bounds, frame.Viewport);
        detailsScrollBounds = detailsViewportClip;
        if (detailsScroll is not null && detailsBody is not null && detailsViewportClip is { } outerClip)
        {
            frame = ElementPresentation.TranslateSubtree(frame, detailsBody.Path,
                detailsScroll.Bounds.X - detailsBody.Bounds.X, detailsScroll.Bounds.Y - detailsBody.Bounds.Y);
            detailsBody = frame.Elements.Single(element => element.Id == "details-scroll-body");
            ArrangedElement? excerptViewport =
                frame.Elements.SingleOrDefault(element => element.Id == "source-excerpt-viewport");
            ArrangedElement? excerptBody =
                frame.Elements.SingleOrDefault(element => element.Id == "source-excerpt-body");
            float detailsBottom = frame.Elements.Where(element => element.Path != detailsBody.Path &&
                                                                  IsInSubtree(element.Path, detailsBody.Path) &&
                                                                  (excerptBody is null || !IsInSubtree(element.Path,
                                                                      excerptBody.Path)))
                .Select(element => element.Bounds.Bottom).DefaultIfEmpty(detailsBody.Bounds.Y).Max();
            detailsScrollMaximum = Math.Max(0, detailsBottom - detailsBody.Bounds.Y - outerClip.Height);
            detailsScrollOffset = Math.Clamp(detailsScrollOffset, 0, detailsScrollMaximum);
            sourceExcerptScrollBounds = excerptViewport?.Bounds;
            if (excerptViewport is not null && excerptBody is not null)
            {
                DrawRect excerptExtent = SubtreeBounds(frame, excerptBody);
                float excerptViewportWidth = Intersect(excerptViewport.Bounds, outerClip)?.Width ?? 0;
                sourceExcerptScrollMaximumX = Math.Max(0,
                    excerptExtent.Right - excerptBody.Bounds.X - excerptViewportWidth);
                sourceExcerptScrollMaximumY = Math.Max(0,
                    excerptExtent.Bottom - excerptBody.Bounds.Y - excerptViewport.Bounds.Height);
                sourceExcerptScrollOffsetX = Math.Clamp(sourceExcerptScrollOffsetX, 0,
                    sourceExcerptScrollMaximumX);
                sourceExcerptScrollOffsetY = Math.Clamp(sourceExcerptScrollOffsetY, 0,
                    sourceExcerptScrollMaximumY);
                if (sourceExcerptScrollOffsetX > 0 || sourceExcerptScrollOffsetY > 0)
                {
                    frame = ElementPresentation.TranslateSubtree(frame, excerptBody.Path,
                        (float)-sourceExcerptScrollOffsetX, (float)-sourceExcerptScrollOffsetY);
                }
            }

            if (detailsScrollOffset > 0)
            {
                frame = ElementPresentation.TranslateSubtree(frame, detailsBody.Path, 0, (float)-detailsScrollOffset);
            }

            frame = ClipElementBounds(frame, "details-scroll-content", outerClip);
            frame = ClipSubtreeAndHitTargets(frame, detailsBody.Path, outerClip);
            if (excerptViewport is not null && excerptBody is not null)
            {
                DrawRect? currentExcerptViewport = frame.Elements
                    .SingleOrDefault(element => element.Id == "source-excerpt-viewport")?.Bounds;
                ArrangedElement? currentExcerptBody = frame.Elements
                    .SingleOrDefault(element => element.Id == "source-excerpt-body");
                if (currentExcerptViewport is { } excerptClip && currentExcerptBody is not null)
                {
                    DrawRect? visibleExcerptClip = Intersect(excerptClip, outerClip);
                    if (visibleExcerptClip is { } visibleClip)
                    {
                        sourceExcerptScrollBounds = visibleClip;
                        frame = ClipElementBounds(frame, "source-excerpt-viewport", visibleClip);
                        frame = ClipSubtreeAndHitTargets(frame, currentExcerptBody.Path, visibleClip);
                    }
                    else
                    {
                        sourceExcerptScrollBounds = null;
                    }
                }
            }
        }
        else
        {
            sourceExcerptScrollBounds = null;
            sourceExcerptScrollMaximumX = 0;
            sourceExcerptScrollMaximumY = 0;
        }

        ArrangedElement? viewport = frame.Elements.SingleOrDefault(element => element.Id == "graph-viewport");
        if (viewport is null)
        {
            return frame;
        }

        viewportPath = viewport.Path;
        viewportBounds = viewport.Bounds;
        headerDragPath = frame.Elements.SingleOrDefault(element => element.Id == "header-drag-region")?.Path;
        if (initialFitPending && camera.FitToBounds(GraphLayout.Bounds(graph), viewport.Bounds))
        {
            initialFitPending = false;
        }

        frame = presenter.PresentFrame(frame, graph, camera, selectedNodeId, animationTimeSeconds);
        frame = AddGraphControls(frame);
        frame = AddDropdownOverlay(frame);
        frame = ApplyButtonFeedback(frame);
        currentPresentedFrame = frame;
        return frame;
    }

    private ElementFrame ClipSubtreeAndHitTargets(ElementFrame frame, string subtreePath, DrawRect clipBounds)
    {
        var commands = frame.Commands.ToList();
        var sources = frame.CommandSources.ToList();
        int first = sources.FindIndex(source => IsInSubtree(source.ElementPath, subtreePath));
        int last = sources.FindLastIndex(source => IsInSubtree(source.ElementPath, subtreePath));
        if (first >= 0)
        {
            commands.Insert(first, new PushClipCommand(clipBounds));
            sources.Insert(first, new DrawCommandSource(subtreePath));
            commands.Insert(last + 2, new PopClipCommand());
            sources.Insert(last + 2, new DrawCommandSource(subtreePath));
        }

        ArrangedElement[] elements = frame.Elements.Select(element =>
        {
            if (!IsInSubtree(element.Path, subtreePath) || element.Options.Interaction is null)
            {
                return element;
            }

            DrawRect? intersection = Intersect(element.Bounds, clipBounds);
            return intersection is { } visible
                ? element with { Bounds = visible }
                : element with { Options = element.Options with { Interaction = null } };
        }).ToArray();

        return frame with
        {
            Commands = Array.AsReadOnly(commands.ToArray()),
            CommandSources = Array.AsReadOnly(sources.ToArray()),
            Elements = Array.AsReadOnly(elements)
        };
    }

    private static ElementFrame ClipElementBounds(ElementFrame frame, string elementId, DrawRect clipBounds)
    {
        ArrangedElement[] elements = frame.Elements.Select(element => element.Id == elementId
            ? element with { Bounds = clipBounds }
            : element).ToArray();
        return frame with { Elements = Array.AsReadOnly(elements) };
    }

    private ElementFrame AddGraphControls(ElementFrame frame)
    {
        ArrangedElement? viewport = frame.Elements.SingleOrDefault(element => element.Id == "graph-viewport");
        if (viewport is null || viewport.Bounds.Width < 150 || viewport.Bounds.Height < 48)
        {
            return frame;
        }

        var commands = frame.Commands.ToList();
        var sources = frame.CommandSources.ToList();
        var elements = frame.Elements.ToList();
        float right = viewport.Bounds.Right - 12;
        float y = viewport.Bounds.Y + 12;
        const float buttonHeight = 34;
        float resetWidth = 68;
        float fitWidth = 56;
        Add("fit", "Fit", "fit", right - resetWidth - fitWidth - 6, fitWidth);
        Add("reset", "Reset", "reset", right - resetWidth, resetWidth);

        return frame with
        {
            Commands = Array.AsReadOnly(commands.ToArray()),
            CommandSources = Array.AsReadOnly(sources.ToArray()),
            Elements = Array.AsReadOnly(elements.ToArray())
        };

        void Add(string id, string label, string action, float x, float width)
        {
            var bounds = new DrawRect(x, y, width, buttonHeight);
            string path = viewport.Path + "/graph-command-" + id;
            DrawColor fill = pressedElementPath == path ? new(.29f, .47f, .62f) : new(.20f, .30f, .43f);
            commands.Add(new RoundedRectangleCommand(bounds, 6, fill));
            sources.Add(new DrawCommandSource(path));
            commands.Add(new TextBoxCommand(label, ButtonStyle,
                new(bounds.X + 8, bounds.Y + 7, bounds.Width - 16, bounds.Height - 12), false, Foreground));
            sources.Add(new DrawCommandSource(path));
            elements.Add(new ArrangedElement(path, id, bounds,
                new ElementOptions { Interaction = new(action, 6) }));
        }
    }

    private ElementFrame AddDropdownOverlay(ElementFrame frame)
    {
        if (activeOverlay is null || overlayProgress <= 0)
        {
            return frame;
        }

        ArrangedElement? anchor = frame.Elements.SingleOrDefault(element => element.Id == OverlayAnchorId());
        if (anchor is null)
        {
            return frame;
        }

        IReadOnlyList<(string Label, string Action)> options = GetOverlayOptions();
        overlayAnchorBounds ??= anchor.Bounds;
        DrawRect origin = overlayAnchorBounds.Value;
        int page = ActiveOptionsPage();
        int pageCount = Math.Max(1, (options.Count + SelectionOptionPageSize - 1) / SelectionOptionPageSize);
        int start = Math.Clamp(page, 0, pageCount - 1) * SelectionOptionPageSize;
        int count = Math.Min(SelectionOptionPageSize, Math.Max(0, options.Count - start));
        const float padding = 6;
        const float rowHeight = 34;
        float footerHeight = pageCount > 1 ? 30 : 0;
        overlayWidth ??= Math.Max(origin.Width, options.Select(option =>
            textMeasurer!.Measure(option.Label, ButtonStyle).Width
            + padding * 2 + 8).DefaultIfEmpty(0).Append(pageCount > 1 ? 132 : 0).Max());
        float targetWidth = Math.Min(overlayWidth.Value, Math.Max(1, frame.Viewport.Width - 24));
        float targetHeight = padding * 2 + count * rowHeight + footerHeight;
        float targetX = Math.Clamp(origin.X, frame.Viewport.X + 12,
            Math.Max(frame.Viewport.X + 12, frame.Viewport.Right - targetWidth - 12));
        float targetY = origin.Bottom + 5;
        float progress = (float)overlayProgress;
        var popup = new DrawRect(
            Lerp(origin.X, targetX, progress),
            Lerp(origin.Y, targetY, progress),
            Lerp(origin.Width, targetWidth, progress),
            Lerp(origin.Height, targetHeight, progress));
        DrawRect? clip = Intersect(popup, frame.Viewport);
        if (clip is null)
        {
            return frame;
        }

        var commands = frame.Commands.ToList();
        var sources = frame.CommandSources.ToList();
        var elements = frame.Elements.ToList();
        string overlayPath = "root/app-overlay";
        commands.Add(new PushClipCommand(clip.Value));
        sources.Add(new DrawCommandSource(overlayPath));
        commands.Add(new RoundedRectangleCommand(popup, 8, new(
            Lerp(.20f, .10f, progress), Lerp(.30f, .13f, progress), Lerp(.43f, .20f, progress))));
        sources.Add(new DrawCommandSource(overlayPath));
        commands.Add(new RoundedBorderCommand(popup, 8, 1, PanelBorder));
        sources.Add(new DrawCommandSource(overlayPath));

        for (int row = 0; row < count; row++)
        {
            (string label, string action) = options[start + row];
            var rowBounds = new DrawRect(popup.X + padding, popup.Y + padding + row * rowHeight,
                popup.Width - padding * 2, rowHeight - 2);
            string path = $"{overlayPath}/option-{row}";
            commands.Add(new RoundedRectangleCommand(rowBounds, 5,
                pressedElementPath == path ? new(.29f, .47f, .62f) : new(.20f, .30f, .43f)));
            sources.Add(new DrawCommandSource(path));
            commands.Add(new TextBoxCommand(label, ButtonStyle,
                new(rowBounds.X + 4, rowBounds.Y + 6, rowBounds.Width - 8, rowBounds.Height - 8), false,
                Foreground));
            sources.Add(new DrawCommandSource(path));
            DrawRect? visible = Intersect(rowBounds, clip.Value);
            if (overlayProgress >= .99 && visible is { } hitBounds && hitBounds.Height >= rowBounds.Height - .5f)
            {
                elements.Add(new ArrangedElement(path, $"overlay-option-{row}", hitBounds,
                    new ElementOptions { Interaction = new(action, 5) }));
            }
        }

        if (pageCount > 1)
        {
            float footerY = popup.Bottom - footerHeight + 1;
            AddFooter("‹", page > 0 ? PageAction(-1) : null, popup.X + padding, footerY, 38);
            string pageText = $"{page + 1} / {pageCount}";
            commands.Add(new TextBoxCommand(pageText, DetailStyle, new(popup.X + 50, footerY + 6,
                popup.Width - 100, footerHeight - 8), false, Muted));
            sources.Add(new DrawCommandSource(overlayPath));
            AddFooter("›", page + 1 < pageCount ? PageAction(1) : null,
                popup.Right - padding - 38, footerY, 38);
        }

        commands.Add(new PopClipCommand());
        sources.Add(new DrawCommandSource(overlayPath));
        return frame with
        {
            Commands = Array.AsReadOnly(commands.ToArray()),
            CommandSources = Array.AsReadOnly(sources.ToArray()),
            Elements = Array.AsReadOnly(elements.ToArray())
        };

        void AddFooter(string label, string? action, float footerX, float footerY, float buttonWidth)
        {
            var bounds = new DrawRect(footerX, footerY, buttonWidth, footerHeight - 2);
            string path = $"{overlayPath}/footer-{label}";
            commands.Add(new RoundedRectangleCommand(bounds, 4, new(.20f, .30f, .43f)));
            sources.Add(new DrawCommandSource(path));
            commands.Add(new TextBoxCommand(label, ButtonStyle,
                new(bounds.X + 10, bounds.Y + 3, bounds.Width - 20, bounds.Height - 4), false, Foreground));
            sources.Add(new DrawCommandSource(path));
            if (action is not null && overlayProgress >= .99 && Intersect(bounds, clip.Value) is { } hitBounds)
            {
                elements.Add(new ArrangedElement(path, $"overlay-footer-{label}", hitBounds,
                    new ElementOptions { Interaction = new(action, 4) }));
            }
        }
    }

    private ElementFrame ApplyButtonFeedback(ElementFrame frame)
    {
        if (feedbackElementPath is null)
        {
            return frame;
        }

        ArrangedElement? target = frame.Elements.FirstOrDefault(element => element.Path == feedbackElementPath);
        if (target?.Options.Interaction is null)
        {
            return frame;
        }

        double offset;
        if (pressedElementPath == feedbackElementPath)
        {
            double elapsed = Math.Max(0, animationTimeSeconds - buttonPressStartSeconds);
            offset = 2 * (1 - Math.Exp(-elapsed * 22));
        }
        else
        {
            double elapsed = Math.Max(0, animationTimeSeconds - buttonReleaseStartSeconds);
            offset = 2 * Math.Exp(-elapsed * 20) * Math.Cos(elapsed * 24);
            if (elapsed > .22)
            {
                feedbackElementPath = null;
                return frame;
            }
        }

        return ElementPresentation.TranslateSubtree(frame, feedbackElementPath, 0, (float)offset);
    }

    private IReadOnlyList<(string Label, string Action)> GetOverlayOptions()
    {
        return activeOverlay switch
        {
            "workspace" =>
            [
                ("Choose File…", "pick-source-file"),
                ("Choose Folder…", "pick-source-folder"),
                ("Cancel", "cancel-overlay")
            ],
            "workspace-candidates" => workspaceCandidates.Select((candidate, index) =>
                    (Path.GetFileName(candidate), $"choose-workspace:{index}")).Append(("Cancel", "cancel-overlay"))
                .ToArray(),
            "project" => codeIndex?.Projects.Select(project =>
                (project.Name, $"select-project:{project.Id}")).ToArray() ?? [],
            "configuration" => CurrentProjectConfigurations().Select(configuration =>
                (configuration, $"select-configuration:{configuration}")).ToArray(),
            "target-framework" => CurrentProjectTargetFrameworks().Prepend("Auto").Select(framework =>
                (framework, $"select-target-framework:{framework}")).ToArray(),
            _ => []
        };
    }

    private int ActiveOptionsPage() => activeOverlay switch
    {
        "project" => projectOptionsPage,
        "configuration" => configurationOptionsPage,
        "target-framework" => targetFrameworkOptionsPage,
        "workspace-candidates" => workspaceOptionsPage,
        _ => 0
    };

    private int workspaceOptionsPage;

    private string PageAction(int delta) => activeOverlay switch
    {
        "project" => $"page-project:{Math.Clamp(projectOptionsPage + delta, 0, int.MaxValue)}",
        "configuration" => $"page-configuration:{Math.Clamp(configurationOptionsPage + delta, 0, int.MaxValue)}",
        "target-framework" =>
            $"page-target-framework:{Math.Clamp(targetFrameworkOptionsPage + delta, 0, int.MaxValue)}",
        "workspace-candidates" => $"page-workspace:{Math.Clamp(workspaceOptionsPage + delta, 0, int.MaxValue)}",
        _ => "cancel-overlay"
    };

    private string OverlayAnchorId() => activeOverlay switch
    {
        "project" => "project-dropdown",
        "configuration" => "configuration-dropdown",
        "target-framework" => "target-framework-dropdown",
        _ => "workspace-button"
    };

    private string? OverlayAnchorPath() => currentPresentedFrame?.Elements
        .SingleOrDefault(element => element.Id == OverlayAnchorId())?.Path;

    private bool IsOverlayElementPath(string? path) => path is not null &&
                                                       (path == "root/app-overlay" ||
                                                        path.StartsWith("root/app-overlay/", StringComparison.Ordinal));

    private ArrangedElement? CurrentPresentedElement(string? path) => path is null
        ? null
        : currentPresentedFrame?.Elements.SingleOrDefault(element => element.Path == path);

    private void SetOverlay(string? overlay)
    {
        if (overlay is null)
        {
            pendingOverlay = null;
            StartOverlayTransition(0);
            if (overlayProgress <= 0)
            {
                activeOverlay = null;
            }

            return;
        }

        if (activeOverlay is not null && activeOverlay != overlay && overlayProgress > 0)
        {
            pendingOverlay = overlay;
            if (overlayTargetProgress != 0)
            {
                StartOverlayTransition(0);
            }

            return;
        }

        pendingOverlay = null;
        if (activeOverlay != overlay || overlayTargetProgress == 0)
        {
            activeOverlay = overlay;
            overlayAnchorBounds = currentPresentedFrame?.Elements
                .SingleOrDefault(element => element.Id == OverlayAnchorId())?.Bounds;
            overlayWidth = null;
        }

        activeOverlay = overlay;
        ResetOptionsPage(overlay);
        StartOverlayTransition(1);
    }

    private void StartOverlayTransition(double target)
    {
        overlayStartProgress = overlayProgress;
        overlayStartSeconds = animationTimeSeconds;
        overlayTargetProgress = target;
    }

    private void ResetOptionsPage(string overlay)
    {
        switch (overlay)
        {
            case "project":
                projectOptionsPage = 0;
                break;
            case "configuration":
                configurationOptionsPage = 0;
                break;
            case "target-framework":
                targetFrameworkOptionsPage = 0;
                break;
            default:
                workspaceOptionsPage = 0;
                break;
        }
    }

    private void ToggleSourceExcerpt()
    {
        sourceExcerptExpanded = !sourceExcerptExpanded;
        sourceExcerptStartProgress = sourceExcerptProgress;
        sourceExcerptTargetProgress = sourceExcerptExpanded ? 1 : 0;
        sourceExcerptStartSeconds = animationTimeSeconds;
    }

    private static double AnimateValue(double from, double to, double elapsed, double duration)
    {
        double progress = Math.Clamp(elapsed / duration, 0, 1);
        double eased = progress * progress * (3 - 2 * progress);
        return from + (to - from) * eased;
    }

    private static DrawRect? Intersect(DrawRect left, DrawRect right)
    {
        float x = Math.Max(left.X, right.X);
        float y = Math.Max(left.Y, right.Y);
        float rightEdge = Math.Min(left.Right, right.Right);
        float bottomEdge = Math.Min(left.Bottom, right.Bottom);
        return rightEdge <= x || bottomEdge <= y ? null : new(x, y, rightEdge - x, bottomEdge - y);
    }

    private static DrawRect SubtreeBounds(ElementFrame frame, ArrangedElement root)
    {
        float right = root.Bounds.Right;
        float bottom = root.Bounds.Bottom;
        foreach (ArrangedElement element in frame.Elements)
        {
            if (IsInSubtree(element.Path, root.Path))
            {
                right = Math.Max(right, element.Bounds.Right);
                bottom = Math.Max(bottom, element.Bounds.Bottom);
            }
        }

        return new(root.Bounds.X, root.Bounds.Y, Math.Max(0, right - root.Bounds.X),
            Math.Max(0, bottom - root.Bounds.Y));
    }

    private static float Lerp(float from, float to, float progress) => from + (to - from) * progress;

    private static bool IsInSubtree(string path, string rootPath) =>
        path == rootPath || path.StartsWith(rootPath + "/", StringComparison.Ordinal);

    internal bool HandleInput(WindowsUiInputEvent input)
    {
        DrawRect? viewport = viewportBounds;
        bool buttonReleased = false;
        if (input.Kind == WindowsUiInputKind.PointerCaptureLost)
        {
            editing.HandleFocusedInput(input);
            bool canceled = interaction.Cancel() || draggingWindow || pressedElementPath is not null;
            draggingWindow = false;
            pressedElementPath = null;
            feedbackElementPath = null;
            return canceled;
        }

        if (input.Kind == WindowsUiInputKind.FocusLost)
        {
            editing.ClearInteraction();
            bool editorChanged = editing.Blur();
            bool gestureChanged = interaction.Cancel() || draggingWindow || pressedElementPath is not null;
            bool overlayChanged = activeOverlay is not null || pendingOverlay is not null || overlayTargetProgress > 0;
            draggingWindow = false;
            pressedElementPath = null;
            SetOverlay(null);
            return editorChanged || gestureChanged || overlayChanged;
        }

        if (input.Kind == WindowsUiInputKind.KeyDown && input.Key == WindowsUiKey.Escape &&
            (activeOverlay is not null || pendingOverlay is not null))
        {
            SetOverlay(null);
            return true;
        }

        if (input.Kind == WindowsUiInputKind.PointerDown)
        {
            if (activeOverlay is not null && !IsOverlayElementPath(input.ElementPath) &&
                input.ElementPath != OverlayAnchorPath())
            {
                SetOverlay(null);
            }

            ArrangedElement? target = CurrentPresentedElement(input.ElementPath);
            if (target?.Options.Interaction is { } targetInteraction &&
                targetInteraction.Action != "canvas" && targetInteraction.Action != "details-scroll" &&
                targetInteraction.Action != "drag-window")
            {
                pressedElementPath = target.Path;
                feedbackElementPath = target.Path;
                buttonPressStartSeconds = animationTimeSeconds;
                buttonReleaseStartSeconds = double.NegativeInfinity;
            }

            if (input.ElementPath == headerDragPath)
            {
                draggingWindow = true;
                lastDragX = input.ClientX;
                lastDragY = input.ClientY;
                return true;
            }
        }

        if (input.Kind == WindowsUiInputKind.PointerMoved && draggingWindow)
        {
            int deltaX = input.ClientX - lastDragX;
            int deltaY = input.ClientY - lastDragY;
            bool moved = moveWindowByPixels?.Invoke(deltaX, deltaY) ?? false;
            if (moved)
            {
                lastDragX = input.ClientX - deltaX;
                lastDragY = input.ClientY - deltaY;
            }
            else
            {
                lastDragX = input.ClientX;
                lastDragY = input.ClientY;
            }

            return moved;
        }

        if (input.Kind == WindowsUiInputKind.PointerUp)
        {
            if (draggingWindow)
            {
                draggingWindow = false;
                pressedElementPath = null;
                return true;
            }

            if (pressedElementPath is not null)
            {
                feedbackElementPath = pressedElementPath;
                pressedElementPath = null;
                buttonReleaseStartSeconds = animationTimeSeconds;
                buttonReleased = true;
            }
        }

        if (input.Kind == WindowsUiInputKind.PointerWheel)
        {
            LogicalPoint pointer = PointerDips(input);
            double detents = input.WheelDelta / 120d;
            if (sourceExcerptScrollBounds is { } excerptBounds && PresenterPointInside(excerptBounds, pointer))
            {
                if (input.HorizontalWheel || input.Shift)
                {
                    double requestedHorizontal = sourceExcerptScrollOffsetX + detents * ScrollDipsPerDetent;
                    double nextHorizontal = Math.Clamp(requestedHorizontal, 0, sourceExcerptScrollMaximumX);
                    bool changed = Math.Abs(nextHorizontal - sourceExcerptScrollOffsetX) > double.Epsilon;
                    sourceExcerptScrollOffsetX = nextHorizontal;
                    return changed;
                }

                double requestedVertical = sourceExcerptScrollOffsetY - detents * ScrollDipsPerDetent;
                double nextVertical = Math.Clamp(requestedVertical, 0, sourceExcerptScrollMaximumY);
                double unconsumed = requestedVertical - nextVertical;
                double nextOuterOffset = Math.Clamp(detailsScrollOffset + unconsumed, 0, detailsScrollMaximum);
                bool innerChanged = Math.Abs(nextVertical - sourceExcerptScrollOffsetY) > double.Epsilon;
                bool outerChanged = Math.Abs(nextOuterOffset - detailsScrollOffset) > double.Epsilon;
                sourceExcerptScrollOffsetY = nextVertical;
                detailsScrollOffset = nextOuterOffset;
                return innerChanged || outerChanged;
            }

            if (detailsScrollBounds is { } scrollBounds && PresenterPointInside(scrollBounds, pointer) &&
                !input.HorizontalWheel && !input.Shift)
            {
                double requestedOffset = detailsScrollOffset - detents * ScrollDipsPerDetent;
                double nextOffset = Math.Clamp(requestedOffset, 0, detailsScrollMaximum);
                bool changed = Math.Abs(nextOffset - detailsScrollOffset) > double.Epsilon;
                detailsScrollOffset = nextOffset;
                return changed;
            }
        }

        if (editing.TryFocus(input))
        {
            return true;
        }

        bool focusChanged = input.Kind == WindowsUiInputKind.PointerDown && editing.Blur();
        if (input.Kind == WindowsUiInputKind.PointerDown && input.ElementPath != viewportPath)
        {
            return focusChanged || pressedElementPath is not null;
        }

        if (editing.HasFocusedEditor)
        {
            if (input.Kind == WindowsUiInputKind.KeyDown && input.Key == WindowsUiKey.Enter)
            {
                return editing.FocusedEditorId switch
                {
                    _ => true
                };
            }

            if (input.Kind == WindowsUiInputKind.KeyDown && input.Key == WindowsUiKey.Escape)
            {
                return editing.Blur();
            }

            if (input.Kind is WindowsUiInputKind.Character or WindowsUiInputKind.KeyDown or
                WindowsUiInputKind.PointerMoved or WindowsUiInputKind.PointerUp or WindowsUiInputKind.CaretBlink)
            {
                return editing.HandleFocusedInput(input);
            }
        }

        if (viewport is null || viewportPath is null)
        {
            return focusChanged;
        }

        switch (input.Kind)
        {
            case WindowsUiInputKind.PointerDown when input.ElementPath == viewportPath:
            {
                LogicalPoint point = PointerDips(input);
                GraphNode? node = presenter.HitTestNode(graph, camera, viewport.Value, point.X, point.Y);
                if (node is not null)
                {
                    bool changed = selectedNodeId != node.Id || focusChanged;
                    selectedNodeId = node.Id;
                    return changed;
                }

                interaction.BeginPan(point.X, point.Y);
                return focusChanged;
            }

            case WindowsUiInputKind.PointerMoved when interaction.IsPanning:
            {
                LogicalPoint point = PointerDips(input);
                return interaction.UpdatePan(point.X, point.Y, camera);
            }

            case WindowsUiInputKind.PointerUp:
                return buttonReleased || interaction.EndPan();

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
        ProcessRuntimeCompletions();
        AnalysisNode? selectedSourceNode = GetSelectedSourceNode();
        if (runtimePanel.HandleAction(action, selectedSourceNode,
                CurrentRuntimeSourceIdentity(selectedSourceNode)))
        {
            return true;
        }

        switch (action)
        {
            case "cancel-load":
                if (!isLoading)
                {
                    return false;
                }

                analysisSession?.CancelCurrent();
                activeGeneration = 0;
                isLoading = false;
                loadingProgress = null;
                status = "Source loading canceled. Project tooling may take time to stop; no target was launched.";
                return true;

            case "load-source":
                return LoadSource();

            case "cancel-picker":
            case "cancel-workspace-choice":
            case "cancel-overlay":
                SetOverlay(null);
                return true;

            case "toggle-project-options":
                projectOptionsPage = 0;
                SetOverlay(activeOverlay == "project" ? null : "project");
                return true;

            case "toggle-configuration-options":
                configurationOptionsPage = 0;
                SetOverlay(activeOverlay == "configuration" ? null : "configuration");
                return true;

            case "toggle-target-framework-options":
                targetFrameworkOptionsPage = 0;
                SetOverlay(activeOverlay == "target-framework" ? null : "target-framework");
                return true;

            case "toggle-source-excerpt":
                ToggleSourceExcerpt();
                return true;

            case "expand-callers":
                return ExpandSelectedNode(CallDirection.Callers);

            case "expand-callees":
                return ExpandSelectedNode(CallDirection.Callees);

            case "collapse-selection":
                return CollapseSelectedNode();

            case "reset-graph":
                return ResetGraph();

            case "walk-step-out" when walkthrough is not null:
                walkthrough = WalkthroughNavigator.StepOut(walkthrough);
                status = walkthrough.Status ?? status;
                return true;

            case "walk-back" when walkthrough is not null:
                walkthrough = WalkthroughNavigator.Back(walkthrough);
                status = walkthrough.Status ?? status;
                return true;

            case "walk-reset" when codeIndex is not null && walkthrough is not null:
                walkthrough = WalkthroughNavigator.Reset(codeIndex, walkthrough);
                status = walkthrough.Status ?? status;
                return true;

            case "walk-end":
                walkthrough = null;
                return true;

            case "fit" when viewportBounds is { } bounds:
                return camera.FitToBounds(GraphLayout.Bounds(graph), bounds);

            case "reset":
                camera.Reset();
                return true;

            default:
                if (action is not null && action.StartsWith("choose-workspace:", StringComparison.Ordinal))
                {
                    return ChooseWorkspaceCandidate(action);
                }

                if (action is not null && action.StartsWith("select-project:", StringComparison.Ordinal))
                {
                    return SelectProject(action["select-project:".Length..]);
                }

                if (action is not null && action.StartsWith("select-configuration:", StringComparison.Ordinal))
                {
                    return SelectConfiguration(action["select-configuration:".Length..]);
                }

                if (action is not null && action.StartsWith("select-target-framework:", StringComparison.Ordinal))
                {
                    return SelectTargetFramework(action["select-target-framework:".Length..]);
                }

                if (action is not null && action.StartsWith("simulate:", StringComparison.Ordinal))
                {
                    return StartWalkthrough(new(action["simulate:".Length..]));
                }

                if (action is not null && action.StartsWith("walk-callback:", StringComparison.Ordinal))
                {
                    string linkId = Uri.UnescapeDataString(action["walk-callback:".Length..]);
                    FlowLink? registration = codeIndex?.FlowLinks.FirstOrDefault(link =>
                        link.Id == linkId && link.Kind == FlowLinkKind.Registration);
                    return registration is null
                        ? false
                        : StartWalkthrough(registration.Target, registration);
                }

                if (action is not null && action.StartsWith("walk-step-into:", StringComparison.Ordinal) &&
                    codeIndex is not null && walkthrough is not null)
                {
                    walkthrough = WalkthroughNavigator.StepInto(codeIndex, walkthrough,
                        action["walk-step-into:".Length..]);
                    status = walkthrough.Status ?? status;
                    return true;
                }

                if (action is not null && action.StartsWith("walk-step-over:", StringComparison.Ordinal) &&
                    codeIndex is not null && walkthrough is not null)
                {
                    walkthrough = WalkthroughNavigator.StepOver(codeIndex, walkthrough,
                        action["walk-step-over:".Length..]);
                    status = walkthrough.Status ?? status;
                    return true;
                }

                if (action is not null && action.StartsWith("assume-branch:", StringComparison.Ordinal) &&
                    codeIndex is not null && walkthrough is not null)
                {
                    return AssumeWalkthroughBranch(action);
                }

                if (action is not null && action.StartsWith("page-project:", StringComparison.Ordinal))
                {
                    return ChangeOptionsPage(action, "page-project:", ref projectOptionsPage,
                        codeIndex?.Projects.Count ?? 0);
                }

                if (action is not null && action.StartsWith("page-configuration:", StringComparison.Ordinal))
                {
                    return ChangeOptionsPage(action, "page-configuration:", ref configurationOptionsPage,
                        CurrentProjectConfigurations().Count);
                }

                if (action is not null && action.StartsWith("page-target-framework:", StringComparison.Ordinal))
                {
                    return ChangeOptionsPage(action, "page-target-framework:", ref targetFrameworkOptionsPage,
                        CurrentProjectTargetFrameworks().Count);
                }

                if (action is not null && action.StartsWith("page-workspace:", StringComparison.Ordinal))
                {
                    return ChangeOptionsPage(action, "page-workspace:", ref workspaceOptionsPage,
                        workspaceCandidates.Length + 1);
                }

                return false;
        }
    }

    internal bool AcceptPickerSelection(string? path, bool isFolder)
    {
        SetOverlay(null);
        if (path is null)
        {
            status = "Workspace selection cancelled.";
            return true;
        }

        try
        {
            if (isFolder)
            {
                return ResolveWorkspaceFolder(path);
            }

            if (!IsSourceWorkspaceFile(path))
            {
                status = "Choose a `.csproj`, `.sln`, or `.slnx` file.";
                return true;
            }

            StartSelectedWorkspace(path);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            workspaceCandidates = [];
            status = $"Could not inspect the selected location: {exception.Message}";
            return true;
        }
    }

    internal void AdvanceAnimations(double nowSeconds)
    {
        if (double.IsFinite(nowSeconds) && nowSeconds >= animationTimeSeconds)
        {
            animationTimeSeconds = nowSeconds;
            overlayProgress = AnimateValue(overlayStartProgress, overlayTargetProgress,
                animationTimeSeconds - overlayStartSeconds, OverlayAnimationSeconds);
            sourceExcerptProgress = AnimateValue(sourceExcerptStartProgress, sourceExcerptTargetProgress,
                animationTimeSeconds - sourceExcerptStartSeconds, SourceExcerptAnimationSeconds);
            if (overlayTargetProgress == 0 && overlayProgress <= 0)
            {
                activeOverlay = null;
                if (pendingOverlay is { } nextOverlay)
                {
                    pendingOverlay = null;
                    activeOverlay = nextOverlay;
                    overlayAnchorBounds = null;
                    overlayWidth = null;
                    ResetOptionsPage(nextOverlay);
                    StartOverlayTransition(1);
                }
            }
        }
    }

    private bool LoadSource()
    {
        SetOverlay(activeOverlay == "workspace" ? null : "workspace");
        workspaceCandidates = [];
        status = "Choose a source file or a folder containing a solution or project.";
        return true;
    }

    internal bool LoadSource(LoadRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        runtimePanel.StopForSourceChange();
        if (analysisSession is null)
        {
            status = "Source analysis is not available in this scene.";
            return true;
        }

        bool changingWorkspace = !string.IsNullOrWhiteSpace(request.Path) &&
                                 (activeRequest is null || !PathsEqual(activeRequest.Path, request.Path));
        activeRequest = request;
        if (changingWorkspace)
        {
            selectedProjectPath = null;
            selectedProjectId = null;
        }

        workspaceName = Path.GetFileNameWithoutExtension(request.Path);
        selectedConfiguration = request.Configuration;
        selectedTargetFramework = request.TargetFramework;
        SetOverlay(null);
        return StartAnalysis(request);
    }

    private bool StartAnalysis(LoadRequest request)
    {
        if (analysisSession is null)
        {
            status = "Source analysis is not available in this scene.";
            return true;
        }

        try
        {
            activeGeneration = analysisSession.StartLoad(request);
        }
        catch (ObjectDisposedException)
        {
            status = "The analysis session has already ended.";
            return true;
        }

        codeIndex = null;
        graph = new GraphModel([], []);
        graphRootId = null;
        graphExpansions.Clear();
        walkthrough = null;
        selectedNodeId = null;
        initialFitPending = false;
        camera.Reset();
        isLoading = true;
        loadingStartedSeconds = animationTimeSeconds;
        loadingProgress = new("Starting analysis");
        status =
            "Loading trusted source; MSBuild tasks or generators may execute. The target application is not launched.";
        return true;
    }

    private bool ResolveWorkspaceFolder(string folder)
    {
        if (!Directory.Exists(folder))
        {
            status = "The selected folder no longer exists.";
            return true;
        }

        string[] candidates = Directory.EnumerateFiles(folder)
            .Where(IsSourceWorkspaceFile)
            .OrderBy(path => WorkspaceFileOrder(Path.GetExtension(path)))
            .ThenBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
            .ToArray();
        string[] solutions = candidates.Where(path => IsSolutionFile(Path.GetExtension(path))).ToArray();
        if (solutions.Length == 1)
        {
            StartSelectedWorkspace(solutions[0]);
            return true;
        }

        if (solutions.Length == 0 && candidates.Length == 1)
        {
            StartSelectedWorkspace(candidates[0]);
            return true;
        }

        if (candidates.Length == 0)
        {
            status = "The selected folder has no top-level `.slnx`, `.sln`, or `.csproj` files.";
            return true;
        }

        if (candidates.Length > MaximumFolderCandidates)
        {
            workspaceCandidates = candidates;
            SetOverlay("workspace-candidates");
            status = $"Found {candidates.Length} source files; choose File to select one explicitly.";
            return true;
        }

        workspaceCandidates = candidates;
        SetOverlay("workspace-candidates");
        status = solutions.Length > 1
            ? "Multiple top-level solutions were found; choose a workspace explicitly."
            : "Multiple top-level projects were found; choose one explicitly.";
        return true;
    }

    private bool ChooseWorkspaceCandidate(string action)
    {
        string indexText = action["choose-workspace:".Length..];
        if (!int.TryParse(indexText, out int index) || index < 0 || index >= workspaceCandidates.Length)
        {
            status = "The selected workspace candidate is no longer available.";
            workspaceCandidates = [];
            return true;
        }

        string path = workspaceCandidates[index];
        workspaceCandidates = [];
        SetOverlay(null);
        StartSelectedWorkspace(path);
        return true;
    }

    private bool StartSelectedWorkspace(string path)
    {
        if (!IsSourceWorkspaceFile(path))
        {
            status = "Choose a `.csproj`, `.sln`, or `.slnx` file.";
            return true;
        }

        workspaceCandidates = [];
        SetOverlay(null);
        selectedProjectPath = null;
        selectedProjectId = null;
        selectedConfiguration = "Debug";
        selectedTargetFramework = null;
        return LoadSource(new LoadRequest(path));
    }

    private bool SelectProject(string projectId)
    {
        if (codeIndex?.Projects.FirstOrDefault(candidate => candidate.Id == projectId) is not { } project)
        {
            status = "The selected source project is no longer available.";
            SetOverlay(null);
            return true;
        }

        selectedProjectId = project.Id;
        selectedProjectPath = project.FilePath;
        SetOverlay(null);
        AnalysisNode? root = codeIndex.EntryPoints
                                 .Where(entryPoint => entryPoint.ProjectId == project.Id)
                                 .Select(entryPoint => codeIndex.FindNode(entryPoint.Method))
                                 .FirstOrDefault(node => node is not null)
                             ?? codeIndex.SearchMethods(string.Empty, 1, project.Id).FirstOrDefault();
        if (root is null)
        {
            graph = new GraphModel([], []);
            selectedNodeId = null;
            status = $"Project '{project.Name}' has no indexed source methods.";
            return true;
        }

        SetSourceRoot(root, false, 1);
        return true;
    }

    private bool SelectConfiguration(string configuration)
    {
        if (!CurrentProjectConfigurations().Contains(configuration, StringComparer.OrdinalIgnoreCase))
        {
            status = $"Configuration '{configuration}' is not available for this workspace.";
            SetOverlay(null);
            return true;
        }

        selectedConfiguration = configuration;
        SetOverlay(null);
        return ReloadWorkspace();
    }

    private bool SelectTargetFramework(string targetFramework)
    {
        bool useAutomaticTarget = string.Equals(targetFramework, "Auto", StringComparison.OrdinalIgnoreCase);
        if (!useAutomaticTarget &&
            !CurrentProjectTargetFrameworks().Contains(targetFramework, StringComparer.OrdinalIgnoreCase))
        {
            status = $"Target framework '{targetFramework}' is not available for this project.";
            SetOverlay(null);
            return true;
        }

        selectedTargetFramework = useAutomaticTarget ? null : targetFramework;
        SetOverlay(null);
        return ReloadWorkspace();
    }

    private bool ReloadWorkspace()
    {
        if (activeRequest is null)
        {
            status = "Choose a workspace before changing its configuration.";
            return true;
        }

        return LoadSource(activeRequest with
        {
            Configuration = selectedConfiguration,
            TargetFramework = selectedTargetFramework
        });
    }

    private SourceProject? CurrentProject() => codeIndex?.Projects.FirstOrDefault(project =>
        project.Id == selectedProjectId) ?? codeIndex?.Projects.FirstOrDefault();

    private string CurrentProjectName() => CurrentProject()?.Name ?? "Choose project";

    private IReadOnlyList<string> CurrentProjectConfigurations()
    {
        SourceProject? project = CurrentProject();
        if (project?.Configurations.Count > 0)
        {
            return project.Configurations;
        }

        if (codeIndex?.Configurations.Count > 0)
        {
            return codeIndex.Configurations;
        }

        return [selectedConfiguration];
    }

    private IReadOnlyList<string> CurrentProjectTargetFrameworks() =>
        CurrentProject()?.TargetFrameworks ?? Array.Empty<string>();

    private bool UsesConfigurationFallback() => CurrentProject()?.UsesConfigurationFallback ?? false;

    private bool ChangeOptionsPage(string action, string prefix, ref int page, int count)
    {
        if (!action.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        int pageCount = Math.Max(1, (count + SelectionOptionPageSize - 1) / SelectionOptionPageSize);
        if (!int.TryParse(action[prefix.Length..], out int requestedPage))
        {
            return false;
        }

        page = Math.Clamp(requestedPage, 0, pageCount - 1);
        return true;
    }

    private void SelectionOptions(UiBuilder ui, string id, IEnumerable<(string Label, string Action)> options,
        int page, string group)
    {
        (string Label, string Action)[] available = options.ToArray();
        if (available.Length == 0)
        {
            return;
        }

        int pageCount = Math.Max(1, (available.Length + SelectionOptionPageSize - 1) / SelectionOptionPageSize);
        int currentPage = Math.Clamp(page, 0, pageCount - 1);
        using (ui.OpenElement(id, new()
               {
                   Layout = new(ElementDirection.Column, Gap: 4, Padding: 4)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(Math.Min(available.Length, SelectionOptionPageSize) * 34 + 36)
                   },
                   Background = new(Surface, 6),
                   Border = new(PanelBorder, 1, 6)
               }))
        {
            int first = currentPage * SelectionOptionPageSize;
            int last = Math.Min(first + SelectionOptionPageSize, available.Length);
            for (int index = first; index < last; index++)
            {
                var option = available[index];
                Button(ui, $"option-{index}", option.Label, option.Action, new(.20f, .30f, .43f));
            }

            if (pageCount > 1)
            {
                using (ui.OpenElement("pagination", new()
                       {
                           Layout = new(ElementDirection.Row, Gap: 8)
                           {
                               Width = ElementSize.Grow,
                               Height = ElementSize.Fixed(30)
                           }
                       }))
                {
                    Button(ui, "previous", "Previous", $"page-{group}:previous", new(.20f, .24f, .32f));
                    Label(ui, "page-number", $"{currentPage + 1} / {pageCount}", DetailStyle, Muted);
                    Button(ui, "next", "Next", $"page-{group}:next", new(.20f, .24f, .32f));
                }
            }
        }
    }

    private static bool IsSourceWorkspaceFile(string path)
    {
        string extension = Path.GetExtension(path);
        return extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase) || IsSolutionFile(extension);
    }

    private static bool IsSolutionFile(string extension) =>
        extension.Equals(".sln", StringComparison.OrdinalIgnoreCase) ||
        extension.Equals(".slnx", StringComparison.OrdinalIgnoreCase);

    private static int WorkspaceFileOrder(string extension) => extension.ToLowerInvariant() switch
    {
        ".slnx" => 0,
        ".sln" => 1,
        _ => 2
    };

    private static bool PathsEqual(string left, string right) =>
        string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);

    private bool UseRootSearch()
    {
        if (codeIndex is null)
        {
            status = "Load a source project or solution before choosing a method root.";
            return true;
        }

        string query = editing.Text(VisualiserEditing.RootSearchId).Trim();
        IReadOnlyList<AnalysisNode> matches = codeIndex.SearchMethods(query, DirectCallLimit, selectedProjectId);
        if (matches.Count == 0)
        {
            status = $"No source method matched '{query}'.";
            return true;
        }

        SetSourceRoot(matches[0], true, matches.Count);
        return true;
    }

    private bool StartWalkthrough(SymbolId root, FlowLink? registration = null)
    {
        if (codeIndex is null || codeIndex.FindNode(root) is not { Kind: AnalysisNodeKind.Method } method)
        {
            status = "Simulate requires an indexed source method.";
            return true;
        }

        SetSourceRoot(method, false, 1);
        walkthrough = WalkthroughNavigator.Start(codeIndex, method.Id, registration);
        status = walkthrough.Status ?? status;
        return true;
    }

    private bool AssumeWalkthroughBranch(string action)
    {
        if (codeIndex is null || walkthrough is null)
        {
            return false;
        }

        string[] parts = action.Split(':');
        if (parts.Length != 3 || !int.TryParse(parts[1], out int branchIndex) ||
            !int.TryParse(parts[2], out int alternativeIndex))
        {
            return false;
        }

        IReadOnlyList<BranchSite> branches = WalkthroughNavigator.GetAvailableBranches(codeIndex, walkthrough);
        if (branchIndex < 0 || branchIndex >= branches.Count || alternativeIndex < 0 ||
            alternativeIndex >= branches[branchIndex].Alternatives.Count)
        {
            return false;
        }

        walkthrough = WalkthroughNavigator.AssumeBranch(codeIndex, walkthrough, branches[branchIndex].Id,
            branches[branchIndex].Alternatives[alternativeIndex]);
        status = walkthrough.Status ?? status;
        return true;
    }

    private bool ExpandSelectedNode(CallDirection direction)
    {
        if (codeIndex?.FindNode(selectedNodeId is null ? default : new SymbolId(selectedNodeId)) is not
            { Kind: AnalysisNodeKind.Method } node)
        {
            status = "Select a source method before expanding callers or callees.";
            return true;
        }

        graphExpansions.Add(new(node.Id, direction));
        RebuildAnalysisGraph();
        int count = codeIndex.Calls.Count(call => direction == CallDirection.Callees
            ? call.Caller == node.Id
            : call.Target == node.Id);
        status = $"Expanded {direction.ToString().ToLowerInvariant()} from {node.Title}: {count} direct call site(s)." +
                 (graphTruncated ? " Graph display is bounded; use Fit to see the expanded view." : string.Empty);
        walkthrough = null;
        return true;
    }

    private bool CollapseSelectedNode()
    {
        if (selectedNodeId is null)
        {
            return false;
        }

        var id = new SymbolId(selectedNodeId);
        bool removed = graphExpansions.RemoveWhere(expansion => expansion.Method == id) > 0;
        RebuildAnalysisGraph();
        walkthrough = null;
        status = removed ? "Collapsed the selected method's graph expansion." : "The selected method had no expansion.";
        return true;
    }

    private bool ResetGraph()
    {
        graphExpansions.Clear();
        if (graphRootId is { } root)
        {
            graphExpansions.Add(new(root, CallDirection.Callees));
        }

        RebuildAnalysisGraph();
        walkthrough = null;
        status = "Reset graph to the selected source root and its direct callees.";
        return true;
    }

    private void RebuildAnalysisGraph()
    {
        if (codeIndex is null || graphRootId is not { } root || codeIndex.FindNode(root) is null)
        {
            graph = new GraphModel([], []);
            graphTruncated = false;
            return;
        }

        AnalysisGraphBuildResult result = AnalysisGraphBuilder.Create(codeIndex, root, graphExpansions);
        graph = result.Graph;
        graphTruncated = result.IsTruncated;
    }

    private string LoadingStatus()
    {
        string stage = loadingProgress?.Stage ?? "Starting analysis";
        string item = loadingProgress?.Item is { Length: > 0 } name ? $" · {name}" : string.Empty;
        string counts = loadingProgress is { Completed: { } completed, Total: > 0 } progress
            ? $" · {completed}/{progress.Total} projects completed in this stage"
            : string.Empty;
        double elapsed = Math.Max(0, animationTimeSeconds - loadingStartedSeconds);
        return $"Loading · {stage}{item}{counts} · {elapsed:F0}s elapsed (overall progress indeterminate)";
    }

    private AnalysisNode? GetSelectedSourceNode() =>
        codeIndex is not null && selectedNodeId is not null
            ? codeIndex.FindNode(new(selectedNodeId))
            : null;

    private string? CurrentRuntimeSourceIdentity(AnalysisNode? selectedMethod) => codeIndex is null
        ? null
        : RuntimeSymbolMapper.CreateSourceIdentity(codeIndex,
            selectedMethod?.SourceProjectId ?? selectedProjectId, selectedConfiguration, selectedTargetFramework);

    private void ProcessRuntimeCompletions() => runtimePanel.ProcessPendingSnapshots();

    private void ProcessAnalysisCompletions()
    {
        if (analysisSession is null)
        {
            return;
        }

        if (analysisSession.TryTakeProgress(out AnalysisProgressUpdate update) &&
            isLoading && update.Generation == activeGeneration)
        {
            loadingProgress = update.Progress;
        }

        while (analysisSession.TryDequeue(out AnalysisCompletion completion))
        {
            if (completion.Generation != activeGeneration)
            {
                continue;
            }

            isLoading = false;
            loadingProgress = null;
            if (completion.Error is { } error)
            {
                codeIndex = null;
                graph = new GraphModel([], []);
                graphRootId = null;
                graphExpansions.Clear();
                walkthrough = null;
                selectedNodeId = null;
                status = $"Source load failed: {error}";
                continue;
            }

            if (completion.Index is not { } index)
            {
                continue;
            }

            codeIndex = index;
            workspaceName = string.IsNullOrWhiteSpace(index.WorkspaceName)
                ? Path.GetFileNameWithoutExtension(index.InputPath)
                : index.WorkspaceName;
            SourceProject? preferredProject = index.Projects.FirstOrDefault(project =>
                selectedProjectPath is not null &&
                string.Equals(project.FilePath, selectedProjectPath, StringComparison.OrdinalIgnoreCase));
            EntryPoint? preferredEntryPoint = preferredProject is null
                ? index.EntryPoints.FirstOrDefault()
                : index.EntryPoints.FirstOrDefault(entryPoint => entryPoint.ProjectId == preferredProject.Id);
            selectedProjectId = preferredProject?.Id ?? preferredEntryPoint?.ProjectId;
            if (selectedProjectId is null)
            {
                selectedProjectId = index.Projects.FirstOrDefault()?.Id;
            }

            selectedProjectPath = CurrentProject()?.FilePath;
            if (index.Configurations.Count > 0 && !index.Configurations.Contains(selectedConfiguration,
                    StringComparer.OrdinalIgnoreCase))
            {
                selectedConfiguration = index.Configurations[0];
            }

            AnalysisNode? root = preferredEntryPoint is not null
                ? index.FindNode(preferredEntryPoint.Method)
                : null;
            if (root is null)
            {
                root = index.SearchMethods(string.Empty, 1, selectedProjectId).FirstOrDefault();
            }

            if (root is null)
            {
                graph = new GraphModel([], []);
                graphRootId = null;
                graphExpansions.Clear();
                selectedNodeId = null;
                status = $"Loaded '{Path.GetFileName(index.InputPath)}', but no source methods were indexed.";
                continue;
            }

            SetSourceRoot(root, false, 1);
        }
    }

    private void SetSourceRoot(AnalysisNode root, bool fromSearch, int matchCount)
    {
        if (codeIndex is null)
        {
            return;
        }

        graphRootId = root.Id;
        graphExpansions.Clear();
        graphExpansions.Add(new(root.Id, CallDirection.Callees));
        walkthrough = null;
        selectedProjectId = root.SourceProjectId ?? selectedProjectId;
        selectedProjectPath = CurrentProject()?.FilePath ?? selectedProjectPath;
        selectedNodeId = root.Id.Value;
        initialFitPending = true;
        RebuildAnalysisGraph();
        CallNeighborhood neighborhood = codeIndex.GetNeighborhood(root.Id, CallDirection.Callees, DirectCallLimit);

        int selectedProjectEntryPoints = codeIndex.EntryPoints.Count(entryPoint =>
            selectedProjectId is null || entryPoint.ProjectId == selectedProjectId);
        string rootKind = selectedProjectEntryPoints == 0
            ? "Library method root"
            : selectedProjectEntryPoints > 1
                ? $"{selectedProjectEntryPoints} executable entry points in {CurrentProjectName()}"
                : "Executable entry point";
        string rootMessage = fromSearch
            ? $"Method root: {root.Title} from {root.ProjectName}; selected first of {matchCount} match(es)"
            : $"{rootKind}; showing {root.Title} from {root.ProjectName}";
        string truncation = neighborhood.IsTruncated || graphTruncated
            ? $" · graph bounded at {DirectCallLimit} direct calls / 128 nodes"
            : string.Empty;
        string diagnostics = codeIndex.Diagnostics.Count > 0
            ? $" · {codeIndex.Diagnostics.Count} load/compiler diagnostic(s)"
            : string.Empty;
        status =
            $"{rootMessage} · {neighborhood.Calls.Count} outgoing call site(s){truncation}{diagnostics} · static possibilities, not runtime evidence.";
    }

    private void RenderWalkthroughDetails(UiBuilder ui)
    {
        if (codeIndex is not { } index || walkthrough is not { } state)
        {
            return;
        }

        Label(ui, "walkthrough-heading", "Simulate · hypothetical", BodyStyle, new(.96f, .78f, .40f),
            growWidth: true);
        if (state.Registration is { } registration)
        {
            AnalysisNode? registrationSource = index.FindNode(registration.Source);
            Label(ui, "walkthrough-registration",
                $"Separate event entry: {registration.CallbackName} registered from {registrationSource?.Title}",
                DetailStyle, Muted, growWidth: true);
        }

        Label(ui, "walkthrough-stack-heading", "Hypothetical stack (assumed)", DetailStyle, Foreground,
            growWidth: true);
        for (int frameIndex = 0; frameIndex < state.Frames.Count; frameIndex++)
        {
            WalkthroughFrame frame = state.Frames[frameIndex];
            AnalysisNode? method = index.FindNode(frame.Method);
            string location = method?.Location is { } source
                ? $" · {Path.GetFileName(source.FilePath)}:{source.Line}"
                : string.Empty;
            Label(ui, $"walkthrough-frame-{frameIndex}",
                $"{frameIndex + 1}. {method?.Title ?? frame.Method.Value}{location}",
                DetailStyle, frameIndex == state.Frames.Count - 1 ? Foreground : Muted, growWidth: true);
        }

        using (ui.OpenElement("walkthrough-controls", new()
               {
                   Layout = new(ElementDirection.Row, Gap: 4)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(32)
                   }
               }))
        {
            Button(ui, "walkthrough-step-out", "Out", "walk-step-out", new(.20f, .30f, .43f));
            Button(ui, "walkthrough-back", "Back", "walk-back", new(.20f, .24f, .32f));
            Button(ui, "walkthrough-reset", "Reset", "walk-reset", new(.20f, .24f, .32f));
            Button(ui, "walkthrough-end", "End", "walk-end", new(.55f, .20f, .23f));
        }

        IReadOnlyList<BranchSite> branches = WalkthroughNavigator.GetAvailableBranches(index, state);
        for (int branchIndex = 0; branchIndex < Math.Min(3, branches.Count); branchIndex++)
        {
            BranchSite branch = branches[branchIndex];
            string assumedAlternative = state.Assumptions.FirstOrDefault(assumption =>
                assumption.BranchId == branch.Id)?.Alternative ?? string.Empty;
            Label(ui, $"walkthrough-branch-{branchIndex}", $"Branch: {branch.Predicate}", DetailStyle, Muted,
                growWidth: true);
            for (int alternativeIndex = 0; alternativeIndex < branch.Alternatives.Count; alternativeIndex++)
            {
                string alternative = branch.Alternatives[alternativeIndex];
                Button(ui, $"walkthrough-assume-{branchIndex}-{alternativeIndex}",
                    assumedAlternative == alternative ? $"Assumed: {alternative}" : $"Assume: {alternative}",
                    $"assume-branch:{branchIndex}:{alternativeIndex}", new(.20f, .30f, .43f));
            }
        }

        IReadOnlyList<WalkthroughCallOption> calls = state.GetAvailableCalls(index, 4);
        Label(ui, "walkthrough-next-heading", "Possible next calls · not executed", DetailStyle, Foreground,
            growWidth: true);
        if (calls.Count == 0)
        {
            Label(ui, "walkthrough-no-calls", "No further direct calls are indexed for this frame.", DetailStyle,
                Muted, growWidth: true);
        }

        for (int indexInCalls = 0; indexInCalls < calls.Count; indexInCalls++)
        {
            WalkthroughCallOption option = calls[indexInCalls];
            AnalysisNode? target = index.FindNode(option.Call.Target);
            string branch = option.Call.BranchPredicate is { } predicate
                ? $" · assume {predicate} = {option.Call.BranchArm}"
                : string.Empty;
            Label(ui, $"walkthrough-call-{indexInCalls}",
                $"{option.Call.Location?.Line}: {target?.Title ?? option.Call.Expression}{branch}", DetailStyle,
                option.Call.Resolution == CallResolution.DeclaredTarget ? Muted : new(.94f, .67f, .38f),
                growWidth: true);
            using (ui.OpenElement($"walkthrough-call-actions-{indexInCalls}", new()
                   {
                       Layout = new(ElementDirection.Row, Gap: 4)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Fixed(30)
                       }
                   }))
            {
                Button(ui, $"walkthrough-into-{indexInCalls}", "Into", $"walk-step-into:{option.Id}",
                    new(.20f, .36f, .48f));
                Button(ui, $"walkthrough-over-{indexInCalls}", "Over", $"walk-step-over:{option.Id}",
                    new(.20f, .24f, .32f));
            }
        }

        for (int indexInSteps = Math.Max(0, state.Steps.Count - 3); indexInSteps < state.Steps.Count; indexInSteps++)
        {
            WalkthroughStep step = state.Steps[indexInSteps];
            Label(ui, $"walkthrough-history-{indexInSteps}",
                $"{step.Action}: {step.Summary}", DetailStyle, Muted, growWidth: true);
        }

        if (state.Status is { Length: > 0 } statusText)
        {
            Label(ui, "walkthrough-status", statusText, DetailStyle, Muted, growWidth: true);
        }
    }

    private static LogicalPoint PointerDips(WindowsUiInputEvent input) =>
        WindowsUiGeometry.ClientPixelsToDips(input.ClientX, input.ClientY, input.Dpi);

    private static bool PresenterPointInside(DrawRect bounds, LogicalPoint point) =>
        point.X >= bounds.X && point.X < bounds.Right && point.Y >= bounds.Y && point.Y < bounds.Bottom;

    private static void Button(UiBuilder ui, string id, string label, string action, DrawColor color,
        float? height = null)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new(ElementDirection.Row, Padding: 10)
                   {
                       Width = ElementSize.Fit,
                       Height = height is { } fixedHeight ? ElementSize.Fixed(fixedHeight) : ElementSize.Grow
                   },
                   Background = new(color, 7),
                   Interaction = new(action, 7)
               }))
        {
            Label(ui, "label", label, ButtonStyle, Foreground);
        }
    }

    private void Editor(UiBuilder ui, string id, ElementSize width)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new(ElementDirection.Row, Padding: 8)
                   {
                       Width = width,
                       Height = ElementSize.Grow
                   },
                   Background = new(new DrawColor(.035f, .05f, .075f), 6),
                   Border = new(PanelBorder, 1, 6),
                   EditableText = editing.Snapshot(id),
                   Interaction = new($"edit:{id}", 6)
               }))
        {
        }
    }

    private static void Label(UiBuilder ui, string id, string content, TextStyle style, DrawColor color,
        bool growWidth = false, bool wrap = false, float? fixedWidth = null)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new()
                   {
                       Width = fixedWidth is { } width
                           ? ElementSize.Fixed(width)
                           : growWidth
                               ? ElementSize.Grow
                               : ElementSize.Fit
                   },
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