namespace ScratchGround;

/// <summary>
/// A styled range of a text: <paramref name="Start"/> and <paramref name="Length"/> count UTF-16 chars. Null
/// properties keep the text's own style and colour. Weight, italic, underline and strikethrough change layout, so
/// measurement uses them too; colour and background only change drawing.
/// </summary>
/// <remarks>
/// Put runs into a <see cref="TextRuns"/> with <see cref="TextRuns.Create"/>, which checks them (rule SGUI007 checks
/// constant values: start 0 or more, length above 0, weight 1 through 999).
/// </remarks>
/// <param name="Start">The first UTF-16 index of the range; 0 or more.</param>
/// <param name="Length">The number of UTF-16 chars in the range; above 0.</param>
/// <param name="Color">The text colour for the range, or null to keep the text's colour.</param>
/// <param name="Weight">The font weight for the range, from 1 through 999, or null to keep the style's weight.</param>
/// <param name="Italic">True to draw the range in italic.</param>
/// <param name="Underline">True to underline the range.</param>
/// <param name="Strikethrough">True to strike through the range.</param>
/// <param name="Background">A colour to fill behind the range, or null for none.</param>
public readonly record struct TextRun(
    int Start,
    int Length,
    DrawColor? Color = null,
    int? Weight = null,
    bool Italic = false,
    bool Underline = false,
    bool Strikethrough = false,
    DrawColor? Background = null);

/// <summary>
/// Styled ranges for one text, compared by value so equal runs share cached layouts and frame diffs stay stable.
/// Runs may not overlap; build them with <see cref="Create"/>, which checks that.
/// </summary>
/// <remarks>
/// Use them with <see cref="ElementText"/> or <see cref="TextBoxCommand"/>. Text with runs is never drawn from the
/// bitmap glyph cache. When the text gets shorter, the renderer cuts runs off at its end, but build new runs for
/// the new text so the ranges still mean what you intend.
/// </remarks>
public sealed class TextRuns : IEquatable<TextRuns>
{
    private readonly TextRun[] runs;
    private readonly int hash;

    private TextRuns(TextRun[] runs)
    {
        this.runs = runs;
        var combined = new HashCode();
        foreach (TextRun run in runs)
        {
            combined.Add(run);
        }

        hash = combined.ToHashCode();
    }

    /// <summary>The runs, sorted by <see cref="TextRun.Start"/> and not overlapping.</summary>
    public IReadOnlyList<TextRun> Runs => runs;

    /// <summary>True when any run changes layout (weight, italic, underline or strikethrough).</summary>
    public bool AffectsLayout => runs.Any(run => run.Weight is not null || run.Italic || run.Underline || run.Strikethrough);

    /// <summary>
    /// Checks and stores runs for a text of <paramref name="textLength"/> chars. Runs must be non-empty, in range,
    /// sorted by <see cref="TextRun.Start"/> and not overlapping, with weights from 1 through 999.
    /// Returns null for no runs.
    /// </summary>
    /// <param name="textLength">The length in UTF-16 chars of the text the runs style.</param>
    /// <param name="runs">The runs, sorted by start. They are copied.</param>
    /// <returns>The checked runs, or null when <paramref name="runs"/> is empty.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="runs"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// A run has a length of 0 or less, starts before 0 or before the previous run ends (unsorted or overlapping),
    /// or ends past <paramref name="textLength"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A run's weight is outside 1 through 999.</exception>
    public static TextRuns? Create(int textLength, IEnumerable<TextRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        TextRun[] list = [.. runs];
        if (list.Length == 0)
        {
            return null;
        }

        int end = 0;
        foreach (TextRun run in list)
        {
            if (run.Length <= 0 || run.Start < end || run.Start + run.Length > textLength)
            {
                throw new ArgumentException("Text runs must be non-empty, sorted, non-overlapping and inside the text.", nameof(runs));
            }

            if (run.Weight is < 1 or > 999)
            {
                throw new ArgumentOutOfRangeException(nameof(runs), "Run weights go from 1 through 999.");
            }

            end = run.Start + run.Length;
        }

        return new TextRuns(list);
    }

    /// <summary>Whether <paramref name="other"/> holds the same runs in the same order.</summary>
    /// <param name="other">The runs to compare with.</param>
    /// <returns>True when every run matches.</returns>
    public bool Equals(TextRuns? other) =>
        other is not null && (ReferenceEquals(this, other) || (hash == other.hash && runs.AsSpan().SequenceEqual(other.runs)));

    /// <summary>Whether <paramref name="obj"/> is a <see cref="TextRuns"/> with the same runs.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns>True when <paramref name="obj"/> holds the same runs in the same order.</returns>
    public override bool Equals(object? obj) => Equals(obj as TextRuns);

    /// <summary>A hash of the runs, computed once.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode() => hash;
}
