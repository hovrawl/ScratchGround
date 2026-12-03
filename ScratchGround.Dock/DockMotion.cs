using ScratchGround;

namespace ScratchGround.Dock;

internal sealed class DockMotion
{
    private const double ItemDuration = 0.3;
    private const double PressDuration = 0.15;
    private const double SelectionDuration = 0.3;
    private const double ReflowDuration = 0.3;
    private const float PressScale = 0.95f;
    private readonly Dictionary<string, ScalarTransition> itemProgress = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BoundsTransition> reflow = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PressMotion> presses = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ScalarTransition> selections = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DrawRect> priorLayoutBounds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DrawRect> priorReflowBounds = new(StringComparer.Ordinal);

    private readonly ScalarKeyframeCurve selectionCurve = new(1,
    [
        new(0.5f, 0.95f, Easing.OutCubic),
        new(0.75f, 1.02f, Easing.OutCubic),
        new(1, 1, Easing.OutCubic)
    ]);

    internal bool AnimationsEnabled { get; private set; } = true;

    internal bool HasActiveAnimations =>
        itemProgress.Values.Any(transition => transition.IsRunning) ||
        reflow.Values.Any(transition => transition.IsRunning) ||
        presses.Values.Any(press => press.Transition.IsRunning) ||
        selections.Values.Any(transition => transition.IsRunning);

    internal bool Add(string id, double nowSeconds)
    {
        if (itemProgress.TryGetValue(id, out ScalarTransition? existing))
        {
            if (existing.Target > 0)
            {
                return false;
            }

            if (AnimationsEnabled)
            {
                existing.Retarget(1, nowSeconds);
            }
            else
            {
                existing.Snap(1);
            }

            return true;
        }

        var transition = new ScalarTransition(0, ItemDuration, Easing.OutCubic);
        if (AnimationsEnabled)
        {
            transition.Retarget(1, nowSeconds);
        }
        else
        {
            transition.Snap(1);
        }

        itemProgress.Add(id, transition);
        return true;
    }

    internal bool Remove(string id, double nowSeconds)
    {
        if (!itemProgress.TryGetValue(id, out ScalarTransition? transition) || transition.Target == 0)
        {
            return false;
        }

        if (AnimationsEnabled)
        {
            transition.Retarget(0, nowSeconds);
        }
        else
        {
            transition.Snap(0);
            TrimRemovedItems();
        }

        return true;
    }

    internal bool Reset(double nowSeconds)
    {
        if (itemProgress.Count == 0)
        {
            return false;
        }

        foreach (ScalarTransition transition in itemProgress.Values)
        {
            if (AnimationsEnabled)
            {
                transition.Retarget(0, nowSeconds);
            }
            else
            {
                transition.Snap(0);
            }
        }

        if (!AnimationsEnabled)
        {
            TrimRemovedItems();
        }

        return true;
    }

    internal bool IsVisible(string id) => itemProgress.TryGetValue(id, out ScalarTransition? transition) &&
                                          (transition.Target > 0 || transition.Value > 0 || transition.IsRunning);

    internal float ProgressFor(string id) => itemProgress.TryGetValue(id, out ScalarTransition? transition)
        ? transition.Value
        : 0;

    internal void SetAnimationsEnabled(bool enabled)
    {
        if (AnimationsEnabled == enabled)
        {
            return;
        }

        AnimationsEnabled = enabled;
        Snap();
    }

    internal void Snap()
    {
        foreach (ScalarTransition transition in itemProgress.Values)
        {
            transition.Snap(transition.Target);
        }

        TrimRemovedItems();
        reflow.Clear();
        selections.Clear();
        foreach (PressMotion press in presses.Values)
        {
            if (press.Held)
            {
                press.Transition.Snap(PressScale);
            }
        }

        foreach (string id in presses.Where(pair => !pair.Value.Held).Select(pair => pair.Key).ToArray())
        {
            presses.Remove(id);
        }
    }

