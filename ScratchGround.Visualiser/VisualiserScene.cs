using ScratchGround;
using ScratchGround.Visualiser.Analysis;
using ScratchGround.Visualiser.Canvas;
using ScratchGround.Visualiser.Flow;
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
    private const int DirectCallLimit = 64;
    private const int MaximumFolderCandidates = 12;
    private const int SelectionOptionPageSize = 6;
    private readonly AnalysisSession? analysisSession;
    private readonly VisualiserEditing editing;
    private readonly CanvasCamera camera = new();
    private readonly CanvasInteraction interaction = new();
    private readonly GraphPresenter presenter = new();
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
    private bool pickerChoiceOpen;
    private bool projectOptionsOpen;
    private bool configurationOptionsOpen;
    private bool targetFrameworkOptionsOpen;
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

    internal VisualiserScene(AnalysisSession? analysisSession = null, ITextClipboard? clipboard = null)
    {
        this.analysisSession = analysisSession;
        editing = new VisualiserEditing(clipboard);
        graph = FixtureGraphs.CreateProgramFlow();
    }

    internal bool HasActiveAnimations => true;

    internal bool HasFocusedTextEditor => editing.HasFocusedEditor;

    internal IReadOnlyList<ElementDescription> Describe(bool maximized, ITextEditorLayout? editorLayout = null)
    {
        ProcessAnalysisCompletions();
        if (editorLayout is not null)
        {
            editing.SetLayout(editorLayout);
        }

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
                Button(ui, "load-source", "Load", "load-source", new(.22f, .43f, .68f));
                Button(ui, "minimize", "−", "minimize", new(.20f, .24f, .32f));
                Button(ui, "maximize", maximized ? "❐" : "□", "maximize", new(.20f, .24f, .32f));
                Button(ui, "close", "×", "close", new(.55f, .20f, .23f));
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
                Label(ui, "workspace-label", "Workspace", DetailStyle, Muted);
                Label(ui, "workspace-name", workspaceName, BodyStyle, Foreground, growWidth: true, wrap: false);
                if (codeIndex is not null)
                {
                    Button(ui, "project-dropdown", $"Project: {CurrentProjectName()} ▾", "toggle-project-options",
                        new(.20f, .30f, .43f));
                    string configurationLabel = UsesConfigurationFallback()
                        ? $"Config: {selectedConfiguration} (fallback) ▾"
                        : $"Config: {selectedConfiguration} ▾";
                    Button(ui, "configuration-dropdown", configurationLabel, "toggle-configuration-options",
                        new(.20f, .30f, .43f));
                    Button(ui, "target-framework-dropdown", $"TFM: {selectedTargetFramework ?? "Auto"} ▾",
                        "toggle-target-framework-options", new(.20f, .30f, .43f));
                }
            }

            if (pickerChoiceOpen)
            {
                using (ui.OpenElement("picker-choice", new()
                       {
                           Layout = new(ElementDirection.Row, Gap: 8)
                           {
                               Width = ElementSize.Grow,
                               Height = ElementSize.Fixed(38)
                           }
                       }))
                {
                    Label(ui, "picker-choice-label", "Choose source input", DetailStyle, Muted);
                    Button(ui, "pick-source-file", "File…", "pick-source-file", new(.20f, .36f, .48f));
                    Button(ui, "pick-source-folder", "Folder…", "pick-source-folder", new(.20f, .36f, .48f));
                    Button(ui, "cancel-picker", "Cancel", "cancel-picker", new(.20f, .24f, .32f));
                }
            }

            if (workspaceCandidates.Length > 0)
            {
                using (ui.OpenElement("workspace-candidates", new()
                       {
                           Layout = new(ElementDirection.Row, Gap: 8)
                           {
                               Width = ElementSize.Grow,
                               Height = ElementSize.Fixed(38)
                           }
                       }))
                {
                    Label(ui, "candidate-label", "Choose workspace", DetailStyle, Muted);
                    for (int index = 0; index < workspaceCandidates.Length; index++)
                    {
                        string candidate = workspaceCandidates[index];
                        Button(ui, $"workspace-candidate-{index}", Path.GetFileName(candidate),
                            $"choose-workspace:{index}", new(.20f, .36f, .48f));
                    }

                    Button(ui, "cancel-candidates", "Cancel", "cancel-workspace-choice", new(.20f, .24f, .32f));
                }
            }

            if (codeIndex is not null)
            {
                if (projectOptionsOpen)
                {
                    SelectionOptions(ui, "project-options", codeIndex.Projects.Select(project =>
                        (project.Name, $"select-project:{project.Id}")), projectOptionsPage, "project");
                }

                if (configurationOptionsOpen)
                {
                    SelectionOptions(ui, "configuration-options", CurrentProjectConfigurations().Select(configuration =>
                            (configuration, $"select-configuration:{configuration}")), configurationOptionsPage,
                        "configuration");
                }

                if (targetFrameworkOptionsOpen)
                {
                    SelectionOptions(ui, "target-framework-options",
                        CurrentProjectTargetFrameworks().Prepend("Auto").Select(framework =>
                            (framework, $"select-target-framework:{framework}")), targetFrameworkOptionsPage,
                        "target-framework");
                }
            }

            Label(ui, "trust-warning",
                "Only load trusted source: MSBuild evaluation or generators may run; the target is not launched.",
                DetailStyle, new(.94f, .67f, .38f), growWidth: true);

            if (codeIndex is not null)
            {
                using (ui.OpenElement("root-controls", new()
                       {
                           Layout = new(ElementDirection.Row, Gap: 8)
                           {
                               Width = ElementSize.Grow,
                               Height = ElementSize.Fixed(40)
                           }
                       }))
                {
                    Label(ui, "root-search-label", "Method root", DetailStyle, Muted);
                    Editor(ui, VisualiserEditing.RootSearchId, ElementSize.Grow);
                    Button(ui, "use-root", "Use method", "use-root", new(.20f, .36f, .48f));
                }
            }

            Label(ui, "status", isLoading ? LoadingStatus() : status, DetailStyle, Muted, growWidth: true);
            if (isLoading)
            {
                using (ui.OpenElement("loading-controls", new()
                       {
                           Layout = new(ElementDirection.Row, Gap: 12)
                           {
                               Width = ElementSize.Grow,
                               Height = ElementSize.Fixed(32)
                           }
                       }))
                {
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

                    Button(ui, "cancel-load", "Cancel loading", "cancel-load", new(.20f, .24f, .32f));
                }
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
                        if (codeIndex?.FindNode(new SymbolId(selected.Id)) is { } sourceNode)
                        {
                            if (sourceNode.Location is { } location)
                            {
                                Label(ui, "source-location", $"{location.FilePath}:{location.Line}", DetailStyle,
                                    Muted, growWidth: true);
                            }

                            if (sourceNode.SourceExcerpt is { Length: > 0 } sourceExcerpt)
                            {
                                Label(ui, "source-excerpt-heading", "Original source excerpt", DetailStyle,
                                    Foreground, growWidth: true);
                                string[] excerptLines = sourceExcerpt.Split(
                                    ["\r\n", "\n", "\r"], StringSplitOptions.RemoveEmptyEntries);
                                for (int lineIndex = 0; lineIndex < excerptLines.Length; lineIndex++)
                                {
                                    Label(ui, $"source-excerpt-line-{lineIndex}", excerptLines[lineIndex],
                                        DetailStyle, Muted, growWidth: true, wrap: false);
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
                                    $"{line}  {classification}: {target?.Title ?? call.Expression}", DetailStyle,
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
                                    Button(ui, "simulate-selected", "Simulate", $"simulate:{sourceNode.Id.Value}",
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
                                    Label(ui, "flow-links-heading", "Registration / dispatch boundaries", DetailStyle,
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

                                        if (link.Kind == FlowLinkKind.Registration && link.Source == sourceNode.Id)
                                        {
                                            Button(ui, $"callback-scenario-{index}", $"Scenario: {link.CallbackName}",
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

                                CallSite[] incoming = codeIndex.Calls.Where(call => call.Target == sourceNode.Id)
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
                                ? isLoading ? "Analyzing source in the background. The graph appears when loading completes."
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

                    Spacer(ui, "details-spacer", growHeight: true);
                    Label(ui, "evidence-warning-first",
                        codeIndex is null
                            ? "Fixture edges are cues,"
                            : "Static source relationships are possibilities,", DetailStyle, Muted, growWidth: true);
                    Label(ui, "evidence-warning-second", "not observed calls or runtime.", DetailStyle, Muted,
                        growWidth: true);
                }
            }
        }

        return ui.Complete();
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
        if (input.Kind == WindowsUiInputKind.PointerCaptureLost)
        {
            editing.HandleFocusedInput(input);
            return interaction.Cancel();
        }

        if (input.Kind == WindowsUiInputKind.FocusLost)
        {
            editing.ClearInteraction();
            bool editorChanged = editing.Blur();
            bool gestureChanged = interaction.Cancel();
            return editorChanged || gestureChanged;
        }

        if (editing.TryFocus(input))
        {
            return true;
        }

        bool focusChanged = input.Kind == WindowsUiInputKind.PointerDown && editing.Blur();
        if (input.Kind == WindowsUiInputKind.PointerDown && input.ElementPath != viewportPath)
        {
            return focusChanged;
        }

        if (editing.HasFocusedEditor)
        {
            if (input.Kind == WindowsUiInputKind.KeyDown && input.Key == WindowsUiKey.Enter)
            {
                return editing.FocusedEditorId switch
                {
                    VisualiserEditing.RootSearchId => UseRootSearch(),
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
                pickerChoiceOpen = false;
                return true;

            case "cancel-workspace-choice":
                workspaceCandidates = [];
                return true;

            case "toggle-project-options":
                projectOptionsOpen = !projectOptionsOpen;
                projectOptionsPage = 0;
                configurationOptionsOpen = false;
                targetFrameworkOptionsOpen = false;
                return true;

            case "toggle-configuration-options":
                configurationOptionsOpen = !configurationOptionsOpen;
                configurationOptionsPage = 0;
                projectOptionsOpen = false;
                targetFrameworkOptionsOpen = false;
                return true;

            case "toggle-target-framework-options":
                targetFrameworkOptionsOpen = !targetFrameworkOptionsOpen;
                targetFrameworkOptionsPage = 0;
                projectOptionsOpen = false;
                configurationOptionsOpen = false;
                return true;

            case "use-root":
                return UseRootSearch();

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

                return false;
        }
    }

    internal bool AcceptPickerSelection(string? path, bool isFolder)
    {
        pickerChoiceOpen = false;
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
        }
    }

    private bool LoadSource()
    {
        pickerChoiceOpen = true;
        workspaceCandidates = [];
        status = "Choose a source file or a folder containing a solution or project.";
        return true;
    }

    internal bool LoadSource(LoadRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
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
        projectOptionsOpen = false;
        configurationOptionsOpen = false;
        targetFrameworkOptionsOpen = false;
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
            pickerChoiceOpen = true;
            status = $"Found {candidates.Length} source files; choose File to select one explicitly.";
            return true;
        }

        workspaceCandidates = candidates;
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
        pickerChoiceOpen = false;
        selectedProjectPath = null;
        selectedProjectId = null;
        selectedConfiguration = "Debug";
        selectedTargetFramework = null;
        return LoadSource(new LoadRequest(path));
    }

    private bool SelectProject(string projectId)
    {
        if (codeIndex?.Projects.FirstOrDefault(project => project.Id == projectId) is not { } project)
        {
            status = "The selected source project is no longer available.";
            projectOptionsOpen = false;
            return true;
        }

        selectedProjectId = project.Id;
        selectedProjectPath = project.FilePath;
        projectOptionsOpen = false;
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
            configurationOptionsOpen = false;
            return true;
        }

        selectedConfiguration = configuration;
        configurationOptionsOpen = false;
        return ReloadWorkspace();
    }

    private bool SelectTargetFramework(string targetFramework)
    {
        bool useAutomaticTarget = string.Equals(targetFramework, "Auto", StringComparison.OrdinalIgnoreCase);
        if (!useAutomaticTarget &&
            !CurrentProjectTargetFrameworks().Contains(targetFramework, StringComparer.OrdinalIgnoreCase))
        {
            status = $"Target framework '{targetFramework}' is not available for this project.";
            targetFrameworkOptionsOpen = false;
            return true;
        }

        selectedTargetFramework = useAutomaticTarget ? null : targetFramework;
        targetFrameworkOptionsOpen = false;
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
        int delta = action[prefix.Length..] == "next" ? 1 : -1;
        page = Math.Clamp(page + delta, 0, pageCount - 1);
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