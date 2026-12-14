namespace ScratchGround.Emoter.Ui;

internal readonly record struct GridWindow(
    int FirstRow,
    int VisibleRows,
    int RenderRows,
    int TotalRows,
    int StartIndex,
    int EndExclusive,
    float SubRowFraction,
    float ThumbOffsetFraction,
    float ThumbHeightFraction);

internal sealed class EmojiGridViewport
{
    private const int WheelNotch = 120;
    private const float ScrollEpsilon = 0.002f;
    private const float ScrollSmoothingRate = 18f;

    public EmojiGridViewport(int columns = 8, int visibleRows = 6)
    {
        if (columns <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(columns), "Columns must be positive.");
        }

        if (visibleRows <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(visibleRows), "Visible rows must be positive.");
        }

        Columns = columns;
        VisibleRows = visibleRows;
    }

    public int Columns { get; }

    public int VisibleRows { get; }

    public float TargetScrollRows { get; private set; }

    public float CurrentScrollRows { get; private set; }

    public int ScrollRow => (int)MathF.Floor(TargetScrollRows + 0.5f);

    public bool IsAnimating => MathF.Abs(TargetScrollRows - CurrentScrollRows) > ScrollEpsilon;

    public void Reset()
    {
        TargetScrollRows = 0f;
        CurrentScrollRows = 0f;
    }

    public int TotalRowsFor(int totalItems) =>
        totalItems <= 0 ? 0 : (totalItems + Columns - 1) / Columns;

    public int MaxScrollRowFor(int totalItems) =>
        Math.Max(0, TotalRowsFor(totalItems) - VisibleRows);

    public bool ClampScroll(int totalItems)
    {
        float maxScroll = MaxScrollRowFor(totalItems);
        float clampedTarget = Math.Clamp(TargetScrollRows, 0f, maxScroll);
        float clampedCurrent = Math.Clamp(CurrentScrollRows, 0f, maxScroll);
        if (clampedTarget == TargetScrollRows && clampedCurrent == CurrentScrollRows)
        {
            return false;
        }

        TargetScrollRows = clampedTarget;
        CurrentScrollRows = clampedCurrent;
        return true;
    }

    public void SnapToTarget(int totalItems)
    {
        float maxScroll = MaxScrollRowFor(totalItems);
        TargetScrollRows = Math.Clamp(TargetScrollRows, 0f, maxScroll);
        CurrentScrollRows = TargetScrollRows;
    }

    public bool EnsureIndexVisible(int index, int totalItems, bool animate = true)
    {
        if (totalItems <= 0)
        {
            bool wasNonZero = TargetScrollRows != 0f || CurrentScrollRows != 0f;
            Reset();
            return wasNonZero;
        }

        int clampedIndex = Math.Clamp(index, 0, totalItems - 1);
        int row = clampedIndex / Columns;
        float nextTarget = TargetScrollRows;

        if (row < nextTarget)
        {
            nextTarget = row;
        }
        else if (row >= nextTarget + VisibleRows)
        {
            nextTarget = row - VisibleRows + 1;
        }

        nextTarget = Math.Clamp(nextTarget, 0f, MaxScrollRowFor(totalItems));
        if (MathF.Abs(nextTarget - TargetScrollRows) < 0.0001f)
        {
            if (!animate)
            {
                CurrentScrollRows = TargetScrollRows;
            }

            return false;
        }

        TargetScrollRows = nextTarget;
        if (!animate)
        {
            CurrentScrollRows = nextTarget;
        }

        return true;
    }

    public bool ScrollByRows(int deltaRows, int totalItems, bool animate = true)
    {
        if (deltaRows == 0)
        {
            return false;
        }

        float next = Math.Clamp(TargetScrollRows + deltaRows, 0f, MaxScrollRowFor(totalItems));
        if (MathF.Abs(next - TargetScrollRows) < 0.0001f)
        {
            return false;
        }

        TargetScrollRows = next;
        if (!animate)
        {
            CurrentScrollRows = next;
        }

        return true;
    }

    public bool ScrollByWheel(int wheelDelta, int totalItems, float rowsPerNotch = 3f)
    {
        if (wheelDelta == 0 || totalItems <= 0)
        {
            return false;
        }

        float notches = -wheelDelta / (float)WheelNotch;
        float deltaRows = notches * MathF.Max(0.5f, rowsPerNotch);
        float next = Math.Clamp(TargetScrollRows + deltaRows, 0f, MaxScrollRowFor(totalItems));
        if (MathF.Abs(next - TargetScrollRows) < 0.0001f)
        {
            return false;
        }

        TargetScrollRows = next;
        return true;
    }

    public bool SetScrollFraction(float fraction, int totalItems, bool animate = false)
    {
        float maxScroll = MaxScrollRowFor(totalItems);
        if (maxScroll <= 0f)
        {
            bool wasNonZero = TargetScrollRows != 0f || CurrentScrollRows != 0f;
            Reset();
            return wasNonZero;
        }

        float clampedFraction = Math.Clamp(fraction, 0f, 1f);
        float next = clampedFraction * maxScroll;
        bool changed = MathF.Abs(next - TargetScrollRows) > 0.0001f ||
                       (!animate && MathF.Abs(next - CurrentScrollRows) > 0.0001f);
        if (!changed)
        {
            return false;
        }

        TargetScrollRows = next;
        if (!animate)
        {
            CurrentScrollRows = next;
        }

        return true;
    }

    public bool Advance(double deltaSeconds, int totalItems)
    {
        float maxScroll = MaxScrollRowFor(totalItems);
        TargetScrollRows = Math.Clamp(TargetScrollRows, 0f, maxScroll);
        CurrentScrollRows = Math.Clamp(CurrentScrollRows, 0f, maxScroll);

        float diff = TargetScrollRows - CurrentScrollRows;
        if (MathF.Abs(diff) <= ScrollEpsilon)
        {
            bool snapped = CurrentScrollRows != TargetScrollRows;
            CurrentScrollRows = TargetScrollRows;
            return snapped;
        }

        float dt = (float)Math.Clamp(deltaSeconds, 0.0, 0.05);
        float factor = 1f - MathF.Exp(-ScrollSmoothingRate * dt);
        CurrentScrollRows += diff * factor;

        if (MathF.Abs(TargetScrollRows - CurrentScrollRows) <= ScrollEpsilon)
        {
            CurrentScrollRows = TargetScrollRows;
        }

        return true;
    }

    public GridWindow ComputeWindow(int totalItems)
    {
        int totalRows = TotalRowsFor(totalItems);
        int maxScroll = Math.Max(0, totalRows - VisibleRows);
        float visualScroll = Math.Clamp(CurrentScrollRows, 0f, maxScroll);
        int firstRow = (int)MathF.Floor(visualScroll);
        float subRowFraction = visualScroll - firstRow;
        if (subRowFraction < 0.001f)
        {
            subRowFraction = 0f;
        }

        int renderRows = subRowFraction > 0f ? VisibleRows + 1 : VisibleRows;
        int startIndex = firstRow * Columns;
        int endExclusive = Math.Min(totalItems, (firstRow + renderRows) * Columns);

        float thumbHeight;
        float thumbOffset;
        if (totalRows <= VisibleRows || totalRows == 0)
        {
            thumbHeight = 1f;
            thumbOffset = 0f;
        }
        else
        {
            thumbHeight = Math.Clamp((float)VisibleRows / totalRows, 0.12f, 1f);
            float scrollFraction = visualScroll / maxScroll;
            thumbOffset = scrollFraction * (1f - thumbHeight);
        }

        return new GridWindow(
            FirstRow: firstRow,
            VisibleRows: VisibleRows,
            RenderRows: renderRows,
            TotalRows: totalRows,
            StartIndex: startIndex,
            EndExclusive: endExclusive,
            SubRowFraction: subRowFraction,
            ThumbOffsetFraction: thumbOffset,
            ThumbHeightFraction: thumbHeight);
    }
}
