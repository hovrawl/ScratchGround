using System.Net;
using System.Text;
using Scratch.Library.Models;
using Scratch.Library.Services;

namespace ScratchGround.Tests;

public sealed class BookMetadataLookupTests : IDisposable
{
    private readonly string root =
        Path.Combine(Path.GetTempPath(), "ScratchLibraryMetadataTests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task ImportUsesPublicationLinkTitleAndMetadataLookupUpdatesOnlyAdvertisedJson()
    {
        int requests = 0;
        using var client = CreateClient((request, _) =>
        {
            requests++;
            Assert.Equal("https://example.test/metadata", request.RequestUri!.ToString());
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"metadata":{"title":"Online title","author":["First","Second"],"publisher":"Online publisher"}}""",
                    Encoding.UTF8, "application/vnd.readium+json")
            };
            return Task.FromResult(response);
        });
        using var workflow = new BookWorkflow(Path.Combine(root, "cache"), client);
        string license = await WriteLicenseAsync("""
                                                 {"id":"book-1","links":[
                                                   {"rel":"publication","href":"https://example.test/book.epub","title":"LCPL title"},
                                                   {"rel":"metadata","href":"https://example.test/metadata","type":"application/vnd.readium+json"}]}
                                                 """);

        var imported = await workflow.ImportAsync(license, []);
        Book? updated = await workflow.LookupMetadataAsync(imported);

        Assert.Equal("LCPL title", imported.Title);
        Assert.NotNull(updated);
        Assert.Equal("Online title", updated.Title);
        Assert.Equal("Online publisher", updated.Publisher);
        Assert.Equal("First, Second", updated.Authors);
        Assert.Equal(1, requests);
        Assert.False(File.Exists(workflow.PublicationPath(imported)));
    }

    [Fact]
    public async Task MissingOrUnsupportedMetadataLinkDoesNotSendNetworkRequest()
    {
        int requests = 0;
        using var client = CreateClient((_, _) =>
        {
            requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });
        using var workflow = new BookWorkflow(Path.Combine(root, "cache"), client);
        string license = await WriteLicenseAsync("""
                                                 {"id":"book-2","links":[
                                                   {"rel":"publication","href":"https://example.test/book.epub"},
                                                   {"rel":"metadata","href":"https://example.test/guess","type":"text/html"}]}
                                                 """);
        var imported = await workflow.ImportAsync(license, []);

        Assert.Null(await workflow.LookupMetadataAsync(imported));
        Assert.Equal(0, requests);
    }

    [Fact]
    public async Task MetadataResponseMustBeBoundedAndHaveAnAdvertisedJsonContentType()
    {
        using var client = CreateClient((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{}", Encoding.UTF8, "text/html")
        }));
        using var workflow = new BookWorkflow(Path.Combine(root, "cache"), client);
        string license = await WriteLicenseAsync("""
                                                 {"id":"book-3","links":[{"rel":"metadata","href":"https://example.test/metadata","type":"application/opds+json"}]}
                                                 """);
        var imported = await workflow.ImportAsync(license, []);

        await Assert.ThrowsAsync<InvalidDataException>(() => workflow.LookupMetadataAsync(imported));
    }

    [Fact]
    public async Task MetadataResponseExceedingTheSizeLimitIsRejected()
    {
        using var client = CreateClient((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new NonSeekableStream(new MemoryStream(new byte[256 * 1024 + 1])))
            {
                Headers = { ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/opds+json") }
            }
        }));
        using var workflow = new BookWorkflow(Path.Combine(root, "cache"), client);
        string license = await WriteLicenseAsync("""
                                                 {"id":"book-oversize","links":[{"rel":"metadata","href":"https://example.test/metadata","type":"application/opds+json"}]}
                                                 """);
        var imported = await workflow.ImportAsync(license, []);

        await Assert.ThrowsAsync<InvalidDataException>(() => workflow.LookupMetadataAsync(imported));
    }

    [Fact]
    public async Task CancellationWhileReadingMetadataStopsTheLookup()
    {
        var readStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var client = CreateClient((_, _) =>
        {
            var content = new StreamContent(new BlockingStream(readStarted));
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/opds+json");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        });
        using var workflow = new BookWorkflow(Path.Combine(root, "cache"), client);
        string license = await WriteLicenseAsync("""
                                                 {"id":"book-stream","links":[{"rel":"metadata","href":"https://example.test/metadata","type":"application/opds+json"}]}
                                                 """);
        var imported = await workflow.ImportAsync(license, []);
        using var cancellation = new CancellationTokenSource();

        Task<Book?> lookup = workflow.LookupMetadataAsync(imported, cancellation.Token);
        await readStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => lookup);
    }

    [Fact]
    public async Task TemplatedMetadataLinkIsRejectedWithoutRequest()
    {
        int requests = 0;
        using var client = CreateClient((_, _) =>
        {
            requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });
        using var workflow = new BookWorkflow(Path.Combine(root, "cache"), client);
        string license = await WriteLicenseAsync("""
                                                 {"id":"book-template","links":[{"rel":"metadata","href":"https://example.test/{id}","type":"application/opds+json"}]}
                                                 """);
        var imported = await workflow.ImportAsync(license, []);

        await Assert.ThrowsAsync<InvalidDataException>(() => workflow.LookupMetadataAsync(imported));
        Assert.Equal(0, requests);
    }

    [Fact]
    public async Task PreCanceledMetadataLookupDoesNotSendRequest()
    {
        int requests = 0;
        using var client = CreateClient((_, _) =>
        {
            requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });
        using var workflow = new BookWorkflow(Path.Combine(root, "cache"), client);
        string license = await WriteLicenseAsync("""
                                                 {"id":"book-4","links":[{"rel":"metadata","href":"https://example.test/metadata","type":"application/opds+json"}]}
                                                 """);
        var imported = await workflow.ImportAsync(license, []);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            workflow.LookupMetadataAsync(imported, cancellation.Token));
        Assert.Equal(0, requests);
    }

    private async Task<string> WriteLicenseAsync(string json)
    {
        Directory.CreateDirectory(root);
        string path = Path.Combine(root, Guid.NewGuid().ToString("N") + ".lcpl");
        await File.WriteAllTextAsync(path, json);
        return path;
    }

    private static HttpClient
        CreateClient(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        new(new DelegateHandler(send));

    private sealed class DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken) => send(request, cancellationToken);
    }

    private sealed class BlockingStream(TaskCompletionSource readStarted) : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            readStarted.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }

    private sealed class NonSeekableStream(Stream inner) : Stream
    {
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.ReadAsync(buffer, cancellationToken);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count,
            CancellationToken cancellationToken) =>
            inner.ReadAsync(buffer, offset, count, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }
}