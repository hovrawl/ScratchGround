namespace ScratchGround;

public enum LayoutKey
{
    Tab,
    Space,
    Enter,
    Left,
    Right,
    Up,
    Down
}

/// <summary>What one keyboard event changed and, on activation, which stable target activated.</summary>
public readonly record struct LayoutKeyboardResult(bool Handled, bool Changed, string? ActivatedPath);

/// <summary>Ordered keyboard focus and activation for the layout experiment's button targets.</summary>
public sealed class LayoutKeyboardState
{
    private static readonly DrawColor FocusColor = new(1, .88f, .2f);
    private const float FocusInset = 3;
    private const float FocusWidth = 2;
    private const float FocusRadius = 8;

    private readonly string[] order;
    private readonly Dictionary<string, ButtonModel> buttons;
    private string? focusedPath;
    private string? pressedPath;
    private LayoutKey? pressedKey;
    private bool showFocusIndicator;
    private bool tileGroupAvailable;
    private bool tileGroupFocused;

    public LayoutKeyboardState(IReadOnlyList<string> order, IReadOnlyDictionary<string, ButtonModel> buttons)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(buttons);
        if (order.Count == 0)
        {
            throw new ArgumentException("At least one focus target is required.", nameof(order));
        }

        this.order = order.ToArray();
        this.buttons = new Dictionary<string, ButtonModel>(StringComparer.Ordinal);
        foreach (string path in this.order)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("Focus target paths must not be empty.", nameof(order));
            }

            if (!buttons.TryGetValue(path, out ButtonModel? model))
            {
                throw new ArgumentException($"No button model was provided for focus target '{path}'.",
                    nameof(buttons));
            }

            ArgumentNullException.ThrowIfNull(model);
            this.buttons.Add(path, model);
        }
    }

    public string? FocusedPath => focusedPath;

    public bool ShowsFocusIndicator => showFocusIndicator;

    public string? PressedPath => pressedPath;

    public bool TileGroupFocused => tileGroupFocused;

    /// <summary>Adds or removes the tiles as one Tab stop after the ordered button targets.</summary>
    public bool SetTileGroupAvailable(bool available)
    {
        if (tileGroupAvailable == available)
        {
            return false;
        }

        tileGroupAvailable = available;
        if (available || !tileGroupFocused)
        {
            return false;
        }

        CancelPress();
        tileGroupFocused = false;
        focusedPath = null;
        showFocusIndicator = false;
        return true;
    }

    /// <summary>Transfers dock focus to its tile-group target without defining tile navigation.</summary>
    public bool FocusTileGroup()
    {
        if (!tileGroupAvailable || tileGroupFocused)
        {
            return false;
        }

        CancelPress();
        tileGroupFocused = true;
        focusedPath = null;
        showFocusIndicator = false;
        return true;
    }

    /// <summary>Returns the keyboard-owned pressed visual ahead of the button's pointer hover visual.</summary>
    public ButtonVisual VisualFor(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!buttons.TryGetValue(path, out ButtonModel? button))
        {
            throw new ArgumentException($"'{path}' is not a keyboard focus target.", nameof(path));
        }

        return pressedPath == path ? ButtonVisual.Pressed : button.Visual;
    }

    /// <summary>Handles Tab traversal and unmodified Space/Enter activation.</summary>
    public LayoutKeyboardResult KeyDown(LayoutKey key, bool isRepeat, bool shift, bool control, bool alt)
    {
        if (key == LayoutKey.Tab)
        {
            if (control || alt)
            {
                return default;
            }

            if (isRepeat)
            {
                return new LayoutKeyboardResult(true, false, null);
            }

            bool changed = CancelPress();
            int totalStops = order.Length + (tileGroupAvailable ? 1 : 0);
            int current = tileGroupFocused ? order.Length
                : focusedPath is null ? -1 : Array.IndexOf(order, focusedPath);
            int next = current < 0
                ? (shift ? totalStops - 1 : 0)
                : (current + (shift ? totalStops - 1 : 1)) % totalStops;
            bool nextIsTileGroup = tileGroupAvailable && next == order.Length;
            string? nextPath = nextIsTileGroup ? null : order[next];
            changed |= tileGroupFocused != nextIsTileGroup || focusedPath != nextPath || !showFocusIndicator;
            tileGroupFocused = nextIsTileGroup;
            focusedPath = nextPath;
            showFocusIndicator = true;
            return new LayoutKeyboardResult(true, changed, null);
        }

        if (key is not (LayoutKey.Space or LayoutKey.Enter))
        {
            return default;
        }

        if (control || shift || alt)
        {
            return default;
        }

        if (isRepeat || focusedPath is null || pressedKey is not null)
        {
            return new LayoutKeyboardResult(true, false, null);
        }

        bool focusChanged = !showFocusIndicator;
        showFocusIndicator = true;
        ButtonModel button = buttons[focusedPath];
        if (key == LayoutKey.Space)
        {
            ButtonResult down = button.ButtonDown(true);
            pressedPath = focusedPath;
            pressedKey = key;
            return new LayoutKeyboardResult(true, focusChanged || down.Changed, null);
        }

        ButtonResult enterDown = button.ButtonDown(true);
        ButtonResult enterUp = button.ButtonUp(true);
        return new LayoutKeyboardResult(true, focusChanged || enterDown.Changed || enterUp.Changed,
            enterUp.Activated ? focusedPath : null);
    }

    /// <summary>Completes only the matching Space press; stray and stale key-up messages are ignored.</summary>
    public LayoutKeyboardResult KeyUp(LayoutKey key)
    {
        if (pressedKey != key || pressedPath is null)
        {
            return default;
        }

        string path = pressedPath;
        pressedPath = null;
        pressedKey = null;
        ButtonResult up = buttons[path].ButtonUp(true);
        return new LayoutKeyboardResult(true, up.Changed, up.Activated ? path : null);
    }

    /// <summary>Pointer selection hides the keyboard cue and cancels any unfinished keyboard press.</summary>
    public bool SelectFromPointer(string? path)
    {
        if (path is not null && !buttons.ContainsKey(path))
        {
            throw new ArgumentException($"'{path}' is not a keyboard focus target.", nameof(path));
        }

        bool changed = CancelPress();
        changed |= focusedPath != path || showFocusIndicator;
        changed |= tileGroupFocused;
        tileGroupFocused = false;
        if (path is not null)
        {
            focusedPath = path;
        }

        showFocusIndicator = false;
        return changed;
    }

    /// <summary>Cancels a held keyboard activation but retains the current focus target.</summary>
    public bool CancelPress()
    {
        if (pressedPath is not string path)
        {
            pressedKey = null;
            return false;
        }

        ButtonVisual before = VisualFor(path);
        pressedPath = null;
        pressedKey = null;
        bool modelChanged = buttons[path].CaptureLost().Changed;
        return modelChanged || before != VisualFor(path);
    }

    /// <summary>Clears focus and any pending press when the input window is removed or loses focus.</summary>
    public bool ClearFocus()
    {
        bool changed = CancelPress();
        changed |= focusedPath is not null || showFocusIndicator || tileGroupFocused;
        focusedPath = null;
        tileGroupFocused = false;
        showFocusIndicator = false;
        return changed;
    }

    /// <summary>Builds a high-contrast inset border using the button's presented, not resting, bounds.</summary>
    public RoundedBorderCommand? FocusIndicator(ElementFrame presentedFrame)
    {
        ArgumentNullException.ThrowIfNull(presentedFrame);
        if (!showFocusIndicator || focusedPath is not string path)
        {
            return null;
        }

        ArrangedElement? target = presentedFrame.Elements.FirstOrDefault(element => element.Path == path);
        if (target is null)
        {
            return null;
        }

        DrawRect bounds = target.Bounds;
        if (bounds.Width <= FocusInset * 2 || bounds.Height <= FocusInset * 2)
        {
            return null;
        }

        return new RoundedBorderCommand(
            new DrawRect(bounds.X + FocusInset, bounds.Y + FocusInset,
                bounds.Width - 2 * FocusInset, bounds.Height - 2 * FocusInset),
            FocusRadius, FocusWidth, FocusColor);
    }
}