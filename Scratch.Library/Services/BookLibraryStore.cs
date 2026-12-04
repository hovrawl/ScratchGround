using System.Text.Json;

namespace Scratch.Library.Services;

public sealed record StoredBook(string EpubPath, string? LicensePath);

public sealed class BookLibraryStore
{
    private static readonly string LibraryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MyBookShelf",
        "Library",
        "books.json");

    public async Task<IReadOnlyList<StoredBook>> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(LibraryPath))
            return [];

        await using FileStream stream = File.OpenRead(LibraryPath);
        return await JsonSerializer.DeserializeAsync<List<StoredBook>>(stream, cancellationToken: cancellationToken) ?? [];
    }

    public async Task SaveAsync(IEnumerable<StoredBook> books, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LibraryPath)!);
        await using FileStream stream = File.Create(LibraryPath);
        await JsonSerializer.SerializeAsync(stream, books, cancellationToken: cancellationToken);
    }
}
