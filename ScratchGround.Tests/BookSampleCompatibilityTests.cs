using System.Security.Cryptography;
using Scratch.Library.Services;

namespace ScratchGround.Tests;

public sealed class BookSampleFactAttribute : FactAttribute
{
    public BookSampleFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SCRATCH_LIBRARY_SAMPLE")))
            Skip = "Set SCRATCH_LIBRARY_SAMPLE to an LCPL license to import and download its publication without decrypting.";
    }
}

public sealed class BookSampleCompatibilityTests
{
    [BookSampleFact]
    public async Task SuppliedLicenseImportsAndDownloadsWithoutChangingOriginalOrRequiringPassphrase()
    {
        string source = Environment.GetEnvironmentVariable("SCRATCH_LIBRARY_SAMPLE")!;
        byte[] before = SHA256.HashData(await File.ReadAllBytesAsync(source));
        string cache = Path.Combine(Path.GetTempPath(), "ScratchLibrarySample", Guid.NewGuid().ToString("N"));
        try
        {
            using var workflow = new BookWorkflow(cache);
            var book = await workflow.ImportAsync(source, []);
            Assert.False(string.IsNullOrWhiteSpace(book.PassphraseHint));
            var downloaded = await workflow.DownloadAsync(book);
            Assert.True(downloaded.Downloaded);
            Assert.True(new FileInfo(workflow.PublicationPath(downloaded)).Length > 0);
            Assert.Equal(before, SHA256.HashData(await File.ReadAllBytesAsync(source)));
            Assert.Empty(Directory.GetFiles(cache, "*.plaintext.epub"));
        }
        finally
        {
            if (Directory.Exists(cache)) Directory.Delete(cache, true);
        }
    }
}