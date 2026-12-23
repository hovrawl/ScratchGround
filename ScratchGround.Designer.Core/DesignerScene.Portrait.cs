using ScratchGround;
using ScratchGround.Designer.Preview;

namespace ScratchGround.Designer;

// The portrait shell, for a window or page taller than it is wide (an upright iPad, a phone): the preview fills the
// top, and every side panel shares one sheet below it with a row of tabs. The sheet's grip drags it taller or shorter
// and a tap on the grip hides or shows it. Landscape keeps the side panels.
internal sealed partial class DesignerScene
{
    internal const string SheetResizeAction = "sheet-resize";
    internal const string SheetToggleAction = "sheet-toggle";
    private const string SheetBodyId = "bottom-sheet-body";

    // The sheet's body scrolls up and down: by a finger or pen dragging it (and flinging), and by the wheel.
    private readonly ScrollArea sheetScroll = new(
        ElementAddress.Root("designer-shell").Child("workspace").Child("bottom-sheet").Child(SheetBodyId));
    private DockPanelId? sheetScrollPanel;
    // Set when the sheet's offset moved after the frame was arranged, so the host draws once more.
    private bool sheetRemeasure;

    // Under this width the top bar takes two rows and the sheet's tabs wrap onto more than one row.
    private const float NarrowShellWidth = 600;
    private const float MinSheetHeight = 160;
    // The preview keeps at least this much of the page when the sheet is dragged up.
    private const float MinPortraitPreviewHeight = 180;
    private const float SheetGripHeight = 22;
    private const float SheetTabWidth = 54;

    // A sheet tab this wide shows its name beside its icon.
    private const float NamedSheetTabWidth = 88;

    // The width the sheet's panels get: the page less the shell's margins.
    private float SheetWidth => (shellViewportWidth > 0 ? shellViewportWidth : 800) - 40;

    private bool portraitShell;
    private float shellViewportHeight;
    // Which side's active panel the sheet shows: the side of the panel picked last.
    private DockSide sheetSide = DockSide.Left;
    private bool sheetCollapsed;
    private float? sheetHeight;
    private float gestureStartHeight;
    private string? fittedPreviewKey;

    /// <summary>True while the shell is in its portrait layout, chosen when the window or page is taller than wide.</summary>
    internal bool IsPortraitShell => portraitShell;

    /// <summary>True while the portrait shell is narrow enough for a phone: a two-row top bar and wrapped tabs.</summary>
    internal bool IsNarrowShell => portraitShell && shellViewportWidth > 0 && shellViewportWidth < NarrowShellWidth;

    internal bool IsSheetCollapsed => sheetCollapsed;

    internal DockSide SheetSide => sheetSide;

    internal bool IsResizingSheet => gesture == PointerGesture.ResizingSheet;

    /// <summary>The panel the portrait sheet shows: the active panel on the side picked last.</summary>
    internal DockPanelId? SheetPanel
    {
        get
        {
            IReadOnlyList<DockPanelId> tabs = GetDockPanels(sheetSide);
            DockPanelId? active = sheetSide == DockSide.Left ? activeLeftPanel : activeRightPanel;
            return active is { } panel && tabs.Contains(panel) ? panel : (tabs.Count > 0 ? tabs[0] : null);
        }
    }

    /// <summary>The height the portrait sheet is drawn at: the height it was dragged to, or about two fifths of the
    /// page, always leaving the preview some room.</summary>
    internal float SheetHeight
    {
        get
        {
            float page = shellViewportHeight > 0 ? shellViewportHeight : 800;
            float max = Math.Max(MinSheetHeight, page - MinPortraitPreviewHeight - (IsNarrowShell ? 120 : 90));
            float wanted = sheetHeight ?? MathF.Round(page * 0.42f);
            return Math.Clamp(wanted, MinSheetHeight, max);
        }
    }

    internal void SetSheetHeight(float? height) => sheetHeight = height;

    /// <summary>How many hierarchy rows are drawn at once: up to ten beside the preview, as many as the side panel has
    /// room for, and all of them in the portrait sheet, which scrolls.</summary>
    internal int HierarchyRowsShown
    {
        get
        {
            // In the portrait sheet every row is drawn and the sheet scrolls them.
            // Beside the preview, up to ten rows, fewer when the side panel has no room for them (FitHierarchyRows).
            return portraitShell ? int.MaxValue / 2 : Math.Clamp(hierarchyRowsFit, MinHierarchyRows, MaxHierarchyRows);
        }
    }

    private int SheetTabRows
    {
        get
        {
            int count = GetDockPanels(DockSide.Left).Count + GetDockPanels(DockSide.Right).Count;
            return Math.Max(1, (count + SheetTabsPerRow - 1) / SheetTabsPerRow);
        }
    }

