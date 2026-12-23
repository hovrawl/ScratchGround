using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Net.Http.Headers;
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
    private const int MaximumMetadataBytes = 256 * 1024;
    private static readonly TimeSpan MetadataTimeout = TimeSpan.FromSeconds(8);

    private static readonly HashSet<string> MetadataMediaTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/opds+json",
        "application/opds-publication+json",
        "application/vnd.opds+json",
        "application/vnd.readium+json"
    };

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
        ? Path.Combine(directory, "covers", name)
        : null;

    private string CachePath(Book book, string extension)
    {
        if (book.Key.Length != 64 || !book.Key.All(Uri.IsHexDigit))
            throw new InvalidDataException("Invalid book cache key.");
        return Path.Combine(directory, book.Key + extension);
    }

    public async Task<Book> ImportAsync(string path, IReadOnlyList<Book> existing,
        CancellationToken cancellationToken = default)
    {
        byte[] bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        return await ImportAsync(Path.GetFileName(path), bytes, existing, cancellationToken);
    }

    /// <summary>Imports a license from its contents, as a browser hands over a picked file.</summary>
    public async Task<Book> ImportAsync(string fileName, byte[] bytes, IReadOnlyList<Book> existing,
        CancellationToken cancellationToken = default)
    {
        LcpLicense license = JsonSerializer.Deserialize(bytes, LcpJsonContext.Default.LcpLicense)
                             ?? throw new InvalidDataException("The selected file is not an LCPL license.");
        if (string.IsNullOrWhiteSpace(license.Id)) throw new InvalidDataException("The LCPL license has no identity.");
        string key =
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(license.Provider + "\n" + license.Id)));
        Book? duplicate = existing.FirstOrDefault(book => book.Key == key);
        if (duplicate is not null) return duplicate;
        string title =
            license.Links
                ?.FirstOrDefault(link => string.Equals(link.Rel, "publication", StringComparison.OrdinalIgnoreCase))
                ?.Title is { } linkTitle &&
            !string.IsNullOrWhiteSpace(linkTitle)
                ? linkTitle.Trim()
                : Path.GetFileNameWithoutExtension(fileName);
        var book = new Book(key, license.Id, license.Provider, title,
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
            using HttpResponseMessage response =
                await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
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

            if (total.HasValue && received != total)
                throw new InvalidDataException("The publication download was incomplete.");
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, PublicationPath(book), overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }

        return await ReadPublicationDetailsAsync(book, cancellationToken);
    }

    /// <summary>
    /// Takes a publication the person downloaded themselves (where a browser may not fetch it from the publisher), checks
    /// it is an EPUB and keeps it as this book's publication.
    /// </summary>
    public async Task<Book> AttachPublicationAsync(Book book, byte[] bytes, CancellationToken cancellationToken = default)
    {
        if (bytes.Length < 4 || bytes[0] != (byte)'P' || bytes[1] != (byte)'K')
            throw new InvalidDataException("The chosen file is not an EPUB publication.");
        Directory.CreateDirectory(directory);
        string temporary = PublicationPath(book) + ".partial";
        try
        {
            await File.WriteAllBytesAsync(temporary, bytes, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, PublicationPath(book), overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }

        return await ReadPublicationDetailsAsync(book, cancellationToken);
    }

    private async Task<Book> ReadPublicationDetailsAsync(Book book, CancellationToken cancellationToken)
    {
        try
        {
            EpubMetadata metadata = await EpubMetadataReader.ReadAsync(PublicationPath(book),
                Path.Combine(directory, "covers"), cancellationToken);
            return book with
            {
                Downloaded = true, Title = metadata.Title ?? book.Title, Publisher = metadata.Publisher,
                Authors = metadata.Authors,
                CoverFileName = metadata.CoverPath is null ? null : Path.GetFileName(metadata.CoverPath),
                PassphraseHint = book.PassphraseHint ?? metadata.PassphraseHint, MetadataWarning = null
            };
        }
        catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException or XmlException
                                              or JsonException)
        {
            return book with
            {
                Downloaded = true, MetadataWarning = "Publication downloaded; metadata is unavailable or encrypted."
            };
        }
    }

    /// <summary>
    /// Deletes what the library keeps for a book: its license, its downloaded publication, its cover, and any half-written
    /// copy. The catalog entry is the caller's to remove.
    /// </summary>
    public void Remove(Book book)
    {
        foreach (string path in new[] { LicensePath(book), PublicationPath(book) })
        {
            foreach (string candidate in new[] { path, path + ".partial" })
            {
                if (File.Exists(candidate)) File.Delete(candidate);
            }
        }

        if (CoverPath(book) is { } cover && File.Exists(cover)) File.Delete(cover);
    }

    /// <summary>The publication's download address from the license, or null when it has none.</summary>
    public async Task<Uri?> PublicationLinkAsync(Book book, CancellationToken cancellationToken = default)
    {
        LcpLicense license = await ReadLicenseAsync(book, cancellationToken);
        string? href = license.Links?.FirstOrDefault(link => link.Rel == "publication")?.Href;
        return Uri.TryCreate(href, UriKind.Absolute, out Uri? uri) && uri.Scheme is "http" or "https" ? uri : null;
    }

    public async Task<Book?> LookupMetadataAsync(Book book, CancellationToken cancellationToken = default)
    {
        LcpLicense license = await ReadLicenseAsync(book, cancellationToken);
        LinkItem? link = license.Links?.FirstOrDefault(item =>
            item.Rel is not null &&
            (item.Rel.Equals("metadata", StringComparison.OrdinalIgnoreCase) ||
             item.Rel.Equals("alternate", StringComparison.OrdinalIgnoreCase) ||
             item.Rel.Equals("publication", StringComparison.OrdinalIgnoreCase)) &&
            IsSupportedMetadataType(item.Type));
        if (link is null) return null;
        if (string.IsNullOrWhiteSpace(link.Href) || link.Href.Contains('{') || link.Href.Contains('}') ||
            !Uri.TryCreate(link.Href, UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("http" or "https"))
            throw new InvalidDataException("The license metadata link must be a non-templated HTTP(S) URL.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(MetadataTimeout);
        using HttpResponseMessage response =
            await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        string? responseType = response.Content.Headers.ContentType?.MediaType;
        if (!IsSupportedMetadataType(responseType))
            throw new InvalidDataException(
                "The metadata response did not use an advertised OPDS or Readium JSON media type.");
        if (response.Content.Headers.ContentLength is > MaximumMetadataBytes)
            throw new InvalidDataException("The metadata response exceeded the size limit.");

        await using Stream source = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var content = new MemoryStream();
        byte[] buffer = new byte[8192];
        int count;
        while ((count = await source.ReadAsync(buffer, timeout.Token)) > 0)
        {
            if (content.Length + count > MaximumMetadataBytes)
                throw new InvalidDataException("The metadata response exceeded the size limit.");
            await content.WriteAsync(buffer.AsMemory(0, count), timeout.Token);
        }

        using JsonDocument document = JsonDocument.Parse(content.ToArray(), new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement metadata = GetMetadataObject(document.RootElement);
        string? title = ReadText(metadata, "title");
        string? publisher = ReadText(metadata, "publisher");
        string? authors = ReadNames(metadata, "author") ?? ReadNames(metadata, "authors");
        if (title is null && publisher is null && authors is null) return null;
        return book with
        {
            Title = title ?? book.Title,
            Publisher = publisher ?? book.Publisher,
            Authors = authors ?? book.Authors,
            MetadataWarning = null
        };
    }

    private static bool IsSupportedMetadataType(string? value)
    {
        return MediaTypeHeaderValue.TryParse(value, out MediaTypeHeaderValue? parsed) &&
               parsed.MediaType is { } mediaType && MetadataMediaTypes.Contains(mediaType);
    }

    private static JsonElement GetMetadataObject(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Object && TryGetProperty(root, "metadata", out JsonElement metadata) &&
            metadata.ValueKind == JsonValueKind.Object)
            return metadata;
        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("publications", out JsonElement publications) &&
            publications.ValueKind == JsonValueKind.Array && publications.GetArrayLength() > 0)
        {
            JsonElement first = publications[0];
            if (first.ValueKind == JsonValueKind.Object)
            {
                if (TryGetProperty(first, "metadata", out metadata) && metadata.ValueKind == JsonValueKind.Object)
                    return metadata;
                return first;
            }
        }

        return root;
    }

    private static string? ReadText(JsonElement element, string propertyName)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !TryGetProperty(element, propertyName, out JsonElement value)) return null;
        if (value.ValueKind == JsonValueKind.String) return NonEmpty(value.GetString());
        if (value.ValueKind == JsonValueKind.Object)
            return value.EnumerateObject().Select(property => property.Value.ValueKind == JsonValueKind.String
                    ? NonEmpty(property.Value.GetString())
                    : null)
                .FirstOrDefault(text => text is not null);
        return null;
    }

    private static string? ReadNames(JsonElement element, string propertyName)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !TryGetProperty(element, propertyName, out JsonElement value)) return null;
        IEnumerable<JsonElement> items = value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : [value];
        string[] names = items.Select(item => item.ValueKind == JsonValueKind.String
                ? NonEmpty(item.GetString())
                : item.ValueKind == JsonValueKind.Object
                    ? ReadText(item, "name")
                    : null)
            .Where(name => name is not null)
            .Select(name => name!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return names.Length == 0 ? null : string.Join(", ", names);
    }

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.TryGetProperty(name, out value)) return true;
        foreach (JsonProperty property in element.EnumerateObject())
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }

        value = default;
        return false;
    }

    private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public async Task<TemporaryPublication> DecryptAsync(Book book, string passphrase,
        CancellationToken cancellationToken = default)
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

    public async Task ExportAsync(TemporaryPublication publication, string? destination,
        CancellationToken cancellationToken = default)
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
        LcpLicense license =
            await JsonSerializer.DeserializeAsync(source, LcpJsonContext.Default.LcpLicense, cancellationToken)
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