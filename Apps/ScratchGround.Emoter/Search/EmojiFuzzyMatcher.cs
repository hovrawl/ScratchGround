using ScratchGround.Emoter.Data;

namespace ScratchGround.Emoter.Search;

internal readonly record struct EmojiMatch(
    EmojiEntry Entry,
    int Score,
    bool IsRecent);

internal static class EmojiFuzzyMatcher
{
    public static List<EmojiMatch> Search(
        EmojiCatalog catalog,
        string? query,
        IReadOnlyList<string>? recentGlyphs = null,
        int maxResults = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        if (maxResults <= 0)
        {
            return [];
        }

        string trimmed = string.IsNullOrWhiteSpace(query) ? string.Empty : query.Trim();
        if (trimmed.Length == 0)
        {
            return BuildDefaultOrder(catalog, recentGlyphs, maxResults);
        }

        string normalizedQuery = trimmed.ToLowerInvariant();
        string[] tokens = normalizedQuery.Contains(' ')
            ? normalizedQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            : [];

        IReadOnlyList<EmojiEntry> entries = catalog.Entries;
        List<EmojiMatch> matches = new(Math.Min(entries.Count, 128));

        for (int i = 0; i < entries.Count; i++)
        {
            EmojiEntry entry = entries[i];
            int score = ScoreEntry(entry, normalizedQuery, tokens);
            if (score <= 0)
            {
                continue;
            }

            int recentIndex = FindRecentIndex(recentGlyphs, entry.Glyph);
            bool isRecent = recentIndex >= 0;
            if (isRecent)
            {
                score += Math.Max(40, 260 - recentIndex * 6);
            }

            matches.Add(new EmojiMatch(entry, score, isRecent));
        }

        matches.Sort(static (a, b) =>
        {
            int byScore = b.Score.CompareTo(a.Score);
            if (byScore != 0)
            {
                return byScore;
            }

            int byRecent = b.IsRecent.CompareTo(a.IsRecent);
            if (byRecent != 0)
            {
                return byRecent;
            }

            int byLength = a.Entry.NormalizedName.Length.CompareTo(b.Entry.NormalizedName.Length);
            if (byLength != 0)
            {
                return byLength;
            }

            return StringComparer.Ordinal.Compare(a.Entry.NormalizedName, b.Entry.NormalizedName);
        });

        if (matches.Count > maxResults)
        {
            matches.RemoveRange(maxResults, matches.Count - maxResults);
        }

        return matches;
    }

    private static List<EmojiMatch> BuildDefaultOrder(
        EmojiCatalog catalog,
        IReadOnlyList<string>? recentGlyphs,
        int maxResults)
    {
        IReadOnlyList<EmojiEntry> entries = catalog.Entries;
        int targetCapacity = Math.Min(entries.Count, maxResults);
        List<EmojiMatch> result = new(targetCapacity);
        HashSet<string>? emittedRecents = null;

        if (recentGlyphs is { Count: > 0 })
        {
            emittedRecents = new HashSet<string>(recentGlyphs.Count, StringComparer.Ordinal);
            for (int i = 0; i < recentGlyphs.Count && result.Count < maxResults; i++)
            {
                string glyph = recentGlyphs[i];
                if (catalog.TryGetByGlyph(glyph, out EmojiEntry entry) && emittedRecents.Add(entry.Glyph))
                {
                    result.Add(new EmojiMatch(entry, Score: 10_000 - i, IsRecent: true));
                }
            }
        }

        for (int i = 0; i < entries.Count && result.Count < maxResults; i++)
        {
            EmojiEntry entry = entries[i];
            if (emittedRecents is not null && emittedRecents.Contains(entry.Glyph))
            {
                continue;
            }

            result.Add(new EmojiMatch(entry, Score: 0, IsRecent: false));
        }

        return result;
    }

    private static int ScoreEntry(EmojiEntry entry, string query, string[] tokens)
    {
        int best = ScoreAgainstText(entry.NormalizedName, query, isName: true);

        string[] keywords = entry.NormalizedKeywords;
        for (int i = 0; i < keywords.Length; i++)
        {
            int keywordScore = ScoreAgainstText(keywords[i], query, isName: false);
            if (keywordScore > best)
            {
                best = keywordScore;
            }
        }

        if (tokens.Length > 1)
        {
            int multiScore = ScoreMultiToken(entry, tokens);
            if (multiScore > best)
            {
                best = multiScore;
            }
        }

        return best;
    }

