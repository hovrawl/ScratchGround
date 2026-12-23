using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using Scratch.Library.Models;

namespace Scratch.Library.Services;

public sealed record EpubMetadata(
    string? Title,
    string? Publisher,
    string? Authors,
    string? CoverPath,
    bool IsLcpProtected,
    string? PassphraseHint);

public static class EpubMetadataReader
{
    private static readonly XNamespace ContainerNamespace = "urn:oasis:names:tc:opendocument:xmlns:container";
    private static readonly XNamespace OpfNamespace = "http://www.idpf.org/2007/opf";
    private static readonly XNamespace DublinCoreNamespace = "http://purl.org/dc/elements/1.1/";

    public static async Task<EpubMetadata> ReadAsync(
        string epubPath,
        string coverDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(epubPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(coverDirectory);

        using var archive = ZipFile.OpenRead(epubPath);
        ZipArchiveEntry containerEntry = archive.GetEntry("META-INF/container.xml")
            ?? throw new InvalidOperationException("The EPUB does not contain META-INF/container.xml.");

        XDocument container = await LoadXmlAsync(containerEntry, cancellationToken);
        string opfPath = container
            .Descendants(ContainerNamespace + "rootfile")
            .Select(element => (string?)element.Attribute("full-path"))
            .FirstOrDefault(path => !string.IsNullOrWhiteSpace(path))
            ?? throw new InvalidOperationException("The EPUB container does not identify a package document.");

        ZipArchiveEntry packageEntry = archive.GetEntry(opfPath)
            ?? throw new InvalidOperationException("The EPUB package document was not found.");
        XDocument package = await LoadXmlAsync(packageEntry, cancellationToken);

        string? title = FirstElementValue(package, DublinCoreNamespace + "title");
        string? publisher = FirstElementValue(package, DublinCoreNamespace + "publisher");
        string? authors = string.Join(", ", package.Descendants(DublinCoreNamespace + "creator")
            .Select(element => element.Value.Trim())
            .Where(value => value.Length > 0));

        ZipArchiveEntry? coverEntry = FindCoverEntry(archive, package, opfPath);
        string? coverPath = null;
        if (coverEntry is not null)
        {
            Directory.CreateDirectory(coverDirectory);
            string extension = Path.GetExtension(coverEntry.Name);
            string coverFileName = $"{Path.GetFileNameWithoutExtension(epubPath)}.cover{extension}";
            coverPath = Path.Combine(coverDirectory, coverFileName);
            await using Stream source = coverEntry.Open();
            await using FileStream destination = File.Create(coverPath);
            await source.CopyToAsync(destination, cancellationToken);
        }

        ZipArchiveEntry? licenseEntry = archive.GetEntry("META-INF/license.lcpl") ?? archive.GetEntry("license.lcpl");
        LcpLicense? license = licenseEntry is null ? null : await ReadLicenseAsync(licenseEntry, cancellationToken);
        return new EpubMetadata(
            title,
            publisher,
            authors.Length == 0 ? null : authors,
            coverPath,
            license is not null,
            license?.Encryption?.UserKey?.TextHint);
    }

    private static async Task<XDocument> LoadXmlAsync(ZipArchiveEntry entry, CancellationToken cancellationToken)
    {
        await using Stream stream = entry.Open();
        return await XDocument.LoadAsync(stream, LoadOptions.None, cancellationToken);
    }

    private static async Task<LcpLicense?> ReadLicenseAsync(ZipArchiveEntry entry, CancellationToken cancellationToken)
    {
        await using Stream stream = entry.Open();
        return await JsonSerializer.DeserializeAsync(stream, LcpJsonContext.Default.LcpLicense, cancellationToken);
    }

    private static ZipArchiveEntry? FindCoverEntry(ZipArchive archive, XDocument package, string opfPath)
    {
        XElement? coverItem = package.Descendants(OpfNamespace + "item")
            .FirstOrDefault(item => ((string?)item.Attribute("properties"))?
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Contains("cover-image", StringComparer.Ordinal) == true);

        if (coverItem is null)
        {
            string? coverId = package.Descendants(OpfNamespace + "meta")
                .FirstOrDefault(meta => string.Equals((string?)meta.Attribute("name"), "cover", StringComparison.OrdinalIgnoreCase))?
                .Attribute("content")?.Value;
            if (!string.IsNullOrWhiteSpace(coverId))
                coverItem = package.Descendants(OpfNamespace + "item")
                    .FirstOrDefault(item => string.Equals((string?)item.Attribute("id"), coverId, StringComparison.Ordinal));
        }

        string? href = coverItem?.Attribute("href")?.Value;
        if (string.IsNullOrWhiteSpace(href))
            return null;

        string opfDirectory = Path.GetDirectoryName(opfPath)?.Replace('\\', '/') ?? "";
        string entryPath = string.IsNullOrEmpty(opfDirectory) ? href : $"{opfDirectory}/{href}";
        return archive.GetEntry(entryPath);
    }

    private static string? FirstElementValue(XDocument document, XName name) =>
        document.Descendants(name)
            .Select(element => element.Value.Trim())
            .FirstOrDefault(value => value.Length > 0);
}
