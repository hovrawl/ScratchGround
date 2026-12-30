using System.Globalization;
using ScratchGround;
using ScratchGround.Designer.Animation;
using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Persistence;
using ScratchGround.Designer.Preview;
using ScratchGround.Designer.Project;
using ScratchGround.Designer.Runtime;
using ScratchGround.Designer.Shapes;
using ScratchGround.Designer.Shell;
using ScratchGround.Designer.Widgets;

namespace ScratchGround.Designer;

internal enum DesignerMode
{
    Design,
    Preview
}

internal enum DockSide
{
    Left,
    Right
}

internal enum DockPanelId
{
    Hierarchy,
    Project,
    Widgets,
    Actions,
    Inspector,
    WidgetData,
    Animation,
    Shape,
    Code,
    Sizes,
    Source,
    Style
}

internal sealed partial class DesignerScene : IDisposable
{
    // The frame's colours, from the theme it is drawn in (DesignerScene.Theme.cs).
    private DrawColor WindowSurface => theme.Kit.Window;
    private DrawColor OverflowFill => theme.Overflow;
    private DrawColor WarningFill => theme.Warning;
    private DrawColor ChromeSurface => theme.Kit.Chrome;
    private DrawColor PanelSurface => theme.Kit.Panel;
    private DrawColor ViewportSurface => theme.Viewport;
    private DrawColor PanelBorder => theme.Kit.PanelBorder;
    // The edge of anything you can press or type in: at least 3:1 against the panels and bars it sits on (WCAG 1.4.11),
    // so a field or button doesn't blur into its panel. Panels and bars keep the quieter PanelBorder.
    private DrawColor ControlBorder => theme.Kit.ControlBorder;
    private DrawColor AccentFill => theme.Kit.Accent;
    private DrawColor AccentBorder => theme.Kit.AccentBorder;
    private DrawColor ButtonSurface => theme.Kit.Button;
    private DrawColor InputSurface => theme.Kit.Input;
    private DrawColor DangerSurface => theme.Kit.Danger;
    private DrawColor Foreground => theme.Kit.Foreground;
    private DrawColor OnAccent => theme.Kit.OnAccent;
    private DrawColor Muted => theme.Kit.Muted;
    private DrawColor TreeGuideColor => theme.TreeGuide;

    private static readonly TextStyle TitleStyle = new("Segoe UI", 14, 600);
    private static readonly TextStyle HeadingStyle = new("Segoe UI", 11, 700);
    private static readonly TextStyle BodyStyle = new("Segoe UI", 12);
    private static readonly TextStyle SmallStyle = new("Segoe UI", 11, 600);
    // The type scale: one sans family for the interface (title, section heading, body, button label, caption) and
    // monospace only for code, values and names as they are written in code.
    private static readonly TextStyle MonoStyle = new("Consolas", 11);
    private static readonly TextStyle CaptionStyle = new("Segoe UI", 11);

    private readonly Func<float, float, bool>? moveWindowByDips;
    private readonly bool windowControls;
    private readonly IReadOnlyList<DesignerShellAction> shellActions;
    private readonly ITextClipboard? clipboard;
    private readonly RecentProjectsStore recentProjectsStore;
    private readonly DesignerEditing editing;
    private readonly PreviewComposer previewComposer = new();
    private readonly PreviewWidgetResolver previewWidgetResolver = new();
    private readonly PreviewRuntimeState runtimeState = new();
    private readonly PreviewAnimationEngine animationEngine = new();
    private readonly ShapeStudioCanvas shapeStudio = new();
    private readonly AnimationStudioController animationStudio = new();
    private readonly LiveProjectAssemblyHost liveAssemblyHost = new();
    private readonly HashSet<string> collapsedPaths = new(StringComparer.Ordinal);
    private readonly DocumentHistory history;

    private ProjectFileWatcher? projectFileWatcher;
    private bool autoWatchProject = true;
    private bool liveAssemblyPreviewEnabled = true;

    private SceneDocument document;
    private DesignerMode mode = DesignerMode.Design;
    private ITextLayoutMeasurer? currentMeasurer;
    private IReadOnlyList<SizeCheckResult>? lastSizeCheck;
    private string? selectedNodePath;
    private string? selectedOverlayId;
    private string? currentFilePath;
    private bool isDirty;
    private bool showWelcomeScreen;
    private bool hasOpenScene;
    private IReadOnlyList<RecentProjectEntry> recentProjects;
    private readonly Dictionary<DockPanelId, DockSide> dockPanelSides = new()
    {
        [DockPanelId.Hierarchy] = DockSide.Left,
        [DockPanelId.Project] = DockSide.Left,
        [DockPanelId.Widgets] = DockSide.Left,
        [DockPanelId.Actions] = DockSide.Left,
        [DockPanelId.Inspector] = DockSide.Right,
        [DockPanelId.WidgetData] = DockSide.Right,
        [DockPanelId.Animation] = DockSide.Right,
        [DockPanelId.Shape] = DockSide.Right,
        [DockPanelId.Code] = DockSide.Right,
        [DockPanelId.Sizes] = DockSide.Left,
        [DockPanelId.Source] = DockSide.Left,
        [DockPanelId.Style] = DockSide.Right
    };
    // The shell's widths follow the window or page: full side panels from ExpandedFrom, narrower ones below it, and
    // narrower still under MediumFrom. A collapsed side panel shrinks to a strip of its tabs, giving the preview room.
    private static readonly UiSizeClasses ShellSizes = new(MediumFrom: 1000, ExpandedFrom: 1280);
    private UiSizeClass shellSize = UiSizeClass.Expanded;
    private bool leftDockCollapsed;
    private bool rightDockCollapsed;
    private DockPanelId? activeLeftPanel = DockPanelId.Hierarchy;
    private DockPanelId? activeRightPanel = DockPanelId.Inspector;
    private readonly Dictionary<string, DockPanelId> renderedDockTabPaths = new(StringComparer.Ordinal);
    private DockTabContextMenu? dockContextMenu;
    private DrawRect shellFrameBounds = new(0, 0, 1280, 780);
    private readonly Stack<WidgetEditSession> widgetEditStack = new();
    private string? selectedActionKey;
    private string actionSearchQuery = string.Empty;
    private string newActionNameInput = string.Empty;
    private string newActionArgNameInput = "item";
    private string newActionArgTypeInput = "string";
    private ProjectWorkspace? projectWorkspace;
    private ProjectSceneDescriptor? activeProjectScene;
    private ProjectModelDescriptor? activeProjectModel;
    private ProjectWriteBackMode writeBackMode = ProjectWriteBackMode.PartialDesignerSplit;
    private string? selectedShapeId;
    private IReadOnlyList<WidgetDescriptor> discoveredWidgets = Array.Empty<WidgetDescriptor>();
    private string? lastScannedWidgetSource;
    private string? selectedAnimationTrackId;
    private string? selectedSurfaceAnimId;
    private string codeNamespace = "MyApp";
    private string codeClassName = "";
    private bool includeWindowWrapper;
    private bool usePartialSplit;
    private string? statusMessage;
    private double lastInputTimeSeconds;
    private const float HierarchyIndentStep = 14f;
    private const float MaxHierarchyIndentWidth = 112f;

    private string? headerDragPath;
    private string? viewportPath;
    private string? hierarchyPanelPath;
    private DrawRect? hierarchyPanelBounds;
    private readonly List<VisibleHierarchyRowInfo> visibleHierarchyRowInfos = [];
    private readonly List<RenderedHierarchyRow> renderedHierarchyRows = [];
    private string? dragCandidatePath;
    private string? dragCurrentPath;
    private string dragLabel = string.Empty;
    private float dragStartX;
    private float dragStartY;
    private float dragPointerX;
    private float dragPointerY;
    private bool isDraggingHierarchyNode;
    private bool isDragOutsideHierarchy;
    private SceneDocument? dragOriginalDocument;
    private string? dragOriginalSelectedPath;
    private HashSet<string>? dragOriginalCollapsedPaths;
    private bool suppressNextSelectNode;
    private bool draggingWindow;
    private float lastDragX;
    private float lastDragY;

    // A shell's own ways to open a project (the browser's GitHub and agent), shown on the welcome screen in place of
    // opening a .csproj from disk. Empty on the desktop.
    private readonly IReadOnlyList<DesignerShellAction> openProjectActions;

    internal DesignerScene(
        Func<float, float, bool>? moveWindowByDips = null,
        SceneDocument? initialDocument = null,
        ITextClipboard? clipboard = null,
        bool startOnWelcomeScreen = false,
        string? recentProjectsFilePath = null,
        bool windowControls = true,
        IReadOnlyList<DesignerShellAction>? shellActions = null,
        IReadOnlyList<DesignerShellAction>? openProjectActions = null)
    {
        this.shellActions = shellActions ?? [];
        this.openProjectActions = openProjectActions ?? [];
        this.moveWindowByDips = moveWindowByDips;
        this.windowControls = windowControls;
        this.clipboard = clipboard;
        recentProjectsStore = new RecentProjectsStore(recentProjectsFilePath);
        recentProjects = recentProjectsStore.Load();
        showWelcomeScreen = startOnWelcomeScreen && initialDocument is null;
        hasOpenScene = !showWelcomeScreen;
        editing = new DesignerEditing(clipboard);
        document = initialDocument ?? (showWelcomeScreen ? SampleScenes.CreateBlankScene() : SampleScenes.CreateStarterScene());
        selectedNodePath = document.RootNodes.Count > 0 ? SceneDocumentMutations.GetSegment(document.RootNodes[0], 0) : null;
        history = new DocumentHistory(document, selectedNodePath);
        codeClassName = document.Name;
        runtimeState.ResetToInitial(document);
        animationEngine.Reset(document, runtimeState);
    }

    internal SceneDocument Document => document;

    /// <summary>Shows a message in the status bar, for a shell's own actions (a file picker that failed, an action
    /// the shell doesn't offer).</summary>
    internal void ShowStatus(string message) => Notify(message);

    /// <summary>Marks the open scene as having unsaved changes, for a shell that restores a working copy kept since
    /// the last save.</summary>
    internal void MarkUnsaved() => isDirty = true;

    internal DocumentHistory History => history;

    internal bool IsDraggingHierarchyNode => isDraggingHierarchyNode;

    internal string? DraggingNodePath => isDraggingHierarchyNode ? dragCurrentPath : null;

    internal string? CurrentFilePath => currentFilePath;

    internal bool IsDirty => isDirty;

    internal DesignerMode Mode => mode;

    internal PreviewRuntimeState RuntimeState => runtimeState;

    internal PreviewAnimationEngine AnimationEngine => animationEngine;

    internal string? SelectedNodePath => selectedNodePath;

    internal string? StatusMessage => statusMessage;

    internal PreviewComposer PreviewComposer => previewComposer;

    internal ShapeStudioCanvas ShapeStudio => shapeStudio;

    internal AnimationStudioController AnimationStudio => animationStudio;

    internal bool ShowWelcomeScreen => showWelcomeScreen;

    internal bool HasOpenScene => hasOpenScene;

    internal IReadOnlyList<RecentProjectEntry> RecentProjects => recentProjects;

    internal DockPanelId? ActiveLeftDockPanel => activeLeftPanel;

    internal DockPanelId? ActiveRightDockPanel => activeRightPanel;

    internal bool HasOpenDockContextMenu => dockContextMenu is not null;

    internal DockSide GetDockSide(DockPanelId panel) => dockPanelSides[panel];

    internal bool IsDockCollapsed(DockSide side) => side == DockSide.Left ? leftDockCollapsed : rightDockCollapsed;

    internal UiSizeClass ShellSize => shellSize;

    private float DockPanelWidth => shellSize switch
    {
        UiSizeClass.Expanded => 300,
        UiSizeClass.Medium => 270,
        _ => 240
    };

    internal IReadOnlyList<DockPanelId> GetDockPanels(DockSide side)
    {
        var result = new List<DockPanelId>();
        foreach (DockPanelId id in Enum.GetValues<DockPanelId>())
        {
            if (id == DockPanelId.WidgetData && !IsWidgetDataPanelAvailable)
            {
                continue;
            }

            if (dockPanelSides[id] == side)
            {
                result.Add(id);
            }
        }

        return result;
    }

    internal bool IsWidgetDataPanelAvailable =>
        IsEditingWidget ||
        (activeProjectModel is { Properties.Count: > 0 }) ||
        (SceneDocumentMutations.FindNodeByPath(document, selectedNodePath)?.Widget is not null);

    internal bool IsDockPanelActive(DockPanelId panel) =>
        (panel != DockPanelId.WidgetData || IsWidgetDataPanelAvailable) &&
        (portraitShell ? IsSheetPanel(panel) : activeLeftPanel == panel || activeRightPanel == panel);

    internal bool ShowCodePanel => IsDockPanelActive(DockPanelId.Code);

    internal bool ShowSizesPanel => IsDockPanelActive(DockPanelId.Sizes);

    internal IReadOnlyList<LayoutOverflow> PreviewOverflow => previewComposer.LastOverflow;

    internal IReadOnlyList<SizeCheckResult>? LastSizeCheck => lastSizeCheck;

    internal bool ShowAnimationStudio => IsDockPanelActive(DockPanelId.Animation);

    internal bool ShowShapeStudio => IsDockPanelActive(DockPanelId.Shape);

    internal bool ShowToolbox => IsDockPanelActive(DockPanelId.Widgets);

    internal bool ShowProjectPanel => IsDockPanelActive(DockPanelId.Project);

    internal bool ShowActionsPanel => IsDockPanelActive(DockPanelId.Actions);

    internal bool ShowWidgetDataPanel => IsDockPanelActive(DockPanelId.WidgetData);

    internal bool IsEditingWidget => widgetEditStack.Count > 0;

    internal WidgetDescriptor? ActiveEditedWidget => widgetEditStack.Count > 0 ? widgetEditStack.Peek().Widget : null;

    internal string? ActiveWidgetModelParameterName => widgetEditStack.Count > 0 ? widgetEditStack.Peek().ModelParameterName : null;

    internal int WidgetEditDepth => widgetEditStack.Count;

    internal IReadOnlyList<WidgetBreadcrumbItem> GetWidgetBreadcrumbs()
    {
        if (widgetEditStack.Count == 0)
        {
            return Array.Empty<WidgetBreadcrumbItem>();
        }

        WidgetEditSession[] ordered = widgetEditStack.Reverse().ToArray();
        var crumbs = new List<WidgetBreadcrumbItem>(ordered.Length + 1)
        {
            new(0, ordered[0].ParentDocument.Name, ordered[0].ParentIsDirty, false, null)
        };

        for (int i = 0; i < ordered.Length; i++)
        {
            bool isCurrent = i == ordered.Length - 1;
            bool levelDirty = isCurrent ? isDirty : ordered[i + 1].ParentIsDirty;
            crumbs.Add(new WidgetBreadcrumbItem(
                i + 1,
                ordered[i].Widget.MethodName,
                levelDirty,
                isCurrent,
                ordered[i].Widget.Id));
        }

        return crumbs;
    }

    internal ProjectWorkspace? ProjectWorkspace => projectWorkspace;

    internal ProjectSceneDescriptor? ActiveProjectScene => activeProjectScene;

    internal ProjectModelDescriptor? ActiveProjectModel => activeProjectModel;

    internal ProjectWriteBackMode WriteBackMode => writeBackMode;

    internal LiveProjectAssemblyHost LiveAssemblyHost => liveAssemblyHost;

    internal ProjectFileWatcher? ProjectFileWatcher => projectFileWatcher;

    internal bool AutoWatchProject => autoWatchProject;

    internal bool LiveAssemblyPreviewEnabled => liveAssemblyPreviewEnabled;

    internal IReadOnlyList<WidgetDescriptor> DiscoveredWidgets => discoveredWidgets;

    public bool HasFocusedTextEditor => editing.HasFocusedEditor;

    public bool HasActiveAnimations =>
        animationEngine.HasActiveAnimations || sourceCheckPending || PanelScrollMoving || ShellNeedsFrames ||
        NoticesNeedFrames;

    public IReadOnlyList<ElementDescription> Describe(bool isMaximized, ITextLayoutMeasurer measurer)
    {
        var ui = new UiBuilder();
        Describe(ui, isMaximized, measurer);
        return ui.Complete();
    }

