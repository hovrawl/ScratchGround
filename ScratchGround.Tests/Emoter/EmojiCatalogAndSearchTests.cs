using ScratchGround.Emoter.Data;
using ScratchGround.Emoter.Search;

namespace ScratchGround.Tests.Emoter;

public sealed class EmojiCatalogAndSearchTests
{
    [Fact]
    public void EmbeddedCatalog_LoadsFullCldrEmojiSet()
    {
        EmojiCatalog catalog = EmojiCatalog.Default;

        Assert.True(catalog.Entries.Count > 1500, $"Expected >1500 emojis, got {catalog.Entries.Count}");
        Assert.All(catalog.Entries, entry =>
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Glyph));
            Assert.False(string.IsNullOrWhiteSpace(entry.Name));
            Assert.False(string.IsNullOrWhiteSpace(entry.Category));
        });

        Assert.True(catalog.TryGetByGlyph("🔥", out EmojiEntry fire));
        Assert.Equal("fire", fire.Name);
        Assert.True(catalog.TryGetByGlyph("👍", out EmojiEntry thumbsUp));
        Assert.Equal("thumbs up", thumbsUp.Name);
    }

    [Fact]
    public void Search_EmptyQuery_ReturnsRecentsFirstThenRemainingCatalogWithoutDuplicates()
    {
        EmojiCatalog catalog = EmojiCatalog.Default;
        string[] recents = ["🔥", "🚀", "🔥", "nonexistent"];

        List<EmojiMatch> results = EmojiFuzzyMatcher.Search(catalog, "", recents);

        Assert.Equal(catalog.Entries.Count, results.Count);
        Assert.Equal("🔥", results[0].Entry.Glyph);
        Assert.True(results[0].IsRecent);
        Assert.Equal("🚀", results[1].Entry.Glyph);
        Assert.True(results[1].IsRecent);
        Assert.False(results[2].IsRecent);
        Assert.Equal(1, results.Count(m => m.Entry.Glyph == "🔥"));
        Assert.Equal(1, results.Count(m => m.Entry.Glyph == "🚀"));
    }

    [Fact]
    public void Search_ExactNameMatch_RanksFirst()
    {
        List<EmojiMatch> results = EmojiFuzzyMatcher.Search(EmojiCatalog.Default, "fire");

        Assert.NotEmpty(results);
        Assert.Equal("🔥", results[0].Entry.Glyph);
        Assert.Equal("fire", results[0].Entry.Name);
    }

    [Fact]
    public void Search_PrefixWordBoundaryAndSubsequence_OrderDeterministically()
    {
        EmojiCatalog synthetic = new([
            new EmojiEntry("🔥", "fire", ["flame", "hot"], "Travel"),
            new EmojiEntry("🚒", "fire engine", ["truck"], "Travel"),
            new EmojiEntry("🏕️", "camp fire", ["tent"], "Travel"),
            new EmojiEntry("🧯", "extinguisher", ["fire", "put out"], "Objects"),
            new EmojiEntry("🦊", "fluffy red fox", ["animal"], "Animals")
        ]);

        List<EmojiMatch> results = EmojiFuzzyMatcher.Search(synthetic, "fire");

        Assert.Equal(["🔥", "🚒", "🏕️", "🧯"], results.Select(r => r.Entry.Glyph).ToArray());

        List<EmojiMatch> subseq = EmojiFuzzyMatcher.Search(EmojiCatalog.Default, "tmb");
        Assert.Contains(subseq.Take(10), m => m.Entry.Glyph == "👍");
    }

    [Fact]
    public void Search_KeywordMatch_FindsEmojiByCldrAnnotation()
    {
        List<EmojiMatch> results = EmojiFuzzyMatcher.Search(EmojiCatalog.Default, "rofl");

        Assert.NotEmpty(results);
        Assert.Contains(results.Take(5), m => m.Entry.Glyph is "🤣" or "😂");
    }

    [Fact]
    public void Search_RecencyBoost_BreaksTiesAndPromotesRecentWithinSameTier()
    {
        EmojiCatalog synthetic = new([
            new EmojiEntry("🍎", "red apple", ["fruit"], "Food"),
            new EmojiEntry("🚚", "red truck", ["auto"], "Travel")
        ]);

        List<EmojiMatch> withoutRecents = EmojiFuzzyMatcher.Search(synthetic, "red");
        Assert.Equal("🍎", withoutRecents[0].Entry.Glyph);

        List<EmojiMatch> withRecentTruck = EmojiFuzzyMatcher.Search(synthetic, "red", ["🚚"]);
        Assert.Equal("🚚", withRecentTruck[0].Entry.Glyph);
        Assert.True(withRecentTruck[0].IsRecent);
    }
}
