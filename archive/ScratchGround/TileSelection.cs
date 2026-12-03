namespace ScratchGround;

/// <summary>Stable-ID tile selection and independently replayable push pulses.</summary>
public sealed class TileSelection
{
    public const string InteractionAction = "select-tile";
    public const double PulseDurationSeconds = 0.3;
    public const double PressDurationSeconds = PulseDurationSeconds / 2;
    public const double ReleaseDurationSeconds = PulseDurationSeconds / 2;

    private const float SqueezeScale = 0.95f;
    private const float ExpandScale = 1.02f;
    private const float SqueezeEnd = 0.3f;
    private const float ExpandEnd = 0.65f;
    private const float TileCornerRadius = 12;
    private const float SelectionBorderWidth = 2;

    private enum PulsePhase
    {
        Full,
        Pressing,
        Held,
        Releasing
    }

    private sealed class Pulse
    {
        private ScalarTransition progress;
        private ScalarKeyframeCurve scaleCurve;
        private PulsePhase phase;

        public Pulse(float startingScale, double nowSeconds, bool pointerPress)
        {
            phase = pointerPress ? PulsePhase.Pressing : PulsePhase.Full;
            scaleCurve = pointerPress
                ? new(startingScale, [new(1, SqueezeScale, Easing.OutCubic)])
                : CreateFullCurve(startingScale);
            progress = CreateProgress(pointerPress ? PressDurationSeconds : PulseDurationSeconds, nowSeconds);
        }

        public bool IsRunning => progress.IsRunning;

        public bool ShouldRemove => phase != PulsePhase.Held && !progress.IsRunning;

        public bool IsPointerPressed => phase is PulsePhase.Pressing or PulsePhase.Held;

        public float CurrentScale => scaleCurve.Evaluate(progress.Value);

        public float SampleScale(double nowSeconds)
        {
            progress.Advance(nowSeconds);
            UpdatePhase();
            return CurrentScale;
        }

        public bool Advance(double nowSeconds)
        {
            bool needsAnotherFrame = progress.Advance(nowSeconds);
            UpdatePhase();
            return needsAnotherFrame;
        }

        public bool BeginRelease(double nowSeconds)
        {
            if (!IsPointerPressed)
            {
                return false;
            }

            float startingScale = SampleScale(nowSeconds);
            phase = PulsePhase.Releasing;
            scaleCurve = new(startingScale,
            [
                new(0.5f, ExpandScale, Easing.OutCubic),
                new(1, 1, Easing.OutCubic)
            ]);
            progress = CreateProgress(ReleaseDurationSeconds, nowSeconds);
            return true;
        }

        private void UpdatePhase()
        {
            if (phase == PulsePhase.Pressing && !progress.IsRunning)
            {
                phase = PulsePhase.Held;
            }
        }

        private static ScalarKeyframeCurve CreateFullCurve(float startingScale) => new(startingScale,
        [
            new(SqueezeEnd, SqueezeScale, Easing.OutCubic),
            new(ExpandEnd, ExpandScale, Easing.OutCubic),
            new(1, 1, Easing.OutCubic)
        ]);

        private static ScalarTransition CreateProgress(double durationSeconds, double nowSeconds)
        {
            var transition = new ScalarTransition(0, durationSeconds, static value => value);
            transition.Retarget(1, nowSeconds);
            return transition;
        }
    }

    private readonly Dictionary<string, Pulse> pulses = new(StringComparer.Ordinal);

    public string? PointerPressedId { get; private set; }

    public string? SelectedId { get; private set; }

    public bool IsAnimating => pulses.Values.Any(pulse => pulse.IsRunning);

    /// <summary>Samples all running pulses; returns true if a frame was active before sampling.</summary>
    public bool Advance(double nowSeconds)
    {
        ValidateTime(nowSeconds);
        bool wasAnimating = IsAnimating;
        if (!wasAnimating)
        {
            return false;
        }

        foreach ((string id, Pulse pulse) in pulses.ToArray())
        {
            pulse.Advance(nowSeconds);
            if (pulse.ShouldRemove)
            {
                pulses.Remove(id);
            }
        }

        return true;
    }

