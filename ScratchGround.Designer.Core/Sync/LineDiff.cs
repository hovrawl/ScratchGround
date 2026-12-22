using System.Text;

namespace ScratchGround.Designer.Sync;

/// <summary>A small line diff for showing a change before it's committed: unified-style lines with a few lines of
/// context around each change.</summary>
internal static class LineDiff
{
    /// <summary>Above this many lines on either side the diff isn't worked out, only counted.</summary>
    internal const int MaxLines = 4000;

    internal static string Unified(string? before, string? after, int context = 3)
    {
        string[] a = Lines(before);
        string[] b = Lines(after);
        if (a.Length > MaxLines || b.Length > MaxLines)
        {
            return $"(too long to show: {a.Length} lines before, {b.Length} after)";
        }

        // Longest common subsequence by dynamic programming, after trimming the shared start and end.
        int start = 0;
        while (start < a.Length && start < b.Length && a[start] == b[start])
        {
            start++;
        }

        int endA = a.Length, endB = b.Length;
        while (endA > start && endB > start && a[endA - 1] == b[endB - 1])
        {
            endA--;
            endB--;
        }

        int n = endA - start, m = endB - start;
        var lcs = new int[n + 1, m + 1];
        for (int i = n - 1; i >= 0; i--)
        {
            for (int j = m - 1; j >= 0; j--)
            {
                lcs[i, j] = a[start + i] == b[start + j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        var ops = new List<(char Kind, string Text)>();
        for (int i = 0; i < start; i++)
        {
            ops.Add((' ', a[i]));
        }

        int x = 0, y = 0;
        while (x < n || y < m)
        {
            if (x < n && y < m && a[start + x] == b[start + y])
            {
                ops.Add((' ', a[start + x]));
                x++;
                y++;
            }
            else if (x < n && (y >= m || lcs[x + 1, y] >= lcs[x, y + 1]))
            {
                // Removed lines before added ones, as unified diffs show them.
                ops.Add(('-', a[start + x]));
                x++;
            }
            else
            {
                ops.Add(('+', b[start + y]));
                y++;
            }
        }

        for (int i = endA; i < a.Length; i++)
        {
            ops.Add((' ', a[i]));
        }

        // Keep only changed lines and their context.
        var keep = new bool[ops.Count];
        for (int i = 0; i < ops.Count; i++)
        {
            if (ops[i].Kind == ' ')
            {
                continue;
            }

            for (int k = Math.Max(0, i - context); k <= Math.Min(ops.Count - 1, i + context); k++)
            {
                keep[k] = true;
            }
        }

        var text = new StringBuilder();
        bool skipping = false;
        for (int i = 0; i < ops.Count; i++)
        {
            if (!keep[i])
            {
                skipping = true;
                continue;
            }

            if (skipping)
            {
                text.Append("…\n");
            }

            skipping = false;
            text.Append(ops[i].Kind).Append(' ').Append(ops[i].Text).Append('\n');
        }

        if (text.Length == 0)
        {
            return "(no line changes)";
        }

        if (skipping)
        {
            text.Append("…\n");
        }

        return text.ToString();
    }

    private static string[] Lines(string? text) =>
        string.IsNullOrEmpty(text) ? [] : text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
}
