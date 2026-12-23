using Scratch.Library.Models;

namespace Scratch.Library.Services;

public sealed record BookGroup(string Key, string Name, int Count);

public static class BookGrouping
{
    public static IReadOnlyList<BookGroup> GetGroups(IEnumerable<Book> books)
    {
        Book[] items = books.ToArray();
        var groups = new List<BookGroup> { new("all", "All", items.Length) };
        groups.AddRange(items
            .Select(book => Normalize(book.ManualGroup))
            .Where(name => name is not null)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .Select(name => new BookGroup("manual:" + name, name!, items.Count(book => Same(book.ManualGroup, name)))));
        groups.AddRange(Values(items.SelectMany(book => SplitAuthors(book.Authors)))
            .Select(name => new BookGroup("author:" + name, name,
                items.Count(book => SplitAuthors(book.Authors).Contains(name, StringComparer.OrdinalIgnoreCase)))));
        groups.AddRange(Values(items.Select(book => book.Publisher))
            .Select(name => new BookGroup("publisher:" + name, name,
                items.Count(book => Same(book.Publisher, name)))));
        return groups;
    }

    public static IReadOnlyList<Book> Filter(IEnumerable<Book> books, string groupKey)
    {
        Book[] items = books.ToArray();
        if (groupKey == "all") return items;
        int separator = groupKey.IndexOf(':');
        if (separator < 0) return [];
        string kind = groupKey[..separator];
        string value = groupKey[(separator + 1)..];
        if (value.Length == 0) return [];
        return kind switch
        {
            "manual" => items.Where(book => Same(book.ManualGroup, value)).ToArray(),
            "author" => items
                .Where(book => SplitAuthors(book.Authors).Contains(value, StringComparer.OrdinalIgnoreCase)).ToArray(),
            "publisher" => items.Where(book => Same(book.Publisher, value)).ToArray(),
            _ => []
        };
    }

    private static IEnumerable<string> Values(IEnumerable<string?> values) => values
        .Select(Normalize)
        .Where(value => value is not null)
        .Select(value => value!)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(value => value, StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<string> SplitAuthors(string? authors) =>
        (authors ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool Same(string? left, string? right) =>
        string.Equals(Normalize(left), right, StringComparison.OrdinalIgnoreCase);
}