namespace ScratchGround;

/// <summary>Independent, ID-keyed bounds transitions between arranged item slots.</summary>
public sealed class ItemReflow
{
    public const double DurationSeconds = 0.3;

    private sealed class Motion
    {
        public Motion(float x, float y, float width, float height)
        {
            X = new ScalarTransition(x, DurationSeconds, Easing.OutCubic);
            Y = new ScalarTransition(y, DurationSeconds, Easing.OutCubic);
            Width = new ScalarTransition(width, DurationSeconds, Easing.OutCubic);
            Height = new ScalarTransition(height, DurationSeconds, Easing.OutCubic);
        }

        public ScalarTransition X { get; }
        public ScalarTransition Y { get; }
        public ScalarTransition Width { get; }
        public ScalarTransition Height { get; }

        public bool IsRunning => X.IsRunning || Y.IsRunning || Width.IsRunning || Height.IsRunning;

        public void Advance(double nowSeconds)
        {
            X.Advance(nowSeconds);
            Y.Advance(nowSeconds);
            Width.Advance(nowSeconds);
            Height.Advance(nowSeconds);
        }
    }

    private readonly Dictionary<string, Motion> motions = new(StringComparer.Ordinal);

    public bool IsAnimating => motions.Values.Any(motion => motion.IsRunning);

    /// <summary>Retargets selected stable IDs from their current bounds to their new arranged slots.</summary>
    public void Retarget(ElementFrame fromFrame, ElementFrame toFrame, IReadOnlyList<string> elementIds,
        double nowSeconds)
    {
        ArgumentNullException.ThrowIfNull(fromFrame);
        ArgumentNullException.ThrowIfNull(toFrame);
        ArgumentNullException.ThrowIfNull(elementIds);
        ValidateTime(nowSeconds);

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var elements = new List<(string Id, ArrangedElement From, ArrangedElement To)>(elementIds.Count);
        foreach (string id in elementIds)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("Element IDs must be non-empty.", nameof(elementIds));
            }

            if (!ids.Add(id))
            {
                throw new ArgumentException($"Element ID '{id}' occurs more than once.", nameof(elementIds));
            }

            elements.Add((id, FindById(fromFrame, id, nameof(fromFrame)), FindById(toFrame, id, nameof(toFrame))));
        }

        RetainItems(ids);
        foreach ((string id, ArrangedElement from, ArrangedElement to) in elements)
        {
            if (!motions.TryGetValue(id, out Motion? motion))
            {
                motion = new Motion(from.Bounds.X, from.Bounds.Y, from.Bounds.Width, from.Bounds.Height);
                motions.Add(id, motion);
            }

            motion.Advance(nowSeconds);
            motion.X.Retarget(to.Bounds.X, nowSeconds);
            motion.Y.Retarget(to.Bounds.Y, nowSeconds);
            motion.Width.Retarget(to.Bounds.Width, nowSeconds);
            motion.Height.Retarget(to.Bounds.Height, nowSeconds);
        }
    }

    /// <summary>Samples all active positions; returns true if a frame was active before sampling.</summary>
    public bool Advance(double nowSeconds)
    {
        ValidateTime(nowSeconds);
        bool wasAnimating = IsAnimating;
        if (!wasAnimating)
        {
            return false;
        }

        foreach (Motion motion in motions.Values)
        {
            motion.Advance(nowSeconds);
        }

        return true;
    }

    /// <summary>Applies interpolated bounds to selected item subtrees using each frame's current paths.</summary>
    public ElementFrame Present(ElementFrame frame, IReadOnlyList<string> elementIds)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(elementIds);

        ElementFrame presented = frame;
        foreach (string id in elementIds)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("Element IDs must be non-empty.", nameof(elementIds));
            }

            ArrangedElement element = FindById(presented, id, nameof(elementIds));
            if (!motions.TryGetValue(id, out Motion? motion))
            {
                continue;
            }

            var bounds = new DrawRect(motion.X.Value, motion.Y.Value, motion.Width.Value, motion.Height.Value);
            if (bounds != element.Bounds)
            {
                presented = ElementPresentation.MapSubtreeToBounds(presented, element.Path, bounds);
            }
        }

        return presented;
    }

    /// <summary>Discards positions for items that are no longer in the active sample subset.</summary>
    public void RetainItems(IReadOnlyCollection<string> elementIds)
    {
        ArgumentNullException.ThrowIfNull(elementIds);
        var retained = new HashSet<string>(elementIds, StringComparer.Ordinal);
        foreach (string id in retained)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("Element IDs must be non-empty.", nameof(elementIds));
            }
        }

        foreach (string id in motions.Keys.Where(id => !retained.Contains(id)).ToArray())
        {
            motions.Remove(id);
        }
    }

    /// <summary>Stops all movement; the arranged frame becomes the presentation immediately.</summary>
    public bool Clear()
    {
        bool changed = motions.Count != 0;
        motions.Clear();
        return changed;
    }

    private static ArrangedElement FindById(ElementFrame frame, string id, string parameterName) =>
        frame.Elements.SingleOrDefault(element => element.Id == id)
        ?? throw new ArgumentException($"The arranged frame does not contain element ID '{id}'.", parameterName);

    private static void ValidateTime(double nowSeconds)
    {
        if (!double.IsFinite(nowSeconds) || nowSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(nowSeconds), nowSeconds,
                "Elapsed animation time must be finite and non-negative.");
        }
    }
}