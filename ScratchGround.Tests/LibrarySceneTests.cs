using System.Net;
using System.Security.Cryptography;
using Scratch.Library;
using Scratch.Library.Models;
using Scratch.Library.Services;
using ScratchGround;

namespace ScratchGround.Tests;

// The library's shared scene (Apps/Scratch.Library.Core), as both the Windows window and the browser canvas run it.
public sealed class LibrarySceneTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "scratch-library-scene-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }

    [Theory]
    [InlineData(1120, 720, false)]
    [InlineData(1280, 800, false)]
    [InlineData(1180, 820, false)]
    [InlineData(844, 390, false)]
    [InlineData(820, 1180, true)]
    [InlineData(390, 844, true)]
    [InlineData(320, 640, true)]
    public void BothLayoutsFitEverySizeWithoutOverflow(float width, float height, bool vertical)
    {
        using var scene = new LibraryScene(new FakePlatform(), directory);
        Book longTitle = new(new string('d', 64), "long", "Provider",
            "An Extraordinarily Long Title About Lighthouses, Harbours and Everything Between Them",
            Publisher: "A Publisher With A Rather Long Name", Authors: "Somebody Withaverylongname, Another Author");
        scene.SetBooks([.. SampleBooks.Create(), longTitle], longTitle.Key);

        ElementFrame frame = Arrange(scene, width, height);

        Assert.Equal(vertical, frame.Elements.Any(element => element.Id == "chips"));
        Assert.Equal(!vertical, frame.Elements.Any(element => element.Id == "sidebar"));
        Assert.True(frame.FindOverflow().Count == 0, string.Join("\n", frame.FindOverflow().Select(o => $"{o.Grade} {o.Axis} {o.Amount} {o.Container?.Path} :: {string.Join(", ", o.Elements.Select(e => e.Path))}")));
        foreach (ArrangedElement element in frame.Elements.Where(element => element.Options.Interaction is not null &&
                                                                            element.Id is not "group-all" && !element.Path.Contains("chips")))
        {
            Assert.True(element.Bounds.X >= 0 && element.Bounds.Right <= width + 0.5f, element.Path);
        }
    }

    [Fact]
    public void PhoneShowsOneColumnAndIPadPortraitTwo()
    {
        using var scene = new LibraryScene(new FakePlatform(), directory);
        scene.SetBooks(SampleBooks.Create());

        ElementFrame phone = Arrange(scene, 390, 844);
        Assert.Equal(1, Cards(phone, "row-0"));
        Assert.Equal(2, Cards(Arrange(scene, 820, 1180), "row-0"));
        Assert.Equal(3, Cards(Arrange(scene, 1280, 800), "row-0"));
    }

    [Fact]
    public async Task SampleBooksAddAndRemoveThroughTheStore()
    {
        var platform = new FakePlatform();
        using var scene = new LibraryScene(platform, directory);
        scene.Started();
        Drain(scene);
        Assert.Contains(Arrange(scene, 390, 844).Elements, element => element.Options.Interaction?.Action == "add-samples");

        scene.Activate("add-samples");
        Drain(scene);

        Assert.Equal(9, scene.Books.Count);
        Assert.Equal(9, (await new BookLibraryStore(directory).LoadBooksAsync()).Count);
        Assert.True(platform.Saves > 0);
        Assert.Contains(scene.NoticeTexts, text => text.Contains("sample books", StringComparison.Ordinal));
        Assert.DoesNotContain(Arrange(scene, 1120, 720).Elements, element => element.Id == "download");

        scene.Activate("remove-samples");
        Drain(scene);
        Assert.Empty(scene.Books);
    }

    [Fact]
    public void GroupDialogTakesTypedTextAndSavesTheGroup()
    {
        using var scene = new LibraryScene(new FakePlatform(), directory);
        Book book = SampleBooks.Create()[1];
        scene.SetBooks([book], book.Key);

        scene.Activate("set-group:" + book.Key);
        Assert.True(scene.IsTextEditorFocused);
        ElementFrame open = Arrange(scene, 390, 844, bottomInset: 300);
        ArrangedElement card = Assert.Single(open.Elements, element => element.Path.EndsWith("/n4:card", StringComparison.Ordinal) && element.Path.Contains("dialog"));
        Assert.True(card.Bounds.Bottom <= 844 - 300, "The dialog sits above the on-screen keyboard.");

        scene.HandleInput(new UiInputEvent(UiInputKind.Text, null, null, null, 0, 0, 1, Text: "Weekenx"));
        scene.HandleInput(new UiInputEvent(UiInputKind.KeyDown, null, null, UiKey.Backspace, 0, 0, 1));
        scene.HandleInput(new UiInputEvent(UiInputKind.Text, null, null, null, 0, 0, 1, Text: "d"));
        scene.HandleInput(new UiInputEvent(UiInputKind.KeyDown, null, null, UiKey.Enter, 0, 0, 1));
        Drain(scene);

        Assert.False(scene.IsTextEditorFocused);
        Assert.Equal("Weekend", scene.Books.Single().ManualGroup);
        Assert.Contains(Arrange(scene, 1120, 720).Elements, element => element.Id == "group-manual:Weekend");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UnlockIsOfferedOnlyWherePlatformAllowsIt(bool canExport)
    {
        using var scene = new LibraryScene(new FakePlatform { CanExport = canExport }, directory);
        Book book = new(new string('a', 64), "fixture", "Provider", "Downloaded title", Downloaded: true);
        scene.SetBooks([book], book.Key);

        Assert.Equal(canExport, Arrange(scene, 1120, 720).Elements.Any(element => element.Id == "decrypt"));
        scene.Activate("decrypt:" + book.Key);
        Assert.Equal(canExport, scene.IsTextEditorFocused);
    }

    [Fact]
    public async Task RefusedDownloadOffersTheLinkAndAddingTheFileByHand()
    {
        var platform = new FakePlatform();
        using var client = new HttpClient(new FailingHandler());
        using var scene = new LibraryScene(platform, directory, client);
        using var workflow = new BookWorkflow(directory, client);
        Book book = await workflow.ImportAsync("fixture.lcpl", License("https://example.com/book.epub"), []);
        scene.SetBooks([book], book.Key);

        scene.Activate("download:" + book.Key);
        Drain(scene);

        Assert.Contains(scene.NoticeTexts, text => text.Contains("Open its link", StringComparison.Ordinal));
        ElementFrame frame = Arrange(scene, 1120, 720);
        Assert.Contains(frame.Elements, element => element.Id == "open-link");
        Assert.Contains(frame.Elements, element => element.Id == "attach");
        scene.Activate("open-link:" + book.Key);
        Assert.Equal(new Uri("https://example.com/book.epub"), platform.OpenedLink);

        platform.NextPick = new PickedFile("book.epub", MinimalEpub());
        scene.Activate("attach:" + book.Key);
        Drain(scene);
        Assert.True(scene.Books.Single().Downloaded);
        Assert.DoesNotContain(Arrange(scene, 1120, 720).Elements, element => element.Id == "open-link");
    }

    [Fact]
    public async Task RemovingABookDeletesItsLicensePublicationAndCover()
    {
        var platform = new FakePlatform();
        using var workflow = new BookWorkflow(directory);
        Book book = await workflow.ImportAsync("fixture.lcpl", License("https://example.com/book.epub"), []);
        await File.WriteAllBytesAsync(workflow.PublicationPath(book), MinimalEpub());
        Directory.CreateDirectory(Path.Combine(directory, "covers"));
        book = book with { Downloaded = true, CoverFileName = book.Key + ".cover.png" };
        await File.WriteAllBytesAsync(workflow.CoverPath(book)!, [1, 2, 3]);
        Book sample = SampleBooks.Create()[0];
        await new BookLibraryStore(directory).SaveBooksAsync([book, sample]);

        using var scene = new LibraryScene(platform, directory);
        scene.Started();
        Drain(scene);
        Assert.Contains(Arrange(scene, 390, 844).Elements, element => element.Id == "remove");

        scene.Activate("remove:" + book.Key);
        Assert.False(scene.IsTextEditorFocused);
        ElementFrame confirm = Arrange(scene, 390, 844);
        Assert.Contains(confirm.Elements, element => element.Options.Text?.Content.Contains("downloaded EPUB", StringComparison.Ordinal) == true);
        scene.HandleInput(new UiInputEvent(UiInputKind.Text, null, null, null, 0, 0, 1, Text: "x"));
        scene.Activate("dialog-save");
        Drain(scene);

        Assert.Equal([sample.Key], scene.Books.Select(item => item.Key));
        Assert.False(File.Exists(workflow.LicensePath(book)));
        Assert.False(File.Exists(workflow.PublicationPath(book)));
        Assert.False(File.Exists(workflow.CoverPath(book)!));
        Assert.Equal([sample.Key], (await new BookLibraryStore(directory).LoadBooksAsync()).Select(item => item.Key));
        Assert.True(platform.Saves > 0);
    }

    [Fact]
    public void ManagedCryptoGivesTheSameBytesAsThePlatform()
    {
        byte[] key = RandomNumberGenerator.GetBytes(32);
        byte[] data = RandomNumberGenerator.GetBytes(96);
        byte[] iv = RandomNumberGenerator.GetBytes(16);
        byte[] cipher = Aes.Create() is var aes && (aes.Key = key) is not null
            ? aes.EncryptCbc(data, iv, PaddingMode.None)
            : [];

        var native = (Md5: LcpCrypto.Md5(data), Hmac: LcpCrypto.HmacMd5(key, data),
            Pbkdf2: LcpCrypto.Pbkdf2Md5(key, iv, 9, 16), Aes: LcpCrypto.AesCbcDecryptNoPadding(key, iv, cipher, 0, cipher.Length));
        LcpCrypto.ForceManaged = true;
        try
        {
            Assert.Equal(native.Md5, LcpCrypto.Md5(data));
            Assert.Equal(native.Hmac, LcpCrypto.HmacMd5(key, data));
            Assert.Equal(native.Pbkdf2, LcpCrypto.Pbkdf2Md5(key, iv, 9, 16));
            Assert.Equal(data, LcpCrypto.AesCbcDecryptNoPadding(key, iv, cipher, 0, cipher.Length));
            Assert.Equal(native.Aes, data);
        }
        finally
        {
            LcpCrypto.ForceManaged = false;
        }
    }

    private static int Cards(ElementFrame frame, string row)
    {
        ArrangedElement rowElement = Assert.Single(frame.Elements, element => element.Id == row);
        return frame.Elements.Count(element => element.Id?.StartsWith("card-", StringComparison.Ordinal) == true &&
                                               element.Path.StartsWith(rowElement.Path + "/", StringComparison.Ordinal));
    }

    private static ElementFrame Arrange(LibraryScene scene, float width, float height, float bottomInset = 0)
    {
        var ui = new UiBuilder { Viewport = new UiViewport(width, height) { BottomInset = bottomInset } };
        scene.Describe(ui);
        using var layout = new UiLayout(new ApproximateTextMeasurer());
        return scene.PresentFrame(layout.Arrange(ui.Complete(), width, height));
    }

    private static void Drain(LibraryScene scene)
    {
        double time = 0;
        for (int attempt = 0; attempt < 300 && scene.IsWorkPending; attempt++)
        {
            Thread.Sleep(10);
            scene.Advance(time += 0.01);
        }

        Assert.False(scene.IsWorkPending);
    }

    private static byte[] License(string href) => System.Text.Encoding.UTF8.GetBytes($$"""
        {"id":"fixture","provider":"https://provider.example","links":[{"rel":"publication","href":"{{href}}","type":"application/epub+zip"}]}
        """);

    private static byte[] MinimalEpub()
    {
        using var stream = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var writer = new StreamWriter(zip.CreateEntry("mimetype").Open()))
                writer.Write("application/epub+zip");
        }

        return stream.ToArray();
    }

    private sealed class FailingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("TypeError: Failed to fetch");
    }

    private sealed class FakePlatform : ILibraryPlatform
    {
        public int Saves;
        public Uri? OpenedLink;
        public PickedFile? NextPick;

        public bool HasWindowControls => false;
        public bool CanExport { get; init; }
        public bool TouchFirst => true;
        public ITextClipboard? Clipboard => null;
        public void Invalidate() { }
        public Task<PickedFile?> PickLicenseAsync() => Task.FromResult(NextPick);
        public Task<PickedFile?> PickPublicationAsync() => Task.FromResult(NextPick);
        public Task<string?> SaveFileAsync(string suggestedFileName, string sourcePath) => Task.FromResult<string?>(null);
        public Task<PixelImage?> DecodeImageAsync(byte[] bytes) => Task.FromResult<PixelImage?>(new PixelImage(1, 1, [0, 0, 0, 255]));
        public Task SaveChangesAsync() { Interlocked.Increment(ref Saves); return Task.CompletedTask; }
        public void OpenLink(Uri address) => OpenedLink = address;
        public void CloseWindow() { }
        public void MinimizeWindow() { }
        public bool MoveWindowBy(float deltaX, float deltaY) => false;
    }
}
