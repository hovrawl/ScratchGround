namespace ScratchGround;

/// <summary>What one tile keyboard event handled, changed, and optionally selected by stable ID.</summary>
public readonly record struct TileKeyboardResult(bool Handled, bool Changed, string? ActivatedId);

/// <summary>Stable-ID keyboard focus and selection for a spatially arranged tile group.</summary>
public sealed class TileKeyboardState
{
    private static readonly DrawColor FocusColor = new(.35f, .95f, 1);
    private const float FocusInset = 3;
    private const float FocusWidth = 2;
    private const float FocusRadius = 9;
    private const float DirectionEpsilon = 0.01f;

    private string[] itemIds = [];
    private string? focusedId;
    private string? pressedId;
    private LayoutKey? pressedKey;
    private bool showsFocusIndicator;

    public bool HasItems => itemIds.Length > 0;

    public string? FocusedId => focusedId;

    public bool ShowsFocusIndicator => showsFocusIndicator;

    public LayoutKey? PressedKey => pressedKey;

    /// <summary>Updates the active stable IDs, retaining valid focus and cancelling presses on removal.</summary>
    public bool SetItems(IReadOnlyCollection<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var next = ids.ToArray();
        if (next.Any(string.IsNullOrWhiteSpace) || next.Distinct(StringComparer.Ordinal).Count() != next.Length)
        {
            throw new ArgumentException("Tile IDs must be non-empty and unique.", nameof(ids));
        }

        if (itemIds.SequenceEqual(next, StringComparer.Ordinal))
        {
            return false;
        }

        itemIds = next;
        if (focusedId is string current && !itemIds.Contains(current, StringComparer.Ordinal))
        {
            CancelPress();
            focusedId = null;
        }

        return true;
    }

    /// <summary>Enters the tile group, restoring its last valid tile or choosing the first active tile.</summary>
    public bool EnterGroup()
    {
        if (!HasItems)
        {
            return false;
        }

        bool changed = !showsFocusIndicator;
        if (focusedId is null)
        {
            focusedId = itemIds[0];
            changed = true;
        }

        showsFocusIndicator = true;
        return changed;
    }

    /// <summary>Leaves the group while remembering the stable ID for the next Tab entry.</summary>
    public bool LeaveGroup()
    {
        bool changed = CancelPress();
        changed |= showsFocusIndicator;
        showsFocusIndicator = false;
        return changed;
    }

    /// <summary>Handles spatial arrows and unmodified Space/Enter activation while the group is focused.</summary>
    public TileKeyboardResult KeyDown(LayoutKey key, bool isRepeat, bool shift, bool control, bool alt,
        ElementFrame arrangedFrame)
    {
        ArgumentNullException.ThrowIfNull(arrangedFrame);
        if (!showsFocusIndicator || focusedId is null)
        {
            return default;
        }

        if (key is LayoutKey.Left or LayoutKey.Right or LayoutKey.Up or LayoutKey.Down)
        {
            if (shift || control || alt)
            {
                return default;
            }

            CancelPress();
            string? next = FindNeighbor(focusedId, key, arrangedFrame);
            bool changed = next is not null && next != focusedId;
            if (changed)
            {
                focusedId = next;
            }

            return new TileKeyboardResult(true, changed, null);
        }

        if (key is not (LayoutKey.Space or LayoutKey.Enter) || shift || control || alt)
        {
            return default;
        }

        if (isRepeat || pressedKey is not null)
        {
            return new TileKeyboardResult(true, false, null);
        }

        if (key == LayoutKey.Space)
        {
            pressedId = focusedId;
            pressedKey = key;
            return new TileKeyboardResult(true, false, null);
        }

        return new TileKeyboardResult(true, true, focusedId);
    }

    /// <summary>Completes Space only when its matching key is released while its original tile remains focused.</summary>
    public TileKeyboardResult KeyUp(LayoutKey key)
    {
        if (key != LayoutKey.Space || pressedKey != LayoutKey.Space)
        {
            return new TileKeyboardResult(key == LayoutKey.Space, false, null);
        }

        string? activatedId = pressedId == focusedId && showsFocusIndicator ? pressedId : null;
        pressedKey = null;
        pressedId = null;
        return new TileKeyboardResult(true, activatedId is not null, activatedId);
    }

    /// <summary>Cancels an armed Space activation without changing focus.</summary>
    public bool CancelPress()
    {
        bool changed = pressedKey is not null || pressedId is not null;
        pressedKey = null;
        pressedId = null;
        return changed;
    }

    /// <summary>Clears the tile focus and any pending activation.</summary>
    public bool ClearFocus()
    {
        bool changed = CancelPress();
        changed |= focusedId is not null || showsFocusIndicator;
        focusedId = null;
        showsFocusIndicator = false;
        return changed;
    }

    /// <summary>Builds a paint-only inset cue from the tile's currently presented bounds.</summary>
    public RoundedBorderCommand? FocusIndicator(ElementFrame presentedFrame)
    {
        ArgumentNullException.ThrowIfNull(presentedFrame);
        if (!showsFocusIndicator || focusedId is not string id)
        {
            return null;
        }

        ArrangedElement? target = presentedFrame.Elements.FirstOrDefault(element => element.Id == id);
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

    private string? FindNeighbor(string sourceId, LayoutKey direction, ElementFrame frame)
    {
        ArrangedElement? source = frame.Elements.FirstOrDefault(element => element.Id == sourceId);
        if (source is null)
        {
            return null;
        }

        float sourceX = source.Bounds.X + source.Bounds.Width / 2;
        float sourceY = source.Bounds.Y + source.Bounds.Height / 2;
        string? bestId = null;
        float bestScore = float.PositiveInfinity;
        foreach (string candidateId in itemIds)
        {
            if (candidateId == sourceId)
            {
                continue;
            }

            ArrangedElement? candidate = frame.Elements.FirstOrDefault(element => element.Id == candidateId);
            if (candidate is null)
            {
                continue;
            }

            float deltaX = candidate.Bounds.X + candidate.Bounds.Width / 2 - sourceX;
            float deltaY = candidate.Bounds.Y + candidate.Bounds.Height / 2 - sourceY;
            float primary;
            float perpendicular;
            switch (direction)
            {
                case LayoutKey.Left when deltaX < -DirectionEpsilon:
                    primary = -deltaX;
                    perpendicular = Math.Abs(deltaY);
                    break;
                case LayoutKey.Right when deltaX > DirectionEpsilon:
                    primary = deltaX;
                    perpendicular = Math.Abs(deltaY);
                    break;
                case LayoutKey.Up when deltaY < -DirectionEpsilon:
                    primary = -deltaY;
                    perpendicular = Math.Abs(deltaX);
                    break;
                case LayoutKey.Down when deltaY > DirectionEpsilon:
                    primary = deltaY;
                    perpendicular = Math.Abs(deltaX);
                    break;
                default:
                    continue;
            }

            float score = primary + perpendicular * 2;
            if (score < bestScore)
            {
                bestScore = score;
                bestId = candidateId;
            }
        }

        return bestId;
    }
}