    /// <summary>Returns the topmost active tile ID under a signed client-pixel point, if any.</summary>
    public string? HitTestId(ElementFrame presentedFrame, int x, int y, uint dpi)
    {
        ArgumentNullException.ThrowIfNull(presentedFrame);
        ArrangedElement? target = presentedFrame.HitTestPixels(x, y, dpi);
        return target?.Options.Interaction?.Action == InteractionAction ? target.Id : null;
    }

    /// <summary>Selects the pressed tile or clears selection on a background press.</summary>
    public bool PointerDown(ElementFrame presentedFrame, int x, int y, uint dpi, double nowSeconds,
        bool preserveSelection)
    {
        ArgumentNullException.ThrowIfNull(presentedFrame);
        ValidateTime(nowSeconds);
        bool changed = PointerUp(nowSeconds);
        string? tileId = HitTestId(presentedFrame, x, y, dpi);
        if (tileId is not null)
        {
            float startingScale = pulses.TryGetValue(tileId, out Pulse? current)
                ? current.SampleScale(nowSeconds)
                : 1;
            SelectedId = tileId;
            pulses[tileId] = new Pulse(startingScale, nowSeconds, pointerPress: true);
            PointerPressedId = tileId;
            return true;
        }

        return changed || (!preserveSelection && ClearSelection());
    }

    /// <summary>Ends pointer feedback after it leaves the originally pressed presented tile.</summary>
    public bool PointerMoved(ElementFrame presentedFrame, int x, int y, uint dpi, double nowSeconds)
    {
        ArgumentNullException.ThrowIfNull(presentedFrame);
        ValidateTime(nowSeconds);
        return PointerPressedId is string pressedId && HitTestId(presentedFrame, x, y, dpi) != pressedId &&
               PointerUp(nowSeconds);
    }

    /// <summary>Releases pointer feedback; repeated release notifications are harmless.</summary>
    public bool PointerUp(double nowSeconds)
    {
        ValidateTime(nowSeconds);
        if (PointerPressedId is not string pressedId)
        {
            return false;
        }

        PointerPressedId = null;
        return pulses.TryGetValue(pressedId, out Pulse? pulse) && pulse.BeginRelease(nowSeconds);
    }

    public bool PointerLeft(double nowSeconds) => PointerUp(nowSeconds);

    public bool PointerCaptureLost(double nowSeconds) => PointerUp(nowSeconds);