    private int SheetTabsPerRow
    {
        get
        {
            float available = Math.Max(SheetTabWidth, (shellViewportWidth > 0 ? shellViewportWidth : 800) - 40);
            return Math.Max(1, (int)(available / (SheetTabWidth + 4)));
        }
    }

    internal void SetSheetCollapsed(bool collapsed) => sheetCollapsed = collapsed;

    // In portrait only the panel in the sheet counts as open, so what the preview area shows (the Shape Studio, the
    // code editor) always matches the tab that's picked.
    private bool IsSheetPanel(DockPanelId panel) => SheetPanel == panel;

    // A press on the sheet's grip starts dragging its height. Returns false for any other press.
    private bool TryBeginSheetResize(UiInputEvent input)
    {
        if (!portraitShell || ActionAt(input) != SheetResizeAction)
        {
            return false;
        }

        BeginGesture(PointerGesture.ResizingSheet, input);
        gestureStartHeight = sheetCollapsed ? 0 : SheetHeight;
        return true;
    }

    private void MoveSheetResize(UiInputEvent input)
    {
        float travelled = MathF.Abs(input.Y - gestureStartY);
        if (travelled < PanThreshold && gestureLastY == gestureStartY)
        {
            return;
        }

        // Dragging a hidden sheet up brings it back from its grip.
        sheetCollapsed = false;
        float height = gestureStartHeight - (input.Y - gestureStartY);
        sheetHeight = Math.Max(MinSheetHeight, height);
        gestureLastY = input.Y;
    }

    private void EndSheetResize()
    {
        if (gestureLastY == gestureStartY)
        {
            // A tap on the grip hides or shows the sheet.
            sheetCollapsed = !sheetCollapsed;
            statusMessage = sheetCollapsed ? "Panels hidden. Tap a tab or the grip to show them." : null;
            return;
        }

        // A drag well below the shortest height hides the sheet, the way a sheet is flicked away on a phone.
        if (gestureStartHeight - (gestureLastY - gestureStartY) < MinSheetHeight * 0.6f)
        {
            sheetCollapsed = true;
            sheetHeight = null;
            statusMessage = "Panels hidden. Tap a tab or the grip to show them.";
            return;
        }

        sheetHeight = SheetHeight;
        statusMessage = null;
    }

    internal float SheetScrollOffset => sheetScroll.Offset;

    internal bool CanScrollSheet => portraitShell && !sheetCollapsed && sheetScroll.CanScroll;

    private bool SheetScrollMoving => sheetRemeasure || portraitShell && sheetScroll.IsFlinging;

    // A finger or pen dragging the sheet's body scrolls it, and the wheel over it does too. Once a drag starts it
    // takes the press away from whatever it began on: a hierarchy row isn't dragged and a field isn't edited.
    private bool HandleSheetScroll(UiInputEvent input)
    {
        if (!portraitShell || sheetCollapsed || gesture != PointerGesture.None)
        {
            return false;
        }

        if (input.Kind == UiInputKind.PointerWheel)
        {
            return IsInSheetBody(input) && sheetScroll.Wheel(input, 40);
        }

        bool wasDragging = sheetScroll.IsDragging;
        if (!sheetScroll.HandleTouch(input))
        {
            return false;
        }

        if (!wasDragging && sheetScroll.IsDragging)
        {
            if (dragCandidatePath is not null)
            {
                ClearHierarchyDragState();
                suppressNextSelectNode = true;
            }

            editing.Blur();
            runtimeState.PressedElementPath = null;
        }

        return true;
    }

    private bool IsInSheetBody(UiInputEvent input) =>
        input.ElementPath is { } path && input.PresentedFrame?.Elements.FirstOrDefault(element => element.Id == SheetBodyId) is { } body &&
        path.StartsWith(body.Path, StringComparison.Ordinal);

    private void MeasureSheetScroll(ElementFrame frame)
    {
        if (portraitShell && !sheetCollapsed && sheetScroll.Measure(frame))
        {
            sheetRemeasure = true;
        }
    }

    private void AdvanceSheetScroll(double elapsedSeconds)
    {
        sheetRemeasure = false;
        if (portraitShell && sheetScroll.IsFlinging)
        {
            sheetScroll.Advance(elapsedSeconds);
        }
    }

    // A thin thumb at the sheet's right edge while its panel is taller than the sheet.
    private ElementFrame AppendSheetScrollThumb(ElementFrame frame)
    {
        if (!portraitShell || sheetCollapsed || sheetScroll.ThumbBounds(frame, width: 4) is not { } thumb ||
            frame.Elements.FirstOrDefault(element => element.Id == SheetBodyId) is not { } body)
        {
            return frame;
        }

        return frame with
        {
            Commands = [.. frame.Commands, new RoundedRectangleCommand(thumb, 2, Muted with { A = 0.55f })],
            CommandSources = [.. frame.CommandSources, new DrawCommandSource(body.Path)]
        };
    }

