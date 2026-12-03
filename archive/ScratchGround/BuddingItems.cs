namespace ScratchGround;

/// <summary>Bounded item count with independently timed, reversible budding progress.</summary>
public sealed class BuddingItems
{
    private const float RightEdgePortion = 0.6f;
    private const float LeftEdgeDelay = 0.25f;
    private const float Pinch = 0.3f;
    private readonly int capacity;
    private readonly List<ScalarTransition> progress = [];

    public BuddingItems(int capacity = 6)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Capacity must be positive.");
        }

        this.capacity = capacity;
    }

    public int Count => progress.Count;

    public bool IsAnimating => progress.Any(item => item.IsRunning);

    public float ProgressAt(int index) => progress[index].Value;

    public bool TryAdd(double nowSeconds)
    {
        ValidateTime(nowSeconds);
        Advance(nowSeconds);
        if (progress.Count > 0 && progress[^1].Target == 0)
        {
            progress[^1].Retarget(1, nowSeconds);
            return true;
        }

        if (progress.Count >= capacity)
        {
            return false;
        }

        var item = new ScalarTransition(0, DotStrip.DurationSeconds, static value => value);
        item.Retarget(1, nowSeconds);
        progress.Add(item);
        return true;
    }

    public bool TryRemove(double nowSeconds)
    {
        ValidateTime(nowSeconds);
        Advance(nowSeconds);
        if (progress.Count == 0 || progress[^1].Target == 0)
        {
            return false;
        }

        progress[^1].Retarget(0, nowSeconds);
        if (!progress[^1].IsRunning)
        {
            progress.RemoveAt(progress.Count - 1);
        }

        return true;
    }

    public bool Reset()
    {
        bool changed = progress.Count != 0;
        progress.Clear();
        return changed;
    }

    /// <summary>Advances every active item and discards a completed trailing removal.</summary>
    public bool Advance(double nowSeconds)
    {
        ValidateTime(nowSeconds);
        bool wasAnimating = IsAnimating;
        if (!wasAnimating)
        {
            return false;
        }

        foreach (ScalarTransition item in progress)
        {
            item.Advance(nowSeconds);
        }

        if (progress.Count > 0 && progress[^1].Target == 0 && !progress[^1].IsRunning)
        {
            progress.RemoveAt(progress.Count - 1);
        }

        return true;
    }

    /// <summary>Snaps additions to visible and completes removals when the containing surface is hidden.</summary>
    public bool Settle()
    {
        bool changed = false;
        foreach (ScalarTransition item in progress)
        {
            changed |= item.Snap(item.Target);
        }

        if (progress.Count > 0 && progress[^1].Target == 0)
        {
            progress.RemoveAt(progress.Count - 1);
            changed = true;
        }

        return changed;
    }

    /// <summary>Applies item geometry over resting tile slots without changing the layout pass.</summary>
    public ElementFrame Present(ElementFrame frame, IReadOnlyList<string> orderedTilePaths)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(orderedTilePaths);
        if (progress.Count > orderedTilePaths.Count)
        {
            throw new ArgumentException("There must be one arranged tile path per item slot.",
                nameof(orderedTilePaths));
        }

        if (frame.Commands.Count != frame.CommandSources.Count)
        {
            throw new InvalidOperationException("Command provenance must align with the arranged frame.");
        }

        ElementFrame presented = frame;
        DrawRect previous = default;
        for (int index = 0; index < progress.Count; index++)
        {
            string path = orderedTilePaths[index];
            ArrangedElement slotElement = presented.Elements.SingleOrDefault(element => element.Path == path)
                                          ?? throw new ArgumentException(
                                              $"The arranged frame does not contain tile path '{path}'.",
                                              nameof(orderedTilePaths));
            DrawRect slot = slotElement.Bounds;
            DrawRect target = index == 0
                ? PopIn(slot, progress[index].Value)
                : Bud(previous, slot, progress[index].Value);
            presented = TransformSubtree(presented, path, slot, target);
            previous = target;
        }

        return presented;
    }

    public static DrawRect PopIn(DrawRect slot, float progress)
    {
        float t = Easing.Clamp01(progress);
        if (t >= 1)
        {
            return slot;
        }

        DotRect shape = DotStrip.PopIn(t * (float)DotStrip.DurationSeconds,
            new DotRect(slot.X, slot.Right, slot.Height));
        float centerY = slot.Y + slot.Height / 2;
        return new DrawRect(shape.Left, centerY - shape.Height / 2, shape.Width, shape.Height);
    }

    public static DrawRect Bud(DrawRect from, DrawRect slot, float progress)
    {
        float t = Easing.Clamp01(progress);
        if (t <= 0)
        {
            return from;
        }

        if (t >= 1)
        {
            return slot;
        }

        if (slot.X >= from.X)
        {
            DotRect shape = DotStrip.Cloned(t * DotStrip.DurationSeconds,
                new DotRect(from.X, from.Right, from.Height),
                new DotRect(slot.X, slot.Right, slot.Height));
            float horizontalCenterY = Easing.Lerp(from.Y + from.Height / 2,
                slot.Y + slot.Height / 2, Easing.OutCubic(t));
            return new DrawRect(shape.Left, horizontalCenterY - shape.Height / 2, shape.Width, shape.Height);
        }

        // The next row wraps left, so use a centered two-dimensional bud rather than letting
        // the delayed horizontal edge cross over the leading edge.
        float pinch = 1 - Pinch * MathF.Sin(MathF.PI * t);
        float width = Easing.Lerp(from.Width, slot.Width, t) * pinch;
        float height = Easing.Lerp(from.Height, slot.Height, t) * pinch;
        float centerX = Easing.Lerp(from.X + from.Width / 2, slot.X + slot.Width / 2, Easing.OutCubic(t));
        float centerY = Easing.Lerp(from.Y + from.Height / 2, slot.Y + slot.Height / 2, Easing.OutCubic(t));
        return new DrawRect(centerX - width / 2, centerY - height / 2, width, height);
    }

    private static ElementFrame TransformSubtree(ElementFrame frame, string rootPath, DrawRect from, DrawRect to)
    {
        float scaleX = from.Width == 0 ? 0 : to.Width / from.Width;
        float scaleY = from.Height == 0 ? 0 : to.Height / from.Height;
        float radiusScale = Math.Min(MathF.Abs(scaleX), MathF.Abs(scaleY));

        DrawRect MapBounds(DrawRect bounds) => new(
            to.X + (bounds.X - from.X) * scaleX,
            to.Y + (bounds.Y - from.Y) * scaleY,
            bounds.Width * scaleX,
            bounds.Height * scaleY);

        bool InSubtree(string path) => path == rootPath || path.StartsWith(rootPath + "/", StringComparison.Ordinal);

        ArrangedElement[] elements = frame.Elements
            .Select(element => InSubtree(element.Path) ? element with { Bounds = MapBounds(element.Bounds) } : element)
            .ToArray();
        DrawCommand[] commands = frame.Commands
            .Select((command, index) => InSubtree(frame.CommandSources[index].ElementPath)
                ? MapCommand(command, MapBounds, radiusScale)
                : command)
            .ToArray();

        return frame with
        {
            Elements = Array.AsReadOnly(elements),
            Commands = Array.AsReadOnly(commands)
        };
    }

    private static DrawCommand MapCommand(DrawCommand command, Func<DrawRect, DrawRect> mapBounds,
        float radiusScale) => command switch
    {
        RoundedRectangleCommand rectangle => rectangle with
        {
            Bounds = mapBounds(rectangle.Bounds),
            Radius = rectangle.Radius * radiusScale
        },
        RoundedBorderCommand border => border with
        {
            Bounds = mapBounds(border.Bounds),
            Radius = border.Radius * radiusScale,
            Width = border.Width * radiusScale
        },
        TextBoxCommand text => text with
        {
            Bounds = mapBounds(text.Bounds)
        },
        _ => throw new NotSupportedException("Unsupported drawing command in a layout frame.")
    };

    private static void ValidateTime(double nowSeconds)
    {
        if (!double.IsFinite(nowSeconds) || nowSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(nowSeconds), nowSeconds,
                "Elapsed animation time must be finite and non-negative.");
        }
    }
}