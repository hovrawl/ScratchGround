namespace ScratchGround;

/// <summary>
/// A styled range of a text: <paramref name="Start"/> and <paramref name="Length"/> count UTF-16 chars. Null
/// properties keep the text's own style and colour. Weight, italic, underline and strikethrough change layout, so
/// measurement uses them too; colour and background only change drawing.
/// </summary>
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

    public IReadOnlyList<TextRun> Runs => runs;

    /// <summary>True when any run changes layout (weight, italic, underline or strikethrough).</summary>
    public bool AffectsLayout => runs.Any(run => run.Weight is not null || run.Italic || run.Underline || run.Strikethrough);

    /// <summary>
    /// Checks and stores runs for a text of <paramref name="textLength"/> chars. Runs must be non-empty, in range,
    /// sorted by <see cref="TextRun.Start"/> and not overlapping, with weights from 1 through 999.
    /// Returns null for no runs.
    /// </summary>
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

    public bool Equals(TextRuns? other) =>
        other is not null && (ReferenceEquals(this, other) || (hash == other.hash && runs.AsSpan().SequenceEqual(other.runs)));

    public override bool Equals(object? obj) => Equals(obj as TextRuns);

    public override int GetHashCode() => hash;
}