    // On a tablet or phone (any window short of the expanded size class) the first time a scene, or a new artboard
    // size, is shown, the preview zooms out if the artboard is larger than it, so the whole artboard is in view. After
    // that the zoom is the user's. It never zooms in, and a wide desktop window starts at 100%.
    private void FitPreviewOnOpen(ElementFrame frame)
    {
        string key = $"{document.Name}|{document.Artboard.Width:0}x{document.Artboard.Height:0}";
        if (shellSize == UiSizeClass.Expanded || key == fittedPreviewKey ||
            frame.Elements.FirstOrDefault(element => element.Id == PreviewComposer.ViewportElementId) is not { } viewport)
        {
            return;
        }

        fittedPreviewKey = key;
        // The zoom readout was described before the fit, so draw once more.
        sheetRemeasure |= previewComposer.FitIfLarger(viewport.Bounds, document.Artboard);
    }

    private void DescribePortraitWorkspace(UiBuilder ui)
    {
        using (ui.OpenElement("workspace", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, Gap: 0)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Grow
            }
        }))
        {
            DescribePreviewPanel(ui);
            DescribeBottomSheet(ui);
        }
    }

    private void DescribeBottomSheet(UiBuilder ui)
    {
        DockPanelId? active = SheetPanel;
        using (ui.OpenElement("bottom-sheet", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, Gap: 6)
            {
                Sides = new ElementPadding(10, 0, 10, 10),
                Width = ElementSize.Grow,
                Height = sheetCollapsed ? ElementSize.Fit : ElementSize.Fixed(SheetHeight)
            },
            Background = new ElementBackground(PanelSurface, 10),
            Border = new ElementBorder(PanelBorder, 1, 10)
        }))
        {
            DescribeSheetGrip(ui);
            DescribeSheetTabs(ui, active);

            if (sheetCollapsed)
            {
                return;
            }

            // A different panel starts at its top.
            if (active != sheetScrollPanel)
            {
                sheetScrollPanel = active;
                sheetScroll.Model.ScrollTo(0);
            }

            using (ui.OpenElement(SheetBodyId, new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Column, Gap: 6)
                {
                    Width = ElementSize.Grow,
                    Height = ElementSize.Grow
                },
                Clip = sheetScroll.Clip()
            }))
            {
                if (active is { } panel)
                {
                    DescribeDockPanelContent(ui, panel);
                }
            }
        }
    }

    // The grip along the sheet's top edge: drag it to change the sheet's height, tap it to hide or show the sheet.
    private void DescribeSheetGrip(UiBuilder ui)
    {
        bool active = gesture == PointerGesture.ResizingSheet;
        using (ui.OpenElement("sheet-grip", new ElementOptions
        {
            Layout = new ElementLayout
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(SheetGripHeight),
                AlignX = ElementAlign.Center,
                AlignY = ElementAlign.Center
            },
            Interaction = new ElementInteraction(SheetResizeAction, 6)
        }))
        {
            using (ui.OpenElement("grip", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Fixed(active ? 56 : 40), Height = ElementSize.Fixed(active ? 5 : 4) },
                Background = new ElementBackground(active ? AccentBorder : Muted, 2)
            })) { }
        }
    }

    // Every panel from both sides in one row of tabs, wrapped onto more rows when the page is narrow.
    private void DescribeSheetTabs(UiBuilder ui, DockPanelId? active)
    {
        List<DockPanelId> tabs = [.. GetDockPanels(DockSide.Left), .. GetDockPanels(DockSide.Right)];
        int perRow = SheetTabsPerRow;
        // Spread the tabs evenly over the rows they need, so a last row doesn't hold a single tab.
        int rows = (tabs.Count + perRow - 1) / perRow;
        perRow = rows > 0 ? (tabs.Count + rows - 1) / rows : perRow;
        bool namedTabs = SheetWidth / Math.Max(1, perRow) >= NamedSheetTabWidth;

        using (ui.OpenElement("sheet-tabs", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, Gap: 4)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Fit
            }
        }))
        {
            for (int rowStart = 0; rowStart < tabs.Count; rowStart += perRow)
            {
                int rowEnd = Math.Min(tabs.Count, rowStart + perRow);
                using (ui.OpenElement($"sheet-tabs-row-{rowStart}", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Fixed(ControlHeight + 2)
                    }
                }))
                {
                    for (int i = rowStart; i < rowEnd; i++)
                    {
                        DockPanelId tab = tabs[i];
                        bool isActive = active == tab && !sheetCollapsed;
                        // Icons, with the open tab named; every tab is named when each has room for it.
                        DescribeIconButton(ui, $"dock-tab-btn-{tab}", GetDockTabIcon(tab), GetDockTabLabel(tab),
                            $"dock-tab:{tab}", namedTabs || isActive ? GetDockTabLabel(tab) : null, active: isActive,
                            height: ControlHeight + 2, grow: true);
                    }
                }
            }
        }
    }
}
