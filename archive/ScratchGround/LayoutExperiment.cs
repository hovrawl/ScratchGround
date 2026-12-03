using System.ComponentModel;
using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace ScratchGround;

/// <summary>Event-driven descriptions, Clay geometry, managed pointer interaction, and drawing commands.</summary>
public static class LayoutExperiment
{
    private const int TileCapacity = 6;
    private const float CornerRadius = 20;
    private const float ShadowOffsetY = 6;
    private static readonly ShadowStyle Shadow = new(12, 36, 0.5f, CornerRadius);
    private static readonly PanelStyle Style = new(CornerRadius, ShadowOffsetY, Shadow);
    private static readonly TextStyle HeadingStyle = new("Segoe UI", 22, 600);
    private static readonly TextStyle LabelStyle = new("Segoe UI", 16, 600);
    private static readonly TextStyle DetailStyle = new("Segoe UI", 12);
    private static readonly DrawColor Foreground = new(0.93f, 0.95f, 0.99f);
    private static readonly DrawColor Muted = new(0.66f, 0.72f, 0.82f);
    private static readonly DrawColor TileInk = new(0.07f, 0.09f, 0.12f);

    private static readonly (string Id, string Label, string LongLabel, string Detail, DrawColor Color)[] Tiles =
    [
        ("inbox", "Inbox", "Inbox — everything waiting for your attention", "Latin · café", new(0.30f, 0.62f, 1.00f)),
        ("japanese", "日本語", "日本語のテキストとカタカナの長いラベル", "ひらがな · 漢字", new(0.40f, 0.80f, 0.55f)),
        ("arabic", "مرحبا بالعالم", "مرحبا بالعالم — a longer multilingual label", "Arabic · العربية",
            new(1.00f, 0.65f, 0.40f)),
        ("greek", "Ελληνικά", "Ελληνικά — μια μεγαλύτερη ετικέτα", "Greek · Καλημέρα", new(0.80f, 0.60f, 0.95f)),
        ("cyrillic", "Кириллица", "Кириллица — длинная подпись для проверки", "Cyrillic · Привет",
            new(0.95f, 0.80f, 0.40f)),
        ("emoji", "🙂 🎉", "🙂 🎉 Emoji and a deliberately much longer title", "Emoji · Unicode",
            new(0.45f, 0.80f, 0.85f))
    ];

