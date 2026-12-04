using System.Net;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Scratch.Library.Models;
using Scratch.Library.Services;

namespace ScratchGround.Tests;

public sealed class BookWorkflowTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ScratchLibraryTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task ImportCopiesLicenseDeduplicatesAndSurvivesReload()
    {
        Directory.CreateDirectory(root);
        string license = Path.Combine(root, "sample.lcpl");
        await File.WriteAllTextAsync(license, """{"id":"book-1","provider":"Publisher","links":[{"rel":"publication","href":"https://example.test/book.epub"}]}""");
        using var workflow = new BookWorkflow(Path.Combine(root, "cache"));
        var book = await workflow.ImportAsync(license, []);
        Assert.NotEqual(license, workflow.LicensePath(book));
        Assert.True(File.Exists(workflow.LicensePath(book)));
        Assert.Equal(book, await workflow.ImportAsync(license, [book]));
        var store = new BookLibraryStore(Path.Combine(root, "cache"));
        await store.SaveBooksAsync([book]);
        Assert.Equal(book, Assert.Single(await store.LoadBooksAsync()));
    }

    [Fact]
    public async Task InvalidLicenseIsNotImported()
    {
        Directory.CreateDirectory(root);
        string license = Path.Combine(root, "bad.lcpl");
        await File.WriteAllTextAsync(license, "{}");
        using var workflow = new BookWorkflow(Path.Combine(root, "cache"));
        await Assert.ThrowsAsync<InvalidDataException>(() => workflow.ImportAsync(license, []));
    }

    [Fact]
    public async Task FailedDownloadLeavesNoPublishedOrPartialFile()
    {
        Directory.CreateDirectory(root);
        string license = Path.Combine(root, "sample.lcpl");
        await File.WriteAllTextAsync(license, """{"id":"book-1","links":[{"rel":"publication","href":"https://example.test/book.epub"}]}""");
        using var client = new HttpClient(new Handler());
        using var workflow = new BookWorkflow(Path.Combine(root, "cache"), client);
        var book = await workflow.ImportAsync(license, []);
        await Assert.ThrowsAsync<HttpRequestException>(() => workflow.DownloadAsync(book));
        Assert.False(File.Exists(workflow.PublicationPath(book)));
        Assert.Empty(Directory.GetFiles(Path.Combine(root, "cache"), "*.partial", SearchOption.AllDirectories));
        Assert.True(File.Exists(workflow.LicensePath(book)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DownloadReportsStreamedProgress(bool knownLength)
    {
        byte[] bytes = CreateEpub();
        using var client = CreateClient(bytes, knownLength);
        using var workflow = new BookWorkflow(Path.Combine(root, "cache"), client);
        Book book = await ImportAsync(workflow);
        var updates = new List<DownloadProgress>();

        Book downloaded = await workflow.DownloadAsync(book, new InlineProgress(updates.Add));

        Assert.True(downloaded.Downloaded);
        Assert.True(updates.Count > 2);
        Assert.Equal(0, updates[0].ReceivedBytes);
        Assert.Equal(bytes.Length, updates[^1].ReceivedBytes);
        Assert.All(updates, update => Assert.Equal(knownLength ? (long?)bytes.Length : null, update.TotalBytes));
        Assert.True(updates.Zip(updates.Skip(1)).All(pair => pair.First.ReceivedBytes < pair.Second.ReceivedBytes));
        if (knownLength) Assert.Equal(1d, updates[^1].Fraction);
        else Assert.All(updates, update => Assert.Null(update.Fraction));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(workflow.PublicationPath(book)));
        AssertNoPartialFiles();
    }

    [Fact]
    public async Task CancellationMidDownloadPreservesLicenseAndAllowsRetry()
    {
        byte[] bytes = CreateEpub();
        using var client = CreateClient(bytes);
        using var workflow = new BookWorkflow(Path.Combine(root, "cache"), client);
        Book book = await ImportAsync(workflow);
        byte[] license = await File.ReadAllBytesAsync(workflow.LicensePath(book));
        using var cancellation = new CancellationTokenSource();
        long received = 0;
        var progress = new InlineProgress(update =>
        {
            received = update.ReceivedBytes;
            if (received > 0) cancellation.Cancel();
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => workflow.DownloadAsync(book, progress, cancellation.Token));

        Assert.InRange(received, 1, bytes.Length - 1);
        Assert.False(File.Exists(workflow.PublicationPath(book)));
        Assert.Equal(license, await File.ReadAllBytesAsync(workflow.LicensePath(book)));
        AssertNoPartialFiles();
        Book retried = await workflow.DownloadAsync(book);
        Assert.True(retried.Downloaded);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(workflow.PublicationPath(book)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("relative/book.epub")]
    [InlineData("not a URI")]
    [InlineData("file:///C:/book.epub")]
    [InlineData("ftp://example.test/book.epub")]
    public async Task UnsupportedPublicationLinkDoesNotSendRequest(string? href)
    {
        int requests = 0;
        using var client = new HttpClient(new DelegateHandler(() =>
        {
            requests++;
            return new HttpResponseMessage(HttpStatusCode.OK);
        }));
        using var workflow = new BookWorkflow(Path.Combine(root, "cache"), client);
        Book book = await ImportAsync(workflow, href);

        await Assert.ThrowsAsync<InvalidDataException>(() => workflow.DownloadAsync(book));

        Assert.Equal(0, requests);
        Assert.True(File.Exists(workflow.LicensePath(book)));
        Assert.False(File.Exists(workflow.PublicationPath(book)));
        AssertNoPartialFiles();
    }

    [Fact]
    public async Task IncompleteDownloadDoesNotReplaceExistingPublication()
    {
        byte[] bytes = CreateEpub();
        using var client = CreateClient(bytes, declaredLength: bytes.Length + 1);
        using var workflow = new BookWorkflow(Path.Combine(root, "cache"), client);
        Book book = await ImportAsync(workflow);
        byte[] original = [1, 2, 3];
        await File.WriteAllBytesAsync(workflow.PublicationPath(book), original);

        await Assert.ThrowsAsync<InvalidDataException>(() => workflow.DownloadAsync(book));

        Assert.Equal(original, await File.ReadAllBytesAsync(workflow.PublicationPath(book)));
        Assert.True(File.Exists(workflow.LicensePath(book)));
        AssertNoPartialFiles();
    }

    [Fact]
    public async Task DownloadExtractsSyntheticMetadataAndCover()
    {
        using var client = CreateClient(CreateEpub());
        using var workflow = new BookWorkflow(Path.Combine(root, "cache"), client);
        Book imported = await ImportAsync(workflow);

        Book book = await workflow.DownloadAsync(imported);

        Assert.Equal("Synthetic title", book.Title);
        Assert.Equal("Synthetic publisher", book.Publisher);
        Assert.Equal("First Author, Second Author", book.Authors);
        Assert.Null(book.MetadataWarning);
        Assert.True(book.Downloaded);
        Assert.Equal(new byte[] { 137, 80, 78, 71 }, await File.ReadAllBytesAsync(workflow.CoverPath(book)!));
    }

    [Fact]
    public async Task WrongPassphraseLeavesNoPlaintextAndCorrectPassphraseDecrypts()
    {
        const string passphrase = "synthetic secret";
        byte[] userKey = SHA256.HashData(Encoding.UTF8.GetBytes(passphrase));
        byte[] contentKey = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();
        string license = JsonSerializer.Serialize(new
        {
            id = "book-1",
            encryption = new
            {
                profile = "http://readium.org/lcp/basic-profile",
                user_key = new { key_check = Convert.ToBase64String(Encrypt(Encoding.ASCII.GetBytes("book-1"), userKey)) },
                content_key = new { encrypted_value = Convert.ToBase64String(Encrypt(contentKey, userKey)) }
            }
        });
        Directory.CreateDirectory(root);
        string source = Path.Combine(root, "encrypted.lcpl");
        await File.WriteAllTextAsync(source, license);
        using var workflow = new BookWorkflow(Path.Combine(root, "cache"));
        Book book = await workflow.ImportAsync(source, []);
        const string chapter = "<html><body>Synthetic plaintext</body></html>";
        byte[] encrypted = CreateArchive(new Dictionary<string, byte[]>
        {
            ["mimetype"] = Encoding.ASCII.GetBytes("application/epub+zip"),
            ["OPS/chapter.xhtml"] = Encrypt(Encoding.UTF8.GetBytes(chapter), contentKey),
            ["META-INF/license.lcpl"] = Encoding.UTF8.GetBytes(license),
            ["META-INF/encryption.xml"] = Encoding.UTF8.GetBytes("""
                <encryption xmlns="urn:oasis:names:tc:opendocument:xmlns:container" xmlns:enc="http://www.w3.org/2001/04/xmlenc#" xmlns:ds="http://www.w3.org/2000/09/xmldsig#">
                  <enc:EncryptedData>
                    <enc:EncryptionMethod Algorithm="http://www.w3.org/2001/04/xmlenc#aes256-cbc" />
                    <ds:KeyInfo><ds:RetrievalMethod Type="http://readium.org/2014/01/lcp#EncryptedContentKey" /></ds:KeyInfo>
                    <enc:CipherData><enc:CipherReference URI="OPS/chapter.xhtml" /></enc:CipherData>
                  </enc:EncryptedData>
                </encryption>
                """)
        });
        await File.WriteAllBytesAsync(workflow.PublicationPath(book), encrypted);

        await Assert.ThrowsAsync<CryptographicException>(() => workflow.DecryptAsync(book, "wrong secret"));
        Assert.Empty(Directory.GetFiles(root, "*.plaintext.epub", SearchOption.AllDirectories));

        string plaintextPath;
        using (TemporaryPublication publication = await workflow.DecryptAsync(book, passphrase))
        {
            plaintextPath = publication.Path;
            using ZipArchive archive = ZipFile.OpenRead(plaintextPath);
            Assert.Null(archive.GetEntry("META-INF/encryption.xml"));
            Assert.Null(archive.GetEntry("META-INF/license.lcpl"));
            using var reader = new StreamReader(archive.GetEntry("OPS/chapter.xhtml")!.Open());
            Assert.Equal(chapter, await reader.ReadToEndAsync());
        }
        Assert.False(File.Exists(plaintextPath));
        Assert.Equal(encrypted, await File.ReadAllBytesAsync(workflow.PublicationPath(book)));
        Assert.Equal(license, await File.ReadAllTextAsync(workflow.LicensePath(book)));
    }

    [Theory]
    [InlineData("success")]
    [InlineData("dialog-cancel")]
    [InlineData("token-cancel")]
    [InlineData("failure")]
    public async Task ExportAlwaysRemovesTemporaryPlaintext(string outcome)
    {
        Directory.CreateDirectory(root);
        string plaintext = Path.Combine(root, "temporary.plaintext.epub");
        byte[] bytes = CreateEpub();
        await File.WriteAllBytesAsync(plaintext, bytes);
        string destination = Path.Combine(root, "export.epub");
        byte[] original = [4, 5, 6];
        await File.WriteAllBytesAsync(destination, original);
        using var workflow = new BookWorkflow(Path.Combine(root, "cache"));
        var publication = new TemporaryPublication(plaintext);
        using var cancellation = new CancellationTokenSource();
        if (outcome == "token-cancel") cancellation.Cancel();

        if (outcome == "failure")
        {
            destination = Path.Combine(root, "missing", "export.epub");
            await Assert.ThrowsAsync<DirectoryNotFoundException>(() => workflow.ExportAsync(publication, destination));
        }
        else if (outcome == "token-cancel")
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => workflow.ExportAsync(publication, destination, cancellation.Token));
        else
            await workflow.ExportAsync(publication, outcome == "dialog-cancel" ? null : destination);

        Assert.False(File.Exists(plaintext));
        AssertNoPartialFiles();
        if (outcome == "success") Assert.Equal(bytes, await File.ReadAllBytesAsync(destination));
        else Assert.Equal(original, await File.ReadAllBytesAsync(Path.Combine(root, "export.epub")));
    }

    [Fact]
    public async Task CanceledCatalogReplacementPreservesExistingCatalog()
    {
        string cache = Path.Combine(root, "cache");
        using var workflow = new BookWorkflow(cache);
        Book book = await ImportAsync(workflow);
        var store = new BookLibraryStore(cache);
        await store.SaveBooksAsync([book]);
        string catalog = Path.Combine(cache, "lcpl-books-v1.json");
        byte[] original = await File.ReadAllBytesAsync(catalog);
        using var cancellation = new CancellationTokenSource();

        IEnumerable<Book> Replacement()
        {
            yield return book with { Title = "Replacement" };
            cancellation.Cancel();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.SaveBooksAsync(Replacement(), cancellation.Token));

        Assert.Equal(original, await File.ReadAllBytesAsync(catalog));
        Assert.Equal(book, Assert.Single(await store.LoadBooksAsync()));
        AssertNoPartialFiles();
    }

    private async Task<Book> ImportAsync(BookWorkflow workflow, string? href = "https://example.test/book.epub")
    {
        Directory.CreateDirectory(root);
        string path = Path.Combine(root, "sample.lcpl");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new
        {
            id = "book-1", links = new[] { new { rel = "publication", href } }
        }));
        return await workflow.ImportAsync(path, []);
    }

    private void AssertNoPartialFiles() =>
        Assert.Empty(Directory.GetFiles(root, "*.partial", SearchOption.AllDirectories));

    private static HttpClient CreateClient(byte[] bytes, bool knownLength = true, long? declaredLength = null) =>
        new(new DelegateHandler(() =>
        {
            var content = new StreamContent(new ChunkedStream(bytes));
            if (knownLength) content.Headers.ContentLength = declaredLength ?? bytes.Length;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        }));

    private static byte[] CreateEpub() => CreateArchive(new Dictionary<string, byte[]>
    {
        ["mimetype"] = Encoding.ASCII.GetBytes("application/epub+zip"),
        ["META-INF/container.xml"] = Encoding.UTF8.GetBytes("""
            <container xmlns="urn:oasis:names:tc:opendocument:xmlns:container">
              <rootfiles><rootfile full-path="OPS/package.opf" /></rootfiles>
            </container>
            """),
        ["OPS/package.opf"] = Encoding.UTF8.GetBytes("""
            <package xmlns="http://www.idpf.org/2007/opf" xmlns:dc="http://purl.org/dc/elements/1.1/">
              <metadata><dc:title> Synthetic title </dc:title><dc:publisher>Synthetic publisher</dc:publisher>
                <dc:creator>First Author</dc:creator><dc:creator>Second Author</dc:creator></metadata>
              <manifest><item id="cover" href="cover.png" properties="cover-image" media-type="image/png" /></manifest>
            </package>
            """),
        ["OPS/cover.png"] = [137, 80, 78, 71]
    });

    private static byte[] CreateArchive(Dictionary<string, byte[]> entries)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, bytes) in entries)
            {
                using Stream stream = archive.CreateEntry(name).Open();
                stream.Write(bytes);
            }
        return output.ToArray();
    }

    private static byte[] Encrypt(byte[] plaintext, byte[] key)
    {
        using Aes aes = Aes.Create();
        aes.Key = key;
        aes.IV = Enumerable.Range(0, 16).Select(value => (byte)value).ToArray();
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        using ICryptoTransform encryptor = aes.CreateEncryptor();
        return aes.IV.Concat(encryptor.TransformFinalBlock(plaintext, 0, plaintext.Length)).ToArray();
    }

    private sealed class InlineProgress(Action<DownloadProgress> report) : IProgress<DownloadProgress>
    {
        public void Report(DownloadProgress value) => report(value);
    }

    private sealed class DelegateHandler(Func<HttpResponseMessage> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(response());
    }

    private sealed class ChunkedStream(byte[] bytes) : Stream
    {
        private int position;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => position; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count)
        {
            int length = Math.Min(Math.Min(count, 37), bytes.Length - position);
            bytes.AsSpan(position, length).CopyTo(buffer.AsSpan(offset, length));
            position += length;
            return length;
        }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int length = Math.Min(Math.Min(buffer.Length, 37), bytes.Length - position);
            bytes.AsMemory(position, length).CopyTo(buffer);
            position += length;
            return ValueTask.FromResult(length);
        }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class Handler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("unavailable", Encoding.UTF8) });
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }
}