    internal void Advance(double nowSeconds)
    {
        foreach (ScalarTransition transition in itemProgress.Values)
        {
            transition.Advance(nowSeconds);
        }

        TrimRemovedItems();

        foreach (BoundsTransition transition in reflow.Values)
        {
            transition.Advance(nowSeconds);
        }

        foreach (string id in reflow.Where(pair => !pair.Value.IsRunning).Select(pair => pair.Key).ToArray())
        {
            reflow.Remove(id);
        }

        foreach (PressMotion press in presses.Values)
        {
            press.Transition.Advance(nowSeconds);
        }

        foreach (string id in presses
                     .Where(pair => !pair.Value.Held && !pair.Value.Transition.IsRunning &&
                                    pair.Value.Transition.Value == 1)
                     .Select(pair => pair.Key).ToArray())
        {
            presses.Remove(id);
        }

        foreach (ScalarTransition transition in selections.Values)
        {
            transition.Advance(nowSeconds);
        }

        foreach (string id in selections.Where(pair => !pair.Value.IsRunning).Select(pair => pair.Key).ToArray())
        {
            selections.Remove(id);
        }
    }

    internal void Press(string id, double nowSeconds)
    {
        if (!AnimationsEnabled)
        {
            return;
        }

        var transition = new ScalarTransition(1, PressDuration, Easing.OutCubic);
        transition.Retarget(PressScale, nowSeconds);
        presses[id] = new(transition);
    }

    internal void Release(string id, double nowSeconds)
    {
        if (!presses.TryGetValue(id, out PressMotion? press))
        {
            return;
        }

        press.Held = false;
        if (AnimationsEnabled)
        {
            press.Transition.Retarget(1, nowSeconds);
        }
        else
        {
            presses.Remove(id);
        }
    }

    internal void Select(string id, double nowSeconds)
    {
        if (!AnimationsEnabled)
        {
            return;
        }

        float progress = selections.TryGetValue(id, out ScalarTransition? current) ? current.Value : 0;
        var transition = new ScalarTransition(progress, SelectionDuration, Easing.OutCubic);
        transition.Retarget(1, nowSeconds);
        selections[id] = transition;
    }