    /// <summary>Call on the application's DPI-aware UI thread, like the other floating-window modes.</summary>
    public static int Run()
    {
        using var devices = new GraphicsDevices();
        using var text = new TextService(devices);
        using var adapter = new ClayLayoutAdapter(text, new LayoutExperimentAspectRenderer());
        var renderer = new D2DDrawingRenderer(devices, text);

        FloatingPanel? panel = null;
        BarLayout placement = default;
        uint dpi = Placement.BaseDpi;
        IReadOnlyList<DrawCommand> commands = [];
        ElementFrame? frame = null;
        ElementFrame? restingFrame = null;
        var addTranslation = new ElementTranslation();
        var surfaceTransition = new SurfaceTransition();
        var buddingItems = new BuddingItems();
        var itemReflow = new ItemReflow();
        var tileSelection = new TileSelection();
        var tileKeyboardState = new TileKeyboardState();
        long animationClockStart = Stopwatch.GetTimestamp();
        var addButton = new ButtonModel();
        var removeButton = new ButtonModel();
        var resetButton = new ButtonModel();
        LayoutPointerState? pointerState = null;
        LayoutKeyboardState? keyboardState = null;
        string? addPath = null;
        string? removePath = null;
        string? resetPath = null;
        bool recreating = false;
        bool wide = true;
        bool longLabels = false;
        bool reverseOrder = false;
        bool spacious = true;
        bool outlineButton = false;
        bool wrapping = false;
        ElementSizeMode wrappingWidth = ElementSizeMode.Grow;

        double AnimationTime() => Stopwatch.GetElapsedTime(animationClockStart).TotalSeconds;

        void SetPresentedFrame()
        {
            ElementFrame arranged =
                restingFrame ?? throw new InvalidOperationException("The layout has not been arranged.");
            string[] activeTileIds = ActiveTileIds(buddingItems.Count);
            tileKeyboardState.SetItems(wrapping ? [] : activeTileIds);
            bool hadTileGroupFocus = keyboardState?.TileGroupFocused == true;
            keyboardState?.SetTileGroupAvailable(tileKeyboardState.HasItems);
            if (hadTileGroupFocus && keyboardState?.TileGroupFocused != true)
            {
                tileKeyboardState.LeaveGroup();
            }
            else if (keyboardState?.TileGroupFocused == true && tileKeyboardState.FocusedId is null)
            {
                tileKeyboardState.EnterGroup();
            }

            itemReflow.RetainItems(activeTileIds);
            ElementFrame reflowed = wrapping ? arranged : itemReflow.Present(arranged, activeTileIds);
            ElementFrame itemsPresented = wrapping
                ? reflowed
                : buddingItems.Present(reflowed, ActiveTilePaths(reflowed, activeTileIds));
            ElementFrame presented = addTranslation.Value == 0
                ? itemsPresented
                : ElementPresentation.TranslateSubtree(itemsPresented, addPath!, 0, addTranslation.Value);
            presented = tileSelection.Present(presented, wrapping ? [] : activeTileIds);
            frame = presented;
            var focusIndicators = new List<DrawCommand>();
            if (keyboardState?.FocusIndicator(presented) is { } buttonFocus)
            {
                focusIndicators.Add(buttonFocus);
            }

            if (tileKeyboardState.FocusIndicator(presented) is { } tileFocus)
            {
                focusIndicators.Add(tileFocus);
            }

            commands = presented.Commands.Concat(focusIndicators).ToArray();
        }

        // Layout is performed before creating/redrawing a surface, never inside its draw callback.
        void RebuildCommands()
        {
            float logicalPerPixel = Placement.BaseDpi / (float)dpi;
            float width = placement.Visual.Width * logicalPerPixel;
            float height = placement.Visual.Height * logicalPerPixel;
            // Two rows need a smaller spacing preset on short/high-DPI work areas.
            bool useSpacious = spacious && height >= 420;
            ElementFrame arranged = adapter.Arrange(
                BuildDescription(
                    longLabels: longLabels,
                    reverseOrder: reverseOrder,
                    spacious: useSpacious,
                    buttonVisual: keyboardState is null ? addButton.Visual : keyboardState.VisualFor(addPath!),
                    outlineButton: outlineButton,
                    wrappedWidth: wrapping && wrappingWidth == ElementSizeMode.Fixed
                        ? Math.Min(wide ? 320 : 180, width - 2 * (useSpacious ? 24 : 12))
                        : null,
                    growWrapped: wrapping && wrappingWidth == ElementSizeMode.Grow,
                    fitWrapped: wrapping && wrappingWidth == ElementSizeMode.Fit,
                    resetButtonVisual: keyboardState is null ? resetButton.Visual : keyboardState.VisualFor(resetPath!),
                    removeButtonVisual: keyboardState is null
                        ? removeButton.Visual
                        : keyboardState.VisualFor(removePath!),
                    itemCount: buddingItems.Count,
                    showRemoveButton: true), width, height);
            if (pointerState is null)
            {
                string addTargetPath = InteractivePath(arranged, "add");
                string removeTargetPath = InteractivePath(arranged, "remove");
                string resetTargetPath = InteractivePath(arranged, "reset");
                addPath = addTargetPath;
                removePath = removeTargetPath;
                resetPath = resetTargetPath;
                pointerState = new LayoutPointerState(new Dictionary<string, ButtonModel>(StringComparer.Ordinal)
                {
                    [addTargetPath] = addButton,
                    [removeTargetPath] = removeButton,
                    [resetTargetPath] = resetButton
                });
                keyboardState = new LayoutKeyboardState([addTargetPath, removeTargetPath, resetTargetPath],
                    new Dictionary<string, ButtonModel>(StringComparer.Ordinal)
                    {
                        [addTargetPath] = addButton,
                        [removeTargetPath] = removeButton,
                        [resetTargetPath] = resetButton
                    });
            }

            restingFrame = arranged;
            SetPresentedFrame();
            foreach (DrawCommand command in arranged.Commands)
            {
                DrawRect bounds = command switch
                {
                    RoundedRectangleCommand rectangle => rectangle.Bounds,
                    RoundedBorderCommand border => border.Bounds,
                    TextBoxCommand label => label.Bounds,
                    _ => throw new NotSupportedException("Unknown layout experiment drawing command.")
                };
                if (bounds.Right > width + .1f || bounds.Bottom > height + .1f)
                {
                    throw new InvalidOperationException(
                        "The measured demo content does not fit this work area. Try a larger monitor or a lower display scale for this trial.");
                }
            }
        }

        void Redraw()
        {
            RebuildCommands();
            panel?.Redraw(new PixelRect(0, 0, placement.Visual.Width, placement.Visual.Height));
        }

        void RedrawPresentation()
        {
            SetPresentedFrame();
            panel?.Redraw(new PixelRect(0, 0, placement.Visual.Width, placement.Visual.Height));
        }

        bool ApplyItemAction(string? path)
        {
            if (path is null)
            {
                return false;
            }

            bool changed = path == addPath
                ? buddingItems.TryAdd(AnimationTime())
                : path == removePath
                    ? buddingItems.TryRemove(AnimationTime())
                    : path == resetPath && buddingItems.Reset();
            if (path == resetPath)
            {
                changed |= tileSelection.Clear();
            }

            if (changed && wrapping)
            {
                buddingItems.Settle();
            }

            if (changed)
            {
                if (path == resetPath)
                {
                    itemReflow.Clear();
                }
                else
                {
                    itemReflow.RetainItems(ActiveTileIds(buddingItems.Count));
                }
            }

            return changed;
        }

        void Apply(LayoutPointerResult result)
        {
            if (recreating)
            {
                return;
            }

            bool itemsChanged = ApplyItemAction(result.ActivatedPath);
            if (result.Changed || result.ActivatedPath is not null || itemsChanged)
            {
                Redraw();
            }
        }

        void ApplyKeyboard(LayoutKeyboardResult result, bool pointerChanged)
        {
            if (recreating)
            {
                return;
            }

            bool itemsChanged = ApplyItemAction(result.ActivatedPath);
            LayoutPointerResult hover = UpdatePointerHover();
            if (pointerChanged || hover.Changed || result.Changed || result.ActivatedPath is not null || itemsChanged)
            {
                Redraw();
            }
        }

        void ApplyTileKeyboard(TileKeyboardResult result, bool pointerChanged)
        {
            if (recreating)
            {
                return;
            }

            bool selectionChanged = false;
            if (result.ActivatedId is string activatedId)
            {
                selectionChanged = tileSelection.Select(activatedId, AnimationTime());
            }

            LayoutPointerResult hover = UpdatePointerHover();
            if (pointerChanged || hover.Changed)
            {
                Redraw();
            }
            else if (result.Changed || selectionChanged)
            {
                RedrawPresentation();
            }
        }

        LayoutPointerResult UpdatePointerHover()
        {
            if (!PInvoke.GetCursorPos(out var point))
            {
                throw Native.LastError("Getting the pointer after layout failed.");
            }

            return pointerState!.PointerMoved(
                frame!, point.X - placement.Visual.X, point.Y - placement.Visual.Y, dpi);
        }

        bool RefreshPointer()
        {
            LayoutPointerResult result = UpdatePointerHover();
            Apply(result);
            return result.Changed;
        }

        string? ButtonPathAt(int x, int y)
        {
            ArrangedElement? target = frame!.HitTestPixels(x, y, dpi);
            return target is not null &&
                   (target.Path == addPath || target.Path == removePath || target.Path == resetPath)
                ? target.Path
                : null;
        }

        void OnInputFocusLost()
        {
            if (recreating)
            {
                return;
            }

            bool focusChanged = keyboardState!.ClearFocus();
            focusChanged |= tileKeyboardState.ClearFocus();
            bool pointerChanged = pointerState!.Reset().Changed;
            pointerChanged |= tileSelection.PointerCaptureLost(AnimationTime());
            bool presentationChanged = addTranslation.Snap(addTranslation.Target);
            if (focusChanged || pointerChanged || presentationChanged)
            {
                Redraw();
            }
        }

        void CreateInput()
        {
            panel!.CreateInput("ScratchGround layout input", new InputRegion
            {
                KeyDownWithRepeat = OnKeyDown,
                KeyUp = OnKeyUp,
                PointerMoved = (x, y) =>
                {
                    bool selectionChanged = tileSelection.PointerMoved(frame!, x, y, dpi, AnimationTime());
                    LayoutPointerResult result = pointerState!.PointerMoved(frame!, x, y, dpi);
                    Apply(result with { Changed = result.Changed || selectionChanged });
                },
                Left = () =>
                {
                    bool selectionChanged = tileSelection.PointerLeft(AnimationTime());
                    LayoutPointerResult result = pointerState!.PointerLeft();
                    Apply(result with { Changed = result.Changed || selectionChanged });
                },
                ButtonDown = (x, y) =>
                {
                    string? buttonPath = ButtonPathAt(x, y);
                    bool selectionChanged = tileSelection.PointerDown(frame!, x, y, dpi, AnimationTime(),
                        preserveSelection: buttonPath is not null);
                    bool focusChanged = keyboardState!.SelectFromPointer(buttonPath);
                    focusChanged |= tileKeyboardState.ClearFocus();
                    LayoutPointerResult result = pointerState!.ButtonDown(frame!, x, y, dpi);
                    Apply(result with { Changed = result.Changed || focusChanged || selectionChanged });
                    return result.CaptureWanted || tileSelection.PointerPressedId is not null;
                },
                ButtonUp = (x, y) =>
                {
                    bool selectionChanged = tileSelection.PointerUp(AnimationTime());
                    LayoutPointerResult result = pointerState!.ButtonUp(frame!, x, y, dpi);
                    Apply(result with { Changed = result.Changed || selectionChanged });
                },
                CaptureLost = () =>
                {
                    bool selectionChanged = tileSelection.PointerCaptureLost(AnimationTime());
                    LayoutPointerResult result = pointerState!.CaptureLost();
                    Apply(result with { Changed = result.Changed || selectionChanged });
                },
                ActivationChanged = active =>
                {
                    if (!active)
                    {
                        OnInputFocusLost();
                    }
                },
                KeyboardFocusChanged = focused =>
                {
                    if (!focused)
                    {
                        OnInputFocusLost();
                    }
                }
            }, activating: true);
        }

        void RemoveInput()
        {
            bool pointerFeedbackChanged = tileSelection.PointerCaptureLost(AnimationTime());
            bool wasRecreating = recreating;
            recreating = true;
            try
            {
                panel?.DestroyInput();
            }
            finally
            {
                recreating = wasRecreating;
            }

            bool focusChanged = keyboardState?.ClearFocus() == true;
            focusChanged |= tileKeyboardState.ClearFocus();
            bool pointerChanged = pointerState?.Reset().Changed == true;
            if (focusChanged || pointerChanged || pointerFeedbackChanged)
            {
                Redraw();
            }
        }

        void ToggleSurface()
        {
            surfaceTransition.Toggle(AnimationTime());
            RemoveInput();

            if (surfaceTransition.TargetVisible)
            {
                panel!.Show();
            }

            panel!.SetPresentation(surfaceTransition.CurrentPresentation);
            devices.Composition.Commit();
        }

        void OnAnimationFrame()
        {
            if (!surfaceTransition.IsRunning && !addTranslation.IsRunning && !buddingItems.IsAnimating &&
                !itemReflow.IsAnimating && !tileSelection.IsAnimating)
            {
                return;
            }

            double now = AnimationTime();
            bool reflowChanged = itemReflow.Advance(now);
            if (surfaceTransition.IsRunning)
            {
                surfaceTransition.Advance(now);
                panel!.SetPresentation(surfaceTransition.CurrentPresentation);
                devices.Composition.Commit();

                if (!surfaceTransition.IsRunning)
                {
                    if (surfaceTransition.TargetVisible)
                    {
                        CreateInput();
                        RefreshPointer();
                    }
                    else
                    {
                        panel.Hide();
                        bool settledItems = buddingItems.Settle();
                        bool snappedAdd = addTranslation.Snap(addTranslation.Target);
                        bool clearedReflow = itemReflow.Clear();
                        bool settledSelection = tileSelection.Settle();
                        if (settledItems || snappedAdd || clearedReflow || settledSelection)
                        {
                            Redraw();
                        }
                    }
                }
            }

            if (addTranslation.IsRunning)
            {
                addTranslation.Advance(now);
                SetPresentedFrame();
                if (!surfaceTransition.CanInteract || !RefreshPointer())
                {
                    RedrawPresentation();
                }
            }

            int previousItemCount = buddingItems.Count;
            if (buddingItems.Advance(now))
            {
                if (buddingItems.Count != previousItemCount)
                {
                    Redraw();
                }
                else
                {
                    RedrawPresentation();
                }
            }

            if (reflowChanged && !buddingItems.IsAnimating && !addTranslation.IsRunning)
            {
                RedrawPresentation();
            }

            if (tileSelection.Advance(now))
            {
                RedrawPresentation();
            }
        }

        void RecreatePanel()
        {
            addTranslation.Snap(addTranslation.Target);
            tileSelection.PointerCaptureLost(AnimationTime());
            itemReflow.Clear();
            recreating = true;
            keyboardState?.ClearFocus();
            tileKeyboardState.ClearFocus();
            pointerState?.Reset();
            try
            {
                CreatePanel();
            }
            finally
            {
                recreating = false;
            }

            RefreshPointer();
        }

        void CreatePanel()
        {
            panel?.Dispose();
            panel = null;

            MonitorInfo monitor = Monitors.FromCursor();
            dpi = monitor.Dpi;
            float logicalPerPixel = Placement.BaseDpi / (float)dpi;
            // Leave enough space for the shadow as well as a little breathing room at the work-area edges.
            const float edgeMargin = 42;
            float width = Math.Min(wide ? 1000 : 680,
                Math.Max(1, monitor.WorkArea.Width * logicalPerPixel - 2 * edgeMargin));
            float height = Math.Min(420,
                Math.Max(1, monitor.WorkArea.Height * logicalPerPixel - 2 * edgeMargin));
            if (width < 240 || height < 300)
            {
                throw new InvalidOperationException(
                    "The layout trial needs at least 240 × 300 logical units plus its 42-unit shadow margin on each side. Try a larger monitor or a lower display scale.");
            }

            PixelRect visual = Placement.Centered(monitor.WorkArea, dpi, width, height);
            int margin = Placement.ToPhysical(Shadow.Margin + ShadowOffsetY, dpi);
            placement = new BarLayout(visual, visual.Inflate(margin));
            RebuildCommands();

            // Assign immediately so the outer finally also cleans up failures in input creation/showing.
            panel = new FloatingPanel(devices, placement, dpi, Style,
                (_, _) => renderer.Draw(commands), "ScratchGround layout experiment");
            panel.SetPresentation(surfaceTransition.CurrentPresentation);
            devices.Composition.Commit();
            panel.Show();
            CreateInput();
            if (!panel.Activate())
            {
                Console.WriteLine("Layout experiment: Windows refused activation; click the panel to use its keys.");
            }
        }

        bool IsKeyDown(VIRTUAL_KEY key) => (PInvoke.GetKeyState((int)key) & 0x8000) != 0;

        LayoutKey? LayoutKeyFor(int key) => (VIRTUAL_KEY)key switch
        {
            VIRTUAL_KEY.VK_TAB => LayoutKey.Tab,
            VIRTUAL_KEY.VK_SPACE => LayoutKey.Space,
            VIRTUAL_KEY.VK_RETURN => LayoutKey.Enter,
            VIRTUAL_KEY.VK_LEFT => LayoutKey.Left,
            VIRTUAL_KEY.VK_RIGHT => LayoutKey.Right,
            VIRTUAL_KEY.VK_UP => LayoutKey.Up,
            VIRTUAL_KEY.VK_DOWN => LayoutKey.Down,
            _ => null
        };

        void OnKeyDown(int key, bool isRepeat)
        {
            LayoutKey? layoutKey = LayoutKeyFor(key);
            if (layoutKey is LayoutKey focusKey)
            {
                bool shift = IsKeyDown(VIRTUAL_KEY.VK_SHIFT);
                bool control = IsKeyDown(VIRTUAL_KEY.VK_CONTROL);
                bool alt = IsKeyDown(VIRTUAL_KEY.VK_MENU);
                bool modifiersAllowed = focusKey == LayoutKey.Tab ? !control && !alt : !shift && !control && !alt;
                if (modifiersAllowed)
                {
                    bool pointerChanged = pointerState!.CaptureLost().Changed;
                    pointerChanged |= tileSelection.PointerCaptureLost(AnimationTime());
                    if (focusKey == LayoutKey.Tab)
                    {
                        bool hadTileGroupFocus = keyboardState!.TileGroupFocused;
                        LayoutKeyboardResult result = keyboardState.KeyDown(focusKey, isRepeat, shift,
                            control, alt);
                        bool focusChanged = hadTileGroupFocus != keyboardState.TileGroupFocused;
                        if (focusChanged)
                        {
                            focusChanged |= keyboardState.TileGroupFocused
                                ? tileKeyboardState.EnterGroup()
                                : tileKeyboardState.LeaveGroup();
                        }

                        ApplyKeyboard(result with { Changed = result.Changed || focusChanged }, pointerChanged);
                    }
                    else if (focusKey is LayoutKey.Left or LayoutKey.Right or LayoutKey.Up or LayoutKey.Down)
                    {
                        if (keyboardState!.TileGroupFocused)
                        {
                            TileKeyboardResult result = tileKeyboardState.KeyDown(focusKey, isRepeat, shift,
                                control, alt, restingFrame!);
                            ApplyTileKeyboard(result, pointerChanged);
                        }
                        else if (tileKeyboardState.HasItems)
                        {
                            bool dockFocusChanged = keyboardState.FocusTileGroup();
                            bool tileFocusChanged = tileKeyboardState.EnterGroup();
                            ApplyKeyboard(new LayoutKeyboardResult(true, dockFocusChanged || tileFocusChanged, null),
                                pointerChanged);
                        }
                        else if (pointerChanged)
                        {
                            ApplyKeyboard(default, pointerChanged);
                        }
                    }
                    else if (keyboardState!.TileGroupFocused && focusKey is LayoutKey.Space or LayoutKey.Enter)
                    {
                        TileKeyboardResult result = tileKeyboardState.KeyDown(focusKey, isRepeat, shift,
                            control, alt, restingFrame!);
                        ApplyTileKeyboard(result, pointerChanged);
                    }
                    else if (focusKey is LayoutKey.Space or LayoutKey.Enter)
                    {
                        LayoutKeyboardResult result = keyboardState!.KeyDown(focusKey, isRepeat, shift,
                            control, alt);
                        ApplyKeyboard(result, pointerChanged);
                    }

                    return;
                }
            }

            // InputRegion's native callback boundary reports exceptions through FloatingWindows.RunLoop.
            if (key == (int)VIRTUAL_KEY.VK_ESCAPE)
            {
                keyboardState!.ClearFocus();
                tileKeyboardState.ClearFocus();
                PInvoke.PostQuitMessage(0);
                return;
            }

            bool reordering = key == (int)VIRTUAL_KEY.VK_O;
            bool changingSpacing = key == (int)VIRTUAL_KEY.VK_P;
            bool reflowing = reordering || changingSpacing;
            ElementFrame? priorLayout = reflowing ? restingFrame : null;
            if (key == (int)VIRTUAL_KEY.VK_L || reordering ||
                key == (int)VIRTUAL_KEY.VK_P || key == (int)VIRTUAL_KEY.VK_B ||
                key == (int)VIRTUAL_KEY.VK_T || key == (int)VIRTUAL_KEY.VK_A ||
                key == (int)VIRTUAL_KEY.VK_R || key == (int)VIRTUAL_KEY.VK_G)
            {
                keyboardState!.CancelPress();
                tileKeyboardState.CancelPress();
            }

            switch ((VIRTUAL_KEY)key)
            {
                case VIRTUAL_KEY.VK_W:
                    wide = !wide;
                    RecreatePanel();
                    return;
                case VIRTUAL_KEY.VK_L:
                    longLabels = !longLabels;
                    break;
                case VIRTUAL_KEY.VK_O:
                    reverseOrder = !reverseOrder;
                    break;
                case VIRTUAL_KEY.VK_P:
                    spacious = !spacious;
                    break;
                case VIRTUAL_KEY.VK_B:
                    outlineButton = !outlineButton;
                    break;
                case VIRTUAL_KEY.VK_T:
                    addTranslation.Snap(addTranslation.Target == 0 ? 48 : 0);
                    break;
                case VIRTUAL_KEY.VK_A:
                    pointerState!.Reset();
                    addTranslation.Retarget(addTranslation.Target == 0 ? 48 : 0, AnimationTime());
                    Redraw();
                    RefreshPointer();
                    return;
                case VIRTUAL_KEY.VK_R:
                    wrapping = !wrapping;
                    keyboardState!.ClearFocus();
                    tileKeyboardState.ClearFocus();
                    break;
                case VIRTUAL_KEY.VK_G:
                    wrappingWidth = wrappingWidth switch
                    {
                        ElementSizeMode.Grow => ElementSizeMode.Fit,
                        ElementSizeMode.Fit => ElementSizeMode.Fixed,
                        _ => ElementSizeMode.Grow
                    };
                    break;
                default:
                    return;
            }

            if (reflowing)
            {
                pointerState!.Reset();
                RebuildCommands();
                if (wrapping)
                {
                    itemReflow.Clear();
                }
                else
                {
                    itemReflow.Retarget(priorLayout!, restingFrame!, ActiveTileIds(buddingItems.Count),
                        AnimationTime());
                }

                RedrawPresentation();
                RefreshPointer();
                return;
            }

            // A geometry change cancels an in-flight press; a later release must not click it.
            itemReflow.Clear();
            buddingItems.Settle();
            addTranslation.Snap(addTranslation.Target);
            pointerState!.Reset();
            Redraw();
            RefreshPointer();
        }

        void OnKeyUp(int key)
        {
            LayoutKey? layoutKey = LayoutKeyFor(key);
            if (layoutKey != LayoutKey.Space && layoutKey != LayoutKey.Enter)
            {
                return;
            }

            if (keyboardState!.TileGroupFocused)
            {
                TileKeyboardResult tileResult = tileKeyboardState.KeyUp(layoutKey.Value);
                ApplyTileKeyboard(tileResult, pointerChanged: false);
            }
            else
            {
                LayoutKeyboardResult result = keyboardState.KeyUp(layoutKey.Value);
                ApplyKeyboard(result, pointerChanged: false);
            }
        }

        GlobalHotKey surfaceHotKey;
        try
        {
            surfaceHotKey = new GlobalHotKey(
                HOT_KEY_MODIFIERS.MOD_CONTROL | HOT_KEY_MODIFIERS.MOD_ALT,
                VIRTUAL_KEY.VK_SPACE,
                ToggleSurface);
        }
        catch (Win32Exception exception)
        {
            Console.Error.WriteLine($"Layout experiment: could not register Ctrl+Alt+Space: {exception.Message}");
            return 2;
        }

        using var registeredSurfaceHotKey = surfaceHotKey;

        try
        {
            RecreatePanel();
            using var tray = new TrayIcon("ScratchGround layout experiment", () => PInvoke.PostQuitMessage(0));
            Console.WriteLine(
                "Layout experiment: Ctrl+Alt+Space summons/dismisses the surface; W narrow/wide; L short/long labels; O reverse tiles; P padding/gaps; B filled/outline button; A animate Add; T snap Add; R wrapping trial; G Grow/Fit/Fixed paragraph width.");
            Console.WriteLine(
                "Keyboard: Tab/Shift+Tab focus Add/Remove/Reset/tiles; arrows move tile focus; Space selects on release; Enter selects on press.");
            Console.WriteLine(
                "R replaces tiles with a paragraph (Grow width by default); G cycles Grow/Fit/Fixed width. W changes available width, L the text. The following label tracks measured height.");
            Console.WriteLine(
                "Escape or tray > Close exits. Click the panel to restore keyboard focus after summoning.");
            Console.WriteLine(
                "The Add, Remove, and Reset buttons fit their measured labels; L also toggles Add/Add item. No explicit button width.");
            Console.WriteLine(
                "Start empty. Add buds the next tile, Remove reverses the last tile, and Reset clears the strip.");
            Console.WriteLine(
                "Click a tile to select it with a push pulse; clicking the background clears selection.");
            Console.WriteLine(
                "Tab to the tile group to focus a tile; arrows navigate by layout position, Space/Enter select it.");
            Console.WriteLine(
                "Drag off before release to cancel; drag back onto it to activate. A animates Add; T snaps it to the other endpoint.");
            Console.WriteLine(
                "Short work areas use compact spacing automatically; this trial requires at least 240 × 300 DIPs plus shadow margins.");
            return FloatingWindows.RunLoop(
                () => surfaceTransition.IsRunning || addTranslation.IsRunning || buddingItems.IsAnimating ||
                      itemReflow.IsAnimating || tileSelection.IsAnimating,
                OnAnimationFrame);
        }
        finally
        {
            recreating = true;
            keyboardState?.ClearFocus();
            tileKeyboardState.ClearFocus();
            pointerState?.Reset();
            panel?.Dispose();
        }
    }

