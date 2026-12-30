using ScratchGround;

namespace ScratchGround.Designer;

// Scrolling for the panels: the portrait sheet's body, and each side panel's between its header and its tabs. A panel
// taller than its room scrolls by the wheel, or by a finger or pen dragging it (and flinging), with a thin thumb beside
// it. The hierarchy scrolls to the element selected on the canvas.
internal sealed partial class DesignerScene
{
    private const string SheetBodyId = "bottom-sheet-body";
    private const string LeftBodyId = "left-dock-panel-body";
    private const string RightBodyId = "right-dock-panel-body";
    private const float PanelWheelStep = 40;
    private const float PanelThumbWidth = 4;

    private readonly ScrollArea sheetScroll = PanelArea("bottom-sheet", SheetBodyId);
    private readonly ScrollArea leftScroll = PanelArea("left-dock-panel", LeftBodyId);
    private readonly ScrollArea rightScroll = PanelArea("right-dock-panel", RightBodyId);
    private readonly Dictionary<ScrollArea, DockPanelId?> scrolledPanels = [];
    private string? revealedNodePath;
    // Set when an offset moved after the frame was arranged, so the host draws once more.
    private bool panelsRemeasure;

    internal float SheetScrollOffset => sheetScroll.Offset;

    internal bool CanScrollSheet => portraitShell && !sheetCollapsed && sheetScroll.CanScroll;

    /// <summary>How far a side panel is scrolled.</summary>
    internal float PanelScrollOffset(DockSide side) => SideScroll(side).Offset;

    private bool PanelScrollMoving => panelsRemeasure || ShownScrollAreas().Any(area => area.IsFlinging);

    private static ScrollArea PanelArea(string panel, string body) =>
        new(ElementAddress.Root("designer-shell").Child("workspace").Child(panel).Child(body));

    private ScrollArea SideScroll(DockSide side) => side == DockSide.Left ? leftScroll : rightScroll;

    private IEnumerable<ScrollArea> ShownScrollAreas()
    {
        if (IsPiecePickerOpen)
        {
            yield return pickerScroll;
            yield break;
        }

        if (showWelcomeScreen)
        {
            yield return welcomeScroll;
            yield break;
        }

        if (portraitShell)
        {
            if (!sheetCollapsed)
            {
                yield return sheetScroll;
            }

            yield break;
        }

        if (!leftDockCollapsed)
        {
            yield return leftScroll;
        }

        if (!rightDockCollapsed)
        {
            yield return rightScroll;
        }
    }

    // A different panel starts at its top.
    private void StartAtTop(ScrollArea area, DockPanelId? panel)
    {
        if (!scrolledPanels.TryGetValue(area, out DockPanelId? last) || last != panel)
        {
            scrolledPanels[area] = panel;
            area.StopFling();
            area.Model.ScrollTo(0);
        }
    }

    // Once a drag starts it takes the press away from whatever it began on: a hierarchy row isn't dragged and a field
    // isn't edited. A panel that fits leaves the press alone, so its rows can still be dragged with a finger.
    private bool HandlePanelScroll(UiInputEvent input)
    {
        // A finger on a slider may still turn out to be scrolling.
        if (gesture is not (PointerGesture.None or PointerGesture.SlideCandidate))
        {
            return false;
        }

        foreach (ScrollArea area in ShownScrollAreas())
        {
            if (input.Kind == UiInputKind.PointerWheel)
            {
                if (IsInside(area, input) && area.Wheel(input, PanelWheelStep))
                {
                    return true;
                }

                continue;
            }

            bool wasDragging = area.IsDragging;
            if (!area.HandleTouch(input))
            {
                continue;
            }

            if (!wasDragging && area.IsDragging)
            {
                if (dragCandidatePath is not null)
                {
                    ClearHierarchyDragState();
                    suppressNextSelectNode = true;
                }

                gesture = PointerGesture.None;
                animationStudio.EndPointer();
                editing.Blur();
                runtimeState.PressedElementPath = null;
            }

            return true;
        }

        return false;
    }

    private static bool IsInside(ScrollArea area, UiInputEvent input) =>
        input.ElementPath is { } path && input.PresentedFrame?.FindElement(area.Viewport) is { } body &&
        (path == body.Path || path.StartsWith(body.Path + "/", StringComparison.Ordinal));

    private void MeasurePanelScrolls(ElementFrame frame)
    {
        foreach (ScrollArea area in ShownScrollAreas())
        {
            panelsRemeasure |= area.Measure(frame);
        }

        RevealSelectedRow(frame);
    }

    // Selecting something on the canvas brings its row into view; after that the scroll is the person's.
    private void RevealSelectedRow(ElementFrame frame)
    {
        if (selectedNodePath == revealedNodePath || isDraggingHierarchyNode)
        {
            return;
        }

        string action = $"select-node:{selectedNodePath}";
        if (frame.Elements.FirstOrDefault(element => element.Options.Interaction?.Action == action) is not { } row)
        {
            return;
        }

        revealedNodePath = selectedNodePath;
        foreach (ScrollArea area in ShownScrollAreas())
        {
            if (frame.FindElement(area.Viewport) is { } body && row.Path.StartsWith(body.Path + "/", StringComparison.Ordinal))
            {
                panelsRemeasure |= area.EnsureVisible(frame, row);
            }
        }
    }

    private void AdvancePanelScrolls(double elapsedSeconds)
    {
        panelsRemeasure = false;
        foreach (ScrollArea area in ShownScrollAreas())
        {
            if (area.IsFlinging)
            {
                area.Advance(elapsedSeconds);
            }
        }
    }

    // A thin thumb beside a panel that is taller than its room, in the panel's own margin so it covers nothing.
    private ElementFrame AppendPanelThumbs(ElementFrame frame)
    {
        List<DrawCommand>? commands = null;
        List<DrawCommandSource>? sources = null;
        foreach (ScrollArea area in ShownScrollAreas())
        {
            if (area.ThumbBounds(frame, PanelThumbWidth, inset: 0) is not { } thumb || frame.FindElement(area.Viewport) is not { } body)
            {
                continue;
            }

            commands ??= [.. frame.Commands];
            sources ??= [.. frame.CommandSources];
            commands.Add(new RoundedRectangleCommand(thumb with { X = thumb.X + PanelThumbWidth + 3 }, 2, theme.Kit.ScrollThumb));
            sources.Add(new DrawCommandSource(body.Path));
        }

        return commands is null ? frame : frame with { Commands = commands.ToArray(), CommandSources = sources!.ToArray() };
    }
}