    internal ElementFrame Present(ElementFrame arranged, IReadOnlyList<string> tileIds, double nowSeconds)
    {
        ArgumentNullException.ThrowIfNull(arranged);
        ArgumentNullException.ThrowIfNull(tileIds);
        ElementFrame presented = arranged;
        var currentLayout = new Dictionary<string, DrawRect>(StringComparer.Ordinal);
        foreach (string id in tileIds)
        {
            ArrangedElement tile = arranged.Elements.Single(element => element.Id == id &&
                                                                       element.Options.Background is not null);
            currentLayout.Add(id, tile.Bounds);

            if (!AnimationsEnabled || !priorLayoutBounds.TryGetValue(id, out DrawRect oldBounds) ||
                oldBounds == tile.Bounds)
            {
                continue;
            }

            if (reflow.TryGetValue(id, out BoundsTransition? existing))
            {
                existing.Retarget(tile.Bounds, nowSeconds);
                continue;
            }

            DrawRect start = priorReflowBounds.TryGetValue(id, out DrawRect previousReflow)
                ? previousReflow
                : oldBounds;
            if (start.Width > 0 && start.Height > 0 && start != tile.Bounds)
            {
                var transition = new BoundsTransition(start, ReflowDuration, Easing.OutCubic);
                transition.Retarget(tile.Bounds, nowSeconds);
                reflow.Add(id, transition);
            }
        }

        priorLayoutBounds.Clear();
        foreach ((string id, DrawRect bounds) in currentLayout)
        {
            priorLayoutBounds.Add(id, bounds);
        }

        foreach (string id in tileIds)
        {
            if (!reflow.TryGetValue(id, out BoundsTransition? transition) || !transition.IsRunning)
            {
                continue;
            }

            string path = presented.Elements.Single(element => element.Id == id &&
                                                               element.Options.Background is not null).Path;
            presented = ElementPresentation.MapSubtreeToBounds(presented, path, transition.Value);
        }

        var currentReflowBounds = new Dictionary<string, DrawRect>(StringComparer.Ordinal);
        foreach (string id in tileIds)
        {
            ArrangedElement tile = presented.Elements.Single(element => element.Id == id &&
                                                                        element.Options.Background is not null);
            currentReflowBounds.Add(id, tile.Bounds);
        }

        priorReflowBounds.Clear();
        foreach ((string id, DrawRect bounds) in currentReflowBounds)
        {
            priorReflowBounds.Add(id, bounds);
        }

        for (int index = 0; index < tileIds.Count; index++)
        {
            string id = tileIds[index];
            float progress = ProgressFor(id);
            if (progress != 1)
            {
                ArrangedElement tile = presented.Elements.Single(element => element.Id == id &&
                                                                            element.Options.Background is not null);
                DrawRect current = tile.Bounds;
                DrawRect neighbor = index > 0
                    ? presented.Elements.Single(element => element.Id == tileIds[index - 1] &&
                                                           element.Options.Background is not null).Bounds
                    : current;
                DrawRect small = Collapse(current, neighbor);
                DrawRect bounds = Lerp(small, current, progress);
                presented = ElementPresentation.MapSubtreeToBounds(presented, tile.Path, bounds);
            }
        }

        foreach (string id in tileIds)
        {
            float scale = ScaleFor(id);
            if (MathF.Abs(scale - 1) < 0.0001f)
            {
                continue;
            }

            ArrangedElement tile = presented.Elements.Single(element => element.Id == id &&
                                                                        element.Options.Background is not null);
            presented = ElementPresentation.MapSubtreeToBounds(presented, tile.Path, Scale(tile.Bounds, scale));
        }

        return presented;
    }

    private float ScaleFor(string id)
    {
        float scale = presses.TryGetValue(id, out PressMotion? press) ? press.Transition.Value : 1;
        if (selections.TryGetValue(id, out ScalarTransition? selection))
        {
            scale *= selectionCurve.Evaluate(selection.Value);
        }

        return scale;
    }

    private void TrimRemovedItems()
    {
        foreach (string id in itemProgress
                     .Where(pair => pair.Value.Target == 0 && pair.Value.Value == 0 && !pair.Value.IsRunning)
                     .Select(pair => pair.Key).ToArray())
        {
            itemProgress.Remove(id);
        }
    }

    private static DrawRect Collapse(DrawRect bounds, DrawRect neighbor)
    {
        float width = MathF.Max(1, bounds.Width * 0.06f);
        float height = MathF.Max(1, bounds.Height * 0.06f);
        float centerX = neighbor.X + neighbor.Width / 2;
        float centerY = neighbor.Y + neighbor.Height / 2;
        return new(centerX - width / 2, centerY - height / 2, width, height);
    }

    private static DrawRect Lerp(DrawRect from, DrawRect to, float amount) => new(
        Easing.Lerp(from.X, to.X, amount),
        Easing.Lerp(from.Y, to.Y, amount),
        MathF.Max(0, Easing.Lerp(from.Width, to.Width, amount)),
        MathF.Max(0, Easing.Lerp(from.Height, to.Height, amount)));

    private static DrawRect Scale(DrawRect bounds, float scale)
    {
        float width = bounds.Width * scale;
        float height = bounds.Height * scale;
        return new(bounds.X + (bounds.Width - width) / 2, bounds.Y + (bounds.Height - height) / 2, width, height);
    }

    private sealed class PressMotion(ScalarTransition transition)
    {
        internal ScalarTransition Transition { get; } = transition;
        internal bool Held { get; set; } = true;
    }
}