    /// <summary>Pure authoring pass: tile names/colors do not depend on labels; moving between rows changes parent-local identity.</summary>
    public static IReadOnlyList<ElementDescription> BuildDescription(
        bool longLabels = false, bool reverseOrder = false, bool spacious = true,
        ButtonVisual buttonVisual = ButtonVisual.Normal, bool outlineButton = false,
        float? wrappedWidth = null, bool growWrapped = false, bool fitWrapped = false,
        ButtonVisual resetButtonVisual = ButtonVisual.Normal,
        ButtonVisual removeButtonVisual = ButtonVisual.Normal, int itemCount = TileCapacity,
        bool showRemoveButton = false)
    {
        if (itemCount < 0 || itemCount > TileCapacity)
        {
            throw new ArgumentOutOfRangeException(nameof(itemCount), itemCount,
                $"Item count must be between zero and {TileCapacity}.");
        }

        // Clay's padding and gaps are integral DIPs; keep both variants whole-valued.
        float padding = spacious ? 24 : 12;
        float gap = spacious ? 16 : 8;
        var ui = new UiBuilder();

        using (ui.OpenElement("panel", new()
               {
                   Layout = new(ElementDirection.Column, padding, gap)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow
                   },
                   Background = new(new(0.08f, 0.10f, 0.15f), CornerRadius)
               }))
        {
            using (ui.OpenElement("header", new()
                   {
                       Layout = new(ElementDirection.Row, Gap: gap) { Width = ElementSize.Grow }
                   }))
            {
                Label(ui, "title", "Layout lab", HeadingStyle, Foreground);
                using (ui.OpenElement("spacer", new()
                       {
                           Layout = new() { Width = ElementSize.Grow }
                       }))
                {
                }

                AddButton(ui, buttonVisual, outlineButton, longLabels ? "Add item" : "Add");
                if (showRemoveButton)
                {
                    RemoveButton(ui, removeButtonVisual, outlineButton);
                }

                ResetButton(ui, resetButtonVisual, outlineButton);
            }

            Label(ui, "summary", "Nested rows + columns · measured text · grow sizing", DetailStyle, Muted,
                growWidth: true);

            using (ui.OpenElement("tiles", new()
                   {
                       Layout = new(ElementDirection.Column, Gap: gap)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Grow
                       }
                   }))
            {
                if (fitWrapped || growWrapped || wrappedWidth is not null)
                {
                    using (ui.OpenElement("paragraph", new()
                           {
                               Layout = new(Padding: 8)
                               {
                                   Width = fitWrapped ? ElementSize.Fit :
                                       growWrapped ? ElementSize.Grow : ElementSize.Fixed(wrappedWidth!.Value)
                               },
                               Background = new(new(0.14f, 0.18f, 0.25f), 8),
                               Border = new(Muted, Radius: 8),
                               Text = new(longLabels
                                   ? "Whole paragraphs stay in DirectWrite. Clay places the next element below the measured text. The paragraph can take its available width from its parent.\n日本語 · café · 🙂"
                                   : "A wrapped paragraph.\n日本語 · café · 🙂", DetailStyle, Foreground, Wrap: true)
                           }))
                    {
                    }

                    Label(ui, "after-paragraph", "This label follows the paragraph's height.", DetailStyle, Muted,
                        growWidth: true);
                }
                else
                {
                    for (int row = 0; row < 2; row++)
                    {
                        using (ui.OpenElement($"row-{row}", new()
                               {
                                   Layout = new(ElementDirection.Row, Gap: gap)
                                   {
                                       Width = ElementSize.Grow,
                                       Height = ElementSize.Grow
                                   }
                               }))
                        {
                            for (int column = 0; column < 3; column++)
                            {
                                int index = row * 3 + column;
                                int tileIndex = reverseOrder ? Tiles.Length - 1 - index : index;
                                var tile = Tiles[tileIndex];
                                bool active = tileIndex < itemCount;
                                using (ui.OpenElement(tile.Id, new()
                                       {
                                           Layout = new(ElementDirection.Column, spacious ? 16 : 8, gap)
                                           {
                                               Width = ElementSize.Grow,
                                               Height = ElementSize.Grow
                                           },
                                           Background = active ? new(tile.Color, 12) : null
                                       }))
                                {
                                    if (active)
                                    {
                                        Label(ui, "label", longLabels ? tile.LongLabel : tile.Label, LabelStyle,
                                            TileInk, growWidth: true);
                                        using (ui.OpenElement("spacer", new()
                                               {
                                                   Layout = new() { Height = ElementSize.Grow }
                                               }))
                                        {
                                        }

                                        Label(ui, "detail", tile.Detail, DetailStyle, TileInk, growWidth: true);
                                    }
                                }
                            }
                        }
                    }
                }
            }

