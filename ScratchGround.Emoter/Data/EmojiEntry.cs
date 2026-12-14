namespace ScratchGround.Emoter.Data;

internal sealed record EmojiEntry(
    string Glyph,
    string Name,
    string[] Keywords,
    string Category)
{
    internal string NormalizedName { get; } = Name.ToLowerInvariant();
    internal string[] NormalizedKeywords { get; } = NormalizeKeywords(Keywords);

    private static string[] NormalizeKeywords(string[] keywords)
    {
        if (keywords.Length == 0)
        {
            return [];
        }

        string[] normalized = new string[keywords.Length];
        for (int i = 0; i < keywords.Length; i++)
        {
            normalized[i] = keywords[i].ToLowerInvariant();
        }

        return normalized;
    }
}
