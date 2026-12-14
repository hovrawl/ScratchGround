namespace ScratchGround.Emoter.Ui;

internal readonly record struct GridWindow(
    int FirstRow,
    int VisibleRows,
    int TotalRows,
    int StartIndex,
    int EndExclusive,
    float ThumbOffsetFraction,
    float ThumbHeightFraction);

internal sealed class EmojiGridViewport
{
    private const int WheelNotch = 120;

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

    public int ScrollRow { get; private set; }

    public void Reset() => ScrollRow = 0;

    public int TotalRowsFor(int totalItems) =>
        totalItems <= 0 ? 0 : (totalItems + Columns - 1) / Columns;

    public int MaxScrollRowFor(int totalItems) =>
        Math.Max(0, TotalRowsFor(totalItems) - VisibleRows);

    public bool ClampScroll(int totalItems)
    {
        int clamped = Math.Clamp(ScrollRow, 0, MaxScrollRowFor(totalItems));
        if (clamped == ScrollRow)
        {
            return false;
        }

        ScrollRow = clamped;
        return true;
    }

    public bool EnsureIndexVisible(int index, int totalItems)
    {
        if (totalItems <= 0)
        {
            bool wasNonZero = ScrollRow != 0;
            ScrollRow = 0;
            return wasNonZero;
        }

        int clampedIndex = Math.Clamp(index, 0, totalItems - 1);
        int row = clampedIndex / Columns;
        int nextScroll = ScrollRow;

        if (row < nextScroll)
        {
            nextScroll = row;
        }
        else if (row >= nextScroll + VisibleRows)
        {
            nextScroll = row - VisibleRows + 1;
        }

        nextScroll = Math.Clamp(nextScroll, 0, MaxScrollRowFor(totalItems));
        if (nextScroll == ScrollRow)
        {
            return false;
        }

        ScrollRow = nextScroll;
        return true;
    }

    public bool ScrollByRows(int deltaRows, int totalItems)
    {
        if (deltaRows == 0)
        {
            return false;
        }

        int next = Math.Clamp(ScrollRow + deltaRows, 0, MaxScrollRowFor(totalItems));
        if (next == ScrollRow)
        {
            return false;
        }

        ScrollRow = next;
        return true;
    }

    public bool ScrollByWheel(int wheelDelta, int totalItems, int rowsPerNotch = 3)
    {
        if (wheelDelta == 0 || totalItems <= 0)
        {
            return false;
        }

        int notches = Math.Max(1, (Math.Abs(wheelDelta) + WheelNotch / 2) / WheelNotch);
        int deltaRows = (wheelDelta > 0 ? -notches : notches) * Math.Max(1, rowsPerNotch);
        return ScrollByRows(deltaRows, totalItems);
    }

    public GridWindow ComputeWindow(int totalItems)
    {
        int totalRows = TotalRowsFor(totalItems);
        int maxScroll = Math.Max(0, totalRows - VisibleRows);
        int firstRow = Math.Clamp(ScrollRow, 0, maxScroll);
        int startIndex = firstRow * Columns;
        int endExclusive = Math.Min(totalItems, (firstRow + VisibleRows) * Columns);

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
            float scrollFraction = (float)firstRow / maxScroll;
            thumbOffset = scrollFraction * (1f - thumbHeight);
        }

        return new GridWindow(
            FirstRow: firstRow,
            VisibleRows: VisibleRows,
            TotalRows: totalRows,
            StartIndex: startIndex,
            EndExclusive: endExclusive,
            ThumbOffsetFraction: thumbOffset,
            ThumbHeightFraction: thumbHeight);
    }
}
