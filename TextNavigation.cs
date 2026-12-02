namespace ScratchGround;

/// <summary>Pure geometry for moving between DirectWrite's displayed rows, including wrapped rows.</summary>
public static class TextNavigation
{
    /// <summary>The center of the adjacent row, or null at the first/last row (or without row metrics).</summary>
    public static float? AdjacentRowY(
        float caretTop,
        bool down,
        IReadOnlyList<float> lineTops,
        IReadOnlyList<float> lineHeights)
    {
        if (lineTops.Count != lineHeights.Count)
        {
            throw new ArgumentException("Each line needs a top and a height.");
        }

        if (lineTops.Count == 0)
        {
            return null;
        }

        int row = lineTops.Count - 1;
        while (row > 0 && caretTop < lineTops[row])
        {
            row--;
        }

        row += down ? 1 : -1;
        return row < 0 || row >= lineTops.Count
            ? null
            : lineTops[row] + lineHeights[row] / 2;
    }
}
