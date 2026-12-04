using Scratch.Library.Models;
using Scratch.Library.Services;

namespace ScratchGround.Tests;

public sealed class BookGroupingTests
{
    private static readonly Book[] Books =
    [
        new(new string('a', 64), "1", "Provider A", "Title A", Publisher: "Publisher A", Authors: "Author A, Author B",
            ManualGroup: "Favorites"),
        new(new string('b', 64), "2", "Provider B", "Title B", Publisher: "Publisher A", Authors: "Author B"),
        new(new string('c', 64), "3", "Provider C", "Title C", Publisher: "Publisher C", Authors: "Author C",
            ManualGroup: "Favorites")
    ];

    [Fact]
    public void GroupsIncludeAllManualAuthorAndPublisherCounts()
    {
        IReadOnlyList<BookGroup> groups = BookGrouping.GetGroups(Books);

        Assert.Equal(new[] { "All", "Favorites", "Author A", "Author B", "Author C", "Publisher A", "Publisher C" },
            groups.Select(group => group.Name));
        Assert.Equal(3, Assert.Single(groups, group => group.Key == "all").Count);
        Assert.Equal(2, Assert.Single(groups, group => group.Key == "manual:Favorites").Count);
        Assert.Equal(2, Assert.Single(groups, group => group.Key == "author:Author B").Count);
        Assert.Equal(2, Assert.Single(groups, group => group.Key == "publisher:Publisher A").Count);
    }

    [Fact]
    public void FilteringIsExactAndUnknownGroupsAreEmpty()
    {
        Assert.Equal(Books, BookGrouping.Filter(Books, "all"));
        Assert.Equal(new[] { Books[0], Books[2] }, BookGrouping.Filter(Books, "manual:Favorites"));
        Assert.Equal(new[] { Books[0], Books[1] }, BookGrouping.Filter(Books, "author:Author B"));
        Assert.Empty(BookGrouping.Filter(Books, "author:Author B "));
        Assert.Empty(BookGrouping.Filter(Books, "publisher:Missing"));
        Assert.Empty(BookGrouping.Filter(Books, "unknown:Favorites"));
    }

    [Fact]
    public void ManualGroupRoundTripsAndLegacyRecordsDefaultToNoGroup()
    {
        Book legacy = System.Text.Json.JsonSerializer.Deserialize<Book>("""
                                                                        {"key":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","licenseId":"1","provider":"P","title":"T"}
                                                                        """)!;

        Assert.Null(legacy.ManualGroup);
        Book grouped = legacy with { ManualGroup = "Favorites" };
        Assert.Equal("Favorites", grouped.ManualGroup);
    }

    [Fact]
    public async Task ManualGroupPersistsAcrossCatalogReload()
    {
        string directory = Path.Combine(Path.GetTempPath(), "ScratchLibraryGroups", Guid.NewGuid().ToString("N"));
        try
        {
            var store = new BookLibraryStore(directory);
            var book = new Book(new string('a', 64), "fixture", "Provider", "Title", ManualGroup: "Favorites");

            await store.SaveBooksAsync([book]);
            IReadOnlyList<Book> loaded = await store.LoadBooksAsync();

            Assert.Equal("Favorites", Assert.Single(loaded).ManualGroup);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }
}