    private static int ScoreAgainstText(string text, string query, bool isName)
    {
        if (text.Length == 0 || query.Length > text.Length)
        {
            return 0;
        }

        if (text.Equals(query, StringComparison.Ordinal))
        {
            return isName ? 10_000 : 5_500;
        }

        if (text.StartsWith(query, StringComparison.Ordinal))
        {
            int penalty = Math.Min(400, (text.Length - query.Length) * 4);
            return (isName ? 8_500 : 4_800) - penalty;
        }

        int wordPrefixIndex = FindWordPrefixIndex(text, query);
        if (wordPrefixIndex >= 0)
        {
            int penalty = Math.Min(400, wordPrefixIndex * 8 + (text.Length - query.Length) * 2);
            return (isName ? 7_000 : 4_200) - penalty;
        }

        int substringIndex = text.IndexOf(query, StringComparison.Ordinal);
        if (substringIndex >= 0)
        {
            int penalty = Math.Min(400, substringIndex * 10 + (text.Length - query.Length) * 2);
            return (isName ? 5_800 : 3_400) - penalty;
        }

        int subsequenceScore = ScoreSubsequence(text, query);
        if (subsequenceScore > 0)
        {
            return (isName ? 2_200 : 1_200) + subsequenceScore;
        }

        return 0;
    }

    private static int ScoreMultiToken(EmojiEntry entry, string[] tokens)
    {
        int total = 0;
        for (int t = 0; t < tokens.Length; t++)
        {
            string token = tokens[t];
            int tokenBest = ScoreAgainstText(entry.NormalizedName, token, isName: true);
            string[] keywords = entry.NormalizedKeywords;
            for (int k = 0; k < keywords.Length; k++)
            {
                int kwScore = ScoreAgainstText(keywords[k], token, isName: false);
                if (kwScore > tokenBest)
                {
                    tokenBest = kwScore;
                }
            }

            if (tokenBest <= 0)
            {
                return 0;
            }

            total += tokenBest;
        }

        return total / tokens.Length;
    }

    private static int FindWordPrefixIndex(string text, string query)
    {
        for (int i = 1; i <= text.Length - query.Length; i++)
        {
            if (IsWordBoundary(text[i - 1]) && text.AsSpan(i).StartsWith(query, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private static int ScoreSubsequence(string text, string query)
    {
        int queryIndex = 0;
        int firstMatch = -1;
        int lastMatch = -1;
        int consecutiveBonus = 0;
        int wordStartBonus = 0;

        for (int i = 0; i < text.Length && queryIndex < query.Length; i++)
        {
            if (text[i] != query[queryIndex])
            {
                continue;
            }

            if (firstMatch < 0)
            {
                firstMatch = i;
            }

            if (lastMatch == i - 1)
            {
                consecutiveBonus += 35;
            }

            if (i == 0 || IsWordBoundary(text[i - 1]))
            {
                wordStartBonus += 50;
            }

            lastMatch = i;
            queryIndex++;
        }

        if (queryIndex != query.Length)
        {
            return 0;
        }

        int span = lastMatch - firstMatch + 1;
        int gapPenalty = Math.Min(300, (span - query.Length) * 12);
        int lengthPenalty = Math.Min(150, (text.Length - query.Length) * 3);
        return Math.Max(1, 300 + consecutiveBonus + wordStartBonus - gapPenalty - lengthPenalty);
    }

    private static bool IsWordBoundary(char ch) =>
        ch is ' ' or '-' or '_' or ':' or '/' or '(' or ')';

    private static int FindRecentIndex(IReadOnlyList<string>? recentGlyphs, string glyph)
    {
        if (recentGlyphs is null)
        {
            return -1;
        }

        for (int i = 0; i < recentGlyphs.Count; i++)
        {
            if (string.Equals(recentGlyphs[i], glyph, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
