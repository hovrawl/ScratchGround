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
                Authors: "Author", PassphraseHint: new string('H', 180), Downloaded: true,
                MetadataWarning: "Publication downloaded; metadata is unavailable or encrypted.");
            Set(window, "books", new Book[] { book });
            Set(window, "selectedKey", book.Key);
            Set(window, "catalogLoaded", true);
            Set(window, "prompting", prompting);
            if (!prompting) Set(window, "coverImage", new PixelImage(1, 1, [0, 0, 0, 255]));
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
        object completed = typeof(Task).GetMethods().Single(method => method.Name == nameof(Task.FromCanceled) && method.IsGenericMethodDefinition)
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
        string text = Assert.Single(frame.Elements, element => element.Id == "download-progress").Options.Text!.Content;
        Assert.Contains(knownTotal ? "50" : "total unknown", text);

        window.Activate(cancel);

        Assert.True(cancellation.IsCancellationRequested);
    }

    private static void Set(LibraryWindow window, string name, object value) =>
        typeof(LibraryWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, value);

    private sealed class TestWindow : LibraryWindow
    {
        public IReadOnlyList<ElementDescription> Descriptions(ITextLayoutMeasurer measuring) => Describe(measuring);
        public void Activate(ArrangedElement element) => OnActivate(element);
    }

    private sealed class Measuring : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * style.Size * .55f, style.Size * 1.25f);

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            TextSize size = Measure(text, style);
            return shape.Wrap ? new(Math.Min(size.Width, shape.MaxWidth),
                Math.Max(1, MathF.Ceiling(size.Width / shape.MaxWidth)) * size.Height) : size;
        }
    }
}