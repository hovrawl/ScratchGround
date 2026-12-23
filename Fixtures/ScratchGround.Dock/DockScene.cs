using ScratchGround;

namespace ScratchGround.Dock;

internal sealed class DockScene
{
    private const int TileCapacity = 6;
    private const float WindowWidth = 1120;
    private const float Padding = 24;
    private const float DefaultGap = 16;
    private const float CompactGap = 8;
    private static readonly string[] ButtonIds = ["add", "remove", "reset", "close"];
    private static readonly DrawColor Foreground = new(0.93f, 0.95f, 0.99f);
    private static readonly DrawColor Muted = new(0.66f, 0.72f, 0.82f);
    private static readonly DrawColor TileInk = new(0.07f, 0.09f, 0.12f);
    private static readonly TextStyle HeadingStyle = new("Segoe UI", 22, 600);
    private static readonly TextStyle LabelStyle = new("Segoe UI", 16, 600);
    private static readonly TextStyle DetailStyle = new("Segoe UI", 12);
    private static readonly TextStyle ButtonStyle = new("Segoe UI", 14, 600);
    private static readonly DrawColor Surface = new(0.08f, 0.10f, 0.15f);

    private static readonly (string Id, string Label, string Detail, DrawColor Color)[] Tiles =
    [
        ("inbox", "Inbox", "Latin · café\nClick to edit this item", new(0.30f, 0.62f, 1.00f)),
        ("japanese", "日本語", "ひらがな · 漢字\n編集できます", new(0.40f, 0.80f, 0.55f)),
        ("arabic", "مرحبا بالعالم", "Arabic · العربية\nيمكنك التعديل", new(1.00f, 0.65f, 0.40f)),
        ("greek", "Ελληνικά", "Greek · Καλημέρα\nΜπορείτε να επεξεργαστείτε", new(0.80f, 0.60f, 0.95f)),
        ("cyrillic", "Кириллица", "Cyrillic · Привет\nМожно редактировать", new(0.95f, 0.80f, 0.40f)),
        ("emoji", "🙂 🎉", "Emoji · Unicode\nEdit this multiline text", new(0.45f, 0.80f, 0.85f))
    ];

    private readonly DockMotion motion = new();
    private readonly DockEditing editing;
    private int itemCount;
    private int focusStop = -1;
    private int focusedTileIndex;
    private bool reverseOrder;
    private bool compactSpacing;
    private bool showDetails = true;
    private bool showTileBorders = true;
    private bool wrapLabels;
    private bool compactSizing;
    private bool growLabelWidth = true;
    private string? selectedTileId;
    private string? pressedTileId;
    private string? hoveredTileId;
    private string? hoveredAction;
    private string? pressedAction;
    private double lastTimeSeconds;
    private bool suppressEscapeUntilKeyUp;

    internal DockScene(ITextClipboard? clipboard = null)
    {
        editing = new DockEditing(Tiles.Select(tile => (tile.Id, tile.Detail)), DetailStyle,
            clipboard ?? new WindowsTextClipboard());
    }

    internal int ItemCount => itemCount;

    internal bool HasActiveAnimations => motion.HasActiveAnimations;

    internal bool HasFocusedTextEditor => editing.HasFocusedEditor;

    internal bool WantsClose { get; private set; }

    internal bool WantsDismiss { get; private set; }

    internal double LastTimeSeconds => lastTimeSeconds;

    internal void ClearDismissRequest() => WantsDismiss = false;

    internal IReadOnlyList<ElementDescription> Describe(ITextEditorLayout? editorLayout = null)
    {
        var ui = new UiBuilder();
        Describe(ui, editorLayout);
        return ui.Complete();
    }

    internal void Describe(UiBuilder ui, ITextEditorLayout? editorLayout = null)
    {
        if (editorLayout is not null)
        {
            editing.SetLayout(editorLayout);
        }

        float gap = compactSpacing ? CompactGap : DefaultGap;
        using (ui.OpenElement("panel", new()
               {
                   Layout = new(ElementDirection.Column, Padding: Padding, Gap: gap)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow
                   },
                   Background = new(Surface, 20)
               }))
        {
            using (ui.OpenElement("header", new()
                   {
                       Layout = new(ElementDirection.Row, Gap: 12)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Fixed(48)
                       }
                   }))
            {
                Label(ui, "title", "Layout lab", HeadingStyle, Foreground);
                using (ui.OpenElement("header-spacer", new()
                       {
                           Layout = new() { Width = ElementSize.Grow }
                       }))
                {
                }

                Button(ui, 0, "Add", "add", new(0.22f, 0.48f, 0.78f));
                Button(ui, 1, "Remove", "remove", new(0.34f, 0.44f, 0.56f));
                Button(ui, 2, "Reset", "reset", new(0.72f, 0.34f, 0.24f));
                Button(ui, 3, "Close", "close", new(0.25f, 0.16f, 0.20f));
            }

