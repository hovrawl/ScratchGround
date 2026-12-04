using System.Text.Json;
using Scratch.Library.Models;

namespace Scratch.Library.Services;

public sealed record StoredBook(string EpubPath, string? LicensePath);

public sealed class BookLibraryStore
{
    public static string DefaultDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScratchGround", "Library");
    private readonly string catalogPath;

    public BookLibraryStore(string? directory = null)
    {
        catalogPath = Path.Combine(directory ?? DefaultDirectory, "lcpl-books-v1.json");
    }

    public async Task<IReadOnlyList<Book>> LoadBooksAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(catalogPath)) return [];
        await using FileStream stream = File.OpenRead(catalogPath);
        List<Book> books = await JsonSerializer.DeserializeAsync(stream, LcpJsonContext.Default.ListBook, cancellationToken)
            ?? throw new InvalidDataException("The library catalog is empty or invalid.");
        if (books.Any(book => book is null || book.Key is null || book.Key.Length != 64 || !book.Key.All(Uri.IsHexDigit) ||
                              string.IsNullOrWhiteSpace(book.LicenseId) || book.Title is null || book.Provider is null) ||
            books.Select(book => book.Key).Distinct(StringComparer.Ordinal).Count() != books.Count)
            throw new InvalidDataException("The library catalog contains invalid book records.");
        return books;
    }

    public async Task SaveBooksAsync(IEnumerable<Book> books, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(catalogPath)!);
        string temporary = catalogPath + ".partial";
        try
        {
            await using (FileStream stream = File.Create(temporary))
                await JsonSerializer.SerializeAsync(stream, books.ToList(), LcpJsonContext.Default.ListBook, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, catalogPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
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
        return await JsonSerializer.DeserializeAsync(stream, LcpJsonContext.Default.ListStoredBook, cancellationToken) ?? [];
    }

    public async Task SaveAsync(IEnumerable<StoredBook> books, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LibraryPath)!);
        await using FileStream stream = File.Create(LibraryPath);
        await JsonSerializer.SerializeAsync(stream, books.ToList(), LcpJsonContext.Default.ListStoredBook, cancellationToken);
    }
}
