namespace ScratchGround;

/// <summary>Pure geometry for moving between DirectWrite's displayed rows, including wrapped rows.</summary>
public static class TextNavigation
{
    /// <summary>The center of the adjacent row, or null at the first/last row (or without row metrics).</summary>
    /// <param name="caretTop">The top of the caret's current row, in the same units as the line tops.</param>
    /// <param name="down">True for the row below; false for the row above.</param>
    /// <param name="lineTops">The top of each displayed row, in order.</param>
    /// <param name="lineHeights">The height of each displayed row, matching <paramref name="lineTops"/>.</param>
    /// <returns>The vertical center of the row above or below, or null when there is none.</returns>
    /// <exception cref="ArgumentException">The two lists have different lengths.</exception>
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
