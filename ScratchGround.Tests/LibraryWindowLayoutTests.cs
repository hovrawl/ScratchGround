using System.Buffers.Binary;
using System.Reflection;
using Scratch.Library;
using Scratch.Library.Models;
using Scratch.Library.Services;
using ScratchGround;

namespace ScratchGround.Tests;

public sealed class LibraryWindowLayoutTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void EmptySelectedAndPassphraseViewsArrangeWithinWindow(bool selected, bool prompting)
    {
        using var window = new TestWindow();
        if (selected)
        {
            var book = new Book(new string('a', 64), "fixture", "Publisher", new string('T', 65),
                Authors: "Author", CoverFileName: "fixture.cover.bmp", PassphraseHint: new string('H', 180),
                Downloaded: true, MetadataWarning: "Publication downloaded; metadata is unavailable or encrypted.");
            Set(window, "books", new Book[] { book });
            Set(window, "selectedKey", book.Key);
            Set(window, "catalogLoaded", true);
            Set(window, "prompting", prompting);
            if (!prompting) SetCachedCover(window, book.Key, book.CoverFileName!, new PixelImage(1, 1, [0, 0, 0, 255]));
        }

        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);

        ElementFrame frame = adapter.Arrange(window.Descriptions(measuring), 1120, 720);

        Assert.NotEmpty(frame.Commands);
        foreach (ArrangedElement element in frame.Elements.Where(element => element.Options.Interaction is not null))
        {
            Assert.True(element.Bounds.X >= 0 && element.Bounds.Y >= 0);
            Assert.True(element.Bounds.X + element.Bounds.Width <= 1120, element.Id);
            Assert.True(element.Bounds.Y + element.Bounds.Height <= 720, element.Id);
        }

        if (prompting) Assert.Contains(frame.Elements, element => element.Id == "confirm-passphrase");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void KnownAndUnknownDownloadProgressExposeWorkingCancelButton(bool knownTotal)
    {
        using var window = new TestWindow();
        var cancellation = new CancellationTokenSource();
        Type resultType = typeof(LibraryWindow).GetField("pending", BindingFlags.Instance | BindingFlags.NonPublic)!
            .FieldType.GetGenericArguments()[0];
        object completed = typeof(Task).GetMethods().Single(method =>
                method.Name == nameof(Task.FromCanceled) && method.IsGenericMethodDefinition)
            .MakeGenericMethod(resultType).Invoke(null, [new CancellationToken(true)])!;
        Set(window, "pending", completed);
        Set(window, "cancellation", cancellation);
        Set(window, "downloading", true);
        Set(window, "displayedProgress", new DownloadProgress(512, knownTotal ? 1024 : null));
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);

        ElementFrame frame = adapter.Arrange(window.Descriptions(measuring), 1120, 720);
        ArrangedElement cancel = Assert.Single(frame.Elements, element => element.Id == "cancel-operation");
        Assert.True(cancel.Bounds.Y + cancel.Bounds.Height < 720);
        string text = Assert.Single(frame.Elements, element => element.Id == "download-progress").Options.Text!.Value.Content;
        Assert.Contains(knownTotal ? "50" : "total unknown", text);

        window.Activate(cancel);

        Assert.True(cancellation.IsCancellationRequested);
    }

    [Fact]
    public void GroupedCardsShowBookSpecificDownloadAndDecryptActionsWithinWindow()
    {
        using var window = new TestWindow();
        Book first = new(new string('a', 64), "fixture-1", "Provider", new string('T', 60),
            Publisher: "Publisher", Authors: "Author One, Author Two", ManualGroup: "Favorites");
        Book second = new(new string('b', 64), "fixture-2", "Provider", "Downloaded title", Downloaded: true);
        Set(window, "books", new[] { first, second, first with { Key = new string('c', 64), Title = "Third item" } });
        Set(window, "selectedKey", first.Key);
        Set(window, "catalogLoaded", true);
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);

        ElementFrame frame = adapter.Arrange(window.Descriptions(measuring), 1120, 720);

        Assert.Contains(frame.Elements, element => element.Id == "group-choice-0");
        Assert.Contains(frame.Elements, element => element.Id == "group-choice-1");
        Assert.Contains(frame.Elements, element => element.Id == "card-" + first.Key);
        Assert.Contains(frame.Elements, element => element.Id == "card-" + second.Key);
        Assert.Contains(frame.Elements, element => element.Id == "download-" + first.Key);
        Assert.Contains(frame.Elements, element => element.Id == "download-" + second.Key);
        Assert.Contains(frame.Elements, element => element.Id == "decrypt-" + second.Key);
        Assert.Contains(frame.Elements, element => element.Id == "next-books");
        foreach (ArrangedElement element in frame.Elements.Where(element => element.Options.Interaction is not null))
        {
            Assert.True(element.Bounds.X >= 0 && element.Bounds.Y >= 0, element.Id);
            Assert.True(element.Bounds.X + element.Bounds.Width <= 1120, element.Id);
            Assert.True(element.Bounds.Y + element.Bounds.Height <= 720, element.Id);
        }
    }

    [Fact]
    public void MetadataLookupShowsItemLoaderAndCancelableOperation()
    {
        using var window = new TestWindow();
        Book book = new(new string('a', 64), "fixture", "Provider", "New item");
        var cancellation = new CancellationTokenSource();
        Type resultType = typeof(LibraryWindow).GetField("pending", BindingFlags.Instance | BindingFlags.NonPublic)!
            .FieldType.GetGenericArguments()[0];
        object completed = typeof(Task).GetMethods().Single(method =>
                method.Name == nameof(Task.FromCanceled) && method.IsGenericMethodDefinition)
            .MakeGenericMethod(resultType).Invoke(null, [new CancellationToken(true)])!;
        Set(window, "pending", completed);
        Set(window, "cancellation", cancellation);
        Set(window, "metadataLookupKey", book.Key);
        Set(window, "books", new[] { book });
        Set(window, "selectedKey", book.Key);
        Measuring measuring = new();
        using var adapter = new ClayLayoutAdapter(measuring);

        ElementFrame frame = adapter.Arrange(window.Descriptions(measuring), 1120, 720);

        Assert.Contains(frame.Elements, element => element.Id == "metadata-loading-" + book.Key);
        Assert.Contains(frame.Elements, element => element.Id == "metadata-progress-" + book.Key);
        ArrangedElement cancel = Assert.Single(frame.Elements, element => element.Id == "cancel-operation");
        window.Activate(cancel);
        Assert.True(cancellation.IsCancellationRequested);
    }

    [Fact]
    public async Task VisibleCardsRetainCoversAcrossSelectionPromptsAndPaging()
    {
        string directory = Path.Combine(Path.GetTempPath(), "scratch-library-covers-" + Guid.NewGuid().ToString("N"));
        try
        {
            string coversDirectory = Path.Combine(directory, "covers");
            Directory.CreateDirectory(coversDirectory);
            byte[] bmp = CreateSampleBmp();
            Book first = new(new string('a', 64), "fixture-1", "Provider", "First Book",
                CoverFileName: "first.cover.bmp", Downloaded: true);
            Book second = new(new string('b', 64), "fixture-2", "Provider", "Second Book",
                CoverFileName: "second.cover.bmp", Downloaded: true);
            Book third = new(new string('c', 64), "fixture-3", "Provider", "Third Book",
                CoverFileName: "third.cover.bmp", Downloaded: true);
            await File.WriteAllBytesAsync(Path.Combine(coversDirectory, first.CoverFileName!), bmp);
            await File.WriteAllBytesAsync(Path.Combine(coversDirectory, second.CoverFileName!), bmp);
            await File.WriteAllBytesAsync(Path.Combine(coversDirectory, third.CoverFileName!), bmp);

            var store = new BookLibraryStore(directory);
            await store.SaveBooksAsync([first, second, third]);

            using var workflow = new BookWorkflow(directory);
            using var window = new TestWindow();
            Set(window, "workflow", workflow);
            Set(window, "store", store);

            window.Start();
            DrainPending(window);

            Measuring measuring = new();
            using var adapter = new ClayLayoutAdapter(measuring);

            ElementFrame initial = adapter.Arrange(window.Descriptions(measuring), 1120, 720);
            Assert.Contains(initial.Elements, element => element.Id == "cover-image-" + first.Key);
            Assert.Contains(initial.Elements, element => element.Id == "cover-image-" + second.Key);

            window.Activate(Assert.Single(initial.Elements, element => element.Id == "card-" + second.Key));
            DrainPending(window);
            ElementFrame afterSelect = adapter.Arrange(window.Descriptions(measuring), 1120, 720);
            Assert.Contains(afterSelect.Elements, element => element.Id == "cover-image-" + first.Key);
            Assert.Contains(afterSelect.Elements, element => element.Id == "cover-image-" + second.Key);

            window.Activate(Assert.Single(afterSelect.Elements, element => element.Id == "decrypt-" + first.Key));
            ElementFrame passphraseOpen = adapter.Arrange(window.Descriptions(measuring), 1120, 720);
            window.Activate(Assert.Single(passphraseOpen.Elements, element => element.Id == "dismiss-passphrase"));
            ElementFrame afterPassphraseDismiss = adapter.Arrange(window.Descriptions(measuring), 1120, 720);
            Assert.Contains(afterPassphraseDismiss.Elements, element => element.Id == "cover-image-" + first.Key);
            Assert.Contains(afterPassphraseDismiss.Elements, element => element.Id == "cover-image-" + second.Key);

            window.Activate(Assert.Single(afterPassphraseDismiss.Elements, element => element.Id == "set-manual-group"));
            ElementFrame groupOpen = adapter.Arrange(window.Descriptions(measuring), 1120, 720);
            window.Activate(Assert.Single(groupOpen.Elements, element => element.Id == "dismiss-group"));
            ElementFrame afterGroupDismiss = adapter.Arrange(window.Descriptions(measuring), 1120, 720);
            Assert.Contains(afterGroupDismiss.Elements, element => element.Id == "cover-image-" + first.Key);
            Assert.Contains(afterGroupDismiss.Elements, element => element.Id == "cover-image-" + second.Key);

            window.Activate(Assert.Single(afterGroupDismiss.Elements, element => element.Id == "next-books"));
            DrainPending(window);
            ElementFrame pageTwo = adapter.Arrange(window.Descriptions(measuring), 1120, 720);
            Assert.Contains(pageTwo.Elements, element => element.Id == "cover-image-" + third.Key);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    private static void DrainPending(TestWindow window)
    {
        for (int attempt = 0; attempt < 100 && window.HasAnimations(); attempt++)
        {
            Thread.Sleep(10);
            window.StepAnimations(attempt * 0.01, 0.01);
        }

        Assert.False(window.HasAnimations());
    }

    private static byte[] CreateSampleBmp()
    {
        byte[] bmp = new byte[62];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(2), bmp.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(10), 54);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18), 2);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bmp.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bmp.AsSpan(28), 24);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(34), 8);
        bmp[54] = 10;
        bmp[55] = 20;
        bmp[56] = 30;
        return bmp;
    }

    private static void Set(LibraryWindow window, string name, object value) =>
        typeof(LibraryWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, value);

    private static void SetCachedCover(LibraryWindow window, string key, string fileName, PixelImage image)
    {
        FieldInfo field = typeof(LibraryWindow).GetField("coverCache", BindingFlags.Instance | BindingFlags.NonPublic)!;
        object cache = field.GetValue(window)!;
        Type entryType = field.FieldType.GetGenericArguments()[1];
        object entry = Activator.CreateInstance(entryType, fileName, image)!;
        field.FieldType.GetProperty("Item")!.SetValue(cache, entry, [key]);
    }

    private sealed class TestWindow : LibraryWindow
    {
        public IReadOnlyList<ElementDescription> Descriptions(ITextLayoutMeasurer measuring)
        {
            var ui = new UiBuilder();
            Describe(ui, measuring);
            return ui.Complete();
        }
        public void Activate(ArrangedElement element) => OnActivate(element);
        public void Start() => OnStarted();
        public bool HasAnimations() => HasActiveAnimations();
        public void StepAnimations(double elapsed, double delta) => AdvanceAnimations(elapsed, delta);
    }

    private sealed class Measuring : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(text.Length * style.Size * .55f, style.Size * 1.25f);

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            TextSize size = Measure(text, style);
            return shape.Wrap
                ? new(Math.Min(size.Width, shape.MaxWidth),
                    Math.Max(1, MathF.Ceiling(size.Width / shape.MaxWidth)) * size.Height)
                : size;
        }
    }
}