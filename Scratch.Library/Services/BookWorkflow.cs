using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using Scratch.Library.Models;

namespace Scratch.Library.Services;

public sealed record DownloadProgress(long ReceivedBytes, long? TotalBytes)
{
    public double? Fraction => TotalBytes is > 0 ? Math.Clamp((double)ReceivedBytes / TotalBytes.Value, 0, 1) : null;
}

public sealed class TemporaryPublication(string path) : IDisposable
{
    public string Path { get; } = path;

    public void Dispose()
    {
        if (File.Exists(Path)) File.Delete(Path);
    }
}

public sealed class BookWorkflow : IDisposable
{
    private readonly string directory;
    private readonly HttpClient client;
    private readonly bool ownsClient;

    public BookWorkflow(string? directory = null, HttpClient? client = null)
    {
        this.directory = directory ?? BookLibraryStore.DefaultDirectory;
        this.client = client ?? new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        ownsClient = client is null;
    }

    public string LicensePath(Book book) => CachePath(book, ".lcpl");
    public string PublicationPath(Book book) => CachePath(book, ".epub");
    public string? CoverPath(Book book) => book.CoverFileName is { } name && Path.GetFileName(name) == name
        ? Path.Combine(directory, "covers", name) : null;

    private string CachePath(Book book, string extension)
    {
        if (book.Key.Length != 64 || !book.Key.All(Uri.IsHexDigit)) throw new InvalidDataException("Invalid book cache key.");
        return Path.Combine(directory, book.Key + extension);
    }

    public async Task<Book> ImportAsync(string path, IReadOnlyList<Book> existing, CancellationToken cancellationToken = default)
    {
        byte[] bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        LcpLicense license = JsonSerializer.Deserialize(bytes, LcpJsonContext.Default.LcpLicense)
            ?? throw new InvalidDataException("The selected file is not an LCPL license.");
        if (string.IsNullOrWhiteSpace(license.Id)) throw new InvalidDataException("The LCPL license has no identity.");
        string key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(license.Provider + "\n" + license.Id)));
        Book? duplicate = existing.FirstOrDefault(book => book.Key == key);
        if (duplicate is not null) return duplicate;
        var book = new Book(key, license.Id, license.Provider, Path.GetFileNameWithoutExtension(path),
            PassphraseHint: license.Encryption?.UserKey?.TextHint);
        Directory.CreateDirectory(directory);
        string temporary = LicensePath(book) + ".partial";
        try
        {
            await File.WriteAllBytesAsync(temporary, bytes, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, LicensePath(book), overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
        return book;
    }

    public async Task<Book> DownloadAsync(Book book, IProgress<DownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        LcpLicense license = await ReadLicenseAsync(book, cancellationToken);
        string? href = license.Links?.FirstOrDefault(link => link.Rel == "publication")?.Href;
        if (!Uri.TryCreate(href, UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("http" or "https"))
            throw new InvalidDataException("The license has no supported HTTP(S) publication link.");
        string temporary = PublicationPath(book) + ".partial";
        try
        {
            using HttpResponseMessage response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            long? total = response.Content.Headers.ContentLength;
            long received = 0;
            progress?.Report(new(0, total));
            await using (Stream source = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (FileStream output = File.Create(temporary))
            {
                byte[] buffer = new byte[81920];
                int count;
                while ((count = await source.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
                    received += count;
                    progress?.Report(new(received, total));
                }
            }
            if (total.HasValue && received != total) throw new InvalidDataException("The publication download was incomplete.");
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, PublicationPath(book), overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }

        try
        {
            EpubMetadata metadata = await EpubMetadataReader.ReadAsync(PublicationPath(book), Path.Combine(directory, "covers"), cancellationToken);
            return book with
            {
                Downloaded = true, Title = metadata.Title ?? book.Title, Publisher = metadata.Publisher,
                Authors = metadata.Authors, CoverFileName = metadata.CoverPath is null ? null : Path.GetFileName(metadata.CoverPath),
                PassphraseHint = book.PassphraseHint ?? metadata.PassphraseHint, MetadataWarning = null
            };
        }
        catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException or XmlException or JsonException)
        {
            return book with { Downloaded = true, MetadataWarning = "Publication downloaded; metadata is unavailable or encrypted." };
        }
    }

    public async Task<TemporaryPublication> DecryptAsync(Book book, string passphrase, CancellationToken cancellationToken = default)
    {
        LcpLicense license = await ReadLicenseAsync(book, cancellationToken);
        byte[] key = LcpDecryptor.Unlock(license, passphrase);
        byte[]? plaintext = null;
        string path = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".plaintext.epub");
        try
        {
            byte[] encrypted = await File.ReadAllBytesAsync(PublicationPath(book), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            plaintext = LcpDecryptor.DecryptEpub(encrypted, key);
            cancellationToken.ThrowIfCancellationRequested();
            await File.WriteAllBytesAsync(path, plaintext, cancellationToken);
            return new(path);
        }
        catch
        {
            if (File.Exists(path)) File.Delete(path);
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            if (plaintext is not null) CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public async Task ExportAsync(TemporaryPublication publication, string? destination, CancellationToken cancellationToken = default)
    {
        using (publication)
        {
            if (destination is null) return;
            string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".partial";
            try
            {
                await using (FileStream source = File.OpenRead(publication.Path))
                await using (FileStream output = File.Create(temporary))
                    await source.CopyToAsync(output, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                File.Move(temporary, destination, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }

    private async Task<LcpLicense> ReadLicenseAsync(Book book, CancellationToken cancellationToken)
    {
        await using FileStream source = File.OpenRead(LicensePath(book));
        LcpLicense license = await JsonSerializer.DeserializeAsync(source, LcpJsonContext.Default.LcpLicense, cancellationToken)
            ?? throw new InvalidDataException("The cached LCPL license is invalid.");
        if (license.Id != book.LicenseId || license.Provider != book.Provider)
            throw new InvalidDataException("The cached LCPL license identity has changed.");
        return license;
    }

    public void Dispose()
    {
        if (ownsClient) client.Dispose();
    }
}