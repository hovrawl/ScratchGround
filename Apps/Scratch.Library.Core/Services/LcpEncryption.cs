using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Scratch.Library.Models;

namespace Scratch.Library.Services;

/// <summary>
/// Decrypts an EPUB protected with Readium LCP using a configured list of passphrases.
/// </summary>
public sealed class LcpEncryption
{
    private static readonly HttpClient HttpClient = new();
    private readonly string[] passphrases;

    /// <summary>
    /// Creates an LCP decryption service.
    /// </summary>
    /// <param name="passphrases">Passphrases to try in order.</param>
    public LcpEncryption(IEnumerable<string> passphrases)
    {
        ArgumentNullException.ThrowIfNull(passphrases);
        this.passphrases = passphrases
            .Where(passphrase => !string.IsNullOrWhiteSpace(passphrase))
            .ToArray();
    }

    /// <summary>
    /// Decrypts the EPUB identified by <paramref name="fileName"/> and writes a sibling
    /// file with the <c>.decrypted.epub</c> suffix.
    /// </summary>
    /// <returns>The full path of the decrypted EPUB.</returns>
    public string Decrypt(string fileName)
        => DecryptAsync(fileName).GetAwaiter().GetResult();

    /// <summary>
    /// Decrypts a locally available LCP-protected EPUB without downloading it.
    /// </summary>
    public async Task<string> DecryptAsync(string fileName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        string inputPath = Path.GetFullPath(fileName);
        if (!File.Exists(inputPath))
            throw new FileNotFoundException("The encrypted EPUB was not found.", inputPath);

        byte[] encryptedEpub = await File.ReadAllBytesAsync(inputPath, cancellationToken);
        LcpLicense license = ReadEmbeddedLicense(encryptedEpub);
        byte[] contentKey = Unlock(license);
        byte[] decryptedEpub = LcpDecryptor.DecryptEpub(encryptedEpub, contentKey);

        string outputPath = Path.Combine(
            Path.GetDirectoryName(inputPath) ?? AppContext.BaseDirectory,
            $"{Path.GetFileNameWithoutExtension(inputPath)}.decrypted.epub");
        await File.WriteAllBytesAsync(outputPath, decryptedEpub, cancellationToken);
        return outputPath;
    }

    /// <summary>
    /// Reads a standalone LCPL file so the download step can run independently from decryption.
    /// </summary>
    public static async Task<LcpLicense> ReadLicenseAsync(string fileName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        await using FileStream stream = File.OpenRead(Path.GetFullPath(fileName));
        LcpLicense? license = await JsonSerializer.DeserializeAsync(
            stream, LcpJsonContext.Default.LcpLicense, cancellationToken);
        return license ?? throw new InvalidOperationException("The LCPL file is invalid.");
    }

    /// <summary>
    /// Downloads an LCP publication referenced by an LCPL file, reporting byte progress when known.
    /// </summary>
    public static async Task<string> DownloadPublicationAsync(
        LcpLicense license,
        string destinationDirectory,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(license);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);

        string? href = license.Links?
            .FirstOrDefault(link => link.Rel.Equals("publication", StringComparison.OrdinalIgnoreCase))?.Href
            ?? license.Links?
                .FirstOrDefault(link => link.Type.Contains("epub", StringComparison.OrdinalIgnoreCase))?.Href;
        if (string.IsNullOrWhiteSpace(href) ||
            !Uri.TryCreate(href, UriKind.Absolute, out Uri? publicationUri) ||
            (publicationUri.Scheme != Uri.UriSchemeHttp && publicationUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("The LCPL file does not contain a usable publication download link.");
        }

        Directory.CreateDirectory(destinationDirectory);
        string fileName = Path.GetFileName(publicationUri.LocalPath);
        if (string.IsNullOrWhiteSpace(fileName) || !fileName.EndsWith(".epub", StringComparison.OrdinalIgnoreCase))
            fileName = $"{license.Id}.epub";
        string destinationPath = Path.Combine(destinationDirectory, fileName);

        using HttpResponseMessage response = await HttpClient.GetAsync(
            publicationUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        long? contentLength = response.Content.Headers.ContentLength;
        await using Stream input = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using FileStream output = File.Create(destinationPath);
        byte[] buffer = new byte[81920];
        long totalRead = 0;
        int bytesRead;
        while ((bytesRead = await input.ReadAsync(buffer, cancellationToken)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
            totalRead += bytesRead;
            if (contentLength is > 0)
                progress?.Report((double)totalRead / contentLength.Value);
        }

        progress?.Report(1);
        return destinationPath;
    }

    /// <summary>
    /// Stores the LCPL document in an encrypted EPUB so the archive remains self-contained.
    /// </summary>
    public static async Task EmbedLicenseAsync(
        string epubPath,
        string licensePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(epubPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(licensePath);

        string licenseJson = await File.ReadAllTextAsync(licensePath, cancellationToken);
        using var archive = ZipFile.Open(epubPath, ZipArchiveMode.Update);
        archive.GetEntry("META-INF/license.lcpl")?.Delete();
        ZipArchiveEntry licenseEntry = archive.CreateEntry("META-INF/license.lcpl", CompressionLevel.Optimal);
        await using StreamWriter writer = new(licenseEntry.Open());
        await writer.WriteAsync(licenseJson);
    }

    private byte[] Unlock(LcpLicense license)
    {
        if (passphrases.Length == 0)
            throw new CryptographicException("No passphrases were configured.");

        string lastError = "no passphrase matched the license";
        foreach (string passphrase in passphrases)
        {
            try
            {
                return LcpDecryptor.Unlock(license, passphrase);
            }
            catch (CryptographicException exception)
            {
                lastError = exception.Message;
            }
        }

        throw new CryptographicException($"None of the configured passphrases worked: {lastError}");
    }

    private static LcpLicense ReadEmbeddedLicense(byte[] epub)
    {
        using var input = new MemoryStream(epub);
        using var archive = new ZipArchive(input, ZipArchiveMode.Read);
        ZipArchiveEntry? licenseEntry = archive.GetEntry("META-INF/license.lcpl")
            ?? archive.GetEntry("license.lcpl");
        if (licenseEntry == null)
            throw new InvalidOperationException(
                "The EPUB does not contain META-INF/license.lcpl or license.lcpl.");

        using Stream stream = licenseEntry.Open();
        LcpLicense? license = JsonSerializer.Deserialize(stream, LcpJsonContext.Default.LcpLicense);
        return license ?? throw new InvalidOperationException("The embedded LCPL is invalid.");
    }
}