    /// <summary>Selects an item and restarts its pulse from the scale visible at this time.</summary>
    public bool Select(string id, double nowSeconds)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Tile IDs must be non-empty.", nameof(id));
        }

        ValidateTime(nowSeconds);
        if (PointerPressedId is not null)
        {
            PointerUp(nowSeconds);
        }

        float startingScale = pulses.TryGetValue(id, out Pulse? current)
            ? current.SampleScale(nowSeconds)
            : 1;
        SelectedId = id;
        pulses[id] = new Pulse(startingScale, nowSeconds, pointerPress: false);
        return true;
    }

    public bool ClearSelection()
    {
        bool changed = SelectedId is not null;
        SelectedId = null;
        return changed;
    }

    /// <summary>Retains motion and selection only for currently available stable IDs.</summary>
    public bool RetainItems(IReadOnlyCollection<string> elementIds)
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

        bool changed = false;
        foreach (string id in pulses.Keys.Where(id => !retained.Contains(id)).ToArray())
        {
            pulses.Remove(id);
            changed = true;
        }

        if (PointerPressedId is string pressedId && !retained.Contains(pressedId))
        {
            PointerPressedId = null;
            changed = true;
        }

        if (SelectedId is string selectedId && !retained.Contains(selectedId))
        {
            SelectedId = null;
            changed = true;
        }

        return changed;
    }

    /// <summary>Stops all pulses while keeping the current selection.</summary>
    public bool Settle()
    {
        bool changed = pulses.Count != 0 || PointerPressedId is not null;
        PointerPressedId = null;
        pulses.Clear();
        return changed;
    }

    /// <summary>Clears selection and all pulse state.</summary>
    public bool Clear()
    {
        bool changed = ClearSelection();
        changed |= Settle();
        return changed;
    }

    /// <summary>Applies pulse bounds and active tile hit regions without changing the arranged frame.</summary>
    public ElementFrame Present(ElementFrame frame, IReadOnlyList<string> activeTileIds)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(activeTileIds);
        if (frame.Commands.Count != frame.CommandSources.Count)
        {
            throw new InvalidOperationException("Command provenance must align with the arranged frame.");
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in activeTileIds)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("Element IDs must be non-empty.", nameof(activeTileIds));
            }

            if (!ids.Add(id))
            {
                throw new ArgumentException($"Element ID '{id}' occurs more than once.", nameof(activeTileIds));
            }

            _ = FindById(frame, id, nameof(activeTileIds));
        }

        RetainItems(ids);
        ElementFrame presented = frame;
        foreach (string id in activeTileIds)
        {
            ArrangedElement element = FindById(presented, id, nameof(activeTileIds));
            bool visible = element.Bounds.Width > 0 && element.Bounds.Height > 0;
            ElementOptions options = element.Options with
            {
                Interaction = visible ? new ElementInteraction(InteractionAction, TileCornerRadius) : null
            };
            ArrangedElement[] elements = presented.Elements
                .Select(candidate => candidate.Path == element.Path ? candidate with { Options = options } : candidate)
                .ToArray();
            presented = presented with { Elements = Array.AsReadOnly(elements) };

            if (visible && pulses.TryGetValue(id, out Pulse? pulse))
            {
                float scale = pulse.CurrentScale;
                DrawRect targetBounds = ScaleAboutCenter(element.Bounds, scale);
                presented = ElementPresentation.MapSubtreeToBounds(presented, element.Path, targetBounds);
            }
        }

        if (SelectedId is string selectedId && ids.Contains(selectedId))
        {
            ArrangedElement selected = FindById(presented, selectedId, nameof(activeTileIds));
            RoundedRectangleCommand? fill = FindTileFill(presented, selected.Path);
            if (fill is not null && fill.Bounds.Width > 0 && fill.Bounds.Height > 0)
            {
                float radius = Math.Min(fill.Radius, Math.Min(fill.Bounds.Width, fill.Bounds.Height) / 2);
                var outlineBounds = new DrawRect(fill.Bounds.X - SelectionBorderWidth,
                    fill.Bounds.Y - SelectionBorderWidth, fill.Bounds.Width + 2 * SelectionBorderWidth,
                    fill.Bounds.Height + 2 * SelectionBorderWidth);
                DrawCommand[] commands = presented.Commands
                    .Append<DrawCommand>(new RoundedBorderCommand(outlineBounds, radius + SelectionBorderWidth,
                        SelectionBorderWidth,
                        new DrawColor(0.55f, 0.88f, 1)))
                    .ToArray();
                DrawCommandSource[] sources = presented.CommandSources
                    .Append(new DrawCommandSource(selected.Path))
                    .ToArray();
                presented = presented with
                {
                    Commands = Array.AsReadOnly(commands),
                    CommandSources = Array.AsReadOnly(sources)
                };
            }
        }

        return presented;
    }

    private static RoundedRectangleCommand? FindTileFill(ElementFrame frame, string elementPath) =>
        frame.Commands.Zip(frame.CommandSources)
            .Where(pair => pair.Second.ElementPath == elementPath)
            .Select(pair => pair.First)
            .OfType<RoundedRectangleCommand>()
            .LastOrDefault();

    private static DrawRect ScaleAboutCenter(DrawRect bounds, float scale)
    {
        float width = bounds.Width * scale;
        float height = bounds.Height * scale;
        float centerX = bounds.X + bounds.Width / 2;
        float centerY = bounds.Y + bounds.Height / 2;
        return new DrawRect(centerX - width / 2, centerY - height / 2, width, height);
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