            Label(ui, "single-line-caption", "Single-line text editor", DetailStyle, Muted);
            using (ui.OpenElement("single-line-editor", new()
                   {
                       Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fixed(44) },
                       EditableText = editing.Snapshot("single-line"),
                       Interaction = new("edit:single-line", 8)
                   }))
            {
            }

            Label(ui, "summary", $"Items: {itemCount} / {TileCapacity} · two rows · multilingual text",
                DetailStyle, Muted, growWidth: true);

            using (ui.OpenElement("tiles", new()
                   {
                       Layout = new(ElementDirection.Column, Gap: gap)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Grow
                       }
                   }))
            {
                (string Id, string Label, string Detail, DrawColor Color)[] orderedTiles = reverseOrder
                    ? OrderedTiles()
                    : Tiles;
                string[] logicalTileIds = VisibleTileIds();
                float textWidth = MathF.Max(1, (WindowWidth - Padding * 2 - gap * 2) / 3 -
                                               (compactSizing ? 20 : 32));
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
                            (string id, string label, string detail, DrawColor color) = orderedTiles[index];
                            bool interactive = logicalTileIds.Contains(id, StringComparer.Ordinal);
                            bool active = interactive || motion.IsVisible(id);
                            bool focused = focusStop == ButtonIds.Length &&
                                           index == focusedTileIndex && interactive;
                            bool outlined = active &&
                                            (focused || showTileBorders &&
                                                (selectedTileId == id || hoveredTileId == id));
                            using (ui.OpenElement(id, new()
                                   {
                                       Layout = new(ElementDirection.Column, Padding: compactSizing ? 10 : 16, Gap: 10)
                                       {
                                           Width = ElementSize.Grow,
                                           Height = compactSizing ? ElementSize.Fixed(160) : ElementSize.Grow
                                       },
                                       Background = active ? new(color, 12) : null,
                                       Border = outlined ? new(new(0.25f, 0.88f, 0.88f), focused ? 2 : 1, 12) : null,
                                       Interaction = interactive ? new($"tile:{id}", 12) : null
                                   }))
                            {
                                if (active)
                                {
                                    Label(ui, "label", label, LabelStyle, TileInk, growWidth: growLabelWidth,
                                        wrap: wrapLabels, fixedWidth: wrapLabels ? textWidth : null);
                                    using (ui.OpenElement("tile-spacer", new()
                                           {
                                               Layout = new() { Height = ElementSize.Grow }
                                           }))
                                    {
                                    }

                                    if (showDetails)
                                    {
                                        using (ui.OpenElement("detail", new()
                                               {
                                                   Layout = new()
                                                   {
                                                       Width = ElementSize.Grow,
                                                       Height = ElementSize.Fixed(68)
                                                   },
                                                   EditableText = editing.Snapshot(id),
                                                   Interaction = interactive ? new($"edit:{id}", 6) : null
                                               }))
                                        {
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }

            Label(ui, "keyboard-help",
                "Tab controls · arrows enter/move tiles · Space/Enter select · W width · O order · P spacing · B border · A animate · T snap",
                DetailStyle, Muted, growWidth: true);
            Label(ui, "layout-help", "L details · R wrap · G sizing · Esc leaves an editor first · Tab leaves editing",
                DetailStyle, Muted, growWidth: true);
        }
    }

    internal bool Activate(string? action, double nowSeconds = 0)
    {
        lastTimeSeconds = nowSeconds;
        switch (action)
        {
            case "add" when itemCount < TileCapacity && motion.Add(Tiles[itemCount].Id, nowSeconds):
                itemCount++;
                return true;
            case "remove" when itemCount > 0:
                string removedId = Tiles[itemCount - 1].Id;
                if (!motion.Remove(removedId, nowSeconds))
                {
                    return false;
                }

                itemCount--;
                if (selectedTileId == removedId)
                {
                    string[] remainingTileIds = VisibleTileIds();
                    selectedTileId = itemCount > 0 ? remainingTileIds[^1] : null;
                }

                KeepFocusInRange();
                return true;
            case "reset" when itemCount > 0:
                itemCount = 0;
                motion.Reset(nowSeconds);
                selectedTileId = null;
                if (focusStop == ButtonIds.Length)
                {
                    focusStop = ButtonIds.Length - 1;
                }

                return true;
            case "close":
                WantsClose = true;
                return true;
            case not null when action.StartsWith("tile:", StringComparison.Ordinal):
                string id = action[5..];
                if (!VisibleTileIds().Contains(id, StringComparer.Ordinal))
                {
                    return false;
                }

                SelectTile(id, nowSeconds);
                return true;
            default:
                return false;
        }
    }

    internal ElementFrame PresentFrame(ElementFrame arranged)
    {
        string[] tileIds = OrderedTiles().Where(tile => motion.IsVisible(tile.Id)).Select(tile => tile.Id).ToArray();
        return editing.UpdateFrame(motion.Present(arranged, tileIds, lastTimeSeconds));
    }

    internal void AdvanceAnimations(double nowSeconds)
    {
        lastTimeSeconds = nowSeconds;
        motion.Advance(nowSeconds);
    }

    internal bool HandleInput(WindowsUiInputEvent input)
    {
        lastTimeSeconds = input.TimeSeconds;
        bool editorBlurred = false;
        if (input.Kind == WindowsUiInputKind.KeyUp && input.Key == WindowsUiKey.Escape &&
            suppressEscapeUntilKeyUp)
        {
            suppressEscapeUntilKeyUp = false;
            return false;
        }

        if (input.Kind == WindowsUiInputKind.KeyDown && input.Key == WindowsUiKey.Escape &&
            suppressEscapeUntilKeyUp)
        {
            return true;
        }

        if (input.Kind == WindowsUiInputKind.PointerDown)
        {
            if (editing.TryFocus(input))
            {
                return true;
            }

            editing.Blur();
        }

        if (input.Kind == WindowsUiInputKind.PointerWheel && editing.TryScroll(input))
        {
            return true;
        }

        if (editing.HasFocusedEditor)
        {
            if (input.Kind == WindowsUiInputKind.KeyDown && input.Key == WindowsUiKey.Escape)
            {
                if (!input.IsRepeat)
                {
                    editing.Blur();
                    suppressEscapeUntilKeyUp = true;
                }

                return true;
            }

            if (input.Kind == WindowsUiInputKind.KeyDown && input.Key == WindowsUiKey.Tab)
            {
                if (!input.IsRepeat)
                {
                    editing.Blur();
                    MoveFocus(input.Shift);
                }

                return true;
            }

            if (input.Kind is not (WindowsUiInputKind.FocusLost or WindowsUiInputKind.PointerLeft))
            {
                bool editorChanged = editing.HandleFocusedInput(input);
                return editorChanged || input.Kind == WindowsUiInputKind.KeyDown;
            }

            editing.ClearInteraction();
            editorBlurred = editing.Blur();
        }

        switch (input.Kind)
        {
            case WindowsUiInputKind.PointerMoved:
                bool hoverChanged = UpdateHover(input.PresentedFrame, input.ElementPath);
                if (pressedTileId is not null && GetTileId(input.PresentedFrame, input.ElementPath) != pressedTileId)
                {
                    motion.Release(pressedTileId, input.TimeSeconds);
                    pressedTileId = null;
                    hoverChanged = true;
                }

                return hoverChanged;
            case WindowsUiInputKind.PointerLeft:
                bool leftChanged = hoveredTileId is not null || hoveredAction is not null;
                hoveredTileId = null;
                hoveredAction = null;
                if (pressedTileId is not null)
                {
                    motion.Release(pressedTileId, input.TimeSeconds);
                    pressedTileId = null;
                    leftChanged = true;
                }

                return leftChanged;
            case WindowsUiInputKind.PointerDown:
                string? action = GetAction(input.PresentedFrame, input.ElementPath);
                if (action is null)
                {
                    return false;
                }

                SetFocusForAction(action);
                pressedAction = action.StartsWith("tile:", StringComparison.Ordinal) ? null : action;
                pressedTileId = GetTileId(input.PresentedFrame, input.ElementPath);
                if (pressedTileId is not null)
                {
                    motion.Press(pressedTileId, input.TimeSeconds);
                }

                return true;
            case WindowsUiInputKind.PointerUp:
                bool upChanged = pressedAction is not null || pressedTileId is not null;
                pressedAction = null;
                if (pressedTileId is not null)
                {
                    motion.Release(pressedTileId, input.TimeSeconds);
                    pressedTileId = null;
                }

                return UpdateHover(input.PresentedFrame, input.ElementPath) || upChanged;
            case WindowsUiInputKind.PointerCaptureLost:
            case WindowsUiInputKind.FocusLost:
                bool lostChanged = editorBlurred || pressedAction is not null || pressedTileId is not null;
                pressedAction = null;
                if (pressedTileId is not null)
                {
                    motion.Release(pressedTileId, input.TimeSeconds);
                    pressedTileId = null;
                }

                if (input.Kind == WindowsUiInputKind.FocusLost)
                {
                    lostChanged |= focusStop >= 0 || hoveredTileId is not null || hoveredAction is not null;
                    focusStop = -1;
                    hoveredTileId = null;
                    hoveredAction = null;
                }

                return lostChanged;
            case WindowsUiInputKind.KeyDown:
                return HandleKeyDown(input);
            default:
                return false;
        }
    }

    private void Button(UiBuilder ui, int index, string label, string action, DrawColor color)
    {
        bool focused = focusStop == index;
        bool accented = focused || hoveredAction == action;
        DrawColor borderColor = accented ? new(0.25f, 0.88f, 0.88f) : new(0.8f, 0.9f, 1, 0.45f);
        if (pressedAction == action)
        {
            color = new(color.R * 0.78f, color.G * 0.78f, color.B * 0.78f, color.A);
        }

        using (ui.OpenElement(ButtonIds[index], new()
               {
                   Layout = new(ElementDirection.Column, Padding: 8)
                   {
                       Width = ElementSize.Fit,
                       Height = ElementSize.Grow
                   },
                   Background = new(color, 8),
                   Border = new(borderColor, accented ? 1.5f : 1, 8),
                   Interaction = new(action, 8)
               }))
        {
            Label(ui, "label", label, ButtonStyle, Foreground);
        }
    }

    private static void Label(UiBuilder ui, string id, string content, TextStyle style, DrawColor color,
        bool growWidth = false, bool wrap = false, float? fixedWidth = null)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new()
                   {
                       Width = fixedWidth is float width ? ElementSize.Fixed(width) :
                           growWidth ? ElementSize.Grow : ElementSize.Fit
                   },
                   Text = new(content, style, color, wrap)
               }))
        {
        }
    }

    private bool HandleKeyDown(WindowsUiInputEvent input)
    {
        if (input.Key is not WindowsUiKey key)
        {
            return false;
        }

        if (key == WindowsUiKey.Escape && !input.IsRepeat)
        {
            WantsDismiss = true;
            return true;
        }

        if (key == WindowsUiKey.Tab)
        {
            if (input.IsRepeat)
            {
                return false;
            }

            MoveFocus(input.Shift);
            return true;
        }

        if (input.Control || input.Alt)
        {
            return false;
        }

        if (key is WindowsUiKey.Left or WindowsUiKey.Right or WindowsUiKey.Up or WindowsUiKey.Down)
        {
            if (itemCount == 0)
            {
                return false;
            }

            if (focusStop != ButtonIds.Length)
            {
                focusedTileIndex = Math.Clamp(focusedTileIndex, 0, itemCount - 1);
                focusStop = ButtonIds.Length;
                return true;
            }

            int next = NavigateTile(focusedTileIndex, key, itemCount);
            if (next == focusedTileIndex)
            {
                return false;
            }

            focusedTileIndex = next;
            return true;
        }

        if (key is WindowsUiKey.Space or WindowsUiKey.Enter)
        {
            if (input.IsRepeat)
            {
                return false;
            }

            string? action = FocusedAction();
            return action is not null && Activate(action, input.TimeSeconds);
        }

        if (input.Shift || input.IsRepeat)
        {
            return false;
        }

        bool changed = key switch
        {
            WindowsUiKey.A => ToggleAnimations(),
            WindowsUiKey.B => ToggleBorders(),
            WindowsUiKey.G => ToggleSizing(),
            WindowsUiKey.L => ToggleDetails(),
            WindowsUiKey.O => ToggleOrder(),
            WindowsUiKey.P => ToggleSpacing(),
            WindowsUiKey.R => ToggleWrapping(),
            WindowsUiKey.T => SnapAnimations(),
            WindowsUiKey.W => ToggleLabelWidth(),
            WindowsUiKey.Space => false,
            _ => false
        };
        return changed;
    }

    private void MoveFocus(bool backwards)
    {
        int delta = backwards ? -1 : 1;
        focusStop = focusStop < 0
            ? (backwards ? ButtonIds.Length : 0)
            : (focusStop + delta + ButtonIds.Length + 1) % (ButtonIds.Length + 1);
        if (focusStop == ButtonIds.Length && itemCount > 0)
        {
            focusedTileIndex = Math.Clamp(focusedTileIndex, 0, itemCount - 1);
        }
    }

    private string? FocusedAction()
    {
        if (focusStop < 0)
        {
            return null;
        }

        return focusStop < ButtonIds.Length
            ? ButtonIds[focusStop]
            : itemCount > 0 && focusedTileIndex < itemCount
                ? $"tile:{VisibleTileIds()[focusedTileIndex]}"
                : null;
    }

    private void SetFocusForAction(string action)
    {
        int buttonIndex = Array.IndexOf(ButtonIds, action);
        if (buttonIndex >= 0)
        {
            focusStop = buttonIndex;
            return;
        }

        string? tileId = action.StartsWith("tile:", StringComparison.Ordinal) ? action[5..] : null;
        if (tileId is not null)
        {
            focusedTileIndex = Array.IndexOf(VisibleTileIds(), tileId);
            focusStop = ButtonIds.Length;
        }
    }

    private void KeepFocusInRange()
    {
        if (focusStop == ButtonIds.Length)
        {
            if (itemCount == 0)
            {
                focusStop = 1;
            }
            else
            {
                focusedTileIndex = Math.Clamp(focusedTileIndex, 0, itemCount - 1);
            }
        }
    }

    private bool UpdateHover(ElementFrame? frame, string? elementPath)
    {
        string? tile = GetTileId(frame, elementPath);
        string? action = GetAction(frame, elementPath);
        string? button = action is not null && !action.StartsWith("tile:", StringComparison.Ordinal)
            ? action
            : null;
        if (tile == hoveredTileId && button == hoveredAction)
        {
            return false;
        }

        hoveredTileId = tile;
        hoveredAction = button;
        return true;
    }

    private static string? GetAction(ElementFrame? frame, string? elementPath) =>
        frame?.Elements.FirstOrDefault(element => element.Path == elementPath)?.Options.Interaction?.Action;

    private static string? GetTileId(ElementFrame? frame, string? elementPath)
    {
        string? action = GetAction(frame, elementPath);
        return action is not null && action.StartsWith("tile:", StringComparison.Ordinal) ? action[5..] : null;
    }

    private string[] VisibleTileIds()
    {
        IEnumerable<(string Id, string Label, string Detail, DrawColor Color)> activeTiles = Tiles.Take(itemCount);
        return (reverseOrder ? activeTiles.Reverse() : activeTiles).Select(tile => tile.Id).ToArray();
    }

    private (string Id, string Label, string Detail, DrawColor Color)[] OrderedTiles()
    {
        (string Id, string Label, string Detail, DrawColor Color)[] activeTiles = Tiles.Take(itemCount).ToArray();
        if (reverseOrder)
        {
            Array.Reverse(activeTiles);
        }

        return activeTiles.Concat(Tiles.Skip(itemCount)).ToArray();
    }

    private static int NavigateTile(int index, WindowsUiKey key, int count)
    {
        int column = index % 3;
        return key switch
        {
            WindowsUiKey.Left when column > 0 => index - 1,
            WindowsUiKey.Right when column < 2 && index + 1 < count => index + 1,
            WindowsUiKey.Up when index >= 3 => index - 3,
            WindowsUiKey.Down when index + 3 < count => index + 3,
            _ => index
        };
    }

    private bool ToggleAnimations()
    {
        motion.SetAnimationsEnabled(!motion.AnimationsEnabled);
        return true;
    }

    private bool ToggleBorders()
    {
        showTileBorders = !showTileBorders;
        return true;
    }

    private bool ToggleSizing()
    {
        compactSizing = !compactSizing;
        return true;
    }

    private bool ToggleDetails()
    {
        showDetails = !showDetails;
        return true;
    }

    private bool ToggleOrder()
    {
        reverseOrder = !reverseOrder;
        return true;
    }

    private bool ToggleSpacing()
    {
        compactSpacing = !compactSpacing;
        return true;
    }

    private bool ToggleWrapping()
    {
        wrapLabels = !wrapLabels;
        return true;
    }

    private bool ToggleLabelWidth()
    {
        growLabelWidth = !growLabelWidth;
        return true;
    }

    private bool SnapAnimations()
    {
        motion.Snap();
        return true;
    }

    private void SelectTile(string id, double nowSeconds)
    {
        selectedTileId = id;
        focusedTileIndex = Array.IndexOf(VisibleTileIds(), id);
        focusStop = ButtonIds.Length;
        motion.Select(id, nowSeconds);
    }
}