            using (ui.OpenElement("footer", new()
                   {
                       Layout = new(ElementDirection.Column, Gap: 4) { Width = ElementSize.Grow }
                   }))
            {
                Label(ui, "keys",
                    "Tab tiles · arrows move · Space/Enter select · Ctrl+Alt+Space surface · W width · L labels · O order · P spacing · B border · A animate · T snap · R wrap · G sizing · Esc close",
                    DetailStyle, Foreground, growWidth: true);
                Label(ui, "state",
                    $"Items: {itemCount} · Labels: {(longLabels ? "long" : "short")} · Order: {(reverseOrder ? "reversed" : "original")} · Spacing: {(spacious ? "roomy" : "compact")}",
                    DetailStyle, Muted, growWidth: true);
            }
        }

        return ui.Complete();
    }

    // A bespoke application composition, not a widget class or a Clay-specific element.
    private static void AddButton(UiBuilder ui, ButtonVisual visual, bool outline, string label)
    {
        DrawColor color = visual switch
        {
            ButtonVisual.Hover => new(.36f, .70f, 1),
            ButtonVisual.Pressed => new(.18f, .36f, .60f),
            _ => new(.22f, .48f, .78f)
        };
        using (ui.OpenElement("add", new()
               {
                   Layout = new(ElementDirection.Column, 8),
                   Background = outline ? null : new(color, 8),
                   Border = new(new(0.80f, 0.90f, 1, 0.85f),
                       Width: visual == ButtonVisual.Pressed ? 3 : visual == ButtonVisual.Hover ? 2 : 1, Radius: 8),
                   Interaction = new("increment", Radius: 8)
               }))
        {
            Label(ui, "label", label, DetailStyle, Foreground);
        }
    }

    private static void ResetButton(UiBuilder ui, ButtonVisual visual, bool outline)
    {
        DrawColor color = visual switch
        {
            ButtonVisual.Hover => new(.90f, .52f, .38f),
            ButtonVisual.Pressed => new(.54f, .24f, .16f),
            _ => new(.72f, .34f, .24f)
        };
        using (ui.OpenElement("reset", new()
               {
                   Layout = new(ElementDirection.Column, 8),
                   Background = outline ? null : new(color, 8),
                   Border = new(new(1, .82f, .74f, 0.85f),
                       Width: visual == ButtonVisual.Pressed ? 3 : visual == ButtonVisual.Hover ? 2 : 1, Radius: 8),
                   Interaction = new("reset", Radius: 8)
               }))
        {
            Label(ui, "label", "Reset", DetailStyle, Foreground);
        }
    }

    private static void RemoveButton(UiBuilder ui, ButtonVisual visual, bool outline)
    {
        DrawColor color = visual switch
        {
            ButtonVisual.Hover => new(.45f, .57f, .70f),
            ButtonVisual.Pressed => new(.23f, .31f, .42f),
            _ => new(.34f, .44f, .56f)
        };
        using (ui.OpenElement("remove", new()
               {
                   Layout = new(ElementDirection.Column, 8),
                   Background = outline ? null : new(color, 8),
                   Border = new(new(.78f, .86f, .96f, 0.85f),
                       Width: visual == ButtonVisual.Pressed ? 3 : visual == ButtonVisual.Hover ? 2 : 1, Radius: 8),
                   Interaction = new("remove", Radius: 8)
               }))
        {
            Label(ui, "label", "Remove", DetailStyle, Foreground);
        }
    }

    private static string[] ActiveTileIds(int itemCount) => Tiles.Take(itemCount).Select(tile => tile.Id).ToArray();

    private static string[] ActiveTilePaths(ElementFrame frame, IReadOnlyList<string> activeTileIds) =>
        activeTileIds.Select(id => frame.Elements.Single(element => element.Id == id).Path).ToArray();

    private static string InteractivePath(ElementFrame frame, string id) =>
        frame.Elements.Single(element => element.Id == id && element.Options.Interaction is not null).Path;

    private sealed class LayoutExperimentAspectRenderer : ElementAspectRenderer
    {
        public override IReadOnlyList<DrawCommand> CreateBorderCommands(ArrangedElement element)
        {
            if (element.Id == "add" && element.Options.Border is { } border)
            {
                return
                [
                    new RoundedBorderCommand(element.Bounds, border.Radius, border.Width,
                        new DrawColor(0.35f, 0.95f, 0.85f, border.Color.A))
                ];
            }

            return base.CreateBorderCommands(element);
        }
    }

    private static void Label(UiBuilder ui, string id, string content, TextStyle style, DrawColor color,
        bool growWidth = false)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new() { Width = growWidth ? ElementSize.Grow : ElementSize.Fit },
                   Text = new(content, style, color)
               }))
        {
        }
    }
}