    public void Describe(UiBuilder ui, bool isMaximized, ITextLayoutMeasurer measurer)
    {
        ArgumentNullException.ThrowIfNull(ui);
        currentMeasurer = measurer ?? throw new ArgumentNullException(nameof(measurer));
        ProcessPendingWatchReload();
        if (measurer is ITextEditorLayout editorLayout)
        {
            editing.SetLayout(editorLayout);
        }

        ResolveTheme(ui.Appearance);
        SyncInspectorFields();
        shellSize = ui.Viewport.SizeClass(ShellSizes);
        RememberPixelScale(ui.Viewport);
        shellViewportWidth = ui.Viewport.Width;
        shellViewportHeight = ui.Viewport.Height;
        portraitShell = ui.Viewport.IsKnown && ui.Viewport.IsPortrait;

        using (ui.OpenElement("designer-shell", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, Padding: IsNarrowShell ? 6 : 8, Gap: IsNarrowShell ? 6 : 8)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Grow
            },
            Background = new ElementBackground(WindowSurface)
        }))
        {
            DescribeTopBar(ui, isMaximized);
            if (showWelcomeScreen)
            {
                DescribeWelcomeScreen(ui);
            }
            else
            {
                DescribeWorkspace(ui);
            }
            DescribeStatusBar(ui);
            DescribeThemeMenu(ui);
            DescribeNoticesAndLoader(ui);
        }
    }

    public ElementFrame PresentFrame(ElementFrame arrangedFrame)
    {
        ArgumentNullException.ThrowIfNull(arrangedFrame);
        MeasurePanelScrolls(arrangedFrame);
        RememberThemeButton(arrangedFrame);
        return AppendPanelThumbs(PaintShellButtons(PresentArrangedFrame(arrangedFrame)));
    }

    private ElementFrame PresentArrangedFrame(ElementFrame arrangedFrame)
    {
        if (arrangedFrame.Elements.Count > 0)
        {
            shellFrameBounds = arrangedFrame.Elements[0].Bounds;
        }

        headerDragPath = arrangedFrame.Elements.SingleOrDefault(element => element.Id == "header-drag")?.Path;
        viewportPath = arrangedFrame.Elements.SingleOrDefault(element => element.Id == PreviewComposer.ViewportElementId)?.Path;
        ArrangedElement? hierarchyPanel = arrangedFrame.Elements.SingleOrDefault(element => element.Id == "hierarchy-panel");
        hierarchyPanelPath = hierarchyPanel?.Path;
        // The tree takes its own height inside the panel's body; the drop area is the body, so the room under the last row
        // counts as inside.
        hierarchyPanelBounds = hierarchyPanel is null
            ? null
            : arrangedFrame.Elements.FirstOrDefault(element => element.Id is SheetBodyId or LeftBodyId or RightBodyId &&
                  hierarchyPanel.Path.StartsWith(element.Path + "/", StringComparison.Ordinal))?.Bounds ?? hierarchyPanel.Bounds;
        renderedHierarchyRows.Clear();
        renderedDockTabPaths.Clear();
        Dictionary<string, ArrangedElement> byId = new(StringComparer.Ordinal);
        Dictionary<string, ArrangedElement> bySelectAction = new(StringComparer.Ordinal);
        Dictionary<string, ArrangedElement> byCollapseAction = new(StringComparer.Ordinal);
        foreach (ArrangedElement element in arrangedFrame.Elements)
        {
            if (element.Id is not null && element.Id.StartsWith("tree-row-", StringComparison.Ordinal))
            {
                byId[element.Id] = element;
            }
            string? action = element.Options.Interaction?.Action;
            if (action is not null && action.StartsWith("dock-tab:", StringComparison.Ordinal))
            {
                if (Enum.TryParse(action["dock-tab:".Length..], ignoreCase: false, out DockPanelId tabId))
                {
                    renderedDockTabPaths[element.Path] = tabId;
                }
            }
            else if (action is not null && action.StartsWith("select-node:", StringComparison.Ordinal))
            {
                bySelectAction[action["select-node:".Length..]] = element;
            }
            else if (action is not null && action.StartsWith("toggle-collapse:", StringComparison.Ordinal))
            {
                byCollapseAction[action["toggle-collapse:".Length..]] = element;
            }
        }

        foreach (VisibleHierarchyRowInfo info in visibleHierarchyRowInfos)
        {
            if (!bySelectAction.TryGetValue(info.NodePath, out ArrangedElement? rowBtn))
            {
                continue;
            }

            DrawRect treeRowBounds = byId.TryGetValue(info.RowContainerId, out ArrangedElement? rowContainer)
                ? rowContainer.Bounds
                : rowBtn.Bounds;
            float contentStartX = byCollapseAction.TryGetValue(info.NodePath, out ArrangedElement? fold)
                ? MathF.Min(rowBtn.Bounds.X, fold.Bounds.X)
                : rowBtn.Bounds.X;

            string label = rowBtn.Options.Text?.Content.Trim() ?? info.NodePath;
            renderedHierarchyRows.Add(new RenderedHierarchyRow(
                info.NodePath,
                rowBtn.Path,
                rowBtn.Bounds,
                treeRowBounds,
                contentStartX,
                info.Depth,
                info.IsLastSibling,
                info.AncestorHasNextSibling,
                label));
        }

        ElementFrame withEditors = editing.UpdateFrame(arrangedFrame);
        if (showWelcomeScreen || currentMeasurer is null || ShowSourceEditor)
        {
            return AppendHierarchyOverlays(withEditors);
        }

        if (ShowStyleStudio)
        {
            return AppendHierarchyOverlays(ComposeStyleStudio(withEditors));
        }

        if (ShowShapeStudio)
        {
            runtimeState.SyncWithDocument(document);
            return AppendHierarchyOverlays(
                shapeStudio.ComposeIntoViewport(withEditors, PreviewComposer.ViewportElementId, GetSelectedShape(), theme));
        }

        if (!hasOpenScene)
        {
            return AppendHierarchyOverlays(withEditors);
        }

        runtimeState.SyncWithDocument(document);
        FitPreviewOnOpen(withEditors);

        ElementFrame presented = previewComposer.PresentFrame(
            withEditors,
            document,
            currentMeasurer,
            selectedElementPath: selectedNodePath,
            showDesignGuides: mode == DesignerMode.Design,
            runtimeState: runtimeState,
            forceVisibleOverlayId: mode == DesignerMode.Design ? selectedOverlayId : null,
            animationEngine: animationEngine,
            activeSurfaceAnimation: GetSelectedSurfaceAnimation(),
            theme: theme,
            liveAssemblyHost: liveAssemblyPreviewEnabled ? liveAssemblyHost : null,
            widgetResolver: previewWidgetResolver);

        if (ShowAnimationStudio)
        {
            presented = AnimationStudioGraph.SpliceIntoFrame(
                presented,
                GetSelectedAnimationTrack(),
                GetSelectedSurfaceAnimation(),
                animationEngine.ScrubTimeSeconds,
                animationStudio,
                document,
                PreviewAnimationEngine.GetMaxDurationSeconds(document),
                theme.Animation);
        }

        return AppendHierarchyOverlays(presented);
    }

    public bool HandleInput(UiInputEvent input)
    {
        ProcessPendingWatchReload();
        if (double.IsFinite(input.TimeSeconds) && input.TimeSeconds >= lastInputTimeSeconds)
        {
            lastInputTimeSeconds = input.TimeSeconds;
        }

        // While blocking work runs, the loader covers the Designer and it takes no input.
        if (IsBusy)
        {
            return false;
        }

        bool feedbackChanged = UpdateButtonFeedback(input);
        return HandleShellInput(input) | feedbackChanged;
    }

    private bool HandleShellInput(UiInputEvent input)
    {
        if (HandleThemeMenuInput(input))
        {
            return true;
        }

        // The panels see a finger first, so dragging anywhere on one that scrolls moves it.
        if (HandlePanelScroll(input))
        {
            // A drag that scrolls a panel is not a press of the button it started on.
            if (input.Kind == UiInputKind.PointerMoved)
            {
                pressedButtonPath = null;
            }

            return true;
        }

        if (input.Kind == UiInputKind.PointerDown)
        {
            if (input.Button == UiPointerButton.Secondary)
            {
                if (input.ElementPath is not null &&
                    renderedDockTabPaths.TryGetValue(input.ElementPath, out DockPanelId tabPanel))
                {
                    OpenDockTabContextMenu(tabPanel, input.X, input.Y);
                    return true;
                }

                if (dockContextMenu is not null)
                {
                    dockContextMenu = null;
                    return true;
                }

                return false;
            }

            if (dockContextMenu is { } openMenu)
            {
                float mx = input.X;
                float my = input.Y;
                dockContextMenu = null;
                if (mx >= openMenu.MenuRect.X && mx <= openMenu.MenuRect.Right &&
                    my >= openMenu.MenuRect.Y && my <= openMenu.MenuRect.Bottom)
                {
                    MoveDockPanel(openMenu.Panel, openMenu.TargetSide);
                    return true;
                }

                return true;
            }

            if (input.Button == UiPointerButton.Middle)
            {
                // The middle button drags the preview from anywhere on it, even over an element.
                if (viewportPath is not null && input.ElementPath == viewportPath && !ShowShapeStudio)
                {
                    BeginPreviewPan(input, immediately: true);
                    return true;
                }

                return false;
            }

            if (editing.TryFocus(input))
            {
                return true;
            }

            bool blurred = editing.Blur();

            if (TryBeginDockResize(input) || TryBeginSheetResize(input))
            {
                return true;
            }

            if (headerDragPath is not null && input.ElementPath == headerDragPath)
            {
                draggingWindow = true;
                lastDragX = input.X;
                lastDragY = input.Y;
                return blurred;
            }

            if (TryBeginHierarchyDrag(input))
            {
                return blurred;
            }

            if (ShowAnimationStudio)
            {
                float xDips = input.X;
                float yDips = input.Y;
                AnimationStudioPointerResult animHit = animationStudio.BeginPointer(
                    document,
                    GetSelectedAnimationTrack(),
                    GetSelectedSurfaceAnimation(),
                    PreviewAnimationEngine.GetMaxDurationSeconds(document),
                    xDips,
                    yDips);
                if (animHit.Handled)
                {
                    ApplyAnimationStudioPointerResult(animHit);
                    return true;
                }
            }

            if (viewportPath is not null && input.ElementPath == viewportPath)
            {
                float xDips = input.X;
                float yDips = input.Y;
                if (ShowStyleStudio)
                {
                    // The Style gallery has nothing to press or select, and the scene under it isn't shown: a press
                    // there only pans (a mouse or one finger) once it moves.
                    BeginPreviewPan(input, immediately: false);
                    return blurred;
                }

                if (ShowShapeStudio)
                {
                    CustomShapeSpec? activeShape = GetSelectedShape();
                    if (activeShape is not null &&
                        shapeStudio.BeginPointer(activeShape, xDips, yDips, out CustomShapeSpec updatedShape))
                    {
                        if (!ReferenceEquals(updatedShape, activeShape))
                        {
                            ReplaceShapeInDocument(updatedShape, recordUndo: shapeStudio.ActiveDragHandle is null);
                        }
                        return true;
                    }
                    return blurred;
                }

                PreviewHitResult? hit = previewComposer.HitTest(xDips, yDips);
                if (hit is not null)
                {
                    if (mode == DesignerMode.Preview)
                    {
                        bool pressChanged = !string.Equals(runtimeState.PressedElementPath, hit.ElementPath, StringComparison.Ordinal);
                        runtimeState.PressedElementPath = hit.ElementPath;
                        if (!string.IsNullOrWhiteSpace(hit.Action) &&
                            runtimeState.Activate(document, hit.Action))
                        {
                            animationEngine.SyncWithState(document, runtimeState, lastInputTimeSeconds);
                            statusMessage = $"Triggered '{hit.Action}'.";
                            return true;
                        }

                        // A press on something with no action may still turn into a pan.
                        BeginPreviewPan(input, immediately: false);
                        if (pressChanged)
                        {
                            return true;
                        }
                    }
                    else if (input.PointerKind == UiPointerKind.Touch)
                    {
                        // A finger selects when it lifts without having panned, so a drag or a pinch doesn't
                        // change the selection on the way.
                        BeginPreviewPan(input, immediately: false);
                        pendingTouchSelection = hit;
                        return blurred;
                    }
                    else
                    {
                        // The press selects; dragging on from it pans the preview.
                        SelectPreviewHit(hit);
                        BeginPreviewPan(input, immediately: false);
                        return true;
                    }
                }
                else
                {
                    BeginPreviewPan(input, immediately: false);
                }
            }

            return blurred;
        }

        // Ctrl+S (Command+S on a Mac) saves the open code file while it's on screen.
        if (input.Kind == UiInputKind.KeyDown && input.Control && !input.Alt && input.Key == UiKey.S &&
            ShowSourceEditor)
        {
            SaveSourceFile();
            return true;
        }

        if (input.Kind == UiInputKind.Pinch)
        {
            return HandlePinch(input);
        }

        if (input.Kind == UiInputKind.PointerWheel && editing.TryScroll(input))
        {
            return true;
        }

        if (editing.HasFocusedEditor &&
            input.Kind is UiInputKind.Text or UiInputKind.KeyDown or
            UiInputKind.CaretBlink or UiInputKind.PointerMoved or
            UiInputKind.PointerUp or UiInputKind.PointerCaptureLost)
        {
            bool handled = editing.HandleFocusedInput(input, out string? committedId);
            if (committedId == SourceEditorId)
            {
                SourceEdited();
            }
            else if (committedId is not null)
            {
                ApplyInspectorField(committedId, editing.Text(committedId));
            }

            return handled;
        }

        switch (input.Kind)
        {
            case UiInputKind.PointerMoved:
                if (HandleGestureMove(input) is { } gestureChanged)
                {
                    return gestureChanged;
                }

                if (dragCandidatePath is not null)
                {
                    return HandleHierarchyDragMove(input);
                }

                if (ShowAnimationStudio && animationStudio.IsDragging)
                {
                    float xDips = input.X;
                    float yDips = input.Y;
                    AnimationStudioPointerResult animDrag = animationStudio.DragPointer(
                        GetSelectedAnimationTrack(),
                        GetSelectedSurfaceAnimation(),
                        PreviewAnimationEngine.GetMaxDurationSeconds(document),
                        xDips,
                        yDips);
                    if (animDrag.Handled)
                    {
                        ApplyAnimationStudioPointerResult(animDrag);
                        return true;
                    }
                    return false;
                }

                if (ShowShapeStudio && shapeStudio.ActiveDragHandle is not null)
                {
                    CustomShapeSpec? activeShape = GetSelectedShape();
                    if (activeShape is not null)
                    {
                        float xDips = input.X;
                        float yDips = input.Y;
                        if (shapeStudio.DragPointer(activeShape, xDips, yDips, out CustomShapeSpec dragged))
                        {
                            ReplaceShapeInDocument(dragged, recordUndo: false);
                            return true;
                        }
                    }
                    return false;
                }

                if (draggingWindow)
                {
                    float deltaX = input.X - lastDragX;
                    float deltaY = input.Y - lastDragY;
                    if (moveWindowByDips?.Invoke(deltaX, deltaY) == true)
                    {
                        return false;
                    }

                    lastDragX = input.X;
                    lastDragY = input.Y;
                    return false;
                }

                if (mode == DesignerMode.Preview)
                {
                    string? nextHover = null;
                    if (viewportPath is not null && input.ElementPath == viewportPath)
                    {
                        float xDips = input.X;
                        float yDips = input.Y;
                        nextHover = previewComposer.HitTest(xDips, yDips)?.ElementPath;
                    }

                    if (!string.Equals(runtimeState.HoveredElementPath, nextHover, StringComparison.Ordinal))
                    {
                        runtimeState.HoveredElementPath = nextHover;
                        return true;
                    }
                }
                break;

            case UiInputKind.PointerWheel:
                if (viewportPath is not null && input.ElementPath == viewportPath)
                {
                    if (input.WheelDelta != 0)
                    {
                        if (input.Control)
                        {
                            // 12% a wheel notch, in proportion for the small steps of a trackpad pinch (which
                            // browsers and Windows send as Ctrl+wheel), about the point under the pointer.
                            float factor = MathF.Pow(1.12f, Math.Clamp(input.WheelDelta / 120f, -4f, 4f));
                            CanvasZoomAt(factor, input.X, input.Y);
                            statusMessage = $"Zoom: {(int)MathF.Round(CanvasZoom * 100f)}%";
                        }
                        else if (input.Shift || input.HorizontalWheel)
                        {
                            float panDips = (input.WheelDelta / 120f) * 28f;
                            CanvasPanBy(input.HorizontalWheel ? -panDips : panDips, 0f);
                        }
                        else
                        {
                            float panDips = (input.WheelDelta / 120f) * 28f;
                            CanvasPanBy(0f, panDips);
                        }
                        return true;
                    }
                }
                break;

            case UiInputKind.KeyDown:
                if (input.Key == UiKey.Escape && dockContextMenu is not null)
                {
                    dockContextMenu = null;
                    return true;
                }
                if (input.Key == UiKey.Escape && dragCandidatePath is not null)
                {
                    CancelHierarchyDrag("Drag cancelled.");
                    return true;
                }
                if (HandleShortcutKey(input))
                {
                    return true;
                }
                break;

            case UiInputKind.PointerUp:
                draggingWindow = false;
                if (gesture != PointerGesture.None)
                {
                    bool tapped = gesture == PointerGesture.PanCandidate && pendingTouchSelection is not null;
                    PreviewHitResult? tappedHit = pendingTouchSelection;
                    bool gestureDrew = EndGesture();
                    if (tapped)
                    {
                        SelectPreviewHit(tappedHit!);
                        gestureDrew = true;
                    }

                    bool released = runtimeState.PressedElementPath is not null;
                    runtimeState.PressedElementPath = null;
                    return gestureDrew || released;
                }

                if (dragCandidatePath is not null)
                {
                    return CompleteHierarchyDrag(input);
                }
                if (animationStudio.IsDragging)
                {
                    bool wasKeyframeDrag = animationStudio.DraggingKeyframeIndex >= 0;
                    animationStudio.EndPointer();
                    if (wasKeyframeDrag)
                    {
                        history.Record(document, selectedNodePath);
                    }
                    return true;
                }
                if (shapeStudio.ActiveDragHandle is not null)
                {
                    shapeStudio.EndPointer();
                    history.Record(document, selectedNodePath);
                    return true;
                }
                if (runtimeState.PressedElementPath is not null)
                {
                    runtimeState.PressedElementPath = null;
                    return true;
                }
                break;

            case UiInputKind.PointerCaptureLost:
            case UiInputKind.FocusLost:
                draggingWindow = false;
                if (gesture != PointerGesture.None)
                {
                    return EndGesture();
                }

                if (dragCandidatePath is not null)
                {
                    bool wasDragging = isDraggingHierarchyNode;
                    CancelHierarchyDrag("Drag cancelled.");
                    return wasDragging;
                }
                if (animationStudio.IsDragging)
                {
                    bool wasKeyframeDrag = animationStudio.DraggingKeyframeIndex >= 0;
                    animationStudio.EndPointer();
                    if (wasKeyframeDrag)
                    {
                        history.Record(document, selectedNodePath);
                    }
                    return true;
                }
                if (shapeStudio.ActiveDragHandle is not null)
                {
                    shapeStudio.EndPointer();
                    history.Record(document, selectedNodePath);
                    return true;
                }
                if (runtimeState.PressedElementPath is not null)
                {
                    runtimeState.PressedElementPath = null;
                    return true;
                }
                break;
        }

        return false;
    }

    public void Activate(string? action)
    {
        if (string.IsNullOrWhiteSpace(action))
        {
            return;
        }

        if (HandleNoticeAction(action) || HandleThemeAction(action))
        {
            return;
        }

        if (HandleStyleAction(action))
        {
            return;
        }

        if (action.StartsWith("dock-tab:", StringComparison.Ordinal))
        {
            if (Enum.TryParse(action["dock-tab:".Length..], ignoreCase: false, out DockPanelId tabId))
            {
                ActivateDockPanel(tabId);
            }
            return;
        }

        // A resize handle works by dragging; its click does nothing more.
        if (action.StartsWith(DockResizeAction, StringComparison.Ordinal) || action == SheetResizeAction)
        {
            return;
        }

        if (action == SheetToggleAction)
        {
            sheetCollapsed = !sheetCollapsed;
            return;
        }

        if (action.StartsWith("dock-collapse:", StringComparison.Ordinal) &&
            Enum.TryParse(action["dock-collapse:".Length..], ignoreCase: false, out DockSide collapseSide))
        {
            SetDockCollapsed(collapseSide, true);
            return;
        }

        if (action.StartsWith("dock-expand:", StringComparison.Ordinal) &&
            Enum.TryParse(action["dock-expand:".Length..], ignoreCase: false, out DockSide expandSide))
        {
            SetDockCollapsed(expandSide, false);
            return;
        }

        if (action.StartsWith("dock-move:", StringComparison.Ordinal))
        {
            string rest = action["dock-move:".Length..];
            int sep = rest.IndexOf(':');
            if (sep > 0 &&
                Enum.TryParse(rest[..sep], ignoreCase: false, out DockPanelId movePanel) &&
                Enum.TryParse(rest[(sep + 1)..], ignoreCase: false, out DockSide moveSide))
            {
                MoveDockPanel(movePanel, moveSide);
            }
            return;
        }

        if (action.StartsWith("recent-open:", StringComparison.Ordinal))
        {
            if (int.TryParse(action["recent-open:".Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int rIdx) &&
                rIdx >= 0 && rIdx < recentProjects.Count)
            {
                OpenProject(recentProjects[rIdx].ProjectPath);
            }
            return;
        }

        if (action.StartsWith("recent-remove:", StringComparison.Ordinal))
        {
            if (int.TryParse(action["recent-remove:".Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int rIdx) &&
                rIdx >= 0 && rIdx < recentProjects.Count)
            {
                RemoveRecentProject(recentProjects[rIdx].ProjectPath);
            }
            return;
        }

        if (action.StartsWith("widget-edit-node:", StringComparison.Ordinal))
        {
            string nodePath = action["widget-edit-node:".Length..];
            selectedNodePath = nodePath;
            selectedOverlayId = null;
            OpenSelectedWidgetForEditing();
            return;
        }

        if (action.StartsWith("studio-attach-custom:", StringComparison.Ordinal))
        {
            if (int.TryParse(action["studio-attach-custom:".Length..], out int idx))
            {
                AttachProjectAnimation(idx);
            }
            return;
        }

        if (action.StartsWith("studio-detach-custom:", StringComparison.Ordinal))
        {
            DetachCustomAnimation(action["studio-detach-custom:".Length..]);
            return;
        }

        if (action.StartsWith("studio-select-track:", StringComparison.Ordinal))
        {
            selectedAnimationTrackId = action["studio-select-track:".Length..];
            animationStudio.SelectedKeyframeIndex = -1;
            statusMessage = $"Selected animation track '{selectedAnimationTrackId}'.";
            return;
        }

        if (action.StartsWith("sizes-select:", StringComparison.Ordinal))
        {
            selectedNodePath = action["sizes-select:".Length..];
            statusMessage = $"Selected {selectedNodePath}, which doesn't fit.";
            return;
        }

        if (action.StartsWith("select-node:", StringComparison.Ordinal))
        {
            if (suppressNextSelectNode)
            {
                suppressNextSelectNode = false;
                return;
            }

            selectedNodePath = action["select-node:".Length..];
            selectedOverlayId = null;
            statusMessage = null;
            return;
        }

        if (action.StartsWith("select-overlay:", StringComparison.Ordinal))
        {
            string overlayId = action["select-overlay:".Length..];
            selectedOverlayId = string.Equals(selectedOverlayId, overlayId, StringComparison.Ordinal) ? null : overlayId;
            statusMessage = selectedOverlayId is not null ? $"Previewing overlay '{selectedOverlayId}'." : null;
            return;
        }

        if (action.StartsWith("toggle-state:", StringComparison.Ordinal))
        {
            string stateName = action["toggle-state:".Length..];
            SceneStateVariable? state = document.States.FirstOrDefault(s => string.Equals(s.Name, stateName, StringComparison.Ordinal));
            if (state is not null)
            {
                runtimeState.Activate(
                    document with { Rules = [new InteractionRule("__ui_cycle", state.Name, StateMutationKind.Cycle)] },
                    "__ui_cycle");
                animationEngine.SyncWithState(document, runtimeState, lastInputTimeSeconds);
                statusMessage = $"{state.Name} = {runtimeState.GetValue(state.Name)}";
            }
            return;
        }

        if (action.StartsWith("widget-insert:", StringComparison.Ordinal))
        {
            string widgetId = action["widget-insert:".Length..];
            InsertDiscoveredWidget(widgetId);
            return;
        }

        if (action.StartsWith("widget-edit:", StringComparison.Ordinal))
        {
            string widgetId = action["widget-edit:".Length..];
            OpenWidgetForEditing(widgetId);
            return;
        }

        if (action.StartsWith("widget-crumb:", StringComparison.Ordinal))
        {
            if (int.TryParse(action["widget-crumb:".Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int level))
            {
                JumpToWidgetBreadcrumbLevel(level);
            }
            return;
        }

        if (action.StartsWith("model-sample-toggle:", StringComparison.Ordinal))
        {
            string propName = action["model-sample-toggle:".Length..];
            string current = runtimeState.GetModelValue(propName) ?? "false";
            string next = string.Equals(current, "true", StringComparison.OrdinalIgnoreCase) ? "false" : "true";
            SetModelSampleValue(propName, next);
            return;
        }

        if (action.StartsWith("widget-mock-toggle:", StringComparison.Ordinal))
        {
            string propName = action["widget-mock-toggle:".Length..];
            string current = GetSelectedWidgetMockValue(propName) ?? "false";
            string next = string.Equals(current, "true", StringComparison.OrdinalIgnoreCase) ? "false" : "true";
            SetSelectedWidgetMockValue(propName, next);
            return;
        }

        if (action == "widget-mock-reset")
        {
            ResetSelectedWidgetMockValues();
            return;
        }

        if (action.StartsWith("shape-select:", StringComparison.Ordinal))
        {
            selectedShapeId = action["shape-select:".Length..];
            shapeStudio.SelectedLayerIndex = 0;
            shapeStudio.SelectedSegmentIndex = -1;
            statusMessage = $"Selected shape '{selectedShapeId}'.";
            return;
        }

        if (action.StartsWith("shape-layer-select:", StringComparison.Ordinal))
        {
            if (int.TryParse(action["shape-layer-select:".Length..], out int idx))
            {
                shapeStudio.SelectedLayerIndex = Math.Max(0, idx);
                shapeStudio.SelectedSegmentIndex = -1;
            }
            return;
        }

        if (action.StartsWith("toggle-collapse:", StringComparison.Ordinal))
        {
            string path = action["toggle-collapse:".Length..];
            if (!collapsedPaths.Remove(path))
            {
                collapsedPaths.Add(path);
            }
            return;
        }

        if (action.StartsWith("tpl:", StringComparison.Ordinal))
        {
            string kindName = action["tpl:".Length..];
            if (Enum.TryParse<ComponentTemplateKind>(kindName, ignoreCase: true, out ComponentTemplateKind kind))
            {
                MutationResult result = ComponentTemplates.InsertTemplate(document, kind, selectedNodePath);
                ApplyMutation(result);
                if (result.Succeeded)
                {
                    statusMessage = $"Inserted {kind} template.";
                }
            }
            return;
        }

        if (action.StartsWith("shape-attach-project:", StringComparison.Ordinal) &&
            int.TryParse(action["shape-attach-project:".Length..], CultureInfo.InvariantCulture, out int projShapeIdx))
        {
            AttachProjectShape(projShapeIdx);
            return;
        }

        if (action.StartsWith("shape-open-project:", StringComparison.Ordinal) &&
            int.TryParse(action["shape-open-project:".Length..], CultureInfo.InvariantCulture, out int openShapeIdx))
        {
            OpenProjectShapeInStudio(openShapeIdx);
            return;
        }

        if (action.StartsWith("project-open-scene:", StringComparison.Ordinal))
        {
            OpenProjectScene(action["project-open-scene:".Length..]);
            return;
        }

        if (action.StartsWith("assign-action:", StringComparison.Ordinal))
        {
            AssignActionToSelectedNode(action["assign-action:".Length..]);
            return;
        }

        if (action.StartsWith("action-select:", StringComparison.Ordinal))
        {
            selectedActionKey = action["action-select:".Length..];
            return;
        }

        if (action.StartsWith("action-delete:", StringComparison.Ordinal))
        {
            DeleteActionDefinition(action["action-delete:".Length..]);
            return;
        }

        if (action.StartsWith("action-arg-type:", StringComparison.Ordinal))
        {
            newActionArgTypeInput = action["action-arg-type:".Length..];
            editing.SyncValue("action-arg-type", newActionArgTypeInput);
            return;
        }

        if (action.StartsWith("action-remove-arg:", StringComparison.Ordinal) &&
            int.TryParse(action["action-remove-arg:".Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int removeArgIdx))
        {
            RemoveArgumentFromSelectedAction(removeArgIdx);
            return;
        }

        if (action.StartsWith("project-bind-model:", StringComparison.Ordinal))
        {
            BindProjectModel(action["project-bind-model:".Length..]);
            return;
        }

        if (action.StartsWith("project-bind-prop:", StringComparison.Ordinal))
        {
            BindSelectedNodeToModelProperty(action["project-bind-prop:".Length..]);
            return;
        }

        if (action.StartsWith("project-bind-repeat:", StringComparison.Ordinal))
        {
            BindSelectedNodeToCollection(action["project-bind-repeat:".Length..]);
            return;
        }

        if (action.StartsWith("project-sample-cycle:", StringComparison.Ordinal))
        {
            CycleModelSampleProperty(action["project-sample-cycle:".Length..]);
            return;
        }

        if (action == "artboard-swap")
        {
            document = SceneDocumentMutations.UpdateArtboard(document, document.Artboard.Height, document.Artboard.Width);
            statusMessage = $"Artboard turned to {document.Artboard.Width:0}x{document.Artboard.Height:0}.";
            return;
        }

        if (action == "overflow-toggle")
        {
            previewComposer.ShowOverflow = !previewComposer.ShowOverflow;
            statusMessage = previewComposer.ShowOverflow ? "Overflow outlines on." : "Overflow outlines off.";
            return;
        }

        if (action == "sizes-check")
        {
            CheckArtboardSizes();
            return;
        }

        if (TryActivateSource(action))
        {
            return;
        }

        if (action == "sizes-toggle")
        {
            ToggleDockPanel(DockPanelId.Sizes);
            return;
        }

        if (action.StartsWith("preset:", StringComparison.Ordinal))
        {
            string[] parts = action["preset:".Length..].Split('x');
            if (parts.Length == 2 &&
                InspectorValueParser.TryParseFloat(parts[0], 120, 3840, out float w) &&
                InspectorValueParser.TryParseFloat(parts[1], 80, 2160, out float h))
            {
                document = SceneDocumentMutations.UpdateArtboard(document, w, h);
                statusMessage = $"Artboard resized to {w:0}x{h:0}.";
            }
            return;
        }

        switch (action)
        {
            case "mode-design":
                mode = DesignerMode.Design;
                statusMessage = "Design mode: click canvas elements to select.";
                break;
            case "mode-preview":
                mode = DesignerMode.Preview;
                selectedOverlayId = null;
                statusMessage = "Preview mode: click interactive elements to run state rules.";
                break;
            case "state-reset":
                runtimeState.ResetToInitial(document);
                animationEngine.Reset(document, runtimeState);
                statusMessage = "Preview states and animations reset.";
                break;
            case "anim-play-pause":
                animationEngine.TogglePlayPause(document);
                break;
            case "anim-reset":
                animationEngine.Reset(document, runtimeState);
                break;
            case "anim-loop":
                animationEngine.Loop = !animationEngine.Loop;
                break;
            case "anim-scrub-0":
                animationEngine.SetScrubTime(0.0, document);
                break;
            case "anim-scrub-50":
                animationEngine.SetScrubTime(PreviewAnimationEngine.GetMaxDurationSeconds(document) * 0.5, document);
                break;
            case "anim-scrub-100":
                animationEngine.SetScrubTime(PreviewAnimationEngine.GetMaxDurationSeconds(document), document);
                break;
            case "anim-scrub-back":
                animationEngine.SetScrubTime(animationEngine.ScrubTimeSeconds - 0.05, document);
                break;
            case "anim-scrub-fwd":
                animationEngine.SetScrubTime(animationEngine.ScrubTimeSeconds + 0.05, document);
                break;
            case "anim-add":
                AddSampleAnimationTrack();
                break;
            case "welcome-show":
                showWelcomeScreen = true;
                dockContextMenu = null;
                statusMessage = "Welcome screen.";
                break;
            case "welcome-new-blank":
                NewBlankScene();
                break;
            case "welcome-open-sample":
                OpenStarterSample();
                break;
            case "code-toggle":
                ToggleDockPanel(DockPanelId.Code);
                break;
            case "studio-toggle":
                ToggleDockPanel(DockPanelId.Animation);
                break;
            case "shape-toggle":
                ToggleDockPanel(DockPanelId.Shape);
                break;
            case "toolbox-toggle":
                ToggleDockPanel(DockPanelId.Widgets);
                break;
            case "project-toggle":
                ToggleDockPanel(DockPanelId.Project);
                break;
            case "actions-toggle":
                ToggleDockPanel(DockPanelId.Actions);
                break;
            case "widget-data-toggle":
                ToggleDockPanel(DockPanelId.WidgetData);
                break;
            case "widget-edit-selected":
                OpenSelectedWidgetForEditing();
                break;
            case "widget-save-close":
                SaveAndCloseWidgetEditor();
                break;
            case "widget-close":
                CloseWidgetEditorWithoutSaving();
                break;
            case "widget-root":
                CloseAllWidgetEditorsWithoutSaving();
                break;
            case "widget-save-all":
                SaveAllWidgetsAndReturnToRoot();
                break;
            case "action-create":
                CreateActionDefinition(newActionNameInput, assignToSelected: false);
                break;
            case "action-quick-create":
                CreateActionDefinition(actionSearchQuery, assignToSelected: true);
                break;
            case "action-add-arg":
                AddArgumentToSelectedAction();
                break;
            case "code-toggle-target-kind":
                document = document with
                {
                    TargetKind = document.TargetKind == ViewTargetKind.Window
                        ? ViewTargetKind.Scene
                        : ViewTargetKind.Window
                };
                isDirty = true;
                history.Record(document, selectedNodePath);
                statusMessage = $"Codegen target set to {(document.TargetKind == ViewTargetKind.Window ? "WindowsUiWindow" : "Scene class")}.";
                break;
            case "project-refresh":
                RefreshProject();
                break;
            case "project-save":
                SaveActiveSceneToProject();
                break;
            case "project-toggle-mode":
                writeBackMode = writeBackMode == ProjectWriteBackMode.PartialDesignerSplit
                    ? ProjectWriteBackMode.DirectAstRewrite
                    : ProjectWriteBackMode.PartialDesignerSplit;
                statusMessage = $"Project write-back mode: {(writeBackMode == ProjectWriteBackMode.PartialDesignerSplit ? "Partial .Designer.cs + JSON" : "Direct C# AST Rewrite")}.";
                break;
            case "project-toggle-watch":
                autoWatchProject = !autoWatchProject;
                SyncProjectWatcher();
                statusMessage = $"Project file watcher {(autoWatchProject ? "enabled" : "disabled")}.";
                break;
            case "project-toggle-live":
                liveAssemblyPreviewEnabled = !liveAssemblyPreviewEnabled;
                if (liveAssemblyPreviewEnabled && projectWorkspace is not null)
                {
                    liveAssemblyHost.LoadFromWorkspace(projectWorkspace);
                }
                else
                {
                    liveAssemblyHost.Unload();
                }
                statusMessage = liveAssemblyPreviewEnabled
                    ? (liveAssemblyHost.IsLoaded ? "Live compiled widget/shape preview enabled." : (liveAssemblyHost.LastError ?? "Live preview enabled (build project to load DLL)."))
                    : "Live compiled preview disabled (using static placeholders).";
                break;
            case "project-new-scene":
                CreateNewProjectScene();
                break;
            case "project-new-window":
                CreateNewProjectWindow();
                break;
            case "project-new-shape":
                CreateNewProjectShape();
                break;
            case "project-new-anim":
                CreateNewProjectAnimation();
                break;
            case "shape-add-star":
                AddShapePreset(ShapePresets.CreateStarBadge(MakeUniqueShapeId("star-badge")));
                break;
            case "shape-add-wave":
                AddShapePreset(ShapePresets.CreateWaveRibbon(MakeUniqueShapeId("wave-ribbon")));
                break;
            case "shape-add-circle":
                AddShapePreset(ShapePresets.CreateCircleGlyph(MakeUniqueShapeId("circle-glyph")));
                break;
            case "shape-tool-move":
                shapeStudio.ActiveTool = ShapeToolKind.SelectMove;
                statusMessage = "Shape tool: Move/Select handles.";
                break;
            case "shape-tool-point":
                shapeStudio.ActiveTool = ShapeToolKind.AddPoint;
                statusMessage = "Shape tool: Click canvas to add line vertices.";
                break;
            case "shape-tool-curve":
                shapeStudio.ActiveTool = ShapeToolKind.AddCurve;
                statusMessage = "Shape tool: Click canvas to add curve segments.";
                break;
            case "shape-tool-ellipse":
                shapeStudio.ActiveTool = ShapeToolKind.AddEllipse;
                statusMessage = "Shape tool: Click canvas to place an ellipse layer.";
                break;
            case "shape-toggle-snap":
                shapeStudio.SnapToGrid = !shapeStudio.SnapToGrid;
                statusMessage = $"Shape grid snap {(shapeStudio.SnapToGrid ? "ON" : "OFF")}.";
                break;
            case "shape-toggle-closed":
                MutateSelectedShapeLayer(layer => layer with { IsClosed = !layer.IsClosed }, "Toggled path closed/open.");
                break;
            case "shape-seg-line":
                ConvertSelectedShapeSegment(ShapeSegmentKind.Line);
                break;
            case "shape-seg-quad":
                ConvertSelectedShapeSegment(ShapeSegmentKind.QuadraticBezier);
                break;
            case "shape-seg-cubic":
                ConvertSelectedShapeSegment(ShapeSegmentKind.CubicBezier);
                break;
            case "shape-seg-arc":
                ConvertSelectedShapeSegment(ShapeSegmentKind.Arc);
                break;
            case "shape-attach-node":
                AttachSelectedShapeToNode();
                break;
            case "shape-detach-node":
                DetachShapeFromSelectedNode();
                break;
            case "shape-copy-cs":
                CopySelectedShapeAspectCode();
                break;
            case "studio-cycle-easing":
                CycleSelectedTrackEasing();
                break;
            case "studio-toggle-keyframes":
                ToggleSelectedTrackKeyframes();
                break;
            case "studio-kf-add":
                AddKeyframeToSelectedTrack();
                break;
            case "studio-kf-del":
                RemoveSelectedKeyframe();
                break;
            case "studio-kf-ease":
                CycleSelectedKeyframeEasing();
                break;
            case "studio-add-surface":
                AddSampleSurfaceAnimation();
                break;
            case "edit-undo":
                Undo();
                break;
            case "edit-redo":
                Redo();
                break;
            case "zoom-in":
                CanvasZoomBy(1.15f);
                statusMessage = $"Zoom: {(int)MathF.Round(CanvasZoom * 100f)}%";
                break;
            case "zoom-out":
                CanvasZoomBy(1f / 1.15f);
                statusMessage = $"Zoom: {(int)MathF.Round(CanvasZoom * 100f)}%";
                break;
            case "zoom-reset" or "zoom-fit" when ShowStyleStudio:
                // The gallery is laid out at the viewport's width, so 100% is also the whole of it in view.
                styleGallery.ResetView();
                statusMessage = "Style gallery back to 100%.";
                break;
            case "zoom-reset":
                previewComposer.ResetView();
                statusMessage = "Canvas view reset to 100%.";
                break;
            case "zoom-fit":
                previewComposer.ResetView();
                previewComposer.FitIfLarger(previewComposer.LastViewportBounds, document.Artboard);
                statusMessage = $"Zoom: {(int)MathF.Round(previewComposer.Zoom * 100f)}%, the whole artboard in view.";
                break;
            case "tree-toggle-all":
                ToggleCollapseAll();
                break;
            case "prop-toggle-editable":
                MutateSelected(n => n with
                {
                    EditableText = n.EditableText is null ? new EditableTextSpec() : null
                });
                break;
            case "prop-toggle-image":
                MutateSelected(n => n with
                {
                    Image = n.Image is null ? new ImageSpec() : null
                });
                break;
            case "prop-add-hover":
                MutateSelected(n =>
                {
                    var hoverBg = new BackgroundSpec(new DrawColorSpec(0.24f, 0.44f, 0.78f), n.Background?.Radius ?? 6f);
                    var hoverOverride = new NodeStateOverride(new StateCondition(PreviewRuntimeState.HoverStateName, "true"), Background: hoverBg);
                    return n with { Overrides = [.. n.Overrides, hoverOverride] };
                });
                break;
            case "prop-add-press":
                MutateSelected(n =>
                {
                    var pressBg = new BackgroundSpec(new DrawColorSpec(0.12f, 0.24f, 0.48f), n.Background?.Radius ?? 6f);
                    var pressOverride = new NodeStateOverride(new StateCondition(PreviewRuntimeState.PressedStateName, "true"), Background: pressBg);
                    return n with { Overrides = [.. n.Overrides, pressOverride] };
                });
                break;
            case "code-toggle-wrapper":
                includeWindowWrapper = !includeWindowWrapper;
                break;
            case "code-toggle-partial":
                usePartialSplit = !usePartialSplit;
                break;
            case "code-copy":
                CopyGeneratedCode();
                break;
            case "state-add-bool":
                AddBoolState();
                break;
            case "overlay-add":
                AddAnchoredOverlay();
                break;
            case "node-add-child":
                ApplyMutation(SceneDocumentMutations.AddChild(document, selectedNodePath));
                break;
            case "node-add-sibling":
                if (selectedNodePath is not null)
                {
                    ApplyMutation(SceneDocumentMutations.AddSibling(document, selectedNodePath));
                }
                else
                {
                    ApplyMutation(SceneDocumentMutations.AddChild(document, null));
                }
                break;
            case "node-duplicate":
                if (selectedNodePath is not null)
                {
                    ApplyMutation(SceneDocumentMutations.DuplicateSubtree(document, selectedNodePath));
                }
                break;
            case "node-move-up":
                if (selectedNodePath is not null)
                {
                    ApplyMutation(SceneDocumentMutations.MoveUp(document, selectedNodePath));
                }
                break;
            case "node-move-down":
                if (selectedNodePath is not null)
                {
                    ApplyMutation(SceneDocumentMutations.MoveDown(document, selectedNodePath));
                }
                break;
            case "node-delete":
                if (selectedNodePath is not null)
                {
                    ApplyMutation(SceneDocumentMutations.DeleteNode(document, selectedNodePath));
                }
                break;
            case "prop-toggle-dir":
                MutateSelected(n => n with
                {
                    Layout = n.Layout with
                    {
                        Direction = n.Layout.Direction == ElementDirection.Column
                            ? ElementDirection.Row
                            : ElementDirection.Column
                    }
                });
                break;
            case "prop-cycle-w":
                MutateSelected(n => n with
                {
                    Layout = n.Layout with { Width = CycleSizeMode(n.Layout.Width, 120f) }
                });
                break;
            case "prop-cycle-h":
                MutateSelected(n => n with
                {
                    Layout = n.Layout with { Height = CycleSizeMode(n.Layout.Height, 40f) }
                });
                break;
            case "prop-cycle-alignx":
                MutateSelected(n => n with { Layout = n.Layout with { AlignX = CycleAlign(n.Layout.AlignX) } });
                break;
            case "prop-cycle-aligny":
                MutateSelected(n => n with { Layout = n.Layout with { AlignY = CycleAlign(n.Layout.AlignY) } });
                break;
            case "prop-toggle-wshrink":
                MutateSelected(n => n with
                {
                    Layout = n.Layout with { Width = n.Layout.Width with { Shrink = !n.Layout.Width.Shrink } }
                });
                break;
            case "prop-toggle-sides":
                MutateSelected(n => n with
                {
                    Layout = n.Layout with
                    {
                        Sides = n.Layout.Sides is null
                            ? new PaddingSpec(n.Layout.Padding, n.Layout.Padding, n.Layout.Padding, n.Layout.Padding)
                            : null
                    }
                });
                break;
            case "prop-toggle-bg":
                MutateSelected(n => n with
                {
                    Background = n.Background is null
                        ? new BackgroundSpec(new DrawColorSpec(0.14f, 0.18f, 0.27f), 6f)
                        : null
                });
                break;
            case "prop-toggle-border":
                MutateSelected(n => n with
                {
                    Border = n.Border is null
                        ? new BorderSpec(new DrawColorSpec(0.30f, 0.38f, 0.54f), 1f, 6f)
                        : null
                });
                break;
            case "prop-toggle-text":
                MutateSelected(n => n with
                {
                    Text = n.Text is null
                        ? new TextSpec("Label", "Segoe UI", 13f, 400, new DrawColorSpec(0.93f, 0.95f, 0.99f))
                        : null
                });
                break;
            case "prop-toggle-wrap":
                MutateSelected(n => n.Text is null
                    ? n
                    : n with { Text = n.Text with { Wrap = !n.Text.Wrap } });
                break;
            case "prop-toggle-interaction":
                MutateSelected(n => n with
                {
                    Interaction = n.Interaction is null
                        ? new InteractionSpec("click-action", 6f)
                        : null
                });
                break;
        }
    }

    public void AdvanceAnimations(double elapsedSeconds, double deltaSeconds = 0.0)
    {
        if (double.IsFinite(elapsedSeconds) && elapsedSeconds >= lastInputTimeSeconds)
        {
            lastInputTimeSeconds = elapsedSeconds;
        }

        animationEngine.Advance(document, elapsedSeconds, deltaSeconds);
        AdvanceSourceCheck(elapsedSeconds);
        AdvancePanelScrolls(elapsedSeconds);
        AdvanceButtonFlash();
        AdvanceNotices();
    }

    public void Dispose()
    {
        projectFileWatcher?.Dispose();
        projectFileWatcher = null;
        liveAssemblyHost.Dispose();
        previewComposer.Dispose();
    }

    private void ApplyMutation(MutationResult result)
    {
        if (!result.Succeeded)
        {
            statusMessage = result.Error;
            return;
        }

        selectedNodePath = result.SelectedPath;
        CommitDocument(result.Document);
        statusMessage = null;
    }

    private void CommitDocument(SceneDocument next)
    {
        history.Record(next, selectedNodePath);
        document = next;
        isDirty = true;
    }

    internal bool Undo()
    {
        if (!history.TryUndo(out DocumentHistoryEntry previous))
        {
            statusMessage = "Nothing to undo.";
            return false;
        }

        document = previous.Document;
        selectedNodePath = previous.SelectedPath;
        isDirty = true;
        runtimeState.SyncWithDocument(document);
        if (selectedNodePath is not null && SceneDocumentMutations.FindNodeByPath(document, selectedNodePath) is null)
        {
            selectedNodePath = document.RootNodes.Count > 0 ? SceneDocumentMutations.GetSegment(document.RootNodes[0], 0) : null;
        }
        statusMessage = "Undid last change.";
        return true;
    }

    internal bool Redo()
    {
        if (!history.TryRedo(out DocumentHistoryEntry next))
        {
            statusMessage = "Nothing to redo.";
            return false;
        }

        document = next.Document;
        selectedNodePath = next.SelectedPath;
        isDirty = true;
        runtimeState.SyncWithDocument(document);
        statusMessage = "Redid change.";
        return true;
    }

    private void SelectPreviewHit(PreviewHitResult hit)
    {
        selectedNodePath = hit.IsOverlay ? selectedNodePath : hit.ElementPath;
        selectedOverlayId = hit.IsOverlay ? hit.OverlayId : null;
        statusMessage = hit.IsOverlay
            ? $"Selected overlay '{hit.OverlayId}'."
            : $"Selected '{hit.ElementPath}'.";
    }

    private bool HandleShortcutKey(UiInputEvent input)
    {
        if (input.Key is null)
        {
            return false;
        }

        if (input.Control && input.Key == UiKey.Z)
        {
            return input.Shift ? Redo() : Undo();
        }

        if (input.Control && input.Key == UiKey.Y)
        {
            return Redo();
        }

        if (input.Control && input.Key == UiKey.R)
        {
            previewComposer.ResetView();
            statusMessage = "Canvas view reset to 100%.";
            return true;
        }

        if (input.Control && input.Key == UiKey.P)
        {
            mode = mode == DesignerMode.Design ? DesignerMode.Preview : DesignerMode.Design;
            statusMessage = mode == DesignerMode.Preview ? "Preview mode." : "Design mode.";
            return true;
        }

        if (!input.Control && !input.Alt && input.Key == UiKey.Delete && selectedNodePath is not null)
        {
            ApplyMutation(SceneDocumentMutations.DeleteNode(document, selectedNodePath));
            return true;
        }

        if (!input.Control && !input.Alt && input.Key == UiKey.Space)
        {
            animationEngine.TogglePlayPause(document);
            return true;
        }

        return false;
    }

    private void ToggleCollapseAll()
    {
        if (collapsedPaths.Count > 0)
        {
            collapsedPaths.Clear();
            statusMessage = "Expanded all hierarchy nodes.";
            return;
        }

        CollectCollapsiblePaths(document.RootNodes, string.Empty, collapsedPaths);
        statusMessage = "Collapsed all parent nodes.";
    }

    private static void CollectCollapsiblePaths(IReadOnlyList<SceneNode> nodes, string parentPath, HashSet<string> target)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            string path = SceneDocumentMutations.CombinePath(parentPath, SceneDocumentMutations.GetSegment(nodes[i], i));
            if (nodes[i].Children.Count > 0)
            {
                target.Add(path);
                CollectCollapsiblePaths(nodes[i].Children, path, target);
            }
        }
    }

    internal void LoadFromFile(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        SceneLoadResult result = SceneJsonSerializer.LoadFromFile(filePath);
        if (!result.Succeeded || result.Document is null)
        {
            Notify(result.Error ?? "Failed to open scene.", isError: true);
            return;
        }

        document = result.Document;
        showWelcomeScreen = false;
        hasOpenScene = true;
        history.Reset(document);
        currentFilePath = filePath;
        codeClassName = document.Name;
        isDirty = false;
        selectedNodePath = document.RootNodes.Count > 0 ? SceneDocumentMutations.GetSegment(document.RootNodes[0], 0) : null;
        selectedOverlayId = null;
        runtimeState.ResetToInitial(document);
        animationEngine.Reset(document, runtimeState);
        Notify($"Opened '{Path.GetFileName(filePath)}'.");
    }

    internal void SaveToFile(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        try
        {
            SceneJsonSerializer.SaveToFile(filePath, document);
            currentFilePath = filePath;
            isDirty = false;
            Notify($"Saved '{Path.GetFileName(filePath)}'.");
        }
        catch (Exception ex)
        {
            Notify($"Save failed: {ex.Message}", isError: true);
        }
    }

    internal GeneratedCodeBundle GenerateCSharpBundle() =>
        CSharpSceneGenerator.GenerateBundle(
            document,
            new CodeGenOptions(
                codeNamespace,
                string.IsNullOrWhiteSpace(codeClassName) ? document.Name : codeClassName,
                includeWindowWrapper,
                usePartialSplit,
                ModelSchema: activeProjectModel,
                EmitAsWindowClass: document.TargetKind == ViewTargetKind.Window));

    internal string GenerateCSharpCode() => GenerateCSharpBundle().PrimaryCode;

    internal void ExportCSharpToFile(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        try
        {
            GeneratedCodeBundle bundle = GenerateCSharpBundle();
            if (!usePartialSplit || bundle.CompanionCode is null || bundle.CompanionFileName is null)
            {
                File.WriteAllText(filePath, bundle.PrimaryCode);
                Notify($"Exported C# to '{Path.GetFileName(filePath)}'.");
                return;
            }

            string dir = Path.GetDirectoryName(filePath) ?? ".";
            string baseName = Path.GetFileNameWithoutExtension(filePath);
            if (baseName.EndsWith(".Designer", StringComparison.OrdinalIgnoreCase))
            {
                baseName = baseName[..^".Designer".Length];
            }

            string designerPath = Path.Combine(dir, $"{baseName}.Designer.cs");
            string companionPath = Path.Combine(dir, $"{baseName}.cs");

            File.WriteAllText(designerPath, bundle.PrimaryCode);
            bool createdCompanion = false;
            if (!File.Exists(companionPath))
            {
                File.WriteAllText(companionPath, bundle.CompanionCode);
                createdCompanion = true;
            }

            Notify(createdCompanion
                ? $"Exported '{Path.GetFileName(designerPath)}' and created '{Path.GetFileName(companionPath)}'."
                : $"Updated '{Path.GetFileName(designerPath)}' (preserved existing '{Path.GetFileName(companionPath)}').");
        }
        catch (Exception ex)
        {
            Notify($"Export failed: {ex.Message}", isError: true);
        }
    }

    private void CopyGeneratedCode()
    {
        string code = GenerateCSharpCode();
        if (clipboard is not null && clipboard.TryWriteText(code))
        {
            statusMessage = "Copied generated C# scene code to clipboard.";
        }
        else
        {
            statusMessage = "Clipboard unavailable.";
        }
    }

    private void MutateSelected(Func<SceneNode, SceneNode> transform)
    {
        if (selectedNodePath is null)
        {
            return;
        }

        ApplyMutation(SceneDocumentMutations.UpdateNode(document, selectedNodePath, transform));
    }

    private void SyncInspectorFields()
    {
        if (ShowStyleStudio)
        {
            SyncStyleFields();
        }

        editing.SyncValue("code-ns", codeNamespace);
        editing.SyncValue("code-class", codeClassName);
        editing.SyncValue(SourceFilterId, sourceFilter);
        editing.SyncValue("action-search", actionSearchQuery);
        editing.SyncValue("new-action-name", newActionNameInput);
        editing.SyncValue("action-arg-name", newActionArgNameInput);
        editing.SyncValue("action-arg-type", newActionArgTypeInput);
        editing.SyncValue("artboard-w", document.Artboard.Width.ToString("0", CultureInfo.InvariantCulture));
        editing.SyncValue("artboard-h", document.Artboard.Height.ToString("0", CultureInfo.InvariantCulture));
        editing.SyncValue("artboard-bg", InspectorValueParser.FormatHexColor(document.Artboard.BackgroundColor));

        SceneNode? selected = SceneDocumentMutations.FindNodeByPath(document, selectedNodePath);
        if (selected is null)
        {
            return;
        }

        editing.SyncValue("node-id", selected.Id ?? string.Empty);
        editing.SyncValue("width-val", ShownSizeValue(selected.Layout.Width));
        editing.SyncValue("height-val", ShownSizeValue(selected.Layout.Height));
        editing.SyncValue("width-min", selected.Layout.Width.Min.ToString("0.##", CultureInfo.InvariantCulture));
        editing.SyncValue("width-max", selected.Layout.Width.Max.ToString("0.##", CultureInfo.InvariantCulture));
        editing.SyncValue("height-min", selected.Layout.Height.Min.ToString("0.##", CultureInfo.InvariantCulture));
        editing.SyncValue("height-max", selected.Layout.Height.Max.ToString("0.##", CultureInfo.InvariantCulture));
        editing.SyncValue("aspect-ratio", selected.Layout.AspectRatio.ToString("0.###", CultureInfo.InvariantCulture));
        if (selected.Layout.Sides is { } sides)
        {
            editing.SyncValue("pad-left", sides.Left.ToString("0.##", CultureInfo.InvariantCulture));
            editing.SyncValue("pad-top", sides.Top.ToString("0.##", CultureInfo.InvariantCulture));
            editing.SyncValue("pad-right", sides.Right.ToString("0.##", CultureInfo.InvariantCulture));
            editing.SyncValue("pad-bottom", sides.Bottom.ToString("0.##", CultureInfo.InvariantCulture));
        }
        editing.SyncValue("padding", selected.Layout.Padding.ToString("0.##", CultureInfo.InvariantCulture));
        editing.SyncValue("gap", selected.Layout.Gap.ToString("0.##", CultureInfo.InvariantCulture));

        if (selected.Background is { } bg)
        {
            editing.SyncValue("bg-color", InspectorValueParser.FormatHexColor(bg.Color));
            editing.SyncValue("bg-radius", bg.Radius.ToString("0.##", CultureInfo.InvariantCulture));
        }

        if (selected.Border is { } border)
        {
            editing.SyncValue("border-color", InspectorValueParser.FormatHexColor(border.Color));
            editing.SyncValue("border-width", border.Width.ToString("0.##", CultureInfo.InvariantCulture));
            editing.SyncValue("border-radius", border.Radius.ToString("0.##", CultureInfo.InvariantCulture));
        }

        if (selected.Text is { } text)
        {
            editing.SyncValue("text-content", text.Content);
            editing.SyncValue("text-binding", selected.TextBindingProperty ?? string.Empty);
            editing.SyncValue("text-font", text.FontFamily);
            editing.SyncValue("text-size", text.FontSize.ToString("0.##", CultureInfo.InvariantCulture));
            editing.SyncValue("text-weight", text.FontWeight.ToString(CultureInfo.InvariantCulture));
            editing.SyncValue("text-color", InspectorValueParser.FormatHexColor(text.Color));
        }

        if (selected.Interaction is { } interaction)
        {
            editing.SyncValue("action", interaction.Action);
            editing.SyncValue("action-radius", interaction.Radius.ToString("0.##", CultureInfo.InvariantCulture));
            ActionDefinitionSpec? matchedAction = FindActionDefinition(interaction.Action);
            if (matchedAction is not null)
            {
                foreach (ActionArgumentSpec arg in matchedAction.EffectiveArguments)
                {
                    string boundVal = interaction.ArgumentBindings is not null &&
                                      interaction.ArgumentBindings.TryGetValue(arg.Name, out string? v)
                        ? v
                        : string.Empty;
                    editing.SyncValue($"action-bind:{arg.Name}", boundVal);
                }
            }
        }

        editing.SyncValue("repeat-collection", selected.Repeat?.CollectionProperty ?? string.Empty);
        editing.SyncValue("repeat-count", (selected.Repeat?.PreviewCount ?? 3).ToString(CultureInfo.InvariantCulture));
        SyncModelSampleEditors();
    }

    private void SyncModelSampleEditors()
    {
        if (activeProjectModel is not null)
        {
            foreach (ProjectModelProperty prop in activeProjectModel.Properties)
            {
                string val = runtimeState.GetModelValue(prop.Name) ?? prop.DefaultSampleValue;
                editing.SyncValue($"model-sample:{prop.Name}", val);
            }
        }

        if (ResolveSelectedWidgetImport(out SceneNode? selectedWidgetNode) is { BoundModel: { Properties.Count: > 0 } widgetModel } &&
            selectedWidgetNode?.Widget is { } widgetSpec)
        {
            foreach (ProjectModelProperty prop in widgetModel.Properties)
            {
                string val = GetEffectiveWidgetMockValue(widgetSpec, prop);
                editing.SyncValue($"widget-mock:{prop.Name}", val);
            }
        }
    }

    internal void ApplyInspectorField(string fieldId, string rawValue)
    {
        if (ApplyStyleField(fieldId, rawValue))
        {
            return;
        }

        switch (fieldId)
        {
            case "code-ns":
                codeNamespace = rawValue;
                return;
            case "code-class":
                codeClassName = rawValue;
                return;
            case SourceFilterId:
                sourceFilter = rawValue;
                return;
            case "artboard-w":
                if (InspectorValueParser.TryParseFloat(rawValue, 120f, 3840f, out float aw))
                {
                    document = SceneDocumentMutations.UpdateArtboard(document, aw, document.Artboard.Height);
                }
                return;
            case "artboard-h":
                if (InspectorValueParser.TryParseFloat(rawValue, 80f, 2160f, out float ah))
                {
                    document = SceneDocumentMutations.UpdateArtboard(document, document.Artboard.Width, ah);
                }
                return;
            case "artboard-bg":
                if (InspectorValueParser.TryParseHexColor(rawValue, out DrawColorSpec abg))
                {
                    document = SceneDocumentMutations.UpdateArtboard(document, document.Artboard.Width, document.Artboard.Height, abg);
                }
                return;
            case "node-id":
                MutateSelected(n => n with { Id = rawValue });
                return;
            case "width-val":
                if (InspectorValueParser.TryParseFloat(rawValue, 0f, 4096f, out float wv))
                {
                    MutateSelected(n => n with { Layout = n.Layout with { Width = SizeValue(n.Layout.Width, wv) } });
                }
                return;
            case "height-val":
                if (InspectorValueParser.TryParseFloat(rawValue, 0f, 4096f, out float hv))
                {
                    MutateSelected(n => n with { Layout = n.Layout with { Height = SizeValue(n.Layout.Height, hv) } });
                }
                return;
            case "width-min" or "width-max" or "height-min" or "height-max":
                if (InspectorValueParser.TryParseFloat(rawValue, 0f, 4096f, out float limit))
                {
                    bool isWidth = fieldId.StartsWith("width", StringComparison.Ordinal);
                    bool isMin = fieldId.EndsWith("min", StringComparison.Ordinal);
                    MutateSelected(n =>
                    {
                        SizeSpec size = isWidth ? n.Layout.Width : n.Layout.Height;
                        size = isMin ? size with { Min = limit } : size with { Max = limit };
                        return n with { Layout = isWidth ? n.Layout with { Width = size } : n.Layout with { Height = size } };
                    });
                }
                return;
            case "aspect-ratio":
                if (InspectorValueParser.TryParseFloat(rawValue, 0f, 100f, out float ratio))
                {
                    MutateSelected(n => n with { Layout = n.Layout with { AspectRatio = ratio } });
                }
                return;
            case "pad-left" or "pad-top" or "pad-right" or "pad-bottom":
                if (InspectorValueParser.TryParseFloat(rawValue, 0f, 512f, out float side))
                {
                    MutateSelected(n =>
                    {
                        PaddingSpec sides = n.Layout.Sides ?? new PaddingSpec(n.Layout.Padding, n.Layout.Padding, n.Layout.Padding, n.Layout.Padding);
                        sides = fieldId switch
                        {
                            "pad-left" => sides with { Left = side },
                            "pad-top" => sides with { Top = side },
                            "pad-right" => sides with { Right = side },
                            _ => sides with { Bottom = side }
                        };
                        return n with { Layout = n.Layout with { Sides = sides } };
                    });
                }
                return;
            case "padding":
                if (InspectorValueParser.TryParseFloat(rawValue, 0f, 512f, out float pad))
                {
                    MutateSelected(n => n with { Layout = n.Layout with { Padding = pad } });
                }
                return;
            case "gap":
                if (InspectorValueParser.TryParseFloat(rawValue, 0f, 512f, out float gap))
                {
                    MutateSelected(n => n with { Layout = n.Layout with { Gap = gap } });
                }
                return;
            case "bg-color":
                if (InspectorValueParser.TryParseHexColor(rawValue, out DrawColorSpec bgColor))
                {
                    MutateSelected(n => n.Background is null ? n : n with { Background = n.Background with { Color = bgColor } });
                }
                return;
            case "bg-radius":
                if (InspectorValueParser.TryParseFloat(rawValue, 0f, 256f, out float bgR))
                {
                    MutateSelected(n => n.Background is null ? n : n with { Background = n.Background with { Radius = bgR } });
                }
                return;
            case "border-color":
                if (InspectorValueParser.TryParseHexColor(rawValue, out DrawColorSpec bColor))
                {
                    MutateSelected(n => n.Border is null ? n : n with { Border = n.Border with { Color = bColor } });
                }
                return;
            case "border-width":
                if (InspectorValueParser.TryParseFloat(rawValue, 0f, 32f, out float bw))
                {
                    MutateSelected(n => n.Border is null ? n : n with { Border = n.Border with { Width = bw } });
                }
                return;
            case "border-radius":
                if (InspectorValueParser.TryParseFloat(rawValue, 0f, 256f, out float br))
                {
                    MutateSelected(n => n.Border is null ? n : n with { Border = n.Border with { Radius = br } });
                }
                return;
            case "text-content":
                MutateSelected(n => n.Text is null ? n : n with { Text = n.Text with { Content = rawValue } });
                return;
            case "text-binding":
                MutateSelected(n => n with { TextBindingProperty = string.IsNullOrWhiteSpace(rawValue) ? null : rawValue.Trim() });
                return;
            case "repeat-collection":
                MutateSelected(n => string.IsNullOrWhiteSpace(rawValue)
                    ? n with { Repeat = null }
                    : n with
                    {
                        Repeat = (n.Repeat ?? new RepeaterBindingSpec(rawValue.Trim())) with { CollectionProperty = rawValue.Trim() }
                    });
                return;
            case "repeat-count":
                if (InspectorValueParser.TryParseInt(rawValue, 0, 50, out int repeatCount))
                {
                    MutateSelected(n => n.Repeat is null ? n : n with { Repeat = n.Repeat with { PreviewCount = repeatCount } });
                }
                return;
            case "text-font":
                if (!string.IsNullOrWhiteSpace(rawValue))
                {
                    MutateSelected(n => n.Text is null ? n : n with { Text = n.Text with { FontFamily = rawValue.Trim() } });
                }
                return;
            case "text-size":
                if (InspectorValueParser.TryParseFloat(rawValue, 6f, 144f, out float fs))
                {
                    MutateSelected(n => n.Text is null ? n : n with { Text = n.Text with { FontSize = fs } });
                }
                return;
            case "text-weight":
                if (InspectorValueParser.TryParseInt(rawValue, 100, 900, out int fw))
                {
                    MutateSelected(n => n.Text is null ? n : n with { Text = n.Text with { FontWeight = fw } });
                }
                return;
            case "text-color":
                if (InspectorValueParser.TryParseHexColor(rawValue, out DrawColorSpec tc))
                {
                    MutateSelected(n => n.Text is null ? n : n with { Text = n.Text with { Color = tc } });
                }
                return;
            case "action":
                MutateSelected(n => n.Interaction is null ? n : n with { Interaction = n.Interaction with { Action = rawValue } });
                return;
            case "action-radius":
                if (InspectorValueParser.TryParseFloat(rawValue, 0f, 256f, out float ar))
                {
                    MutateSelected(n => n.Interaction is null ? n : n with { Interaction = n.Interaction with { Radius = ar } });
                }
                return;
            case "action-search":
                actionSearchQuery = rawValue;
                return;
            case "new-action-name":
                newActionNameInput = rawValue;
                return;
            case "action-arg-name":
                newActionArgNameInput = rawValue;
                return;
            case "action-arg-type":
                newActionArgTypeInput = rawValue;
                return;
        }

        if (fieldId.StartsWith("action-bind:", StringComparison.Ordinal))
        {
            string argName = fieldId["action-bind:".Length..];
            MutateSelected(n =>
            {
                if (n.Interaction is null)
                {
                    return n;
                }

                var nextBindings = n.Interaction.ArgumentBindings is not null
                    ? new Dictionary<string, string>(n.Interaction.ArgumentBindings, StringComparer.Ordinal)
                    : new Dictionary<string, string>(StringComparer.Ordinal);
                if (string.IsNullOrWhiteSpace(rawValue))
                {
                    nextBindings.Remove(argName);
                }
                else
                {
                    nextBindings[argName] = rawValue.Trim();
                }

                return n with { Interaction = n.Interaction with { ArgumentBindings = nextBindings } };
            });
            return;
        }

        if (fieldId.StartsWith("model-sample:", StringComparison.Ordinal))
        {
            string propName = fieldId["model-sample:".Length..];
            SetModelSampleValue(propName, rawValue);
            return;
        }

        if (fieldId.StartsWith("widget-mock:", StringComparison.Ordinal))
        {
            string propName = fieldId["widget-mock:".Length..];
            SetSelectedWidgetMockValue(propName, rawValue);
        }
    }

    private void DescribeTopBar(UiBuilder ui, bool isMaximized)
    {
        // On a narrow portrait page (a phone) the bar takes two rows: the scene and the mode on top, the file actions
        // below. Portrait leaves out the app's name and the artboard presets to make room.
        bool twoRows = IsNarrowShell && !showWelcomeScreen;
        using (ui.OpenElement("top-bar", new ElementOptions
        {
            Layout = new ElementLayout(twoRows ? ElementDirection.Column : ElementDirection.Row, Padding: twoRows ? 6 : 8,
                Gap: twoRows ? 6 : 8)
            {
                Width = ElementSize.Grow,
                Height = twoRows ? ElementSize.Fit : ElementSize.Fixed(ControlHeight + 16)
            },
            Background = new ElementBackground(ChromeSurface, 8),
            Border = new ElementBorder(PanelBorder, 1, 8),
            Clip = new ElementClip(Horizontal: true, Vertical: false)
        }))
        {
            if (!twoRows)
            {
                DescribeTopBarRow(ui, isMaximized, fileActions: true);
                return;
            }

            using (ui.OpenElement("top-bar-row-scene", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Gap: 6) { Width = ElementSize.Grow, Height = ElementSize.Fixed(ControlHeight + 2) }
            }))
            {
                DescribeTopBarRow(ui, isMaximized, fileActions: false);
            }

            using (ui.OpenElement("top-bar-row-actions", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Gap: 6) { Width = ElementSize.Grow, Height = ElementSize.Fixed(ControlHeight + 2) }
            }))
            {
                DescribeTopBarFileActions(ui, grow: true);
            }
        }
    }

    private void DescribeTopBarRow(UiBuilder ui, bool isMaximized, bool fileActions)
    {
        if (!showWelcomeScreen)
        {
            DescribeIconButton(ui, "btn-home", DesignerIcon.Home, "Home", "welcome-show", TopBarLabel("Home"));
        }

        using (ui.OpenElement("header-drag", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Padding: 4, Gap: 10)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Grow,
                AlignY = ElementAlign.Center
            },
            Interaction = new ElementInteraction("header-drag")
        }))
        {
            if (!portraitShell || showWelcomeScreen)
            {
                using (ui.OpenElement("app-name", new ElementOptions
                {
                    // Names shorten with an ellipsis before the buttons run out of room.
                    Layout = new ElementLayout { Width = ElementSize.Fit with { Shrink = true }, Height = ElementSize.Fit },
                    Text = new ElementText("ScratchGround Designer", TitleStyle, Foreground)
                })) { }
            }

            if (!showWelcomeScreen)
            {
                string badgeText = IsEditingWidget && ActiveEditedWidget is { } editedWidget
                    ? $"[Widget] {editedWidget.MethodName}({FormatWidgetParams(editedWidget)}){(isDirty ? "*" : string.Empty)}"
                    : portraitShell
                        ? $"{document.Name}{(isDirty ? "*" : string.Empty)}"
                        : $"{document.Name}{(isDirty ? "*" : string.Empty)} ({document.Artboard.Width:0}x{document.Artboard.Height:0})";
                using (ui.OpenElement("scene-badge", new ElementOptions
                {
                    Layout = new ElementLayout { Width = ElementSize.Fit with { Shrink = true }, Height = ElementSize.Fit },
                    Text = new ElementText(badgeText, portraitShell ? TitleStyle : BodyStyle,
                        IsEditingWidget ? AccentBorder : portraitShell ? Foreground : Muted)
                })) { }
            }
        }

        if (!showWelcomeScreen)
        {
            if (fileActions)
            {
                DescribeTopBarFileActions(ui, grow: false);
                DescribeDivider(ui, "div-mode");
            }

            DescribeIconButton(ui, "btn-design", DesignerIcon.Pencil, "Design", "mode-design", TopBarLabel("Design"),
                active: mode == DesignerMode.Design);
            DescribeIconButton(ui, "btn-preview", DesignerIcon.Eye, "Preview", "mode-preview", TopBarLabel("Preview"),
                active: mode == DesignerMode.Preview);
            if (shellSize != UiSizeClass.Compact && !portraitShell)
            {
                DescribeDivider(ui, "div-presets");
                DescribeSmallButton(ui, "preset-640", "640x420", "preset:640x420", 66);
                DescribeSmallButton(ui, "preset-800", "800x600", "preset:800x600", 66);
            }
        }

        DescribeThemeButton(ui);

        // A shell with no window of its own to move, minimise or close (the browser) leaves these out.
        if (windowControls)
        {
            DescribeDivider(ui, "div-window");
            DescribeIconButton(ui, "minimize", DesignerIcon.Minimize, "Minimise", "minimize", quiet: true);
            DescribeIconButton(ui, "maximize", isMaximized ? DesignerIcon.Restore : DesignerIcon.Maximize,
                isMaximized ? "Restore" : "Maximise", "maximize", quiet: true);
            DescribeIconButton(ui, "close", DesignerIcon.Close, "Close", "close", quiet: true);
        }
    }

    // Undo, Redo, Open and Save (or the widget editor's own buttons), then the shell's own actions. With grow, the
    // buttons share a row of their own evenly.
    private void DescribeTopBarFileActions(UiBuilder ui, bool grow)
    {
        float Width(float natural) => grow ? 400 : natural;
        if (IsEditingWidget)
        {
            DescribeSmallButton(ui, "btn-widget-save", "Save & Back", "widget-save-close", Width(86), AccentFill);
            DescribeSmallButton(ui, "btn-widget-back", "Back", "widget-close", Width(44));
            if (widgetEditStack.Count > 1)
            {
                DescribeSmallButton(ui, "btn-widget-root", "Root", "widget-root", Width(44));
            }
        }
        else
        {
            // On a row of their own (a phone) the buttons share it evenly, which leaves room for their names.
            string? Label(string label) => grow ? label : TopBarLabel(label);
            DescribeIconButton(ui, "btn-undo", DesignerIcon.Undo, "Undo", "edit-undo", Label("Undo"), grow: grow);
            DescribeIconButton(ui, "btn-redo", DesignerIcon.Redo, "Redo", "edit-redo", Label("Redo"), grow: grow);
            if (!grow)
            {
                DescribeDivider(ui, "div-file");
            }

            DescribeIconButton(ui, "btn-open", DesignerIcon.Folder, "Open", "file-open", Label("Open"), grow: grow);
            DescribeIconButton(ui, "btn-save", DesignerIcon.Save, "Save", "file-save", Label("Save"), grow: grow);
        }

        // The shell's own actions (the browser's Commit, for one); the shell handles them in its OnActivate.
        foreach (DesignerShellAction shellAction in shellActions)
        {
            if (shellAction.Icon is { } shellIcon)
            {
                DescribeIconButton(ui, "shell-" + shellAction.Action, shellIcon, shellAction.Label, shellAction.Action,
                    grow ? shellAction.Label : TopBarLabel(shellAction.Label), grow: grow);
            }
            else
            {
                DescribeSmallButton(ui, "shell-" + shellAction.Action, shellAction.Label, shellAction.Action,
                    Width(Math.Max(46, shellAction.Label.Length * 7 + 18)));
            }
        }
    }

    private void DescribeWelcomeScreen(UiBuilder ui)
    {
        using (ui.OpenElement("welcome-screen", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, Padding: IsNarrowShell ? 14 : 24, Gap: IsNarrowShell ? 12 : 16)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Grow
            },
            Background = new ElementBackground(ViewportSurface, 8),
            Border = new ElementBorder(PanelBorder, 1, 8)
        }))
        {
            using (ui.OpenElement("welcome-header", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Column, Gap: 4)
                {
                    Width = ElementSize.Grow,
                    Height = portraitShell ? ElementSize.Fit : ElementSize.Fixed(54)
                }
            }))
            {
                using (ui.OpenElement("welcome-title", new ElementOptions
                {
                    Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(26) },
                    Text = new ElementText("Welcome to ScratchGround Designer", TitleStyle, Foreground)
                })) { }

                using (ui.OpenElement("welcome-subtitle", new ElementOptions
                {
                    Layout = new ElementLayout { Width = ElementSize.Grow, Height = portraitShell ? ElementSize.Fit : ElementSize.Fixed(20) },
                    Text = new ElementText(openProjectActions.Count == 0
                        ? "Open a ScratchGround .csproj project, load a saved scene, or start from a clean blank canvas."
                        : "Open a ScratchGround project, load a saved scene, or start from a clean blank canvas.", BodyStyle, Muted,
                        Wrap: portraitShell)
                })) { }
            }

            // In portrait the two cards stack: getting started on top, recent projects below.
            using (ui.OpenElement("welcome-columns", new ElementOptions
            {
                Layout = new ElementLayout(portraitShell ? ElementDirection.Column : ElementDirection.Row, Gap: IsNarrowShell ? 12 : 16)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Grow
                }
            }))
            {
                using (ui.OpenElement("welcome-actions-card", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Column, Padding: 16, Gap: 10)
                    {
                        Width = portraitShell ? ElementSize.Grow : ElementSize.Fixed(320),
                        Height = portraitShell ? ElementSize.Fit : ElementSize.Grow
                    },
                    Background = new ElementBackground(PanelSurface, 8),
                    Border = new ElementBorder(PanelBorder, 1, 8)
                }))
                {
                    using (ui.OpenElement("welcome-start-hdr", new ElementOptions
                    {
                        Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fit },
                        Text = new ElementText("GET STARTED", HeadingStyle, Muted)
                    })) { }

                    if (openProjectActions.Count == 0)
                    {
                        DescribeWelcomeActionButton(ui, "w-open-proj", "Open Project (.csproj)", "project-open", AccentFill, AccentBorder);
                    }
                    else
                    {
                        for (int i = 0; i < openProjectActions.Count; i++)
                        {
                            DesignerShellAction open = openProjectActions[i];
                            DescribeWelcomeActionButton(ui, $"w-open-proj-{i}", open.Label, open.Action,
                                i == 0 ? AccentFill : ButtonSurface, i == 0 ? AccentBorder : ControlBorder);
                        }
                    }

                    DescribeWelcomeActionButton(ui, "w-open-scene", "Open Scene (.sgscene.json)", "file-open", ButtonSurface, ControlBorder);
                    DescribeWelcomeActionButton(ui, "w-new-blank", "New Blank Scene", "welcome-new-blank", ButtonSurface, ControlBorder);
                    DescribeWelcomeActionButton(ui, "w-open-sample", "Open Starter Sample", "welcome-open-sample", ButtonSurface, ControlBorder);

                    using (ui.OpenElement("welcome-tip", new ElementOptions
                    {
                        Layout = portraitShell
                            ? new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fit }
                            : new ElementLayout { Width = ElementSize.Fixed(280), Height = ElementSize.Fixed(44) },
                        Text = new ElementText(portraitShell
                            ? "Tip: the panels share a sheet below the preview. Drag its grip to resize it, or tap the grip to hide it."
                            : "Tip: drag a side panel's edge to resize it, or collapse it for more preview room.", BodyStyle, Muted, Wrap: true)
                    })) { }
                }

                using (ui.OpenElement("welcome-recent-card", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Column, Padding: 16, Gap: 8)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Grow
                    },
                    Background = new ElementBackground(PanelSurface, 8),
                    Border = new ElementBorder(PanelBorder, 1, 8)
                }))
                {
                    using (ui.OpenElement("welcome-recent-hdr", new ElementOptions
                    {
                        Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fit },
                        Text = new ElementText($"RECENT PROJECTS ({recentProjects.Count})", HeadingStyle, Muted)
                    })) { }

                    if (recentProjects.Count == 0)
                    {
                        using (ui.OpenElement("welcome-recent-empty", new ElementOptions
                        {
                            Layout = portraitShell
                                ? new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fit }
                                : new ElementLayout { Width = ElementSize.Fixed(360), Height = ElementSize.Fixed(40) },
                            Text = new ElementText(openProjectActions.Count == 0
                                ? "No recent projects yet. Click 'Open Project (.csproj)' to load a ScratchGround application."
                                : $"No recent projects yet. Use '{openProjectActions[0].Label}' to load a ScratchGround application.",
                                BodyStyle, Muted, Wrap: true)
                        })) { }
                    }
                    else
                    {
                        for (int i = 0; i < recentProjects.Count && i < 8; i++)
                        {
                            RecentProjectEntry entry = recentProjects[i];
                            using (ui.OpenElement($"welcome-recent-row-{i}", new ElementOptions
                            {
                                Layout = new ElementLayout(ElementDirection.Row, Gap: 6)
                                {
                                    Width = ElementSize.Grow,
                                    Height = ElementSize.Fixed(38)
                                }
                            }))
                            {
                                using (ui.OpenElement($"welcome-recent-open-{i}", new ElementOptions
                                {
                                    Layout = new ElementLayout(ElementDirection.Column, Padding: 6, Gap: 2)
                                    {
                                        Width = ElementSize.Grow,
                                        Height = ElementSize.Grow
                                    },
                                    Background = new ElementBackground(ButtonSurface, 6),
                                    Border = new ElementBorder(ControlBorder, 1, 6),
                                    Interaction = new ElementInteraction($"recent-open:{i}", 6)
                                }))
                                {
                                    using (ui.OpenElement("name", new ElementOptions
                                    {
                                        Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(14) },
                                        Text = new ElementText(entry.Name, SmallStyle, Foreground)
                                    })) { }

                                    using (ui.OpenElement("path", new ElementOptions
                                    {
                                        Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(12) },
                                        Text = new ElementText(entry.ProjectPath, MonoStyle, Muted)
                                    })) { }
                                }

                                DescribeIconButton(ui, $"welcome-recent-rm-{i}", DesignerIcon.Close, "Remove from recent projects", $"recent-remove:{i}");
                            }
                        }
                    }
                }
            }
        }
    }

    private void DescribeWelcomeActionButton(
        UiBuilder ui,
        string id,
        string label,
        string action,
        DrawColor fill,
        DrawColor border)
    {
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Padding: 10)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(36)
            },
            Background = new ElementBackground(fill, 6),
            Border = new ElementBorder(border, 1, 6),
            Text = new ElementText(label, BodyStyle, theme.On(fill)),
            Interaction = new ElementInteraction(action, 6)
        })) { }
    }

    private void DescribeWorkspace(UiBuilder ui)
    {
        if (portraitShell)
        {
            DescribePortraitWorkspace(ui);
            return;
        }

        using (ui.OpenElement("workspace", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Grow
            }
        }))
        {
            // Between each side panel and the preview is a handle that resizes the panel when dragged.
            DescribeDockPanel(ui, DockSide.Left);
            DescribeDockResizeHandle(ui, DockSide.Left);
            DescribePreviewPanel(ui);
            DescribeDockResizeHandle(ui, DockSide.Right);
            DescribeDockPanel(ui, DockSide.Right);
        }
    }

    private void DescribeDockPanel(UiBuilder ui, DockSide side)
    {
        IReadOnlyList<DockPanelId> tabs = GetDockPanels(side);
        DockPanelId? active = side == DockSide.Left ? activeLeftPanel : activeRightPanel;
        if (active is null || !tabs.Contains(active.Value))
        {
            active = tabs.Count > 0 ? tabs[0] : null;
        }

        string panelId = side == DockSide.Left ? "left-dock-panel" : "right-dock-panel";
        if (IsDockCollapsed(side))
        {
            DescribeCollapsedDock(ui, side, panelId, tabs, active);
            return;
        }

        using (ui.OpenElement(panelId, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, Padding: 10, Gap: 6)
            {
                Width = ElementSize.Fixed(DockWidth(side)),
                Height = ElementSize.Grow
            },
            Background = new ElementBackground(PanelSurface, 8),
            Border = new ElementBorder(PanelBorder, 1, 8)
        }))
        {
            if (active is { } header)
            {
                DescribeDockPanelHeader(ui, header);
            }

            // The header and the tabs stay put; what is between them scrolls when it's taller than the room.
            StartAtTop(SideScroll(side), active);
            using (ui.OpenElement($"{panelId}-body", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Column, Gap: 6)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Grow
                },
                Clip = SideScroll(side).Clip()
            }))
            {
                if (active is { } activePanel)
                {
                    DescribeDockPanelContent(ui, activePanel);
                }
                else
                {
                    using (ui.OpenElement($"{panelId}-empty", new ElementOptions
                    {
                        Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fit },
                        Text = new ElementText("No panels docked here. Right-click a tab on the other rail to move it here.", BodyStyle, Muted, Wrap: true)
                    })) { }
                }
            }

            DescribeDockRail(ui, side, tabs, active);
        }
    }

    // A collapsed side panel: a narrow strip with an expand button and a short tab for each panel on that side.
    private void DescribeCollapsedDock(UiBuilder ui, DockSide side, string panelId, IReadOnlyList<DockPanelId> tabs,
        DockPanelId? active)
    {
        using (ui.OpenElement(panelId, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, Padding: 4, Gap: 4)
            {
                Width = ElementSize.Fixed(54),
                Height = ElementSize.Grow
            },
            Background = new ElementBackground(PanelSurface, 8),
            Border = new ElementBorder(PanelBorder, 1, 8)
        }))
        {
            DescribeIconButton(ui, $"{panelId}-expand", side == DockSide.Left ? DesignerIcon.ChevronsRight : DesignerIcon.ChevronsLeft,
                "Expand panel", $"dock-expand:{side}", height: 46);
            foreach (DockPanelId tab in tabs)
            {
                DescribeIconButton(ui, $"dock-tab-btn-{tab}", GetDockTabIcon(tab), GetDockTabLabel(tab), $"dock-tab:{tab}",
                    active: active == tab, height: 46);
            }
        }
    }

    // In portrait the button hides the whole sheet rather than one side.
    private void DescribeDockCollapseButton(UiBuilder ui, DockPanelId panel)
    {
        if (portraitShell)
        {
            DescribeIconButton(ui, $"dock-collapse-{panel}", DesignerIcon.ChevronDown, "Hide the panels", SheetToggleAction, quiet: true);
            return;
        }

        DescribeIconButton(ui, $"dock-collapse-{panel}",
            dockPanelSides[panel] == DockSide.Left ? DesignerIcon.ChevronsLeft : DesignerIcon.ChevronsRight,
            "Collapse panel", $"dock-collapse:{dockPanelSides[panel]}", quiet: true);
    }

    private void DescribeDockRail(
        UiBuilder ui,
        DockSide side,
        IReadOnlyList<DockPanelId> tabs,
        DockPanelId? active)
    {
        string railId = side == DockSide.Left ? "left-dock-rail" : "right-dock-rail";
        using (ui.OpenElement(railId, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, Padding: 4, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fit
            },
            Background = new ElementBackground(ChromeSurface, 6),
            Border = new ElementBorder(PanelBorder, 1, 6)
        }))
        {
            if (tabs.Count == 0)
            {
                using (ui.OpenElement($"{railId}-empty", new ElementOptions
                {
                    Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(20) },
                    Text = new ElementText($"{side} Rail (empty)", SmallStyle, Muted)
                })) { }
                return;
            }

            // Tabs are icons, with the open tab's name beside its icon; a wide panel names every tab, five a row.
            bool wide = DockWidth(side) >= WideDockWidth;
            int maxPerRow = wide ? 5 : tabs.Count;
            // The open tab is named only if its name fits beside the other tabs' icons.
            float railRoom = DockWidth(side) - 28 - (tabs.Count - 1) * (ControlHeight + 4);
            bool nameOpenTab = railRoom >= ControlHeight + 44;
            for (int rowStart = 0; rowStart < tabs.Count; rowStart += maxPerRow)
            {
                int rowEnd = Math.Min(tabs.Count, rowStart + maxPerRow);
                using (ui.OpenElement($"{railId}-row-{rowStart}", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Fixed(ControlHeight)
                    }
                }))
                {
                    for (int i = rowStart; i < rowEnd; i++)
                    {
                        DockPanelId tab = tabs[i];
                        bool isActive = active == tab;
                        DescribeIconButton(ui, $"dock-tab-btn-{tab}", GetDockTabIcon(tab), GetDockTabLabel(tab), $"dock-tab:{tab}",
                            wide || (isActive && nameOpenTab) ? GetDockTabLabel(tab) : null, active: isActive,
                            grow: wide || (isActive && nameOpenTab));
                    }
                }
            }
        }
    }

    // A panel's name, with its own header buttons and the one that collapses the panel. Beside the canvas it stays above
    // the scrolling body; in the portrait sheet, where room is short, it scrolls with it.
    private void DescribeDockPanelHeader(UiBuilder ui, DockPanelId panel)
    {
        using (ui.OpenElement($"dock-hdr-row-{panel}", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight),
                AlignY = ElementAlign.Center
            }
        }))
        {
            DescribeHeading(ui, $"dock-hdr-{panel}", GetDockPanelHeaderTitle(panel));
            if (panel == DockPanelId.Hierarchy)
            {
                DescribeIconButton(ui, "btn-fold-all", collapsedPaths.Count > 0 ? DesignerIcon.ExpandAll : DesignerIcon.CollapseAll,
                    collapsedPaths.Count > 0 ? "Expand all" : "Collapse all", "tree-toggle-all", quiet: true);
            }

            DescribeDockCollapseButton(ui, panel);
        }
    }

    // The width a panel has to describe itself in, for rows that name their icons only when there's room.
    private float PanelRoom(DockPanelId panel) => portraitShell ? SheetWidth : DockWidth(dockPanelSides[panel]);

    // A section's name. In a row with buttons it takes the spare width and sits level with them (the row centres it).
    private void DescribeHeading(UiBuilder ui, string id, string text, DrawColor? color = null)
    {
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fit },
            Text = new ElementText(text, HeadingStyle, color ?? Muted)
        })) { }
    }

    private void DescribeDockPanelContent(UiBuilder ui, DockPanelId panel)
    {
        // Rows of buttons share the panel's width.
        fillPanelRows = true;
        try
        {
            DescribeDockPanelBody(ui, panel);
        }
        finally
        {
            fillPanelRows = false;
        }
    }

    private void DescribeDockPanelBody(UiBuilder ui, DockPanelId panel)
    {
        if (panel == DockPanelId.Hierarchy)
        {
            DescribeHierarchyPanel(ui);
            return;
        }

        switch (panel)
        {
            case DockPanelId.Inspector:
                DescribeInspectorBody(ui);
                break;
            case DockPanelId.Code:
                DescribeCodeExportPanel(ui);
                break;
            case DockPanelId.Animation:
                DescribeAnimationStudioPanel(ui);
                break;
            case DockPanelId.Shape:
                DescribeShapeStudioPanel(ui);
                break;
            case DockPanelId.Widgets:
                DescribeToolboxPanel(ui);
                break;
            case DockPanelId.Project:
                DescribeProjectPanel(ui);
                break;
            case DockPanelId.Actions:
                DescribeActionsPanel(ui);
                break;
            case DockPanelId.WidgetData:
                DescribeWidgetDataPanel(ui);
                break;
            case DockPanelId.Sizes:
                DescribeSizesPanel(ui);
                break;
            case DockPanelId.Style:
                DescribeStyleStudioPanel(ui);
                break;
            case DockPanelId.Source:
                DescribeSourcePanel(ui);
                break;
        }
    }

    private void DescribeHierarchyPanel(UiBuilder ui)
    {
        using (ui.OpenElement("hierarchy-panel", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, Gap: 6)
            {
                Width = ElementSize.Grow,
                // The panel's body scrolls, so the tree takes its own height.
                Height = ElementSize.Fit
            }
        }))
        {
            using (ui.OpenElement("hierarchy-actions", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(ControlHeight)
                }
            }))
            {
                // Icons first; names beside them as the panel widens.
                float room = PanelRoom(DockPanelId.Hierarchy);
                string? Name(string name, float from) => room >= from ? name : null;
                DescribeIconButton(ui, "btn-add-child", DesignerIcon.AddChild, "Add child", "node-add-child", Name("Child", 300), grow: true);
                DescribeIconButton(ui, "btn-add-sib", DesignerIcon.AddSibling, "Add sibling", "node-add-sibling", Name("Sibling", 300), grow: true);
                DescribeIconButton(ui, "btn-dup", DesignerIcon.Copy, "Duplicate", "node-duplicate", Name("Duplicate", WideDockWidth), grow: true);
                DescribeIconButton(ui, "btn-up", DesignerIcon.ArrowUp, "Move up", "node-move-up", Name("Up", WideDockWidth), grow: true);
                DescribeIconButton(ui, "btn-dn", DesignerIcon.ArrowDown, "Move down", "node-move-down", Name("Down", WideDockWidth), grow: true);
                DescribeIconButton(ui, "btn-del", DesignerIcon.Trash, "Delete", "node-delete", Name("Delete", WideDockWidth),
                    fill: DangerSurface, grow: true);
            }

            using (ui.OpenElement("template-actions", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(ControlHeight)
                }
            }))
            {
                DescribeSmallButton(ui, "tpl-btn", "Button", "tpl:Button", 64, name: "Add a button");
                DescribeSmallButton(ui, "tpl-card", "Card", "tpl:Card", 52, name: "Add a card");
                DescribeSmallButton(ui, "tpl-bar", "Toolbar", "tpl:Toolbar", 68, name: "Add a toolbar");
                DescribeSmallButton(ui, "tpl-dd", "Menu", "tpl:DropdownOverlay", 56, name: "Add a dropdown menu");
                DescribeSmallButton(ui, "tpl-mod", "Modal", "tpl:ModalOverlay", 60, name: "Add a modal");
            }

            List<HierarchyTreeEntry> visibleRows = [];
            CollectVisibleHierarchyRows(document.RootNodes, string.Empty, 0, [], visibleRows);
            visibleHierarchyRowInfos.Clear();
            for (int r = 0; r < visibleRows.Count; r++)
            {
                HierarchyTreeEntry row = visibleRows[r];
                string rowContainerId = $"tree-row-{r}";
                visibleHierarchyRowInfos.Add(new VisibleHierarchyRowInfo(
                    row.Path,
                    rowContainerId,
                    row.Depth,
                    row.IsLastSibling,
                    row.AncestorHasNextSibling));
                DescribeHierarchyRow(ui, row.Node, row.Path, row.SiblingIndex, row.Depth, rowContainerId);
            }

            DescribeStatesAndOverlaysSection(ui);
        }
    }

    private void DescribeStatesAndOverlaysSection(UiBuilder ui)
    {
        using (ui.OpenElement("states-header-row", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight),
                AlignY = ElementAlign.Center
            }
        }))
        {
            DescribeHeading(ui, "states-title", "STATES");

            DescribeIconButton(ui, "btn-add-state", DesignerIcon.Plus, "Add a true/false state", "state-add-bool", "Bool");
            DescribeIconButton(ui, "btn-reset-state", DesignerIcon.Restart, "Reset states", "state-reset");
        }

        for (int i = 0; i < document.States.Count; i++)
        {
            SceneStateVariable state = document.States[i];
            string val = runtimeState.GetValue(state.Name) ?? state.InitialValue;
            using (ui.OpenElement($"state-row-{i}", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Padding: RowTextInset)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(ControlHeight)
                },
                Text = new ElementText($"{state.Name} = {val}", MonoStyle, Foreground),
                Interaction = new ElementInteraction($"toggle-state:{state.Name}", 5),
                PaintAspects = [TextButtonName]
            })) { }
        }

        using (ui.OpenElement("overlays-header-row", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight),
                AlignY = ElementAlign.Center
            }
        }))
        {
            DescribeHeading(ui, "overlays-title", "OVERLAYS");

            DescribeIconButton(ui, "btn-add-overlay", DesignerIcon.Plus, "Add a popup", "overlay-add", "Popup");
        }

        for (int i = 0; i < document.Overlays.Count; i++)
        {
            SceneOverlay overlay = document.Overlays[i];
            bool active = string.Equals(selectedOverlayId, overlay.Id, StringComparison.Ordinal) ||
                          runtimeState.IsOverlayVisible(overlay);
            using (ui.OpenElement($"overlay-row-{i}", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Padding: RowTextInset)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(ControlHeight)
                },
                Background = active ? new ElementBackground(AccentFill, 5) : null,
                Border = active ? new ElementBorder(AccentBorder, 1, 5) : null,
                Text = new ElementText($"{overlay.Id} -> {overlay.Anchor.TargetNodeId ?? "fixed"}", MonoStyle, active ? OnAccent : Foreground),
                Interaction = new ElementInteraction($"select-overlay:{overlay.Id}", 5),
                PaintAspects = [TextButtonName]
            })) { }
        }
    }

    private void AddBoolState()
    {
        int index = document.States.Count + 1;
        string name = $"flag{index}";
        while (document.States.Any(s => string.Equals(s.Name, name, StringComparison.Ordinal)))
        {
            index++;
            name = $"flag{index}";
        }

        document = document with
        {
            States = [.. document.States, new SceneStateVariable(name, StateValueKind.Bool, "false", ["false", "true"])]
        };
        runtimeState.SyncWithDocument(document);
        statusMessage = $"Added boolean state '{name}'.";
    }

    private void AddAnchoredOverlay()
    {
        int index = document.Overlays.Count + 1;
        string id = $"popup-{index}";
        SceneNode? selected = SceneDocumentMutations.FindNodeByPath(document, selectedNodePath);
        string? anchorId = selected?.Id;
        SceneOverlay overlay = new(
            id,
            new OverlayAnchor(anchorId, OverlayEdge.BottomLeft, 0f, 6f),
            VisibleWhen: null,
            new SceneNode
            {
                Id = $"{id}-root",
                Layout = new LayoutSpec
                {
                    Direction = ElementDirection.Column,
                    Width = SizeSpec.Fixed(150),
                    Height = SizeSpec.Fixed(48),
                    Padding = 8
                },
                Background = new BackgroundSpec(new DrawColorSpec(0.12f, 0.16f, 0.25f, 0.98f), 8),
                Border = new BorderSpec(new DrawColorSpec(0.35f, 0.52f, 0.82f), 1, 8),
                Text = new TextSpec("Anchored Popup", "Segoe UI", 12, 600, new DrawColorSpec(0.95f, 0.97f, 1f))
            });

        document = document with { Overlays = [.. document.Overlays, overlay] };
        selectedOverlayId = id;
        statusMessage = $"Added overlay '{id}'.";
    }

    private void CollectVisibleHierarchyRows(
        IReadOnlyList<SceneNode> nodes,
        string parentPath,
        int depth,
        bool[] ancestorHasNextSibling,
        List<HierarchyTreeEntry> rows)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            SceneNode node = nodes[i];
            string segment = SceneDocumentMutations.GetSegment(node, i);
            string path = SceneDocumentMutations.CombinePath(parentPath, segment);
            bool isLastSibling = i == nodes.Count - 1;
            rows.Add(new HierarchyTreeEntry(node, path, i, depth, isLastSibling, ancestorHasNextSibling));
            if (node.Children.Count > 0 && !collapsedPaths.Contains(path))
            {
                bool[] nextAncestors = new bool[depth + 1];
                Array.Copy(ancestorHasNextSibling, nextAncestors, ancestorHasNextSibling.Length);
                nextAncestors[depth] = !isLastSibling;
                CollectVisibleHierarchyRows(node.Children, path, depth + 1, nextAncestors, rows);
            }
        }
    }

    private void DescribeHierarchyRow(
        UiBuilder ui,
        SceneNode node,
        string path,
        int siblingIndex,
        int depth,
        string rowContainerId)
    {
        bool isSelected = string.Equals(path, selectedNodePath, StringComparison.Ordinal);
        bool isDragged = isDraggingHierarchyNode && string.Equals(path, dragCurrentPath, StringComparison.Ordinal);
        bool hasChildren = node.Children.Count > 0;
        bool isCollapsed = collapsedPaths.Contains(path);
        string label = string.IsNullOrWhiteSpace(node.Id) ? $"<node {siblingIndex}>" : node.Id;
        float indentWidth = depth > 0 ? MathF.Min(depth * HierarchyIndentStep, MaxHierarchyIndentWidth) : 0f;

        using (ui.OpenElement(rowContainerId, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight)
            }
        }))
        {
            if (indentWidth > 0f)
            {
                using (ui.OpenElement("indent", new ElementOptions
                {
                    Layout = new ElementLayout
                    {
                        Width = ElementSize.Fixed(indentWidth),
                        Height = ElementSize.Grow
                    }
                })) { }
            }

            if (hasChildren)
            {
                DescribeIconButton(ui, "fold", isCollapsed ? DesignerIcon.ChevronRight : DesignerIcon.ChevronDown,
                    isCollapsed ? "Expand" : "Collapse", $"toggle-collapse:{path}", quiet: true);
            }

            DrawColor rowBg = isDragged
                ? (isDragOutsideHierarchy ? DangerSurface : AccentFill)
                : (isSelected ? AccentFill : ButtonSurface);
            ElementBorder? rowBorder = isDragged
                ? new ElementBorder(isDragOutsideHierarchy ? theme.DragCancelBorder : theme.DragBorder, 1.5f, 5)
                : (isSelected ? new ElementBorder(AccentBorder, 1, 5) : null);

            using (ui.OpenElement("row-btn", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Padding: RowTextInset)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Grow
                },
                // A list row has no box of its own: only the selected or dragged row is filled.
                Background = isDragged || isSelected ? new ElementBackground(rowBg, 5) : null,
                Border = rowBorder,
                Text = new ElementText(label, BodyStyle, isDragged || isSelected ? theme.On(rowBg) : Foreground),
                Interaction = new ElementInteraction($"select-node:{path}", 5),
                PaintAspects = [TextButtonName]
            })) { }

            if (node.Widget is not null)
            {
                DescribeIconButton(ui, "edit-into", DesignerIcon.ArrowRight, "Edit inside this widget", $"widget-edit-node:{path}",
                    fill: AccentFill);
            }
        }
    }

    private void DescribePreviewPanel(UiBuilder ui)
    {
        using (ui.OpenElement("center-column", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, Gap: 6)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Grow
            }
        }))
        {
            if (ShowSourceEditor)
            {
                DescribeSourceEditor(ui);
                return;
            }

            if (IsEditingWidget)
            {
                DescribeWidgetBreadcrumbBar(ui);
            }

            using (ui.OpenElement(PreviewComposer.ViewportElementId, new ElementOptions
            {
                Layout = !hasOpenScene && !ShowShapeStudio
                    ? new ElementLayout(ElementDirection.Column, Padding: 24, Gap: 8)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Grow
                    }
                    : new ElementLayout
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Grow
                    },
                Background = new ElementBackground(ViewportSurface, 8),
                Border = new ElementBorder(PanelBorder, 1, 8),
                Interaction = new ElementInteraction(PreviewComposer.ViewportElementId, 8)
            }))
            {
                if (!hasOpenScene && !ShowShapeStudio)
                {
                    using (ui.OpenElement("empty-scene-title", new ElementOptions
                    {
                        Layout = new ElementLayout { Width = ElementSize.Fit, Height = ElementSize.Fit },
                        Text = new ElementText("No scene open", HeadingStyle, Foreground)
                    })) { }

                    string hint = projectWorkspace is not null && projectWorkspace.Scenes.Count > 1
                        ? "Select a scene from the Project panel to open it."
                        : "Select a scene from the Project panel or create a new scene.";
                    using (ui.OpenElement("empty-scene-hint", new ElementOptions
                    {
                        Layout = new ElementLayout { Width = ElementSize.Fit, Height = ElementSize.Fit },
                        Text = new ElementText(hint, SmallStyle, Muted)
                    })) { }
                }
            }

            DescribeAnimationTransportBar(ui);
        }
    }

    private void DescribeWidgetBreadcrumbBar(UiBuilder ui)
    {
        IReadOnlyList<WidgetBreadcrumbItem> crumbs = GetWidgetBreadcrumbs();
        using (ui.OpenElement("widget-breadcrumbs", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Padding: 5, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight + 8)
            },
            Background = new ElementBackground(ChromeSurface, 8),
            Border = new ElementBorder(AccentBorder, 1, 8)
        }))
        {
            for (int i = 0; i < crumbs.Count; i++)
            {
                WidgetBreadcrumbItem crumb = crumbs[i];
                if (i > 0)
                {
                    using (ui.OpenElement($"wb-sep-{i}", new ElementOptions
                    {
                        Layout = new ElementLayout(ElementDirection.Row, Padding: 2)
                        {
                            Width = ElementSize.Fit,
                            Height = ElementSize.Grow
                        },
                        Text = new ElementText(">", SmallStyle, Muted)
                    })) { }
                }

                string label = crumb.IsDirty ? $"{crumb.Label}*" : crumb.Label;
                using (ui.OpenElement($"wb-crumb-{i}", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Row, Padding: RowTextInset)
                    {
                        Width = ElementSize.Fit,
                        Height = ElementSize.Grow
                    },
                    Background = new ElementBackground(crumb.IsCurrent ? AccentFill : PanelSurface, 4),
                    Border = new ElementBorder(crumb.IsCurrent ? AccentBorder : ControlBorder, 1, 4),
                    Text = new ElementText(label, MonoStyle, crumb.IsCurrent ? OnAccent : Foreground),
                    Interaction = new ElementInteraction($"widget-crumb:{crumb.Level}", 4)
                })) { }
            }

            using (ui.OpenElement("wb-spacer", new ElementOptions
            {
                Layout = new ElementLayout
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Grow
                }
            })) { }

            if (SceneDocumentMutations.FindNodeByPath(document, selectedNodePath)?.Widget is { } nestedWidget)
            {
                DescribeSmallButton(ui, "wb-edit-into", $"Edit Into ->", "widget-edit-selected", 88, AccentFill);
            }

            DescribeSmallButton(ui, "wb-save-back", "Save & Back", "widget-save-close", 82, AccentFill);
            DescribeSmallButton(ui, "wb-back", "Back", "widget-close", 42);
            if (widgetEditStack.Count > 1)
            {
                DescribeSmallButton(ui, "wb-save-all", "Save All", "widget-save-all", 62, AccentFill);
                DescribeSmallButton(ui, "wb-root", "Root", "widget-root", 42);
            }
        }
    }

    private void DescribeAnimationTransportBar(UiBuilder ui)
    {
        double maxDur = PreviewAnimationEngine.GetMaxDurationSeconds(document);
        using (ui.OpenElement("anim-transport", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Padding: 6, Gap: 6)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight + 12),
                AlignY = ElementAlign.Center
            },
            Background = new ElementBackground(ChromeSurface, 8),
            Border = new ElementBorder(PanelBorder, 1, 8),
            Clip = new ElementClip(Horizontal: true, Vertical: false)
        }))
        {
            string? Transport(string label) => shellSize == UiSizeClass.Expanded ? label : null;
            string playName = animationEngine.IsPlaying ? "Pause" : "Play";
            DescribeIconButton(ui, "anim-play", animationEngine.IsPlaying ? DesignerIcon.Pause : DesignerIcon.Play, playName,
                "anim-play-pause", Transport(playName), active: animationEngine.IsPlaying);
            DescribeIconButton(ui, "anim-rst", DesignerIcon.Restart, "Back to the start", "anim-reset", Transport("Reset"));
            DescribeIconButton(ui, "anim-lp", DesignerIcon.Loop, "Loop", "anim-loop", Transport("Loop"), active: animationEngine.Loop);
            // The fine scrub steps go first when the preview is narrow; the Animation Studio has them too.
            if (shellSize == UiSizeClass.Expanded)
            {
                DescribeIconButton(ui, "anim-b", DesignerIcon.StepBack, "Back 50 ms", "anim-scrub-back");
                DescribeSmallButton(ui, "anim-0", "0%", "anim-scrub-0", 36);
                DescribeSmallButton(ui, "anim-50", "50%", "anim-scrub-50", 40);
            }

            // On a phone the bar keeps play, reset, loop and zoom; the Animation Studio has the scrub steps and +Anim.
            bool narrow = IsNarrowShell;
            if (!narrow)
            {
                DescribeSmallButton(ui, "anim-100", "100%", "anim-scrub-100", 46);
            }

            if (shellSize == UiSizeClass.Expanded)
            {
                DescribeIconButton(ui, "anim-f", DesignerIcon.StepForward, "Forward 50 ms", "anim-scrub-fwd");
            }

            if (!narrow)
            {
                DescribeIconButton(ui, "anim-new", DesignerIcon.Plus, "Add an animation track", "anim-add", "Track");
            }

            DescribeIconButton(ui, "zoom-out", DesignerIcon.Minus, "Zoom out", "zoom-out");
            // On a phone the zoom button fits the whole artboard instead of going back to 100%.
            DescribeSmallButton(ui, "zoom-rst", $"{(int)MathF.Round(CanvasZoom * 100f)}%", narrow ? "zoom-fit" : "zoom-reset", 48);
            DescribeIconButton(ui, "zoom-in", DesignerIcon.Plus, "Zoom in", "zoom-in");

            using (ui.OpenElement("anim-readout", new ElementOptions
            {
                Layout = new ElementLayout
                {
                    Width = ElementSize.Grow with { Shrink = true },
                    Height = ElementSize.Fit,
                    Sides = new ElementPadding(6, 0, 0, 0)
                },
                Text = new ElementText(
                    IsNarrowShell
                        ? $"{animationEngine.ScrubTimeSeconds:0.00}/{maxDur:0.00}s"
                        : $"t = {animationEngine.ScrubTimeSeconds:0.00}s / {maxDur:0.00}s  ({document.Animations.Count} tracks)",
                    MonoStyle,
                    Muted)
            })) { }
        }
    }

    private void AddSampleAnimationTrack()
    {
        string target = selectedOverlayId ?? selectedNodePath ?? "root";
        int index = document.Animations.Count + 1;
        AnimationTrackSpec track = new(
            Id: $"track-{index}",
            TargetPath: target,
            Kind: AnimationKind.Translate,
            ActiveWhen: null,
            DurationSeconds: 0.30,
            Easing: EasingKind.OutCubic,
            FromX: 0f,
            FromY: 16f,
            ToX: 0f,
            ToY: 0f);
        document = document with { Animations = [.. document.Animations, track] };
        selectedAnimationTrackId = track.Id;
        statusMessage = $"Added animation '{track.Id}' on '{target}'.";
    }

    private void DescribeInspectorBody(UiBuilder ui)
    {
        SceneNode? selected = SceneDocumentMutations.FindNodeByPath(document, selectedNodePath);
        if (selected is null)
        {
            DescribeEditorRow(ui, "row-aw", "Artboard W", "artboard-w");
            DescribeEditorRow(ui, "row-ah", "Artboard H", "artboard-h");
            DescribeEditorRow(ui, "row-abg", "Artboard BG", "artboard-bg");
            return;
        }

        DescribeEditorRow(ui, "row-id", "ID", "node-id");

        if (selected.Widget is { } selectedWidget)
        {
            using (ui.OpenElement("row-widget-edit", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Padding: 4, Gap: 4)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(30),
                    AlignY = ElementAlign.Center
                },
                Background = new ElementBackground(InputSurface, 5),
                Border = new ElementBorder(AccentBorder, 1, 5)
            }))
            {
                using (ui.OpenElement("lbl", new ElementOptions
                {
                    Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fit },
                    Text = new ElementText($"{selectedWidget.DeclaringType}.{selectedWidget.MethodName}", MonoStyle, Foreground)
                })) { }

                DescribeSmallButton(ui, "btn-edit-w", "Edit Into ->", "widget-edit-selected", 92, AccentFill, beside: true);
            }
        }

            using (ui.OpenElement("row-layout-toggles", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(ControlHeight)
                }
            }))
            {
                DescribeSmallButton(ui, "btn-dir", $"Dir: {selected.Layout.Direction}", "prop-toggle-dir", 90);
                DescribeSmallButton(ui, "btn-w", $"W: {selected.Layout.Width.Mode}", "prop-cycle-w", 90);
                DescribeSmallButton(ui, "btn-h", $"H: {selected.Layout.Height.Mode}", "prop-cycle-h", 90);
            }

            if (selected.Layout.Width.Mode is ElementSizeMode.Fixed or ElementSizeMode.Percent)
            {
                DescribeEditorRow(ui, "row-wval",
                    selected.Layout.Width.Mode == ElementSizeMode.Fixed ? "Width px" : "Width %", "width-val");
            }

            if (selected.Layout.Width.Mode != ElementSizeMode.Fixed)
            {
                DescribeEditorRow(ui, "row-wmin", "Width min", "width-min");
                DescribeEditorRow(ui, "row-wmax", "Width max", "width-max");
            }

            if (selected.Layout.Height.Mode is ElementSizeMode.Fixed or ElementSizeMode.Percent)
            {
                DescribeEditorRow(ui, "row-hval",
                    selected.Layout.Height.Mode == ElementSizeMode.Fixed ? "Height px" : "Height %", "height-val");
            }

            if (selected.Layout.Height.Mode != ElementSizeMode.Fixed)
            {
                DescribeEditorRow(ui, "row-hmin", "Height min", "height-min");
                DescribeEditorRow(ui, "row-hmax", "Height max", "height-max");
            }

            using (ui.OpenElement("row-align-toggles", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(ControlHeight)
                }
            }))
            {
                DescribeSmallButton(ui, "btn-ax", $"X: {selected.Layout.AlignX}", "prop-cycle-alignx", 90);
                DescribeSmallButton(ui, "btn-ay", $"Y: {selected.Layout.AlignY}", "prop-cycle-aligny", 90);
                DescribeToggleButton(ui, "tog-shrink", "Shrink W", "prop-toggle-wshrink", selected.Layout.Width.Shrink, 90);
            }

            DescribeEditorRow(ui, "row-aspect", "Aspect", "aspect-ratio");
            DescribeEditorRow(ui, "row-pad", "Padding", "padding");
            using (ui.OpenElement("row-sides-toggle", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(ControlHeight)
                }
            }))
            {
                DescribeToggleButton(ui, "tog-sides", "Each side", "prop-toggle-sides", selected.Layout.Sides is not null, 90);
            }

            if (selected.Layout.Sides is not null)
            {
                DescribeEditorRow(ui, "row-padl", "Pad left", "pad-left");
                DescribeEditorRow(ui, "row-padt", "Pad top", "pad-top");
                DescribeEditorRow(ui, "row-padr", "Pad right", "pad-right");
                DescribeEditorRow(ui, "row-padb", "Pad bottom", "pad-bottom");
            }

            DescribeEditorRow(ui, "row-gap", "Gap", "gap");

            using (ui.OpenElement("row-aspect-toggles", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(ControlHeight)
                }
            }))
            {
                DescribeToggleButton(ui, "tog-bg", "BG", "prop-toggle-bg", selected.Background is not null, 64);
                DescribeToggleButton(ui, "tog-bd", "Border", "prop-toggle-border", selected.Border is not null, 68);
                DescribeToggleButton(ui, "tog-tx", "Text", "prop-toggle-text", selected.Text is not null, 64);
                DescribeToggleButton(ui, "tog-in", "Click", "prop-toggle-interaction", selected.Interaction is not null, 68);
            }

            if (selected.Background is not null)
            {
                DescribeEditorRow(ui, "row-bgc", "BG Hex", "bg-color");
                DescribeEditorRow(ui, "row-bgr", "BG Radius", "bg-radius");
            }

            if (selected.Border is not null)
            {
                DescribeEditorRow(ui, "row-bdc", "Border Hex", "border-color");
                DescribeEditorRow(ui, "row-bdw", "Border W", "border-width");
                DescribeEditorRow(ui, "row-bdr", "Border Rad", "border-radius");
            }

            if (selected.Text is not null)
            {
                DescribeEditorRow(ui, "row-tx", "Text", "text-content");
                DescribeEditorRow(ui, "row-txb", "Bind Prop", "text-binding");
                DescribeEditorRow(ui, "row-tf", "Font", "text-font");
                DescribeEditorRow(ui, "row-ts", "Size", "text-size");
                DescribeEditorRow(ui, "row-tw", "Weight", "text-weight");
                DescribeEditorRow(ui, "row-tc", "Color Hex", "text-color");
                DescribeToggleButton(ui, "tog-wrap", selected.Text.Wrap ? "Wrap: ON" : "Wrap: OFF", "prop-toggle-wrap", selected.Text.Wrap, 96);
            }

            if (selected.Interaction is not null)
            {
                DescribeEditorRow(ui, "row-act", "Action", "action");
                DescribeEditorRow(ui, "row-ar", "Hit Radius", "action-radius");

                using (ui.OpenElement("row-act-search", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Fixed(ControlHeight),
                        AlignY = ElementAlign.Center
                    }
                }))
                {
                    using (ui.OpenElement("lbl", new ElementOptions
                    {
                        Layout = new ElementLayout { Width = ElementSize.Fixed(62), Height = ElementSize.Fit },
                        Text = new ElementText("Find Cmd", BodyStyle, Muted)
                    })) { }

                    using (ui.OpenElement("inp", new ElementOptions
                    {
                        Layout = new ElementLayout(ElementDirection.Row, Padding: 4)
                        {
                            Width = ElementSize.Grow,
                            Height = ElementSize.Grow
                        },
                        Background = new ElementBackground(InputSurface, 4),
                        Border = new ElementBorder(editing.FocusedEditorId == "action-search" ? AccentBorder : ControlBorder, 1, 4),
                        EditableText = editing.Snapshot("action-search"),
                        Interaction = new ElementInteraction($"{DesignerEditing.ActionPrefix}action-search", 4)
                    })) { }

                    DescribeIconButton(ui, "btn-act-quick", DesignerIcon.Plus, "New action", "action-quick-create", "New", fill: AccentFill);
                }

                IReadOnlyList<ActionDefinitionSpec> filteredActions = SearchAvailableActions(actionSearchQuery);
                int matchLimit = Math.Min(4, filteredActions.Count);
                for (int i = 0; i < matchLimit; i++)
                {
                    ActionDefinitionSpec act = filteredActions[i];
                    bool isCurrent = string.Equals(selected.Interaction.Action, act.ActionKey, StringComparison.Ordinal) ||
                                     string.Equals(selected.Interaction.Action, act.Name, StringComparison.Ordinal);
                    string argTag = act.EffectiveArguments.Count > 0 ? $" ({act.EffectiveArguments.Count}a)" : string.Empty;
                    string srcTag = string.IsNullOrWhiteSpace(act.DeclaringType) ? string.Empty : $" [{act.DeclaringType}]";
                    using (ui.OpenElement($"act-pick-{i}", new ElementOptions
                    {
                        Layout = new ElementLayout(ElementDirection.Row, Padding: RowTextInset)
                        {
                            Width = ElementSize.Grow,
                            Height = ElementSize.Fixed(ControlHeight)
                        },
                        Background = isCurrent ? new ElementBackground(AccentFill, 4) : null,
                        Border = isCurrent ? new ElementBorder(AccentBorder, 1, 4) : null,
                        Text = new ElementText($"{act.Name} -> {act.ActionKey}{argTag}{srcTag}", MonoStyle, isCurrent ? OnAccent : Foreground),
                        Interaction = new ElementInteraction($"assign-action:{act.ActionKey}", 4),
                        PaintAspects = [TextButtonName]
                    })) { }
                }

                ActionDefinitionSpec? assignedDef = FindActionDefinition(selected.Interaction.Action);
                if (assignedDef is not null && assignedDef.EffectiveArguments.Count > 0)
                {
                    for (int a = 0; a < assignedDef.EffectiveArguments.Count && a < 4; a++)
                    {
                        ActionArgumentSpec arg = assignedDef.EffectiveArguments[a];
                        DescribeEditorRow(ui, $"row-abind-{a}", $"{arg.Name}:{arg.TypeName}", $"action-bind:{arg.Name}");
                    }
                }
            }

            DescribeEditorRow(ui, "row-rep-col", "Repeat Col", "repeat-collection");
            if (selected.Repeat is not null)
            {
                DescribeEditorRow(ui, "row-rep-cnt", "Repeat #", "repeat-count");
            }

            using (ui.OpenElement("row-extended-aspects", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(ControlHeight)
                }
            }))
            {
                DescribeToggleButton(ui, "tog-ed", "Input", "prop-toggle-editable", selected.EditableText is not null, 58);
                DescribeToggleButton(ui, "tog-img", "Image", "prop-toggle-image", selected.Image is not null, 58);
                DescribeIconButton(ui, "btn-hov", DesignerIcon.Plus, "Add a hover style", "prop-add-hover", "Hover", grow: true);
                DescribeIconButton(ui, "btn-prs", DesignerIcon.Plus, "Add a pressed style", "prop-add-press", "Press", grow: true);
            }
    }

    private AnimationTrackSpec? GetSelectedAnimationTrack() =>
        document.Animations.FirstOrDefault(t => string.Equals(t.Id, selectedAnimationTrackId, StringComparison.Ordinal))
        ?? document.Animations.FirstOrDefault();

    private SurfaceAnimationSpec? GetSelectedSurfaceAnimation() =>
        document.SurfaceAnimations.FirstOrDefault(s => string.Equals(s.Id, selectedSurfaceAnimId, StringComparison.Ordinal))
        ?? document.SurfaceAnimations.FirstOrDefault();

    private void CycleSelectedTrackEasing()
    {
        AnimationTrackSpec? track = GetSelectedAnimationTrack();
        if (track is null)
        {
            return;
        }

        EasingKind next = track.Easing switch
        {
            EasingKind.Linear => EasingKind.OutCubic,
            EasingKind.OutCubic => EasingKind.InCubic,
            EasingKind.InCubic => EasingKind.OutBack,
            EasingKind.OutBack => EasingKind.OutBounce,
            _ => EasingKind.Linear
        };

        document = document with
        {
            Animations = document.Animations.Select(t => t.Id == track.Id ? t with { Easing = next } : t).ToArray()
        };
        isDirty = true;
        statusMessage = $"Track '{track.Id}' easing set to {next}.";
    }

    private void ToggleSelectedTrackKeyframes()
    {
        AnimationTrackSpec? track = GetSelectedAnimationTrack();
        if (track is null)
        {
            return;
        }

        IReadOnlyList<KeyframePointSpec>? nextKeyframes = track.Keyframes is { Count: > 0 }
            ? null
            : [
                new KeyframePointSpec(0.35f, 1.12f, EasingKind.OutBack),
                new KeyframePointSpec(0.70f, 0.96f, EasingKind.InCubic),
                new KeyframePointSpec(1.00f, 1.00f, EasingKind.OutCubic)
            ];

        document = document with
        {
            Animations = document.Animations.Select(t => t.Id == track.Id ? t with { Keyframes = nextKeyframes } : t).ToArray()
        };
        isDirty = true;
        statusMessage = nextKeyframes is null
            ? $"Cleared keyframe curve on '{track.Id}'."
            : $"Applied 3-point ScalarKeyframeCurve to '{track.Id}'.";
    }

    private void AddSampleSurfaceAnimation()
    {
        int index = document.SurfaceAnimations.Count + 1;
        var spec = new SurfaceAnimationSpec(
            Id: $"summon-{index}",
            DurationSeconds: 0.30,
            Easing: EasingKind.OutCubic,
            FromOffsetX: 0f,
            FromOffsetY: 22f,
            FromScaleX: 0.92f,
            FromScaleY: 0.92f,
            FromOpacity: 0f);
        document = document with { SurfaceAnimations = [.. document.SurfaceAnimations, spec] };
        selectedSurfaceAnimId = spec.Id;
        isDirty = true;
        statusMessage = $"Added surface animation '{spec.Id}'.";
    }

    private void ApplyAnimationStudioPointerResult(AnimationStudioPointerResult result)
    {
        if (!string.IsNullOrWhiteSpace(result.SelectedTrackId))
        {
            selectedAnimationTrackId = result.SelectedTrackId;
        }

        if (result.UpdatedTrack is not null)
        {
            document = document with
            {
                Animations = document.Animations
                    .Select(t => string.Equals(t.Id, result.UpdatedTrack.Id, StringComparison.Ordinal) ? result.UpdatedTrack : t)
                    .ToArray()
            };
            isDirty = true;
        }

        if (result.NewScrubTimeSeconds.HasValue)
        {
            animationEngine.SetScrubTime(result.NewScrubTimeSeconds.Value, document);
        }
    }

    private void AddKeyframeToSelectedTrack()
    {
        AnimationTrackSpec? track = GetSelectedAnimationTrack();
        if (track is null)
        {
            statusMessage = "Select or add a track first.";
            return;
        }

        double duration = track.DurationSeconds > 0 ? track.DurationSeconds : 0.25;
        float progress = animationEngine.ScrubTimeSeconds > 0.01
            ? Math.Clamp((float)(animationEngine.ScrubTimeSeconds / duration), 0.05f, 0.98f)
            : 0.5f;
        float value = PreviewAnimationEngine.ResolveEasing(track.Easing)(progress);
        (AnimationTrackSpec updated, int insertedIdx) = AnimationStudioGraph.AddKeyframe(track, progress, value, track.Easing);
        document = document with
        {
            Animations = document.Animations.Select(t => t.Id == track.Id ? updated : t).ToArray()
        };
        animationStudio.SelectedKeyframeIndex = insertedIdx;
        isDirty = true;
        history.Record(document, selectedNodePath);
        statusMessage = $"Added keyframe #{insertedIdx + 1} at t={updated.Keyframes![insertedIdx].Progress:0.00}.";
    }

    private void RemoveSelectedKeyframe()
    {
        AnimationTrackSpec? track = GetSelectedAnimationTrack();
        if (track?.Keyframes is null || track.Keyframes.Count == 0)
        {
            return;
        }

        int idx = animationStudio.SelectedKeyframeIndex >= 0 && animationStudio.SelectedKeyframeIndex < track.Keyframes.Count
            ? animationStudio.SelectedKeyframeIndex
            : track.Keyframes.Count - 1;
        AnimationTrackSpec updated = AnimationStudioGraph.RemoveKeyframe(track, idx);
        document = document with
        {
            Animations = document.Animations.Select(t => t.Id == track.Id ? updated : t).ToArray()
        };
        animationStudio.SelectedKeyframeIndex = updated.Keyframes is { Count: > 0 }
            ? Math.Min(idx, updated.Keyframes.Count - 1)
            : -1;
        isDirty = true;
        history.Record(document, selectedNodePath);
        statusMessage = $"Removed keyframe from '{track.Id}'.";
    }

    private void CycleSelectedKeyframeEasing()
    {
        AnimationTrackSpec? track = GetSelectedAnimationTrack();
        if (track?.Keyframes is null || track.Keyframes.Count == 0)
        {
            return;
        }

        int idx = animationStudio.SelectedKeyframeIndex >= 0 && animationStudio.SelectedKeyframeIndex < track.Keyframes.Count
            ? animationStudio.SelectedKeyframeIndex
            : 0;
        AnimationTrackSpec updated = AnimationStudioGraph.CycleKeyframeEasing(track, idx);
        document = document with
        {
            Animations = document.Animations.Select(t => t.Id == track.Id ? updated : t).ToArray()
        };
        animationStudio.SelectedKeyframeIndex = idx;
        isDirty = true;
        history.Record(document, selectedNodePath);
        statusMessage = $"Keyframe #{idx + 1} easing -> {updated.Keyframes![idx].Easing}.";
    }

    public bool AttachProjectAnimation(int projectAnimIndex)
    {
        if (projectWorkspace is null || projectAnimIndex < 0 || projectAnimIndex >= projectWorkspace.Animations.Count)
        {
            statusMessage = "Open a .csproj with [UiAnimation] members first.";
            return false;
        }

        ProjectAnimationDescriptor anim = projectWorkspace.Animations[projectAnimIndex];
        string targetPath = anim.Kind.Contains("Surface", StringComparison.OrdinalIgnoreCase)
            ? "$window"
            : (selectedOverlayId ?? selectedNodePath ?? "root");
        string id = $"custom-{document.CustomAnimations.Count + 1}-{anim.Name.ToLowerInvariant()}";
        StateCondition? cond = document.States.Count > 0
            ? new StateCondition(document.States[0].Name, document.States[0].Kind == StateValueKind.Bool ? "true" : document.States[0].InitialValue)
            : null;

        var attachment = new CustomAnimationAttachmentSpec(
            Id: id,
            TargetPath: targetPath,
            DeclaringType: anim.DeclaringTypeName,
            MemberName: anim.Name,
            Namespace: anim.Namespace,
            Kind: anim.Kind,
            DisplayName: anim.DisplayName,
            ActiveWhen: cond,
            DurationSeconds: 0.28,
            FromX: 0f,
            FromY: 14f,
            ToX: 0f,
            ToY: 0f);

        document = document with { CustomAnimations = [.. document.CustomAnimations, attachment] };
        isDirty = true;
        history.Record(document, selectedNodePath);
        statusMessage = $"Attached [{anim.Kind}] {anim.DeclaringTypeName}.{anim.Name} -> '{targetPath}'.";
        return true;
    }

    private void DetachCustomAnimation(string attachmentId)
    {
        CustomAnimationAttachmentSpec[] remaining = document.CustomAnimations
            .Where(c => !string.Equals(c.Id, attachmentId, StringComparison.Ordinal))
            .ToArray();
        if (remaining.Length == document.CustomAnimations.Count)
        {
            return;
        }

        document = document with { CustomAnimations = remaining };
        isDirty = true;
        history.Record(document, selectedNodePath);
        statusMessage = $"Detached custom animation '{attachmentId}'.";
    }

    private void DescribeAnimationStudioPanel(UiBuilder ui)
    {
        AnimationTrackSpec? track = GetSelectedAnimationTrack();
        SurfaceAnimationSpec? surface = GetSelectedSurfaceAnimation();

        using (ui.OpenElement(AnimationStudioGraph.GraphViewportId, new ElementOptions
        {
            Layout = new ElementLayout
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(128)
            },
            Background = new ElementBackground(ViewportSurface, 6),
            Border = new ElementBorder(PanelBorder, 1, 6)
        })) { }

        string kfDetail = string.Empty;
        if (track?.Keyframes is { Count: > 0 } kfs &&
            animationStudio.SelectedKeyframeIndex >= 0 &&
            animationStudio.SelectedKeyframeIndex < kfs.Count)
        {
            KeyframePointSpec kp = kfs[animationStudio.SelectedKeyframeIndex];
            kfDetail = $"  kf#{animationStudio.SelectedKeyframeIndex + 1}({kp.Progress:0.00},{kp.Value:0.00} {kp.Easing})";
        }

        string summary = track is not null
            ? $"Track: {track.Id} ({track.Easing}{(track.Keyframes is { Count: > 0 } ? $" +{track.Keyframes.Count}kf" : string.Empty)}){kfDetail}"
            : (surface is not null ? $"Surface: {surface.Id} ({surface.Easing})" : "No tracks yet. Add one below.");

        using (ui.OpenElement("studio-summary", new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(20) },
            Text = new ElementText(summary, CaptionStyle, Foreground)
        })) { }

        using (ui.OpenElement("studio-track-actions", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight)
            }
        }))
        {
            DescribeIconButton(ui, "st-add", DesignerIcon.Plus, "Add an animation track", "anim-add", "Track", grow: true);
            DescribeSmallButton(ui, "st-ease", "Easing", "studio-cycle-easing", 54);
            DescribeToggleButton(ui, "st-kf", "Curve", "studio-toggle-keyframes", track?.Keyframes is { Count: > 0 }, 52);
            DescribeIconButton(ui, "st-surf", DesignerIcon.Plus, "Add a surface animation", "studio-add-surface",
                    PanelRoom(DockPanelId.Animation) >= 250 ? "Surface" : null,
                    fill: AccentFill, grow: true);
        }

        using (ui.OpenElement("studio-kf-actions", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight)
            }
        }))
        {
            DescribeIconButton(ui, "st-kf-add", DesignerIcon.Plus, "Add a keyframe", "studio-kf-add", "Key", grow: true);
            DescribeIconButton(ui, "st-kf-del", DesignerIcon.Minus, "Remove the keyframe", "studio-kf-del", "Key", grow: true);
            DescribeSmallButton(ui, "st-kf-ease", "Key Ease", "studio-kf-ease", 72);
        }

        // Multi-track timeline view
        int totalLanes = Math.Max(1, Math.Min(4, document.Animations.Count + document.CustomAnimations.Count + document.SurfaceAnimations.Count));
        using (ui.OpenElement(AnimationStudioGraph.TimelineViewportId, new ElementOptions
        {
            Layout = new ElementLayout
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(18 + totalLanes * 18)
            },
            Background = new ElementBackground(ViewportSurface, 6),
            Border = new ElementBorder(PanelBorder, 1, 6)
        })) { }

        using (ui.OpenElement("studio-surface-info", new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(18) },
            Text = new ElementText($"Tracks: {document.Animations.Count}  |  Custom: {document.CustomAnimations.Count}  |  Surface: {document.SurfaceAnimations.Count}", CaptionStyle, Muted)
        })) { }

        if (document.CustomAnimations.Count > 0)
        {
            using (ui.OpenElement("st-ca-hdr", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(18) },
                Text = new ElementText("Attached Custom Animations", SmallStyle, Muted)
            })) { }
            for (int i = 0; i < Math.Min(4, document.CustomAnimations.Count); i++)
            {
                CustomAnimationAttachmentSpec custom = document.CustomAnimations[i];
                using (ui.OpenElement($"st-ca-{i}", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Fixed(ControlHeight),
                        AlignY = ElementAlign.Center
                    }
                }))
                {
                    using (ui.OpenElement("lbl", new ElementOptions
                    {
                        Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fit },
                        Text = new ElementText($"{custom.DeclaringType}.{custom.MemberName} -> {custom.TargetPath}", MonoStyle, Foreground)
                    })) { }

                    DescribeIconButton(ui, "rm", DesignerIcon.Close, "Detach", $"studio-detach-custom:{custom.Id}");
                }
            }
        }

        if (projectWorkspace is not null && projectWorkspace.Animations.Count > 0)
        {
            using (ui.OpenElement("st-pa-hdr", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(18) },
                Text = new ElementText($"Project [UiAnimation] ({projectWorkspace.Animations.Count})", SmallStyle, Muted)
            })) { }
            for (int i = 0; i < Math.Min(5, projectWorkspace.Animations.Count); i++)
            {
                ProjectAnimationDescriptor projAnim = projectWorkspace.Animations[i];
                using (ui.OpenElement($"st-pa-{i}", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Fixed(ControlHeight),
                        AlignY = ElementAlign.Center
                    }
                }))
                {
                    using (ui.OpenElement("lbl", new ElementOptions
                    {
                        Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fit },
                        Text = new ElementText($"{projAnim.DisplayName} [{projAnim.Kind}]", MonoStyle, Muted)
                    })) { }

                    DescribeSmallButton(ui, "att", "Attach", $"studio-attach-custom:{i}", 54, AccentFill, beside: true);
                }
            }
        }
    }

    private void DescribeCodeExportPanel(UiBuilder ui)
    {
        DescribeEditorRow(ui, "row-cns", "Namespace", "code-ns");
        DescribeEditorRow(ui, "row-ccls", "Class", "code-class");
        DescribeToggleButton(
            ui,
            "tog-target",
            document.TargetKind == ViewTargetKind.Window ? "Target: WindowsUiWindow" : "Target: Scene Class",
            "code-toggle-target-kind",
            document.TargetKind == ViewTargetKind.Window,
            210);
        if (document.TargetKind == ViewTargetKind.Scene)
        {
            DescribeToggleButton(
                ui,
                "tog-win",
                includeWindowWrapper ? "WindowsUiWindow Wrapper: ON" : "WindowsUiWindow Wrapper: OFF",
                "code-toggle-wrapper",
                includeWindowWrapper,
                220);
        }
        DescribeToggleButton(
            ui,
            "tog-partial",
            usePartialSplit ? "Partial Split (.Designer.cs): ON" : "Partial Split (.Designer.cs): OFF",
            "code-toggle-partial",
            usePartialSplit,
            230);

        using (ui.OpenElement("code-actions", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 6)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight)
            }
        }))
        {
            DescribeSmallButton(ui, "btn-copy-cs", "Copy C#", "code-copy", 80, AccentFill);
            DescribeSmallButton(ui, "btn-exp-cs", "Export .cs", "export-cs", 88);
        }

        string[] previewLines = GenerateCSharpCode()
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n')
            .Take(18)
            .ToArray();

        for (int i = 0; i < previewLines.Length; i++)
        {
            using (ui.OpenElement($"code-line-{i}", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(16) },
                Text = new ElementText(previewLines[i], MonoStyle, Muted)
            })) { }
        }
    }

    internal void CheckArtboardSizes()
    {
        if (currentMeasurer is null)
        {
            statusMessage = "Sizes can be checked once the preview has been drawn.";
            return;
        }

        lastSizeCheck = previewComposer.CheckSizes(
            document,
            currentMeasurer,
            ArtboardPresets.All,
            runtimeState,
            liveAssemblyPreviewEnabled ? liveAssemblyHost : null,
            previewWidgetResolver);
        int failing = lastSizeCheck.Count(result => result.Overflows > 0 || result.Warnings > 0 || result.Error is not null);
        statusMessage = failing == 0
            ? $"All {lastSizeCheck.Count} sizes fit."
            : $"{failing} of {lastSizeCheck.Count} sizes have content that doesn't fit.";
    }

    private void DescribeSizesPanel(UiBuilder ui)
    {
        using (ui.OpenElement("sizes-current", new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(18) },
            Text = new ElementText($"Artboard {document.Artboard.Width:0}x{document.Artboard.Height:0}", BodyStyle, Foreground)
        })) { }

        for (int i = 0; i < ArtboardPresets.All.Count; i++)
        {
            ArtboardPreset preset = ArtboardPresets.All[i];
            bool current = document.Artboard.Width == preset.Width && document.Artboard.Height == preset.Height;
            DescribeToggleButton(ui, $"sizes-preset-{i}", $"{preset.Name} {preset.Label}", preset.Action, current, 280);
        }

        using (ui.OpenElement("sizes-actions", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 6) { Width = ElementSize.Grow, Height = ElementSize.Fixed(ControlHeight) }
        }))
        {
            DescribeSmallButton(ui, "btn-artboard-swap", "Turn", "artboard-swap", 52);
            DescribeToggleButton(ui, "btn-overflow-toggle", previewComposer.ShowOverflow ? "Outlines: ON" : "Outlines: OFF",
                "overflow-toggle", previewComposer.ShowOverflow, 96);
            DescribeSmallButton(ui, "btn-sizes-check", "Check sizes", "sizes-check", 86, AccentFill);
        }

        if (lastSizeCheck is { } results)
        {
            for (int i = 0; i < results.Count; i++)
            {
                SizeCheckResult result = results[i];
                string summary = result.Error is not null
                    ? "layout error"
                    : result.Overflows == 0 && result.Warnings == 0
                        ? "fits"
                        : $"{result.Overflows} overflow, {result.Warnings} warning";
                DescribeSmallButton(ui, $"sizes-result-{i}", $"{result.Preset.Label}: {summary}", result.Preset.Action, 280,
                    result.Error is not null || result.Overflows > 0 ? OverflowFill : result.Warnings > 0 ? WarningFill : null);
            }
        }

        using (ui.OpenElement("sizes-findings-hdr", new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(18) },
            Text = new ElementText("At this size", HeadingStyle, Muted)
        })) { }

        IReadOnlyList<LayoutOverflow> findings = previewComposer.LastOverflow;
        if (findings.Count == 0)
        {
            using (ui.OpenElement("sizes-fits", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(18) },
                Text = new ElementText("Everything fits.", SmallStyle, Muted)
            })) { }
            return;
        }

        for (int i = 0; i < findings.Count && i < 6; i++)
        {
            LayoutOverflow finding = findings[i];
            ArrangedElement first = finding.Elements[0];
            string? logical = previewComposer.LogicalPathOf(first);
            string name = first.Id ?? logical ?? "(anonymous)";
            string where = finding.Container?.Id ?? "artboard";
            string axis = finding.Axis == LayoutAxis.Horizontal ? "wide" : "tall";
            string grade = finding.Grade == LayoutOverflowGrade.Overflow ? "Overflow" : "Cut off";
            string more = finding.Elements.Count > 1 ? $" +{finding.Elements.Count - 1}" : string.Empty;
            string label = $"{grade}: {name}{more} is {finding.Amount:0} too {axis} for {where}";
            DescribeSmallButton(ui, $"sizes-finding-{i}", label, logical is null ? "sizes-check" : $"sizes-select:{logical}", 280,
                finding.Grade == LayoutOverflowGrade.Overflow ? OverflowFill : WarningFill);
        }
    }

    private void DescribeActionsPanel(UiBuilder ui)
    {
        DescribeEditorRow(ui, "row-new-act", "New Action", "new-action-name");
        using (ui.OpenElement("act-create-row", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 6)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight),
                AlignY = ElementAlign.Center
            }
        }))
        {
            DescribeIconButton(ui, "btn-act-add", DesignerIcon.Plus, "Add action", "action-create", "Add action", fill: AccentFill);
            using (ui.OpenElement("act-count", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fit },
                Text = new ElementText($"Scene: {document.Actions.Count} | Proj: {projectWorkspace?.EffectiveActions.Count ?? 0}", CaptionStyle, Muted)
            })) { }
        }

        IReadOnlyList<ActionDefinitionSpec> allActions = GetAllAvailableActions();
        for (int i = 0; i < allActions.Count && i < 8; i++)
        {
            ActionDefinitionSpec act = allActions[i];
            bool isSelected = string.Equals(selectedActionKey, act.ActionKey, StringComparison.Ordinal);
            bool isSceneOwned = string.IsNullOrWhiteSpace(act.DeclaringType);
            string badge = act.EffectiveArguments.Count > 0 ? $" ({act.EffectiveArguments.Count}a)" : string.Empty;
            string src = isSceneOwned ? string.Empty : $" [{act.DeclaringType}]";

            using (ui.OpenElement($"act-row-{i}", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(ControlHeight)
                }
            }))
            {
                using (ui.OpenElement("sel", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Row, Padding: RowTextInset)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Grow
                    },
                    Background = isSelected ? new ElementBackground(AccentFill, 4) : null,
                    Border = isSelected ? new ElementBorder(AccentBorder, 1, 4) : null,
                    Text = new ElementText($"{act.Name}{badge}{src}", MonoStyle, isSelected ? OnAccent : Foreground),
                    Interaction = new ElementInteraction($"action-select:{act.ActionKey}", 4),
                    PaintAspects = [TextButtonName]
                })) { }

                if (isSceneOwned)
                {
                    DescribeIconButton(ui, "del", DesignerIcon.Trash, "Delete action", $"action-delete:{act.ActionKey}", fill: DangerSurface);
                }
            }
        }

        ActionDefinitionSpec? selectedAct = document.Actions.FirstOrDefault(
            a => string.Equals(a.ActionKey, selectedActionKey, StringComparison.Ordinal))
            ?? document.Actions.FirstOrDefault();

        if (selectedAct is null)
        {
            using (ui.OpenElement("act-empty", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fit },
                Text = new ElementText("Add an action above to generate [UiAction] constants and optional typed argument records.", BodyStyle, Muted, Wrap: true)
            })) { }
            return;
        }

        selectedActionKey = selectedAct.ActionKey;
        string recordPreview = selectedAct.EffectiveArguments.Count > 0
            ? $"record {selectedAct.PayloadRecordName}({string.Join(", ", selectedAct.EffectiveArguments.Select(a => $"{a.TypeName} {a.Name}"))})"
            : $"const string {selectedAct.Name} = \"{selectedAct.ActionKey}\"";

        using (ui.OpenElement("act-preview", new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fit },
            Text = new ElementText(recordPreview, MonoStyle, AccentBorder, Wrap: true)
        })) { }

        DescribeEditorRow(ui, "row-arg-n", "Arg Name", "action-arg-name");
        DescribeEditorRow(ui, "row-arg-t", "Arg Type", "action-arg-type");

        using (ui.OpenElement("act-arg-types", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight)
            }
        }))
        {
            DescribeSmallButton(ui, "at-str", "string", "action-arg-type:string", 48);
            DescribeSmallButton(ui, "at-int", "int", "action-arg-type:int", 34);
            DescribeSmallButton(ui, "at-bool", "bool", "action-arg-type:bool", 40);
            if (activeProjectModel is not null)
            {
                DescribeSmallButton(ui, "at-mod", activeProjectModel.Name, $"action-arg-type:{activeProjectModel.Name}", 78);
            }
            DescribeIconButton(ui, "at-add", DesignerIcon.Plus, "Add argument", "action-add-arg", "Arg", fill: AccentFill);
        }

        for (int i = 0; i < selectedAct.EffectiveArguments.Count; i++)
        {
            ActionArgumentSpec arg = selectedAct.EffectiveArguments[i];
            using (ui.OpenElement($"act-arg-row-{i}", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(ControlHeight),
                    AlignY = ElementAlign.Center
                }
            }))
            {
                using (ui.OpenElement("lbl", new ElementOptions
                {
                    Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fit },
                    Text = new ElementText($"{arg.TypeName} {arg.Name}", MonoStyle, Foreground)
                })) { }

                DescribeIconButton(ui, "rm", DesignerIcon.Close, "Remove argument", $"action-remove-arg:{i}", fill: DangerSurface);
            }
        }
    }

    internal IReadOnlyList<ActionDefinitionSpec> GetAllAvailableActions()
    {
        var result = new List<ActionDefinitionSpec>(document.Actions);
        var seenKeys = new HashSet<string>(document.Actions.Select(a => a.ActionKey), StringComparer.OrdinalIgnoreCase);

        if (projectWorkspace is not null)
        {
            foreach (ProjectActionDescriptor projAct in projectWorkspace.EffectiveActions)
            {
                if (!seenKeys.Add(projAct.ActionKey))
                {
                    continue;
                }

                ActionArgumentSpec[] args = projAct.PayloadArgs
                    .Select(a => new ActionArgumentSpec(a.Name, a.TypeName))
                    .ToArray();
                result.Add(new ActionDefinitionSpec(
                    projAct.Name,
                    projAct.ActionKey,
                    args.Length > 0 ? args : null,
                    projAct.DeclaringTypeName,
                    string.IsNullOrWhiteSpace(projAct.Namespace) ? null : projAct.Namespace,
                    projAct.Category));
            }
        }

        return result;
    }

    internal IReadOnlyList<ActionDefinitionSpec> SearchAvailableActions(string? query)
    {
        IReadOnlyList<ActionDefinitionSpec> all = GetAllAvailableActions();
        if (string.IsNullOrWhiteSpace(query))
        {
            return all;
        }

        string q = query.Trim();
        return all.Where(a =>
            a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            a.ActionKey.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            (!string.IsNullOrWhiteSpace(a.DeclaringType) && a.DeclaringType.Contains(q, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
    }

    private ActionDefinitionSpec? FindActionDefinition(string? actionKeyOrName)
    {
        if (string.IsNullOrWhiteSpace(actionKeyOrName))
        {
            return null;
        }

        string trimmed = actionKeyOrName.Trim();
        return GetAllAvailableActions().FirstOrDefault(a =>
            string.Equals(a.ActionKey, trimmed, StringComparison.Ordinal) ||
            string.Equals(a.Name, trimmed, StringComparison.Ordinal));
    }

    internal ActionDefinitionSpec CreateActionDefinition(string? rawName, bool assignToSelected)
    {
        string baseName = string.IsNullOrWhiteSpace(rawName)
            ? $"Action{document.Actions.Count + 1}"
            : CSharpSceneGenerator.SanitizeTypeName(rawName.Trim());
        string baseKey = ToKebabActionKey(string.IsNullOrWhiteSpace(rawName) ? baseName : rawName.Trim());

        string uniqueName = baseName;
        string uniqueKey = baseKey;
        int suffix = 2;
        while (document.Actions.Any(a =>
            string.Equals(a.Name, uniqueName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a.ActionKey, uniqueKey, StringComparison.OrdinalIgnoreCase)))
        {
            uniqueName = $"{baseName}{suffix}";
            uniqueKey = $"{baseKey}-{suffix}";
            suffix++;
        }

        var created = new ActionDefinitionSpec(uniqueName, uniqueKey);
        document = document with { Actions = [.. document.Actions, created] };
        selectedActionKey = created.ActionKey;
        newActionNameInput = string.Empty;
        editing.SyncValue("new-action-name", string.Empty);

        if (assignToSelected && selectedNodePath is not null)
        {
            MutateSelected(n => n with
            {
                Interaction = new InteractionSpec(created.ActionKey, n.Interaction?.Radius ?? 0f)
            });
            actionSearchQuery = string.Empty;
            editing.SyncValue("action-search", string.Empty);
        }
        else
        {
            isDirty = true;
            history.Record(document, selectedNodePath);
        }

        statusMessage = $"Created action '{created.Name}' ({created.ActionKey}).";
        return created;
    }

    private void AssignActionToSelectedNode(string actionKey)
    {
        if (selectedNodePath is null || string.IsNullOrWhiteSpace(actionKey))
        {
            return;
        }

        ActionDefinitionSpec? def = FindActionDefinition(actionKey);
        if (def is not null && !string.IsNullOrWhiteSpace(def.DeclaringType) &&
            !document.Actions.Any(a => string.Equals(a.ActionKey, def.ActionKey, StringComparison.Ordinal)))
        {
            document = document with { Actions = [.. document.Actions, def] };
        }

        MutateSelected(n => n with
        {
            Interaction = new InteractionSpec(actionKey, n.Interaction?.Radius ?? 0f, n.Interaction?.ArgumentBindings)
        });
        statusMessage = $"Assigned action '{actionKey}' to '{selectedNodePath}'.";
    }

    private void DeleteActionDefinition(string actionKey)
    {
        ActionDefinitionSpec[] next = document.Actions
            .Where(a => !string.Equals(a.ActionKey, actionKey, StringComparison.Ordinal))
            .ToArray();
        if (next.Length == document.Actions.Count)
        {
            return;
        }

        document = document with { Actions = next };
        if (string.Equals(selectedActionKey, actionKey, StringComparison.Ordinal))
        {
            selectedActionKey = next.FirstOrDefault()?.ActionKey;
        }

        isDirty = true;
        history.Record(document, selectedNodePath);
        statusMessage = $"Deleted action '{actionKey}'.";
    }

    private void AddArgumentToSelectedAction()
    {
        ActionDefinitionSpec? target = document.Actions.FirstOrDefault(
            a => string.Equals(a.ActionKey, selectedActionKey, StringComparison.Ordinal));
        if (target is null)
        {
            return;
        }

        string argName = string.IsNullOrWhiteSpace(newActionArgNameInput)
            ? $"Arg{target.EffectiveArguments.Count + 1}"
            : CSharpSceneGenerator.SanitizeTypeName(newActionArgNameInput.Trim());
        string argType = string.IsNullOrWhiteSpace(newActionArgTypeInput)
            ? "string"
            : newActionArgTypeInput.Trim();

        List<ActionArgumentSpec> nextArgs = [.. target.EffectiveArguments];
        if (nextArgs.Any(a => string.Equals(a.Name, argName, StringComparison.OrdinalIgnoreCase)))
        {
            argName = $"{argName}{nextArgs.Count + 1}";
        }
        nextArgs.Add(new ActionArgumentSpec(argName, argType));

        document = document with
        {
            Actions = document.Actions.Select(a =>
                string.Equals(a.ActionKey, target.ActionKey, StringComparison.Ordinal)
                    ? a with { Arguments = nextArgs }
                    : a).ToArray()
        };
        isDirty = true;
        history.Record(document, selectedNodePath);
        statusMessage = $"Added argument '{argType} {argName}' to '{target.Name}'.";
    }

    private void RemoveArgumentFromSelectedAction(int index)
    {
        ActionDefinitionSpec? target = document.Actions.FirstOrDefault(
            a => string.Equals(a.ActionKey, selectedActionKey, StringComparison.Ordinal));
        if (target is null || index < 0 || index >= target.EffectiveArguments.Count)
        {
            return;
        }

        List<ActionArgumentSpec> nextArgs = [.. target.EffectiveArguments];
        ActionArgumentSpec removed = nextArgs[index];
        nextArgs.RemoveAt(index);

        document = document with
        {
            Actions = document.Actions.Select(a =>
                string.Equals(a.ActionKey, target.ActionKey, StringComparison.Ordinal)
                    ? a with { Arguments = nextArgs.Count > 0 ? nextArgs : null }
                    : a).ToArray()
        };
        isDirty = true;
        history.Record(document, selectedNodePath);
        statusMessage = $"Removed argument '{removed.Name}' from '{target.Name}'.";
    }

    private static string ToKebabActionKey(string raw)
    {
        var chars = new List<char>(raw.Length + 4);
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (char.IsUpper(c))
            {
                if (i > 0 && chars.Count > 0 && chars[^1] != '-')
                {
                    chars.Add('-');
                }
                chars.Add(char.ToLowerInvariant(c));
            }
            else if (char.IsLetterOrDigit(c))
            {
                chars.Add(c);
            }
            else if (chars.Count > 0 && chars[^1] != '-')
            {
                chars.Add('-');
            }
        }

        string key = new string(chars.ToArray()).Trim('-');
        return string.IsNullOrWhiteSpace(key) ? "action" : key;
    }

    private void DescribeEditorRow(UiBuilder ui, string id, string label, string editorId)
    {
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 6)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight),
                AlignY = ElementAlign.Center
            }
        }))
        {
            // A field's name is interface text and sits level with the middle of its field.
            using (ui.OpenElement("lbl", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Fixed(82), Height = ElementSize.Fit },
                Text = new ElementText(label, BodyStyle, Muted)
            })) { }

            using (ui.OpenElement("inp", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Padding: 4)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Grow
                },
                Background = new ElementBackground(InputSurface, 4),
                Border = new ElementBorder(editing.FocusedEditorId == editorId ? AccentBorder : ControlBorder, 1, 4),
                EditableText = editing.Snapshot(editorId),
                Interaction = new ElementInteraction($"{DesignerEditing.ActionPrefix}{editorId}", 4)
            })) { }
        }
    }

    private void DescribeStatusBar(UiBuilder ui)
    {
        int nodeCount = CountNodes(document.RootNodes);
        string statusText = previewComposer.LastError is not null
            ? $"Layout error: {previewComposer.LastError}"
            : ButtonHint ?? statusMessage ?? (showWelcomeScreen ? "Ready" : null) ?? $"Nodes: {nodeCount}  |  Artboard: {document.Artboard.Width:0}x{document.Artboard.Height:0}  |  Selected: {selectedNodePath ?? "none"}";

        using (ui.OpenElement("status-bar", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Padding: 6)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(28)
            },
            Background = new ElementBackground(ChromeSurface, 6),
            Border = new ElementBorder(PanelBorder, 1, 6),
            Text = new ElementText(statusText, BodyStyle, Muted)
        })) { }
    }

    // A button's width: its natural width when there's room, narrower (its label cut short) when a row runs out of
    // room, so a narrow window squeezes buttons instead of pushing panels off the edge.
    private static ElementSize NaturalWidth(float width) =>
        ElementSize.Grow with { Min = Math.Min(width, 24), Max = width, Shrink = true };

    // Set while a panel describes itself: the buttons of a row share the panel's width evenly, so every row ends at the
    // panel's edge whatever its width. A button beside a name or a field is beside: true and keeps its natural width.
    private bool fillPanelRows;

    private ElementSize ButtonWidth(float width, bool beside) => fillPanelRows && !beside
        ? ElementSize.Grow with { Min = 24, Shrink = true }
        : NaturalWidth(width);

    private void DescribeSmallButton(
        UiBuilder ui,
        string id,
        string label,
        string action,
        float width,
        DrawColor? fill = null,
        string? name = null,
        bool beside = false)
    {
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Padding: 4)
            {
                Width = ButtonWidth(width, beside),
                Height = ElementSize.Fixed(ControlHeight),
                AlignX = ElementAlign.Center,
                AlignY = ElementAlign.Center
            },
            Background = new ElementBackground(fill ?? ButtonSurface, 5),
            Border = new ElementBorder(ControlBorder, 1, 5),
            Interaction = new ElementInteraction(action, 5),
            PaintAspects = [name is null ? TextButtonName : new DesignerButtonName(name)]
        }))
        {
            DescribeButtonLabel(ui, label, theme.On(fill ?? ButtonSurface));
        }
    }

    private void DescribeToggleButton(
        UiBuilder ui,
        string id,
        string label,
        string action,
        bool active,
        float width,
        string? name = null,
        bool beside = false)
    {
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Padding: 4)
            {
                Width = ButtonWidth(width, beside),
                Height = ElementSize.Fixed(ControlHeight),
                AlignX = ElementAlign.Center,
                AlignY = ElementAlign.Center
            },
            Background = new ElementBackground(active ? AccentFill : ButtonSurface, 5),
            Border = new ElementBorder(active ? AccentBorder : ControlBorder, 1, 5),
            Interaction = new ElementInteraction(action, 5),
            PaintAspects = [name is null ? TextButtonName : new DesignerButtonName(name)]
        }))
        {
            DescribeButtonLabel(ui, label, active ? OnAccent : Foreground);
        }
    }

    // Fit, Grow, Fixed, Percent, then Fit again; limits carry across.
    private static SizeSpec CycleSizeMode(SizeSpec current, float defaultFixed) => current.Mode switch
    {
        ElementSizeMode.Fit => current with { Mode = ElementSizeMode.Grow, Value = 0 },
        ElementSizeMode.Grow => current with { Mode = ElementSizeMode.Fixed, Value = current.Value > 0 ? current.Value : defaultFixed },
        ElementSizeMode.Fixed => current with { Mode = ElementSizeMode.Percent, Value = 0.5f },
        _ => current with { Mode = ElementSizeMode.Fit, Value = 0 }
    };

    private static ElementAlign CycleAlign(ElementAlign current) => current switch
    {
        ElementAlign.Start => ElementAlign.Center,
        ElementAlign.Center => ElementAlign.End,
        _ => ElementAlign.Start
    };

    // A Percent value is typed as 0 to 100 and kept as a fraction; anything else is a size in DIPs.
    private static SizeSpec SizeValue(SizeSpec current, float typed) => current.Mode == ElementSizeMode.Percent
        ? current with { Value = Math.Clamp(typed / 100f, 0f, 1f) }
        : SizeSpec.Fixed(typed);

    private static string ShownSizeValue(SizeSpec size) =>
        (size.Mode == ElementSizeMode.Percent ? size.Value * 100f : size.Value).ToString("0.##", CultureInfo.InvariantCulture);


    private void EnsureSelectedShape()
    {
        // Opening the Shape Studio changes nothing: with no shapes yet it waits for Star, Wave or Circle, rather than
        // adding one and marking the scene unsaved.
        if (document.Shapes.Count == 0)
        {
            selectedShapeId = null;
            return;
        }

        if (selectedShapeId is null || !document.Shapes.Any(s => string.Equals(s.Id, selectedShapeId, StringComparison.Ordinal)))
        {
            selectedShapeId = document.Shapes[0].Id;
            shapeStudio.SelectedLayerIndex = 0;
            shapeStudio.SelectedSegmentIndex = -1;
        }
    }

    private CustomShapeSpec? GetSelectedShape()
    {
        if (document.Shapes.Count == 0)
        {
            return null;
        }

        return document.Shapes.FirstOrDefault(s => string.Equals(s.Id, selectedShapeId, StringComparison.Ordinal))
            ?? document.Shapes[0];
    }

    private string MakeUniqueShapeId(string baseId)
    {
        if (!document.Shapes.Any(s => string.Equals(s.Id, baseId, StringComparison.Ordinal)))
        {
            return baseId;
        }

        for (int i = 2; ; i++)
        {
            string candidate = $"{baseId}-{i}";
            if (!document.Shapes.Any(s => string.Equals(s.Id, candidate, StringComparison.Ordinal)))
            {
                return candidate;
            }
        }
    }

    private void AddShapePreset(CustomShapeSpec shape)
    {
        var list = document.Shapes.ToList();
        list.Add(shape);
        document = document with { Shapes = list };
        selectedShapeId = shape.Id;
        shapeStudio.SelectedLayerIndex = 0;
        shapeStudio.SelectedSegmentIndex = -1;
        isDirty = true;
        history.Record(document, selectedNodePath);
        statusMessage = $"Added shape '{shape.Name}'.";
    }

    private void ReplaceShapeInDocument(CustomShapeSpec updated, bool recordUndo)
    {
        var list = document.Shapes.ToList();
        int idx = list.FindIndex(s => string.Equals(s.Id, updated.Id, StringComparison.Ordinal));
        if (idx < 0)
        {
            return;
        }

        list[idx] = updated;
        document = document with { Shapes = list };
        isDirty = true;
        if (recordUndo)
        {
            history.Record(document, selectedNodePath);
        }
    }

    private void MutateSelectedShapeLayer(Func<ShapeLayerSpec, ShapeLayerSpec> mutator, string message)
    {
        CustomShapeSpec? shape = GetSelectedShape();
        if (shape is null || shapeStudio.SelectedLayerIndex < 0 || shapeStudio.SelectedLayerIndex >= shape.EffectiveLayers.Count)
        {
            return;
        }

        var layers = shape.EffectiveLayers.ToList();
        layers[shapeStudio.SelectedLayerIndex] = mutator(layers[shapeStudio.SelectedLayerIndex]);
        ReplaceShapeInDocument(shape with { Layers = layers }, recordUndo: true);
        statusMessage = message;
    }

    private void ConvertSelectedShapeSegment(ShapeSegmentKind kind)
    {
        CustomShapeSpec? shape = GetSelectedShape();
        if (shape is null)
        {
            return;
        }

        int segIdx = shapeStudio.SelectedSegmentIndex;
        if (segIdx < 0 && shapeStudio.SelectedLayerIndex >= 0 && shapeStudio.SelectedLayerIndex < shape.EffectiveLayers.Count)
        {
            segIdx = shape.EffectiveLayers[shapeStudio.SelectedLayerIndex].EffectiveSegments.Count - 1;
        }

        if (segIdx < 0)
        {
            statusMessage = "Select or add a path segment first.";
            return;
        }

        CustomShapeSpec updated = ShapeStudioCanvas.ConvertSegmentKind(shape, shapeStudio.SelectedLayerIndex, segIdx, kind);
        ReplaceShapeInDocument(updated, recordUndo: true);
        shapeStudio.SelectedSegmentIndex = segIdx;
        statusMessage = $"Converted segment {segIdx} to {kind}.";
    }

    private void AttachSelectedShapeToNode()
    {
        CustomShapeSpec? shape = GetSelectedShape();
        if (shape is null || string.IsNullOrWhiteSpace(selectedNodePath))
        {
            statusMessage = "Select both a shape and a scene node to attach.";
            return;
        }

        MutationResult res = SceneDocumentMutations.UpdateNode(document, selectedNodePath, node => node with { ShapeId = shape.Id });
        if (res.Succeeded)
        {
            document = res.Document;
            isDirty = true;
            history.Record(document, selectedNodePath);
            statusMessage = $"Attached shape '{shape.Name}' to '{selectedNodePath}'.";
        }
    }

    private void DetachShapeFromSelectedNode()
    {
        if (string.IsNullOrWhiteSpace(selectedNodePath))
        {
            return;
        }

        MutationResult res = SceneDocumentMutations.UpdateNode(
            document,
            selectedNodePath,
            node => node with { ShapeId = null, ProjectShape = null });
        if (res.Succeeded)
        {
            document = res.Document;
            isDirty = true;
            history.Record(document, selectedNodePath);
            statusMessage = $"Detached shape from '{selectedNodePath}'.";
        }
    }

    public bool AttachProjectShape(int projectShapeIndex)
    {
        if (projectWorkspace is null || projectShapeIndex < 0 || projectShapeIndex >= projectWorkspace.Shapes.Count)
        {
            statusMessage = "Open a .csproj with [UiShape] / IElementPaintAspect types first.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(selectedNodePath))
        {
            statusMessage = "Select a scene node first to attach a project shape.";
            return false;
        }

        ProjectShapeDescriptor shape = projectWorkspace.Shapes[projectShapeIndex];
        var attachment = new ProjectShapeAttachmentSpec(
            TypeName: shape.Name,
            Namespace: string.IsNullOrWhiteSpace(shape.Namespace) ? null : shape.Namespace,
            DisplayName: string.IsNullOrWhiteSpace(shape.DisplayName) ? shape.Name : shape.DisplayName);

        MutationResult res = SceneDocumentMutations.UpdateNode(
            document,
            selectedNodePath,
            node => node with { ProjectShape = attachment });
        if (!res.Succeeded)
        {
            statusMessage = res.Error ?? "Failed to attach project shape.";
            return false;
        }

        document = res.Document;
        isDirty = true;
        history.Record(document, selectedNodePath);
        statusMessage = $"Attached project shape '{attachment.DisplayName}' to '{selectedNodePath}'.";
        return true;
    }

    public bool OpenProjectShapeInStudio(int projectShapeIndex)
    {
        if (projectWorkspace is null || projectShapeIndex < 0 || projectShapeIndex >= projectWorkspace.Shapes.Count)
        {
            statusMessage = "Open a .csproj with generated shape files first.";
            return false;
        }

        ProjectShapeDescriptor descriptor = projectWorkspace.Shapes[projectShapeIndex];
        ShapeImportResult imported = CSharpShapeImporter.ImportFromFile(descriptor.FilePath, descriptor.Name);
        if (!imported.Succeeded || imported.Shape is null)
        {
            statusMessage = imported.Error ?? $"Could not import shape '{descriptor.Name}'.";
            return false;
        }

        CustomShapeSpec shape = imported.Shape;
        List<CustomShapeSpec> shapes = document.Shapes.ToList();
        int existingIdx = shapes.FindIndex(s => string.Equals(s.Id, shape.Id, StringComparison.Ordinal));
        if (existingIdx >= 0)
        {
            shapes[existingIdx] = shape;
        }
        else
        {
            shapes.Add(shape);
        }

        document = document with { Shapes = shapes };
        selectedShapeId = shape.Id;
        shapeStudio.SelectedLayerIndex = 0;
        shapeStudio.SelectedSegmentIndex = -1;
        ActivateDockPanel(DockPanelId.Shape);
        isDirty = true;
        history.Record(document, selectedNodePath);
        statusMessage = $"Imported project shape '{shape.Name}' ({shape.EffectiveLayers.Count} layer(s)) into Shape Studio.";
        return true;
    }

    private void CopySelectedShapeAspectCode()
    {
        CustomShapeSpec? shape = GetSelectedShape();
        if (shape is null)
        {
            statusMessage = "No shape selected to export.";
            return;
        }

        string code = CSharpShapeAspectGenerator.GenerateStandalone(shape, codeNamespace);
        clipboard?.TryWriteText(code);
        statusMessage = $"Copied {CSharpShapeAspectGenerator.GenerateAspectClassName(shape)} C# ({code.Length} chars).";
    }

    private void DescribeShapeStudioPanel(UiBuilder ui)
    {
        CustomShapeSpec? active = GetSelectedShape();

        using (ui.OpenElement("shape-presets-row", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight)
            }
        }))
        {
            DescribeIconButton(ui, "sh-add-star", DesignerIcon.Plus, "Add a star", "shape-add-star", "Star", grow: true);
            DescribeIconButton(ui, "sh-add-wave", DesignerIcon.Plus, "Add a wave", "shape-add-wave", "Wave", grow: true);
            DescribeIconButton(ui, "sh-add-circle", DesignerIcon.Plus, "Add a circle", "shape-add-circle", "Circle", grow: true);
        }

        using (ui.OpenElement("shape-tools-row", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight)
            }
        }))
        {
            DescribeToggleButton(ui, "sh-t-move", "Move", "shape-tool-move", shapeStudio.ActiveTool == ShapeToolKind.SelectMove, 56);
            DescribeToggleButton(ui, "sh-t-pt", "Point", "shape-tool-point", shapeStudio.ActiveTool == ShapeToolKind.AddPoint, 54,
                name: "Add points");
            DescribeToggleButton(ui, "sh-t-crv", "Curve", "shape-tool-curve", shapeStudio.ActiveTool == ShapeToolKind.AddCurve, 54,
                name: "Add curves");
            DescribeToggleButton(ui, "sh-t-ov", "Oval", "shape-tool-ellipse", shapeStudio.ActiveTool == ShapeToolKind.AddEllipse, 50,
                name: "Add ovals");
            DescribeToggleButton(ui, "sh-t-sn", "Snap", "shape-toggle-snap", shapeStudio.SnapToGrid, 44);
        }

        using (ui.OpenElement("shape-seg-row", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight)
            }
        }))
        {
            DescribeSmallButton(ui, "sh-seg-l", "Line", "shape-seg-line", 52);
            DescribeSmallButton(ui, "sh-seg-q", "Quad", "shape-seg-quad", 52);
            DescribeSmallButton(ui, "sh-seg-c", "Cubic", "shape-seg-cubic", 54);
            DescribeSmallButton(ui, "sh-seg-a", "Arc", "shape-seg-arc", 46);
            DescribeSmallButton(ui, "sh-seg-cl", "Close", "shape-toggle-closed", 56);
        }

        using (ui.OpenElement("shape-attach-row", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight)
            }
        }))
        {
            DescribeSmallButton(ui, "sh-attach", "Attach Node", "shape-attach-node", 94, AccentFill);
            DescribeSmallButton(ui, "sh-detach", "Detach", "shape-detach-node", 68);
            DescribeSmallButton(ui, "sh-copy", "Copy C#", "shape-copy-cs", 104);
        }

        for (int i = 0; i < document.Shapes.Count && i < 6; i++)
        {
            CustomShapeSpec s = document.Shapes[i];
            bool isSel = active is not null && string.Equals(s.Id, active.Id, StringComparison.Ordinal);
            using (ui.OpenElement($"sh-item-{i}", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Padding: RowTextInset)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(ControlHeight)
                },
                Background = isSel ? new ElementBackground(AccentFill, 4) : null,
                Border = isSel ? new ElementBorder(AccentBorder, 1, 4) : null,
                Text = new ElementText($"{s.Name} ({s.EffectiveLayers.Count}L)", SmallStyle, isSel ? OnAccent : Foreground),
                Interaction = new ElementInteraction($"shape-select:{s.Id}", 4),
                PaintAspects = [TextButtonName]
            })) { }
        }

        if (active is not null)
        {
            for (int i = 0; i < active.EffectiveLayers.Count && i < 6; i++)
            {
                ShapeLayerSpec layer = active.EffectiveLayers[i];
                bool isSel = i == shapeStudio.SelectedLayerIndex;
                string info = layer.Kind == ShapeLayerKind.Ellipse
                    ? $"Layer {i}: Ellipse ({layer.Id})"
                    : $"Layer {i}: Path {layer.EffectiveSegments.Count}seg ({(layer.IsClosed ? "Closed" : "Open")})";
                using (ui.OpenElement($"sh-layer-{i}", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Row, Padding: RowTextInset)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Fixed(ControlHeight)
                    },
                    Background = isSel ? new ElementBackground(AccentFill, 4) : null,
                    Border = isSel ? new ElementBorder(AccentBorder, 1, 4) : null,
                    Text = new ElementText(info, MonoStyle, isSel ? OnAccent : Foreground),
                    Interaction = new ElementInteraction($"shape-layer-select:{i}", 4),
                    PaintAspects = [TextButtonName]
                })) { }
            }
        }

        if (projectWorkspace is not null && projectWorkspace.Shapes.Count > 0)
        {
            using (ui.OpenElement("sh-proj-hdr", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(16) },
                Text = new ElementText($"PROJECT SHAPES ({projectWorkspace.Shapes.Count})", HeadingStyle, Muted)
            })) { }

            for (int i = 0; i < projectWorkspace.Shapes.Count && i < 6; i++)
            {
                ProjectShapeDescriptor ps = projectWorkspace.Shapes[i];
                using (ui.OpenElement($"sh-proj-row-{i}", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Fixed(ControlHeight)
                    }
                }))
                {
                    using (ui.OpenElement($"sh-proj-lbl-{i}", new ElementOptions
                    {
                        Layout = new ElementLayout(ElementDirection.Row, Padding: RowTextInset)
                        {
                            Width = ElementSize.Grow,
                            Height = ElementSize.Grow
                        },
                        Background = new ElementBackground(InputSurface, 3),
                        Border = new ElementBorder(PanelBorder, 1, 3),
                        Text = new ElementText(ps.DisplayName, MonoStyle, Foreground)
                    })) { }

                    DescribeSmallButton(ui, $"sh-proj-att-{i}", "Attach", $"shape-attach-project:{i}", 52, AccentFill, beside: true);
                    DescribeSmallButton(ui, $"sh-proj-ed-{i}", "Edit", $"shape-open-project:{i}", 42, beside: true);
                }
            }
        }
    }

    public int ScanWidgetsFromPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return 0;
        }

        IReadOnlyList<WidgetDescriptor> found = WidgetCatalogScanner.ScanDirectory(path);
        discoveredWidgets = found;
        SyncPreviewWidgetResolver();
        lastScannedWidgetSource = path;
        statusMessage = found.Count > 0
            ? $"Discovered {found.Count} [UiWidget] method(s) in '{Path.GetFileName(path)}'."
            : $"No [UiWidget] methods found in '{Path.GetFileName(path)}'.";
        return found.Count;
    }

    public bool InsertDiscoveredWidget(string widgetId)
    {
        WidgetDescriptor? descriptor = discoveredWidgets.FirstOrDefault(w =>
            string.Equals(w.Id, widgetId, StringComparison.Ordinal));
        if (descriptor is null)
        {
            statusMessage = $"Widget '{widgetId}' not found in toolbox.";
            return false;
        }

        SceneNode widgetNode = descriptor.CreateSceneNode();
        MutationResult res = SceneDocumentMutations.AddChild(document, selectedNodePath, widgetNode);
        if (!res.Succeeded)
        {
            statusMessage = res.Error ?? "Failed to insert widget.";
            return false;
        }

        document = res.Document;
        selectedNodePath = res.SelectedPath;
        isDirty = true;
        history.Record(document, selectedNodePath);
        statusMessage = $"Inserted widget '{descriptor.DisplayName}' at '{selectedNodePath}'.";
        return true;
    }

    private void DescribeToolboxPanel(UiBuilder ui)
    {
        using (ui.OpenElement("tb-scan-row", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight)
            }
        }))
        {
            DescribeSmallButton(ui, "tb-scan", "Scan Project [UiWidget]...", "widgets-scan-project", 276, AccentFill);
        }

        using (ui.OpenElement("tb-builtins-hdr", new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(18) },
            Text = new ElementText("BUILT-IN TEMPLATES", HeadingStyle, Muted)
        })) { }

        using (ui.OpenElement("tb-tpl-row1", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight)
            }
        }))
        {
            DescribeIconButton(ui, "tb-btn", DesignerIcon.Plus, "Add a button", "tpl:Button", "Button", grow: true);
            DescribeIconButton(ui, "tb-card", DesignerIcon.Plus, "Add a card", "tpl:Card", "Card", grow: true);
            DescribeIconButton(ui, "tb-bar", DesignerIcon.Plus, "Add a toolbar", "tpl:Toolbar", "Toolbar", grow: true);
        }

        using (ui.OpenElement("tb-tpl-row2", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight)
            }
        }))
        {
            DescribeIconButton(ui, "tb-inp", DesignerIcon.Plus, "Add an input", "tpl:InputField", "Input", grow: true);
            DescribeIconButton(ui, "tb-dd", DesignerIcon.Plus, "Add a dropdown menu", "tpl:DropdownOverlay", "Menu", grow: true);
            DescribeIconButton(ui, "tb-mod", DesignerIcon.Plus, "Add a modal", "tpl:ModalOverlay", "Modal", grow: true);
        }

        string appHeader = lastScannedWidgetSource is null
            ? "APP WIDGETS (0 scanned)"
            : $"APP WIDGETS ({discoveredWidgets.Count} from {Path.GetFileName(lastScannedWidgetSource)})";
        using (ui.OpenElement("tb-app-hdr", new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(18) },
            Text = new ElementText(appHeader, HeadingStyle, Muted)
        })) { }

        if (discoveredWidgets.Count == 0)
        {
            using (ui.OpenElement("tb-empty", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fit },
                Text = new ElementText("Decorate reusable UiBuilder methods with [UiWidget] and click Scan Project.", BodyStyle, Muted, Wrap: true)
            })) { }
            return;
        }

        for (int i = 0; i < discoveredWidgets.Count && i < 12; i++)
        {
            WidgetDescriptor w = discoveredWidgets[i];
            string tag = w.IsExplicitAttribute ? "[UiWidget]" : "[Helper]";
            string paramHint = w.Parameters.Count > 0 ? $" ({FormatWidgetParams(w)})" : string.Empty;
            string label = $"{tag} {w.DisplayName}{paramHint}";
            using (ui.OpenElement($"tb-w-row-{i}", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(ControlHeight)
                }
            }))
            {
                using (ui.OpenElement($"tb-w-{i}", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Row, Padding: RowTextInset)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Grow
                    },
                    Background = new ElementBackground(ButtonSurface, 4),
                    Border = new ElementBorder(ControlBorder, 1, 4),
                    Text = new ElementText(label, SmallStyle, Foreground),
                    Interaction = new ElementInteraction($"widget-insert:{w.Id}", 4)
                })) { }

                DescribeSmallButton(ui, $"tb-w-edit-{i}", "Edit", $"widget-edit:{w.Id}", 44, AccentFill, beside: true);
            }
        }
    }

    internal bool OpenWidgetForEditing(string widgetId)
    {
        WidgetDescriptor? widget = discoveredWidgets.FirstOrDefault(w =>
            string.Equals(w.Id, widgetId, StringComparison.Ordinal))
            ?? projectWorkspace?.Widgets.FirstOrDefault(w =>
                string.Equals(w.Id, widgetId, StringComparison.Ordinal));
        if (widget is null)
        {
            statusMessage = $"Widget '{widgetId}' not found.";
            return false;
        }

        return OpenWidgetDescriptorForEditing(widget);
    }

    internal bool OpenSelectedWidgetForEditing()
    {
        SceneNode? selected = SceneDocumentMutations.FindNodeByPath(document, selectedNodePath);
        if (selected?.Widget is not { } inv)
        {
            statusMessage = "Select a widget node first.";
            return false;
        }

        IReadOnlyList<WidgetDescriptor> catalog = discoveredWidgets.Count > 0
            ? discoveredWidgets
            : (projectWorkspace?.Widgets ?? Array.Empty<WidgetDescriptor>());

        WidgetDescriptor? match = catalog.FirstOrDefault(w =>
            string.Equals(w.MethodName, inv.MethodName, StringComparison.Ordinal) &&
            (string.Equals(w.DeclaringTypeName, inv.DeclaringType, StringComparison.Ordinal) ||
             w.DeclaringTypeName.EndsWith("." + inv.DeclaringType, StringComparison.Ordinal)))
            ?? catalog.FirstOrDefault(w =>
                string.Equals(w.MethodName, inv.MethodName, StringComparison.Ordinal));

        if (match is null)
        {
            statusMessage = $"Source method '{inv.DeclaringType}.{inv.MethodName}' was not found in scanned widgets.";
            return false;
        }

        return OpenWidgetDescriptorForEditing(match);
    }

    private bool OpenWidgetDescriptorForEditing(WidgetDescriptor widget)
    {
        // Guard against recursive / duplicate widget sessions on the stack.
        if (widgetEditStack.Count > 0)
        {
            WidgetEditSession[] ordered = widgetEditStack.Reverse().ToArray();
            for (int i = 0; i < ordered.Length; i++)
            {
                if (!IsSameWidget(ordered[i].Widget, widget))
                {
                    continue;
                }

                int existingLevel = i + 1;
                if (existingLevel == ordered.Length)
                {
                    statusMessage = $"Already editing widget '{widget.MethodName}'.";
                    return false;
                }

                bool hasDirtyDescendant = isDirty;
                for (int j = existingLevel + 1; j < ordered.Length; j++)
                {
                    if (ordered[j].ParentIsDirty)
                    {
                        hasDirtyDescendant = true;
                        break;
                    }
                }

                if (hasDirtyDescendant)
                {
                    statusMessage = $"Widget '{widget.MethodName}' is already open earlier in the breadcrumb trail; save or click its breadcrumb to switch back.";
                    return false;
                }

                return JumpToWidgetBreadcrumbLevel(existingLevel);
            }
        }

        WidgetImportResult imported;
        if (projectWorkspace is not null)
        {
            imported = CSharpSceneImporter.ImportWidget(projectWorkspace, widget);
        }
        else if (!string.IsNullOrWhiteSpace(widget.SourceFilePath) && File.Exists(widget.SourceFilePath))
        {
            string src = File.ReadAllText(widget.SourceFilePath);
            imported = CSharpSceneImporter.ImportWidgetFromSource(
                src,
                widget.DeclaringTypeName,
                widget.MethodName,
                Array.Empty<ProjectModelDescriptor>(),
                widget.Parameters.Count + (widget.AcceptsId ? 1 : 0));
        }
        else
        {
            statusMessage = $"Source file for widget '{widget.DisplayName}' is not available.";
            return false;
        }

        if (!imported.Succeeded || imported.Document is null)
        {
            statusMessage = imported.Error ?? $"Failed to open widget '{widget.DisplayName}'.";
            return false;
        }

        var parentSamples = new Dictionary<string, string>(runtimeState.ModelValues, StringComparer.Ordinal);
        widgetEditStack.Push(new WidgetEditSession(
            widget,
            imported.ModelParameterName,
            imported.Parameters,
            document,
            hasOpenScene,
            selectedNodePath,
            selectedOverlayId,
            activeProjectScene,
            activeProjectModel,
            isDirty,
            currentFilePath,
            codeClassName,
            mode,
            parentSamples));

        document = imported.Document;
        hasOpenScene = true;
        activeProjectScene = null;
        activeProjectModel = imported.BoundModel;
        selectedNodePath = document.RootNodes.Count > 0 ? SceneDocumentMutations.GetSegment(document.RootNodes[0], 0) : null;
        selectedOverlayId = null;
        currentFilePath = widget.SourceFilePath;
        codeClassName = widget.DeclaringTypeName;
        isDirty = false;
        collapsedPaths.Clear();
        history.Reset(document, selectedNodePath);
        runtimeState.ResetToInitial(document);
        runtimeState.SyncModelSchema(activeProjectModel);
        animationEngine.Reset(document, runtimeState);

        if (activeProjectModel is not null)
        {
            ActivateDockPanel(DockPanelId.WidgetData);
        }
        else
        {
            ActivateDockPanel(DockPanelId.Inspector);
        }
        SyncModelSampleEditors();

        string modelNote = activeProjectModel is not null
            ? (imported.ModelParameterName is not null
                ? $" (model: {activeProjectModel.Name} {imported.ModelParameterName})"
                : $" ({activeProjectModel.Properties.Count} param(s))")
            : string.Empty;
        statusMessage = $"Editing widget {widget.DeclaringTypeName}.{widget.MethodName}{modelNote}.";
        return true;
    }

    internal bool SaveAndCloseWidgetEditor(bool promoteToUiWidgetAttribute = true)
    {
        if (widgetEditStack.Count == 0)
        {
            return false;
        }

        WidgetEditSession session = widgetEditStack.Peek();
        if (projectWorkspace is null)
        {
            statusMessage = "Open a .csproj project to save widget changes back to C#.";
            return false;
        }

        ProjectWriteResult result = ProjectWriter.SaveWidgetToProject(
            projectWorkspace,
            session.Widget,
            document,
            activeProjectModel,
            session.ModelParameterName,
            promoteToUiWidgetAttribute);

        if (!result.Succeeded)
        {
            statusMessage = result.Error ?? result.Message;
            return false;
        }

        RestoreWidgetEditParent(widgetEditStack.Pop());
        RefreshProject();
        RebindWidgetEditStackDescriptors();
        statusMessage = result.Message;
        return true;
    }

    internal bool CloseWidgetEditorWithoutSaving()
    {
        if (widgetEditStack.Count == 0)
        {
            return false;
        }

        WidgetEditSession session = widgetEditStack.Pop();
        RestoreWidgetEditParent(session);
        statusMessage = $"Closed widget '{session.Widget.MethodName}' and returned to '{document.Name}'.";
        return true;
    }

    internal bool JumpToWidgetBreadcrumbLevel(int targetLevel)
    {
        if (widgetEditStack.Count == 0 || targetLevel < 0 || targetLevel >= widgetEditStack.Count)
        {
            return false;
        }

        int levelsPopped = 0;
        WidgetEditSession? restored = null;
        while (widgetEditStack.Count > targetLevel)
        {
            restored = widgetEditStack.Pop();
            levelsPopped++;
        }

        if (restored is null)
        {
            return false;
        }

        RestoreWidgetEditParent(restored);
        statusMessage = targetLevel == 0
            ? $"Returned to root '{document.Name}' without saving ({levelsPopped} widget level(s) closed)."
            : $"Returned to widget '{document.Name}' without saving ({levelsPopped} level(s) up).";
        return true;
    }

    internal bool CloseAllWidgetEditorsWithoutSaving() => JumpToWidgetBreadcrumbLevel(0);

    internal bool SaveAllWidgetsAndReturnToRoot(bool promoteToUiWidgetAttribute = true)
    {
        if (widgetEditStack.Count == 0)
        {
            return false;
        }

        if (projectWorkspace is null)
        {
            statusMessage = "Open a .csproj project to save widget changes back to C#.";
            return false;
        }

        var savedNames = new List<string>();
        while (widgetEditStack.Count > 0)
        {
            WidgetEditSession session = widgetEditStack.Peek();
            if (isDirty)
            {
                ProjectWriteResult result = ProjectWriter.SaveWidgetToProject(
                    projectWorkspace,
                    session.Widget,
                    document,
                    activeProjectModel,
                    session.ModelParameterName,
                    promoteToUiWidgetAttribute);

                if (!result.Succeeded)
                {
                    statusMessage = result.Error ?? result.Message;
                    return false;
                }

                savedNames.Add(session.Widget.MethodName);
            }

            RestoreWidgetEditParent(widgetEditStack.Pop());
        }

        if (savedNames.Count > 0)
        {
            RefreshProject();
            statusMessage = $"Saved {savedNames.Count} widget(s) ({string.Join(", ", savedNames)}) and returned to '{document.Name}'.";
        }
        else
        {
            statusMessage = $"No unsaved widget edits; returned to '{document.Name}'.";
        }

        return true;
    }

    private void RebindWidgetEditStackDescriptors()
    {
        if (widgetEditStack.Count == 0 || projectWorkspace is null)
        {
            return;
        }

        WidgetEditSession[] ordered = widgetEditStack.Reverse().ToArray();
        widgetEditStack.Clear();
        foreach (WidgetEditSession session in ordered)
        {
            WidgetDescriptor? refreshed = projectWorkspace.Widgets.FirstOrDefault(w => IsSameWidget(w, session.Widget));
            widgetEditStack.Push(refreshed is not null ? session with { Widget = refreshed } : session);
        }
    }

    private static bool IsSameWidget(WidgetDescriptor a, WidgetDescriptor b) =>
        string.Equals(a.Id, b.Id, StringComparison.Ordinal) ||
        (string.Equals(a.DeclaringTypeName, b.DeclaringTypeName, StringComparison.Ordinal) &&
         string.Equals(a.MethodName, b.MethodName, StringComparison.Ordinal) &&
         a.Parameters.Count == b.Parameters.Count);

    private void RestoreWidgetEditParent(WidgetEditSession session)
    {
        document = session.ParentDocument;
        hasOpenScene = session.ParentHasOpenScene;
        selectedNodePath = session.ParentSelectedNodePath;
        selectedOverlayId = session.ParentSelectedOverlayId;
        activeProjectScene = session.ParentProjectScene;
        activeProjectModel = session.ParentProjectModel;
        isDirty = session.ParentIsDirty;
        currentFilePath = session.ParentFilePath;
        codeClassName = session.ParentCodeClassName;
        mode = session.ParentMode;
        collapsedPaths.Clear();
        history.Reset(document, selectedNodePath);
        runtimeState.ResetToInitial(document);
        runtimeState.SyncModelSchema(activeProjectModel);
        foreach (KeyValuePair<string, string> kvp in session.ParentModelValues)
        {
            runtimeState.SetModelValue(kvp.Key, kvp.Value);
        }
        animationEngine.Reset(document, runtimeState);
        if (widgetEditStack.Count > 0 && activeProjectModel is not null)
        {
            ActivateDockPanel(DockPanelId.WidgetData);
        }
        else
        {
            EnsureValidActiveDockPanels();
        }
        SyncModelSampleEditors();
    }

    internal void SetModelSampleValue(string propertyName, string value)
    {
        if (string.IsNullOrWhiteSpace(propertyName))
        {
            return;
        }

        runtimeState.SetModelValue(propertyName, value);
        if (document.ModelBinding is { } binding)
        {
            var nextSamples = binding.SampleValues is not null
                ? new Dictionary<string, string>(binding.SampleValues, StringComparer.Ordinal)
                : new Dictionary<string, string>(StringComparer.Ordinal);
            nextSamples[propertyName] = value;
            document = document with { ModelBinding = binding with { SampleValues = nextSamples } };
        }

        editing.SyncValue($"model-sample:{propertyName}", value);
        statusMessage = $"Test value {propertyName} = \"{value}\"";
    }

    private void SyncPreviewWidgetResolver() =>
        previewWidgetResolver.Update(projectWorkspace, discoveredWidgets);

    private WidgetImportResult? ResolveSelectedWidgetImport(out SceneNode? selectedWidgetNode)
    {
        selectedWidgetNode = SceneDocumentMutations.FindNodeByPath(document, selectedNodePath);
        if (selectedWidgetNode?.Widget is not { } widgetSpec)
        {
            return null;
        }

        return previewWidgetResolver.TryResolve(widgetSpec, out _, out WidgetImportResult? imported)
            ? imported
            : null;
    }

    private string GetEffectiveWidgetMockValue(WidgetInvocationSpec widgetSpec, ProjectModelProperty prop)
    {
        if (widgetSpec.MockValues is not null &&
            widgetSpec.MockValues.TryGetValue(prop.Name, out string? explicitMock))
        {
            return explicitMock;
        }

        if (runtimeState.GetModelValue(prop.Name) is { } parentVal)
        {
            return parentVal;
        }

        return prop.DefaultSampleValue;
    }

    private string? GetSelectedWidgetMockValue(string propertyName)
    {
        if (ResolveSelectedWidgetImport(out SceneNode? selectedNode) is { BoundModel: { } model } &&
            selectedNode?.Widget is { } widgetSpec)
        {
            ProjectModelProperty? prop = model.Properties.FirstOrDefault(p =>
                string.Equals(p.Name, propertyName, StringComparison.Ordinal));
            if (prop is not null)
            {
                return GetEffectiveWidgetMockValue(widgetSpec, prop);
            }
        }

        return selectedNode?.Widget?.MockValues is not null &&
               selectedNode.Widget.MockValues.TryGetValue(propertyName, out string? v)
            ? v
            : null;
    }

    private void SetSelectedWidgetMockValue(string propertyName, string value)
    {
        if (string.IsNullOrWhiteSpace(propertyName))
        {
            return;
        }

        MutateSelected(n =>
        {
            if (n.Widget is null)
            {
                return n;
            }

            var nextMocks = n.Widget.MockValues is not null
                ? new Dictionary<string, string>(n.Widget.MockValues, StringComparer.Ordinal)
                : new Dictionary<string, string>(StringComparer.Ordinal);
            nextMocks[propertyName] = value;
            return n with { Widget = n.Widget with { MockValues = nextMocks } };
        });

        editing.SyncValue($"widget-mock:{propertyName}", value);
        statusMessage = $"Widget mock {propertyName} = \"{value}\"";
    }

    private void ResetSelectedWidgetMockValues()
    {
        MutateSelected(n => n.Widget is null ? n : n with { Widget = n.Widget with { MockValues = null } });
        SyncModelSampleEditors();
        statusMessage = "Reset selected widget mock values to defaults.";
    }

    private void DescribeWidgetDataPanel(UiBuilder ui)
    {
        if (IsEditingWidget && widgetEditStack.Peek() is { } session)
        {
            using (ui.OpenElement("wd-sig", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fit },
                Text = new ElementText($"{session.Widget.DeclaringTypeName}.{session.Widget.MethodName}({FormatWidgetParams(session.Widget)})", MonoStyle, Foreground)
            })) { }

            string badgeNote = session.Widget.IsExplicitAttribute
                ? "Decorated with [UiWidget]"
                : "Inferred helper (Save & Close adds [UiWidget])";
            using (ui.OpenElement("wd-attr-note", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fit },
                Text = new ElementText(badgeNote, SmallStyle, Muted)
            })) { }

            using (ui.OpenElement("wd-actions", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Gap: 6)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(ControlHeight)
                }
            }))
            {
                DescribeSmallButton(ui, "wd-save", "Save & Back", "widget-save-close", 132, AccentFill);
                DescribeSmallButton(ui, "wd-back", "Back", "widget-close", 132);
            }

            if (widgetEditStack.Count > 1)
            {
                using (ui.OpenElement("wd-actions-nested", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Row, Gap: 6)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Fixed(ControlHeight)
                    }
                }))
                {
                    DescribeSmallButton(ui, "wd-save-all", "Save All -> Root", "widget-save-all", 132, AccentFill);
                    DescribeSmallButton(ui, "wd-root", "Skip to Root", "widget-root", 132);
                }
            }
        }

        bool renderedAnyMockSection = false;
        SceneNode? selectedNode = SceneDocumentMutations.FindNodeByPath(document, selectedNodePath);
        if (selectedNode?.Widget is { } selectedNestedWidget)
        {
            using (ui.OpenElement("wd-selected-widget", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Padding: 5, Gap: 6)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(30),
                    AlignY = ElementAlign.Center
                },
                Background = new ElementBackground(InputSurface, 5),
                Border = new ElementBorder(AccentBorder, 1, 5)
            }))
            {
                using (ui.OpenElement("lbl", new ElementOptions
                {
                    Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fit },
                    Text = new ElementText(selectedNestedWidget.MethodName, MonoStyle, Foreground)
                })) { }

                DescribeSmallButton(ui, "wd-edit-into", "Edit Into ->", "widget-edit-selected", 92, AccentFill, beside: true);
            }

            WidgetImportResult? selectedImport = ResolveSelectedWidgetImport(out _);
            if (selectedImport?.BoundModel is { Properties.Count: > 0 } selectedWidgetModel)
            {
                renderedAnyMockSection = true;
                using (ui.OpenElement("wd-wmock-hdr-row", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Row, Gap: 6)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Fixed(ControlHeight),
                        AlignY = ElementAlign.Center
                    }
                }))
                {
                    DescribeHeading(ui, "wd-wmock-hdr", $"WIDGET MOCK: {selectedWidgetModel.Name}", AccentBorder);

                    if (selectedNestedWidget.MockValues is { Count: > 0 })
                    {
                        DescribeSmallButton(ui, "wd-mock-reset", "Reset", "widget-mock-reset", 54, beside: true);
                    }
                }

                for (int i = 0; i < selectedWidgetModel.Properties.Count && i < 12; i++)
                {
                    ProjectModelProperty prop = selectedWidgetModel.Properties[i];
                    if (prop.Kind == ModelPropertyKind.Bool)
                    {
                        string val = GetEffectiveWidgetMockValue(selectedNestedWidget, prop);
                        bool isTrue = string.Equals(val, "true", StringComparison.OrdinalIgnoreCase);
                        DescribeToggleButton(
                            ui,
                            $"wd-wmock-bool-{i}",
                            $"{prop.Name}: {(isTrue ? "true" : "false")}",
                            $"widget-mock-toggle:{prop.Name}",
                            isTrue,
                            276);
                    }
                    else
                    {
                        DescribeEditorRow(ui, $"wd-wmock-prop-{i}", prop.Name, $"widget-mock:{prop.Name}");
                    }
                }
            }
        }

        if (activeProjectModel is { Properties.Count: > 0 })
        {
            renderedAnyMockSection = true;
            string paramLabel = IsEditingWidget
                ? (ActiveWidgetModelParameterName is { } pName
                    ? $"MODEL INTENT: {activeProjectModel.Name} ({pName})"
                    : $"WIDGET PARAMETERS: {activeProjectModel.Name}")
                : $"SCENE MODEL MOCK DATA: {activeProjectModel.Name}";
            using (ui.OpenElement("wd-model-hdr", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(18) },
                Text = new ElementText(paramLabel, HeadingStyle, AccentBorder)
            })) { }

            for (int i = 0; i < activeProjectModel.Properties.Count && i < 12; i++)
            {
                ProjectModelProperty prop = activeProjectModel.Properties[i];
                if (prop.Kind == ModelPropertyKind.Bool)
                {
                    string val = runtimeState.GetModelValue(prop.Name) ?? prop.DefaultSampleValue;
                    bool isTrue = string.Equals(val, "true", StringComparison.OrdinalIgnoreCase);
                    DescribeToggleButton(
                        ui,
                        $"wd-bool-{i}",
                        $"{prop.Name}: {(isTrue ? "true" : "false")}",
                        $"model-sample-toggle:{prop.Name}",
                        isTrue,
                        276);
                }
                else
                {
                    DescribeEditorRow(ui, $"wd-prop-{i}", prop.Name, $"model-sample:{prop.Name}");
                }
            }
        }

        if (!renderedAnyMockSection)
        {
            using (ui.OpenElement("wd-no-model", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fit },
                Text = new ElementText("No model parameters detected for this widget. Edit its visual hierarchy directly in the canvas.", BodyStyle, Muted, Wrap: true)
            })) { }
        }
    }

    private static string FormatWidgetParams(WidgetDescriptor widget)
    {
        if (widget.Parameters.Count == 0)
        {
            return string.Empty;
        }

        return string.Join(", ", widget.Parameters.Take(2).Select(p => $"{p.TypeName} {p.Name}"))
               + (widget.Parameters.Count > 2 ? ", ..." : string.Empty);
    }

    internal bool OpenProject(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            ProjectWorkspace opened = ProjectWorkspaceLoader.LoadFromDirectory(path);
            CloseSourceFile(discardChanges: true);
            sourceFilesDirectory = null;
            projectWorkspace = opened;
            discoveredWidgets = projectWorkspace.Widgets;
            SyncPreviewWidgetResolver();
            lastScannedWidgetSource = string.IsNullOrWhiteSpace(projectWorkspace.ProjectFilePath)
                ? projectWorkspace.ProjectDirectory
                : projectWorkspace.ProjectFilePath;
            codeNamespace = projectWorkspace.RootNamespace;
            ClearActiveScene();
            showWelcomeScreen = false;
            dockContextMenu = null;
            recentProjects = recentProjectsStore.RecordProject(
                string.IsNullOrWhiteSpace(projectWorkspace.ProjectFilePath)
                    ? projectWorkspace.ProjectDirectory
                    : projectWorkspace.ProjectFilePath);
            ActivateDockPanel(DockPanelId.Project);
            EnsureValidActiveDockPanels();
            SyncProjectWatcher();
            if (liveAssemblyPreviewEnabled)
            {
                liveAssemblyHost.LoadFromWorkspace(projectWorkspace);
            }
            else
            {
                liveAssemblyHost.Unload();
            }

            string liveNote = liveAssemblyHost.IsLoaded ? ", live DLL loaded" : string.Empty;
            if (projectWorkspace.Scenes.Count == 1)
            {
                string singleSceneName = projectWorkspace.Scenes[0].Name;
                if (OpenProjectScene(singleSceneName))
                {
                    statusMessage = $"Loaded project '{projectWorkspace.ProjectName}' and opened '{singleSceneName}' ({projectWorkspace.Models.Count} model(s), {projectWorkspace.Widgets.Count} widget(s), {projectWorkspace.Shapes.Count} shape(s){liveNote}).";
                    return true;
                }
            }

            statusMessage = $"Loaded project '{projectWorkspace.ProjectName}': {projectWorkspace.Scenes.Count} scene(s), {projectWorkspace.Models.Count} model(s), {projectWorkspace.Widgets.Count} widget(s), {projectWorkspace.Shapes.Count} shape(s){liveNote}.";
            return true;
        }
        catch (Exception ex)
        {
            statusMessage = $"Failed to open project: {ex.Message}";
            return false;
        }
    }

    internal bool RefreshProject()
    {
        if (projectWorkspace is null)
        {
            statusMessage = "Open a .csproj first before refreshing.";
            return false;
        }

        string target = string.IsNullOrWhiteSpace(projectWorkspace.ProjectFilePath)
            ? projectWorkspace.ProjectDirectory
            : projectWorkspace.ProjectFilePath;
        string? prevSceneName = activeProjectScene?.Name;
        string? prevModelName = activeProjectModel?.Name ?? document.ModelBinding?.ModelTypeName;

        try
        {
            projectWorkspace = ProjectWorkspaceLoader.LoadFromDirectory(target);
            discoveredWidgets = projectWorkspace.Widgets;
            SyncPreviewWidgetResolver();
            activeProjectScene = prevSceneName is null ? null : projectWorkspace.FindScene(prevSceneName);
            activeProjectModel = prevModelName is null ? null : projectWorkspace.FindModel(prevModelName);
            runtimeState.SyncModelSchema(activeProjectModel);
            if (liveAssemblyPreviewEnabled)
            {
                liveAssemblyHost.LoadFromWorkspace(projectWorkspace);
            }
            else
            {
                liveAssemblyHost.Unload();
            }

            statusMessage = $"Refreshed '{projectWorkspace.ProjectName}' ({projectWorkspace.Scenes.Count} scene(s), {projectWorkspace.Models.Count} model(s){(liveAssemblyHost.IsLoaded ? ", live DLL" : "")}).";
            sourceFilesDirectory = null;
            SyncSourceWithDisk();
            return true;
        }
        catch (Exception ex)
        {
            statusMessage = $"Refresh failed: {ex.Message}";
            return false;
        }
    }

    internal bool ProcessPendingWatchReload()
    {
        if (!autoWatchProject || projectFileWatcher is null || !projectFileWatcher.ConsumePendingReload(out string? changedPath))
        {
            return false;
        }

        if (RefreshProject())
        {
            string file = string.IsNullOrWhiteSpace(changedPath) ? "project" : Path.GetFileName(changedPath);
            statusMessage = $"Auto-refreshed '{projectWorkspace?.ProjectName}' after '{file}' changed.";
            return true;
        }

        return false;
    }

    private void SyncProjectWatcher()
    {
        projectFileWatcher?.Dispose();
        projectFileWatcher = null;
        if (!autoWatchProject || projectWorkspace is null || !Directory.Exists(projectWorkspace.ProjectDirectory))
        {
            return;
        }

        try
        {
            projectFileWatcher = new ProjectFileWatcher(
                projectWorkspace.ProjectDirectory,
                projectWorkspace.ProjectName);
        }
        catch
        {
            projectFileWatcher = null;
        }
    }

    internal bool OpenProjectScene(string sceneName)
    {
        if (projectWorkspace is null)
        {
            return false;
        }

        ProjectSceneDescriptor? scene = projectWorkspace.FindScene(sceneName);
        if (scene is null)
        {
            statusMessage = $"Scene '{sceneName}' not found in project.";
            return false;
        }

        SceneImportResult imported = CSharpSceneImporter.ImportScene(projectWorkspace, scene);
        if (!imported.Succeeded || imported.Document is null)
        {
            statusMessage = imported.Error ?? $"Failed to import scene '{sceneName}'.";
            return false;
        }

        document = imported.Document;
        hasOpenScene = true;
        activeProjectScene = scene;
        activeProjectModel = imported.BoundModel;
        currentFilePath = scene.SidecarJsonPath;
        codeNamespace = string.IsNullOrWhiteSpace(scene.Namespace) ? projectWorkspace.RootNamespace : scene.Namespace;
        codeClassName = scene.Name;
        selectedNodePath = document.RootNodes.Count > 0 ? SceneDocumentMutations.GetSegment(document.RootNodes[0], 0) : null;
        selectedOverlayId = null;
        isDirty = false;
        history.Reset(document, selectedNodePath);
        runtimeState.ResetToInitial(document);
        runtimeState.SyncModelSchema(activeProjectModel);
        animationEngine.Reset(document, runtimeState);
        statusMessage = imported.Notes.Count > 0
            ? string.Join(" ", imported.Notes)
            : $"Opened scene '{scene.Name}'.";
        return true;
    }

    internal bool BindProjectModel(string modelName)
    {
        if (projectWorkspace is null)
        {
            return false;
        }

        ProjectModelDescriptor? model = projectWorkspace.FindModel(modelName);
        if (model is null || model.IsEnum)
        {
            statusMessage = $"Model '{modelName}' not found.";
            return false;
        }

        activeProjectModel = model;
        var samples = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (ProjectModelProperty prop in model.Properties)
        {
            samples[prop.Name] = runtimeState.GetModelValue(prop.Name) ?? prop.DefaultSampleValue;
        }

        document = document with
        {
            ModelBinding = new SceneModelBindingSpec(
                model.Name,
                string.IsNullOrWhiteSpace(model.Namespace) ? null : model.Namespace,
                document.ModelBinding?.PropertyName ?? "Model",
                samples)
        };
        runtimeState.SyncModelSchema(model);
        isDirty = true;
        history.Record(document, selectedNodePath);
        statusMessage = $"Bound scene to C# model '{model.Name}' ({model.Properties.Count} properties).";
        return true;
    }

    internal bool SaveActiveSceneToProject()
    {
        if (projectWorkspace is null)
        {
            statusMessage = "Open a .csproj first to save back into a project.";
            return false;
        }

        // Persist current live model sample values in the document's ModelBinding so they round-trip.
        SceneDocument toSave = document;
        if (toSave.ModelBinding is { } binding)
        {
            var mergedSamples = new Dictionary<string, string>(StringComparer.Ordinal);
            if (binding.SampleValues is not null)
            {
                foreach (KeyValuePair<string, string> kvp in binding.SampleValues)
                {
                    mergedSamples[kvp.Key] = kvp.Value;
                }
            }
            foreach (KeyValuePair<string, string> kvp in runtimeState.ModelValues)
            {
                mergedSamples[kvp.Key] = kvp.Value;
            }
            toSave = toSave with { ModelBinding = binding with { SampleValues = mergedSamples } };
            document = toSave;
        }

        ProjectWriteResult result = ProjectWriter.SaveSceneToProject(
            projectWorkspace,
            toSave,
            activeProjectScene,
            writeBackMode,
            activeProjectModel,
            includeWindowWrapper);

        if (!result.Succeeded)
        {
            statusMessage = result.Error ?? result.Message;
            return false;
        }

        isDirty = false;
        RefreshProject();
        activeProjectScene = projectWorkspace?.FindScene(
            activeProjectScene?.Name ?? CSharpSceneGenerator.SanitizeTypeName(document.Name));
        statusMessage = result.Message;
        return true;
    }

    private void BindSelectedNodeToModelProperty(string propertyName)
    {
        if (selectedNodePath is null)
        {
            statusMessage = "Select a node in the hierarchy first to bind a property.";
            return;
        }

        MutateSelected(n => n with
        {
            Text = n.Text ?? new TextSpec(propertyName, "Segoe UI", 13f, 400, new DrawColorSpec(0.93f, 0.95f, 0.99f)),
            TextBindingProperty = propertyName
        });
        statusMessage = $"Bound '{selectedNodePath}' text to Model.{propertyName}.";
    }

    private void BindSelectedNodeToCollection(string collectionProperty)
    {
        if (selectedNodePath is null)
        {
            statusMessage = "Select a container node in the hierarchy first to bind a repeater.";
            return;
        }

        MutateSelected(n => n with
        {
            Repeat = (n.Repeat ?? new RepeaterBindingSpec(collectionProperty)) with
            {
                CollectionProperty = collectionProperty
            }
        });
        statusMessage = $"Bound '{selectedNodePath}' repeater to Model.{collectionProperty}.";
    }

    private void CycleModelSampleProperty(string propertyName)
    {
        ProjectModelProperty? prop = activeProjectModel?.Properties.FirstOrDefault(p =>
            string.Equals(p.Name, propertyName, StringComparison.Ordinal));
        if (prop is null)
        {
            return;
        }

        string current = runtimeState.GetModelValue(prop.Name) ?? prop.DefaultSampleValue;
        string next = prop.Kind switch
        {
            ModelPropertyKind.Bool => string.Equals(current, "true", StringComparison.OrdinalIgnoreCase) ? "false" : "true",
            ModelPropertyKind.Enum when prop.EnumValues.Count > 0 =>
                prop.EnumValues[(prop.EnumValues.ToList().IndexOf(current) + 1) % prop.EnumValues.Count],
            ModelPropertyKind.Int when int.TryParse(current, out int n) => (n + 1).ToString(CultureInfo.InvariantCulture),
            _ => current.EndsWith("!", StringComparison.Ordinal) ? prop.DefaultSampleValue : current + "!"
        };

        runtimeState.SetModelValue(prop.Name, next);
        statusMessage = $"Preview Model.{prop.Name} = {next}";
    }

    private void CreateNewProjectScene()
    {
        if (projectWorkspace is null)
        {
            statusMessage = "Open a .csproj first.";
            return;
        }

        string sceneName = $"NewScene{projectWorkspace.Scenes.Count + 1}Scene";
        SceneDocument fresh = SampleScenes.CreateStarterScene() with { Name = sceneName };
        ProjectWriteResult res = ProjectWriter.SaveSceneToProject(
            projectWorkspace, fresh, existingScene: null, ProjectWriteBackMode.PartialDesignerSplit, activeProjectModel);
        if (res.Succeeded)
        {
            RefreshProject();
            OpenProjectScene(sceneName);
            statusMessage = res.Message;
        }
        else
        {
            statusMessage = res.Error ?? res.Message;
        }
    }

    private void CreateNewProjectWindow()
    {
        if (projectWorkspace is null)
        {
            statusMessage = "Open a .csproj first.";
            return;
        }

        string sceneName = activeProjectScene?.Name ?? document.Name;
        string winName = sceneName.EndsWith("Scene", StringComparison.Ordinal)
            ? sceneName[..^"Scene".Length] + "Window"
            : sceneName + "Window";
        ProjectWriteResult res = ProjectWriter.CreateNewWindow(
            projectWorkspace, winName, sceneName, document.Artboard.Width, document.Artboard.Height);
        RefreshProject();
        statusMessage = res.Message;
    }

    private void CreateNewProjectShape()
    {
        if (projectWorkspace is null)
        {
            statusMessage = "Open a .csproj first.";
            return;
        }

        CustomShapeSpec shape = GetSelectedShape() ?? ShapePresets.CreateStarBadge($"shape-{projectWorkspace.Shapes.Count + 1}");
        ProjectWriteResult res = ProjectWriter.CreateNewShape(projectWorkspace, shape);
        RefreshProject();
        statusMessage = res.Message;
    }

    private void CreateNewProjectAnimation()
    {
        if (projectWorkspace is null)
        {
            statusMessage = "Open a .csproj first.";
            return;
        }

        AnimationTrackSpec track = GetSelectedAnimationTrack()
            ?? new AnimationTrackSpec($"anim-{projectWorkspace.Animations.Count + 1}", "root", AnimationKind.Translate, null, 0.25, EasingKind.OutCubic, 0, 16, 0, 0);
        ProjectWriteResult res = ProjectWriter.CreateNewAnimation(projectWorkspace, track);
        RefreshProject();
        statusMessage = res.Message;
    }

    private void DescribeProjectPanel(UiBuilder ui)
    {
        using (ui.OpenElement("proj-top-row", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight)
            }
        }))
        {
            DescribeSmallButton(ui, "proj-open", openProjectActions.Count == 0 ? "Open .csproj" : "Open…", "project-open", 92, AccentFill);
            DescribeSmallButton(ui, "proj-refresh", "Refresh", "project-refresh", 66);
            DescribeSmallButton(ui, "proj-save", "Save -> Proj", "project-save", 110, AccentFill);
        }

        if (projectWorkspace is null)
        {
            using (ui.OpenElement("proj-empty", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fit },
                Text = new ElementText("Open a ScratchGround.Ui .csproj to browse its Windows, Scenes, Models, Widgets, Shapes, and Animations, and save changes back to C#.", BodyStyle, Muted, Wrap: true)
            })) { }
            return;
        }

        using (ui.OpenElement("proj-summary", new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(18) },
            Text = new ElementText(
                $"{projectWorkspace.ProjectName} | W:{projectWorkspace.Windows.Count} V:{projectWorkspace.Scenes.Count} M:{projectWorkspace.Models.Count} Act:{projectWorkspace.EffectiveActions.Count}",
                MonoStyle,
                Foreground)
        })) { }

        using (ui.OpenElement("proj-mode-row", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight)
            }
        }))
        {
            string modeLabel = writeBackMode == ProjectWriteBackMode.PartialDesignerSplit
                ? "Write: Partial .Designer.cs"
                : "Write: Direct AST Rewrite";
            DescribeToggleButton(ui, "proj-mode", modeLabel, "project-toggle-mode", writeBackMode == ProjectWriteBackMode.DirectAstRewrite, 276);
        }

        using (ui.OpenElement("proj-live-row", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight)
            }
        }))
        {
            DescribeToggleButton(ui, "proj-watch", autoWatchProject ? "Watch: On" : "Watch: Off", "project-toggle-watch", autoWatchProject, 108);
            string liveLabel = !liveAssemblyPreviewEnabled
                ? "Live DLL: Off"
                : (liveAssemblyHost.IsLoaded ? "Live DLL: Active" : "Live DLL: Unbuilt");
            DescribeToggleButton(ui, "proj-live", liveLabel, "project-toggle-live", liveAssemblyPreviewEnabled && liveAssemblyHost.IsLoaded, 164);
        }

        using (ui.OpenElement("proj-new-row", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(ControlHeight)
            }
        }))
        {
            DescribeIconButton(ui, "proj-new-sc", DesignerIcon.Plus, "New scene", "project-new-scene", "Scene");
            DescribeIconButton(ui, "proj-new-wn", DesignerIcon.Plus, "New window", "project-new-window", "Window");
            DescribeIconButton(ui, "proj-new-sh", DesignerIcon.Plus, "New shape", "project-new-shape", "Shape");
            DescribeIconButton(ui, "proj-new-an", DesignerIcon.Plus, "New animation", "project-new-anim", "Animation");
        }

        using (ui.OpenElement("proj-scenes-hdr", new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(16) },
            Text = new ElementText($"VIEWS / SCENES ({projectWorkspace.Scenes.Count})", HeadingStyle, Muted)
        })) { }

        for (int i = 0; i < projectWorkspace.Scenes.Count && i < 6; i++)
        {
            ProjectSceneDescriptor sc = projectWorkspace.Scenes[i];
            bool isActive = activeProjectScene is not null && string.Equals(activeProjectScene.Name, sc.Name, StringComparison.Ordinal);
            string kindTag = sc.IsWindow ? "[Win]" : "[Scn]";
            string tag = sc.SidecarJsonPath is not null ? "[JSON]" : "[AST]";
            using (ui.OpenElement($"proj-sc-{i}", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Padding: RowTextInset)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(ControlHeight)
                },
                Background = isActive ? new ElementBackground(AccentFill, 4) : null,
                Border = isActive ? new ElementBorder(AccentBorder, 1, 4) : null,
                Text = new ElementText($"{kindTag}{tag} {sc.Name}", SmallStyle, isActive ? OnAccent : Foreground),
                Interaction = new ElementInteraction($"project-open-scene:{sc.Name}", 4),
                PaintAspects = [TextButtonName]
            })) { }
        }

        IReadOnlyList<ProjectModelDescriptor> bindableModels = projectWorkspace.Models.Where(m => !m.IsEnum).ToArray();
        using (ui.OpenElement("proj-models-hdr", new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(16) },
            Text = new ElementText($"DOMAIN MODELS ({bindableModels.Count})", HeadingStyle, Muted)
        })) { }

        for (int i = 0; i < bindableModels.Count && i < 4; i++)
        {
            ProjectModelDescriptor m = bindableModels[i];
            bool isBound = activeProjectModel is not null && string.Equals(activeProjectModel.FullName, m.FullName, StringComparison.Ordinal);
            using (ui.OpenElement($"proj-mod-{i}", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Padding: RowTextInset)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(ControlHeight)
                },
                Background = isBound ? new ElementBackground(AccentFill, 4) : null,
                Border = isBound ? new ElementBorder(AccentBorder, 1, 4) : null,
                Text = new ElementText($"{m.Name} ({m.Properties.Count}p)", MonoStyle, isBound ? OnAccent : Foreground),
                Interaction = new ElementInteraction($"project-bind-model:{m.Name}", 4),
                PaintAspects = [TextButtonName]
            })) { }
        }

        if (activeProjectModel is not null && activeProjectModel.Properties.Count > 0)
        {
            using (ui.OpenElement("proj-props-hdr-row", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row, Gap: 6)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Fixed(ControlHeight),
                    AlignY = ElementAlign.Center
                }
            }))
            {
                DescribeHeading(ui, "proj-props-hdr", $"MODEL: {activeProjectModel.Name}");

                DescribeSmallButton(ui, "proj-edit-mocks", "Edit Mocks", "dock-tab:WidgetData", 76, AccentFill, beside: true);
            }

            for (int i = 0; i < activeProjectModel.Properties.Count && i < 6; i++)
            {
                ProjectModelProperty p = activeProjectModel.Properties[i];
                string val = runtimeState.GetModelValue(p.Name) ?? p.DefaultSampleValue;
                using (ui.OpenElement($"proj-prop-row-{i}", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Fixed(ControlHeight)
                    }
                }))
                {
                    using (ui.OpenElement($"proj-prop-val-{i}", new ElementOptions
                    {
                        Layout = new ElementLayout(ElementDirection.Row, Padding: RowTextInset)
                        {
                            Width = ElementSize.Grow,
                            Height = ElementSize.Grow
                        },
                        Background = new ElementBackground(InputSurface, 3),
                        Border = new ElementBorder(ControlBorder, 1, 3),
                        Text = new ElementText($"{p.Name}: {val}", MonoStyle, Foreground),
                        Interaction = new ElementInteraction($"project-sample-cycle:{p.Name}", 3)
                    })) { }

                    if (p.Kind == ModelPropertyKind.Collection)
                    {
                        DescribeSmallButton(ui, $"proj-prop-bind-{i}", "Repeat", $"project-bind-repeat:{p.Name}", 54, AccentFill, beside: true);
                    }
                    else
                    {
                        DescribeSmallButton(ui, $"proj-prop-bind-{i}", "Bind", $"project-bind-prop:{p.Name}", 46, AccentFill, beside: true);
                    }
                }
            }
        }
    }

    private bool TryBeginHierarchyDrag(UiInputEvent input)
    {
        if (input.ElementPath is null)
        {
            return false;
        }

        for (int i = 0; i < renderedHierarchyRows.Count; i++)
        {
            RenderedHierarchyRow row = renderedHierarchyRows[i];
            if (string.Equals(row.RowElementPath, input.ElementPath, StringComparison.Ordinal))
            {
                float xDips = input.X;
                float yDips = input.Y;
                dragCandidatePath = row.NodePath;
                dragCurrentPath = row.NodePath;
                dragLabel = row.Label;
                dragStartX = xDips;
                dragStartY = yDips;
                dragPointerX = xDips;
                dragPointerY = yDips;
                isDraggingHierarchyNode = false;
                isDragOutsideHierarchy = false;
                dragOriginalDocument = document;
                dragOriginalSelectedPath = selectedNodePath;
                dragOriginalCollapsedPaths = [.. collapsedPaths];
                suppressNextSelectNode = false;
                return true;
            }
        }

        return false;
    }

    private bool HandleHierarchyDragMove(UiInputEvent input)
    {
        float xDips = input.X;
        float yDips = input.Y;
        dragPointerX = xDips;
        dragPointerY = yDips;

        if (!isDraggingHierarchyNode)
        {
            float dx = xDips - dragStartX;
            float dy = yDips - dragStartY;
            if (MathF.Sqrt(dx * dx + dy * dy) < 4f)
            {
                return false;
            }

            isDraggingHierarchyNode = true;
            selectedNodePath = dragCurrentPath;
            selectedOverlayId = null;
        }

        bool insideHierarchy = IsPointInsideHierarchyPanel(xDips, yDips);
        isDragOutsideHierarchy = !insideHierarchy;

        if (!insideHierarchy)
        {
            statusMessage = "Drop outside hierarchy or press Esc to cancel drag.";
            return true;
        }

        if (dragCurrentPath is not null &&
            TryResolveHierarchyDropTarget(yDips, out string targetPath, out NodeDropPosition position) &&
            !string.Equals(targetPath, dragCurrentPath, StringComparison.Ordinal))
        {
            MutationResult moved = SceneDocumentMutations.MoveNode(document, dragCurrentPath, targetPath, position);
            if (moved.Succeeded && !ReferenceEquals(moved.Document, document))
            {
                document = moved.Document;
                dragCurrentPath = moved.SelectedPath;
                selectedNodePath = moved.SelectedPath;
                if (position == NodeDropPosition.Inside)
                {
                    collapsedPaths.Remove(targetPath);
                }
                runtimeState.SyncWithDocument(document);
                statusMessage = $"Moving '{dragCurrentPath}' (release to drop, Esc or outside to cancel).";
            }
        }

        return true;
    }

    private bool CompleteHierarchyDrag(UiInputEvent input)
    {
        if (!isDraggingHierarchyNode)
        {
            ClearHierarchyDragState();
            return false;
        }

        float xDips = input.X;
        float yDips = input.Y;
        bool insideHierarchy = IsPointInsideHierarchyPanel(xDips, yDips);

        if (!insideHierarchy)
        {
            CancelHierarchyDrag("Drag cancelled (dropped outside hierarchy).");
            return true;
        }

        SceneDocument? original = dragOriginalDocument;
        string? movedPath = dragCurrentPath;
        ClearHierarchyDragState();
        suppressNextSelectNode = true;

        if (original is not null && !ReferenceEquals(document, original))
        {
            history.Record(document, selectedNodePath);
            isDirty = true;
            runtimeState.SyncWithDocument(document);
            statusMessage = $"Moved '{movedPath}'.";
        }
        else
        {
            statusMessage = null;
        }

        return true;
    }

    private void CancelHierarchyDrag(string message)
    {
        bool wasDragging = isDraggingHierarchyNode;
        if (dragOriginalDocument is not null)
        {
            document = dragOriginalDocument;
            selectedNodePath = dragOriginalSelectedPath;
            collapsedPaths.Clear();
            if (dragOriginalCollapsedPaths is not null)
            {
                foreach (string path in dragOriginalCollapsedPaths)
                {
                    collapsedPaths.Add(path);
                }
            }
            runtimeState.SyncWithDocument(document);
        }

        ClearHierarchyDragState();
        suppressNextSelectNode = true;
        if (wasDragging)
        {
            statusMessage = message;
        }
    }

    private void ClearHierarchyDragState()
    {
        dragCandidatePath = null;
        dragCurrentPath = null;
        dragLabel = string.Empty;
        isDraggingHierarchyNode = false;
        isDragOutsideHierarchy = false;
        dragOriginalDocument = null;
        dragOriginalSelectedPath = null;
        dragOriginalCollapsedPaths = null;
    }

    private bool IsPointInsideHierarchyPanel(float xDips, float yDips) =>
        hierarchyPanelBounds is { } bounds &&
        xDips >= bounds.X &&
        xDips <= bounds.Right &&
        yDips >= bounds.Y &&
        yDips <= bounds.Bottom;

    private bool TryResolveHierarchyDropTarget(float yDips, out string targetPath, out NodeDropPosition position)
    {
        targetPath = string.Empty;
        position = NodeDropPosition.After;
        if (renderedHierarchyRows.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < renderedHierarchyRows.Count; i++)
        {
            RenderedHierarchyRow row = renderedHierarchyRows[i];
            if (yDips >= row.Bounds.Y && yDips <= row.Bounds.Bottom)
            {
                float relY = (yDips - row.Bounds.Y) / MathF.Max(1f, row.Bounds.Height);
                targetPath = row.NodePath;
                position = relY < 0.28f
                    ? NodeDropPosition.Before
                    : (relY > 0.72f ? NodeDropPosition.After : NodeDropPosition.Inside);
                return true;
            }

            if (i + 1 < renderedHierarchyRows.Count &&
                yDips > row.Bounds.Bottom &&
                yDips < renderedHierarchyRows[i + 1].Bounds.Y)
            {
                targetPath = row.NodePath;
                position = NodeDropPosition.After;
                return true;
            }
        }

        RenderedHierarchyRow first = renderedHierarchyRows[0];
        if (yDips < first.Bounds.Y)
        {
            targetPath = first.NodePath;
            position = NodeDropPosition.Before;
            return true;
        }

        RenderedHierarchyRow last = renderedHierarchyRows[^1];
        if (yDips > last.Bounds.Bottom)
        {
            targetPath = last.NodePath;
            position = NodeDropPosition.After;
            return true;
        }

        return false;
    }

    internal void ActivateDockPanel(DockPanelId panel)
    {
        if (panel == DockPanelId.WidgetData && !IsWidgetDataPanelAvailable)
        {
            return;
        }

        dockContextMenu = null;
        if (dockPanelSides[panel] == DockSide.Left)
        {
            activeLeftPanel = panel;
        }
        else
        {
            activeRightPanel = panel;
        }

        // Picking a panel shows it, so a tab on a collapsed strip expands that side, and in portrait the sheet shows
        // it.
        SetDockCollapsed(dockPanelSides[panel], false);
        sheetSide = dockPanelSides[panel];
        sheetCollapsed = false;

        if (panel == DockPanelId.Shape)
        {
            EnsureSelectedShape();
        }
    }

    internal void SetDockCollapsed(DockSide side, bool collapsed)
    {
        if (side == DockSide.Left)
        {
            leftDockCollapsed = collapsed;
        }
        else
        {
            rightDockCollapsed = collapsed;
        }
    }

    internal void ToggleDockPanel(DockPanelId panel)
    {
        if (panel == DockPanelId.WidgetData && !IsWidgetDataPanelAvailable)
        {
            return;
        }

        if (IsDockPanelActive(panel))
        {
            DockSide side = dockPanelSides[panel];
            IReadOnlyList<DockPanelId> sidePanels = GetDockPanels(side);
            DockPanelId preferred = side == DockSide.Left ? DockPanelId.Hierarchy : DockPanelId.Inspector;
            DockPanelId? fallback = sidePanels.Contains(preferred) && preferred != panel
                ? preferred
                : sidePanels.FirstOrDefault(p => p != panel);
            if (side == DockSide.Left)
            {
                activeLeftPanel = fallback;
            }
            else
            {
                activeRightPanel = fallback;
            }
            return;
        }

        ActivateDockPanel(panel);
    }

    internal void MoveDockPanel(DockPanelId panel, DockSide targetSide)
    {
        dockContextMenu = null;
        DockSide oldSide = dockPanelSides[panel];
        if (oldSide == targetSide)
        {
            ActivateDockPanel(panel);
            return;
        }

        dockPanelSides[panel] = targetSide;
        if (targetSide == DockSide.Left)
        {
            activeLeftPanel = panel;
        }
        else
        {
            activeRightPanel = panel;
        }

        IReadOnlyList<DockPanelId> oldSidePanels = GetDockPanels(oldSide);
        if (oldSide == DockSide.Left && activeLeftPanel == panel)
        {
            activeLeftPanel = oldSidePanels.Count > 0 ? oldSidePanels[0] : null;
        }
        else if (oldSide == DockSide.Right && activeRightPanel == panel)
        {
            activeRightPanel = oldSidePanels.Count > 0 ? oldSidePanels[0] : null;
        }

        statusMessage = $"Moved '{GetDockTabLabel(panel)}' to {targetSide} panel.";
    }

    private void EnsureValidActiveDockPanels()
    {
        IReadOnlyList<DockPanelId> leftTabs = GetDockPanels(DockSide.Left);
        if (activeLeftPanel is null || !leftTabs.Contains(activeLeftPanel.Value))
        {
            activeLeftPanel = leftTabs.Contains(DockPanelId.Hierarchy)
                ? DockPanelId.Hierarchy
                : (leftTabs.Count > 0 ? leftTabs[0] : null);
        }

        IReadOnlyList<DockPanelId> rightTabs = GetDockPanels(DockSide.Right);
        if (activeRightPanel is null || !rightTabs.Contains(activeRightPanel.Value))
        {
            activeRightPanel = rightTabs.Contains(DockPanelId.Inspector)
                ? DockPanelId.Inspector
                : (rightTabs.Count > 0 ? rightTabs[0] : null);
        }
    }

    private void OpenDockTabContextMenu(DockPanelId panel, float clickXDips, float clickYDips)
    {
        DockSide currentSide = dockPanelSides[panel];
        DockSide targetSide = currentSide == DockSide.Left ? DockSide.Right : DockSide.Left;
        string label = $"Move '{GetDockTabLabel(panel)}' to {targetSide} Panel";
        float width = Math.Clamp(label.Length * 6.8f + 24f, 180f, 260f);
        const float height = 30f;

        float x = Math.Clamp(clickXDips, shellFrameBounds.X + 8f, MathF.Max(shellFrameBounds.X + 8f, shellFrameBounds.Right - width - 8f));
        float y = Math.Clamp(clickYDips - height - 6f, shellFrameBounds.Y + 8f, MathF.Max(shellFrameBounds.Y + 8f, shellFrameBounds.Bottom - height - 8f));
        dockContextMenu = new DockTabContextMenu(panel, targetSide, label, new DrawRect(x, y, width, height));
    }

    private static string GetDockTabLabel(DockPanelId panel) => panel switch
    {
        DockPanelId.Hierarchy => "Tree",
        DockPanelId.Project => "Proj",
        DockPanelId.Widgets => "Widgets",
        DockPanelId.Actions => "Acts",
        DockPanelId.Inspector => "Inspect",
        DockPanelId.WidgetData => "Widget",
        DockPanelId.Animation => "Anim",
        DockPanelId.Shape => "Shape",
        DockPanelId.Code => "Code",
        DockPanelId.Sizes => "Sizes",
        DockPanelId.Style => "Style",
        DockPanelId.Source => "Source",
        _ => panel.ToString()
    };

    private static string GetDockPanelHeaderTitle(DockPanelId panel) => panel switch
    {
        DockPanelId.Hierarchy => "HIERARCHY",
        DockPanelId.Project => "PROJECT WORKSPACE",
        DockPanelId.Widgets => "WIDGET TOOLBOX",
        DockPanelId.Actions => "ACTIONS",
        DockPanelId.Inspector => "INSPECTOR",
        DockPanelId.WidgetData => "WIDGET MODEL & TEST DATA",
        DockPanelId.Animation => "ANIMATION STUDIO",
        DockPanelId.Shape => "SHAPE STUDIO",
        DockPanelId.Code => "C# CODE EXPORT",
        DockPanelId.Sizes => "SIZES & OVERFLOW",
        DockPanelId.Style => "STYLE STUDIO",
        DockPanelId.Source => "PROJECT SOURCE",
        _ => panel.ToString().ToUpperInvariant()
    };

    private void ClearActiveScene()
    {
        widgetEditStack.Clear();
        activeProjectScene = null;
        activeProjectModel = null;
        hasOpenScene = false;
        document = new SceneDocument
        {
            SchemaVersion = SceneDocument.CurrentSchemaVersion,
            Name = string.Empty,
            Artboard = document.Artboard,
            RootNodes = []
        };
        selectedNodePath = null;
        selectedOverlayId = null;
        currentFilePath = null;
        codeClassName = "GeneratedScene";
        isDirty = false;
        collapsedPaths.Clear();
        history.Reset(document, null);
        runtimeState.ResetToInitial(document);
        animationEngine.Reset(document, runtimeState);
    }

    internal void NewBlankScene(string name = "UntitledScene")
    {
        widgetEditStack.Clear();
        activeProjectScene = null;
        activeProjectModel = null;
        hasOpenScene = true;
        document = SampleScenes.CreateBlankScene(name);
        selectedNodePath = document.RootNodes.Count > 0 ? SceneDocumentMutations.GetSegment(document.RootNodes[0], 0) : null;
        selectedOverlayId = null;
        currentFilePath = null;
        codeClassName = document.Name;
        isDirty = false;
        showWelcomeScreen = false;
        dockContextMenu = null;
        collapsedPaths.Clear();
        history.Reset(document, selectedNodePath);
        runtimeState.ResetToInitial(document);
        animationEngine.Reset(document, runtimeState);
        EnsureValidActiveDockPanels();
        statusMessage = $"Created new blank scene '{document.Name}'.";
    }

    internal void OpenStarterSample()
    {
        widgetEditStack.Clear();
        activeProjectScene = null;
        activeProjectModel = null;
        hasOpenScene = true;
        document = SampleScenes.CreateStarterScene();
        selectedNodePath = document.RootNodes.Count > 0 ? SceneDocumentMutations.GetSegment(document.RootNodes[0], 0) : null;
        selectedOverlayId = null;
        currentFilePath = null;
        codeClassName = document.Name;
        isDirty = false;
        showWelcomeScreen = false;
        dockContextMenu = null;
        collapsedPaths.Clear();
        history.Reset(document, selectedNodePath);
        runtimeState.ResetToInitial(document);
        animationEngine.Reset(document, runtimeState);
        EnsureValidActiveDockPanels();
        statusMessage = "Loaded starter sample scene.";
    }

    internal void RemoveRecentProject(string projectPath)
    {
        recentProjects = recentProjectsStore.RemoveProject(projectPath);
        statusMessage = $"Removed '{Path.GetFileName(projectPath)}' from recent projects.";
    }

    private ElementFrame AppendHierarchyOverlays(ElementFrame frame)
    {
        string? overlaySourcePath = hierarchyPanelPath ?? (frame.Elements.Count > 0 ? frame.Elements[0].Path : null);
        if (overlaySourcePath is null)
        {
            return frame;
        }

        List<DrawCommand> extra = [];

        if (hierarchyPanelPath is not null)
        {
            for (int i = 0; i < renderedHierarchyRows.Count; i++)
            {
                RenderedHierarchyRow row = renderedHierarchyRows[i];
                if (row.Depth <= 0)
                {
                    continue;
                }

                float topY = i == 0 ? row.TreeRowBounds.Y : renderedHierarchyRows[i - 1].TreeRowBounds.Bottom;
                float midY = row.TreeRowBounds.Y + row.TreeRowBounds.Height * 0.5f;
                float bottomY = row.TreeRowBounds.Bottom;
                float rightX = row.ContentStartX - 2f;

                // Vertical continuation lines for ancestor levels that still have following siblings.
                // Guide column `level` belongs to depth `level + 1` nodes.
                for (int level = 0; level < row.Depth - 1; level++)
                {
                    int ancestorDepth = level + 1;
                    if (ancestorDepth >= row.AncestorHasNextSibling.Length || !row.AncestorHasNextSibling[ancestorDepth])
                    {
                        continue;
                    }

                    float guideX = row.TreeRowBounds.X + level * HierarchyIndentStep + HierarchyIndentStep * 0.5f;
                    if (guideX < rightX)
                    {
                        extra.Add(new LineSegmentCommand(guideX, topY, guideX, bottomY, 1.25f, TreeGuideColor));
                    }
                }

                // Current level branch: line going down (to midY for last sibling, or full height otherwise) and to the right.
                int branchLevel = row.Depth - 1;
                float branchX = row.TreeRowBounds.X + branchLevel * HierarchyIndentStep + HierarchyIndentStep * 0.5f;
                if (branchX < rightX)
                {
                    float branchBottomY = row.IsLastSibling ? midY : bottomY;
                    extra.Add(new LineSegmentCommand(branchX, topY, branchX, branchBottomY, 1.25f, TreeGuideColor));
                    extra.Add(new LineSegmentCommand(branchX, midY, rightX, midY, 1.25f, TreeGuideColor));
                }
            }

            // The tree scrolls, so its guide lines are cut at the panel's edges like the rows. The dragged row's label isn't.
            if (extra.Count > 0 && hierarchyPanelBounds is { } treeArea)
            {
                extra.Insert(0, new PushClipCommand(treeArea));
                extra.Add(new PopClipCommand());
            }

            if (isDraggingHierarchyNode)
            {
                string pillText = isDragOutsideHierarchy ? $"Cancel: {dragLabel}" : dragLabel;
                float pillWidth = Math.Clamp(pillText.Length * 7.2f + 24f, 96f, 220f);
                const float pillHeight = 24f;
                DrawRect pillRect = new(dragPointerX + 12f, dragPointerY - pillHeight * 0.5f, pillWidth, pillHeight);
                DrawRect textRect = new(pillRect.X + 8f, pillRect.Y + 4f, pillRect.Width - 16f, pillRect.Height - 8f);

                DrawColor fill = isDragOutsideHierarchy ? theme.DragCancelFill : theme.DragFill;
                DrawColor border = isDragOutsideHierarchy ? theme.DragCancelBorder : theme.DragBorder;

                extra.Add(new RoundedRectangleCommand(pillRect, 5f, fill));
                extra.Add(new RoundedBorderCommand(pillRect, 5f, 1.5f, border));
                extra.Add(new TextBoxCommand(pillText, BodyStyle, textRect, false, Foreground));
            }
        }

        if (dockContextMenu is { } menu)
        {
            DrawRect textRect = new(menu.MenuRect.X + 10f, menu.MenuRect.Y + 7f, menu.MenuRect.Width - 20f, menu.MenuRect.Height - 14f);
            extra.Add(new RoundedRectangleCommand(menu.MenuRect, 6f, theme.Kit.Card with { A = 0.98f }));
            extra.Add(new RoundedBorderCommand(menu.MenuRect, 6f, 1.5f, AccentBorder));
            extra.Add(new TextBoxCommand(menu.Label, SmallStyle, textRect, false, Foreground));
        }

        if (extra.Count == 0)
        {
            return frame;
        }

        List<DrawCommand> commands = new(frame.Commands.Count + extra.Count);
        commands.AddRange(frame.Commands);
        commands.AddRange(extra);

        List<DrawCommandSource> sources = new(frame.CommandSources.Count + extra.Count);
        sources.AddRange(frame.CommandSources);
        for (int i = 0; i < extra.Count; i++)
        {
            sources.Add(new DrawCommandSource(overlaySourcePath));
        }

        return frame with
        {
            Commands = Array.AsReadOnly(commands.ToArray()),
            CommandSources = Array.AsReadOnly(sources.ToArray())
        };
    }

    private sealed record DockTabContextMenu(
        DockPanelId Panel,
        DockSide TargetSide,
        string Label,
        DrawRect MenuRect);

    private readonly record struct HierarchyTreeEntry(
        SceneNode Node,
        string Path,
        int SiblingIndex,
        int Depth,
        bool IsLastSibling,
        bool[] AncestorHasNextSibling);

    private readonly record struct VisibleHierarchyRowInfo(
        string NodePath,
        string RowContainerId,
        int Depth,
        bool IsLastSibling,
        bool[] AncestorHasNextSibling);

    private readonly record struct RenderedHierarchyRow(
        string NodePath,
        string RowElementPath,
        DrawRect Bounds,
        DrawRect TreeRowBounds,
        float ContentStartX,
        int Depth,
        bool IsLastSibling,
        bool[] AncestorHasNextSibling,
        string Label);

    internal sealed record WidgetBreadcrumbItem(
        int Level,
        string Label,
        bool IsDirty,
        bool IsCurrent,
        string? WidgetId);

    private sealed record WidgetEditSession(
        WidgetDescriptor Widget,
        string? ModelParameterName,
        IReadOnlyList<WidgetParameterDescriptor> Parameters,
        SceneDocument ParentDocument,
        bool ParentHasOpenScene,
        string? ParentSelectedNodePath,
        string? ParentSelectedOverlayId,
        ProjectSceneDescriptor? ParentProjectScene,
        ProjectModelDescriptor? ParentProjectModel,
        bool ParentIsDirty,
        string? ParentFilePath,
        string ParentCodeClassName,
        DesignerMode ParentMode,
        IReadOnlyDictionary<string, string> ParentModelValues);

    private static int CountNodes(IReadOnlyList<SceneNode> nodes)
    {
        int total = 0;
        foreach (SceneNode node in nodes)
        {
            total += 1 + CountNodes(node.Children);
        }
        return total;
    }
}
