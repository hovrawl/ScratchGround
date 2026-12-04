using System.Security.Cryptography;
using System.Text;
using Scratch.Library.Models;
using Scratch.Library.Services;
using ScratchGround;

namespace Scratch.Library;

public class LibraryWindow : WindowsUiWindow
{
    private bool draggingWindow;
    private int lastDragX;
    private int lastDragY;
    private const float WindowWidth = 1120;
    private const float WindowHeight = 720;
    private const float DetailTextWidth = WindowWidth - 28 - 300 - 20 - 36 - 100 - 16;
    private readonly WindowState windowState;
    private string? pressedElementPath;
    private string? feedbackElementPath;
    private readonly BookWorkflow workflow = new();
    private readonly BookLibraryStore store = new();
    private IReadOnlyList<Book> books = [];
    private string? selectedKey;
    private int page;
    private const int PageSize = 7;
    private Task<WorkResult>? pending;
    private CancellationTokenSource? cancellation;
    private DownloadProgress? workerProgress;
    private DownloadProgress? displayedProgress;
    private bool downloading;
    private double progressTime;
    private bool catalogLoaded;
    private bool prompting;
    private readonly StringBuilder passphrase = new();
    private string status = "Loading library…";
    private PixelImage? coverImage;
    private Book? SelectedBook => books.FirstOrDefault(book => book.Key == selectedKey);

    private sealed record WorkResult(IReadOnlyList<Book>? Books = null, string? SelectedKey = null,
        TemporaryPublication? Plaintext = null, string Message = "Ready.", PixelImage? Cover = null);

    public LibraryWindow() : base(CreateHostOptions())
    {
        (ScreenPixelRect bounds, var dpi) = CurrentCursorMonitorPlacement();
        windowState = new(bounds, dpi);
    }
    
    private static WindowsUiHostOptions CreateHostOptions()
    {
        (ScreenPixelRect bounds, var dpi) = CurrentCursorMonitorPlacement();
        var hotKey = new WindowsUiHotKey(WindowsUiKey.Space, control: true, alt: true);
        return new WindowsUiHostOptions("Scratch Library", bounds, hotKey: hotKey);
    }
    private static (ScreenPixelRect Bounds, uint Dpi) CurrentCursorMonitorPlacement()
    {
        WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;
        PixelSize pixels = WindowsUiGeometry.ToPixels(WindowWidth, WindowHeight, monitor.Dpi);
        return (WindowsUiGeometry.CenteredWithin(monitor.WorkArea, pixels), monitor.Dpi);
    }

    protected override IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout)
    {
        var ui = new UiBuilder();
        using (ui.OpenElement("root", new()
               {
                   Layout = new(ElementDirection.Column, Padding: 14, Gap: 8)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow
                   },
                   Background = new(ColorPalette.Surface, 18),
                   Border = new(ColorPalette.PanelBorder, 1, 18)
               }))
        {
            
            // header toolbar
            using (ui.OpenElement("toolbar", new()
                   {
                       Layout = new(ElementDirection.Row, Gap: 8)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Fixed(40)
                       }
                   }))
            {
                using (ui.OpenElement("header-drag-region", new()
                       {
                           Layout = new(ElementDirection.Row)
                           {
                               Width = ElementSize.Grow,
                               Height = ElementSize.Grow
                           },
                           Interaction = new("drag-window")
                       }))
                {
                    Label(ui, "title", "Scratch Library", TextStyles.HeadingStyle, ColorPalette.Foreground);
                    Spacer(ui, "title-spacer");
                }

                Button(ui, "minimize", "−", "minimize", new(.20f, .24f, .32f), 36);
                Button(ui, "close", "×", "close", new(.55f, .20f, .23f), 36);
            }

            // content
            using (ui.OpenElement("content", new ()
                   {
                       Border = new ElementBorder(ColorPalette.PanelBorder),
                       Layout = new(ElementDirection.Row)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Grow,
                           Gap = 20f
                       },
                   }))
            {
                // left nav
                using (ui.OpenElement("left-nav", new ()
                   {
                       Layout = new(ElementDirection.Column, Padding: 12, Gap: 10)
                       {
                           Width = ElementSize.Fixed(300F),
                           Height = ElementSize.Grow
                       },
                       Border = new ElementBorder(ColorPalette.PanelBorder),
                       Background = new (new DrawColor(.187F, .167F, .255F))
                   }))
                {

                    Label(ui, "library-heading", "Your books", TextStyles.HeadingStyle, ColorPalette.Foreground);
                    if (pending is null && !prompting)
                        Button(ui, "add-book", catalogLoaded ? "Add LCPL…" : "Retry library load", catalogLoaded ? "add-book" : "reload", ColorPalette.PanelBorder, 40);
                    Label(ui, "count", $"{books.Count} imported", TextStyles.DetailStyle, ColorPalette.Muted);
                    foreach (Book book in books.Skip(page * PageSize).Take(PageSize))
                        Button(ui, "book-" + book.Key, Shorten(book.Title, 29), "select:" + book.Key,
                            book.Key == selectedKey ? new(.24f, .34f, .49f) : ColorPalette.Surface, 46);
                    Spacer(ui, "nav-space", growHeight: true);
                    using (ui.OpenElement("pages", new() { Layout = new(ElementDirection.Row, Gap: 8) { Width = ElementSize.Grow, Height = ElementSize.Fixed(40) } }))
                    {
                        if (page > 0) Button(ui, "previous", "Previous", "previous", ColorPalette.PanelBorder, 36);
                        if ((page + 1) * PageSize < books.Count) Button(ui, "next", "Next", "next", ColorPalette.PanelBorder, 36);
                    }
                    
                }
                // right books
                using (ui.OpenElement("right-container", new ()
                       {
                           Layout = new(ElementDirection.Column)
                           {
                               Width = ElementSize.Grow,
                               Height = ElementSize.Grow,
                           },
                           Border = new ElementBorder(ColorPalette.PanelBorder)
                       }))
                {
                    using (ui.OpenElement("book-list", new ()
                           {
                               Layout = new(ElementDirection.Column, Padding: 18, Gap: 12)
                               {
                                   Width = ElementSize.Grow,
                                   Height = ElementSize.Grow,
                               },
                               Border = new ElementBorder(ColorPalette.PanelBorder)
                           }))
                    {

                        DescribeBook(ui);
                        
                    }
                }
            }
            
            Label(ui, "status", Shorten(status, 150), TextStyles.DetailStyle, ColorPalette.Muted, growWidth: true);
            
        }
        
        return ui.Complete();
    }

    protected override void OnActivate(ArrangedElement element)
    {
        string? action = element.Options.Interaction?.Action;
        if (action is not ("close" or "minimize" or "cancel") && pending is not null) return;
        if (prompting && action is not ("close" or "minimize" or "confirm-passphrase" or "dismiss-passphrase")) return;
        try
        {
            switch (action)
            {
                case "close":
                    Host.Close();
                    break;
                case "minimize":
                    Host.Minimize();
                    break;
                case "reload":
                    LoadLibrary();
                    break;
                case "add-book":
                    ImportBook();
                    break;
                case "download":
                    DownloadBook();
                    break;
                case "decrypt":
                    prompting = true;
                    passphrase.Clear();
                    break;
                case "confirm-passphrase":
                    DecryptBook();
                    break;
                case "dismiss-passphrase":
                    prompting = false;
                    passphrase.Clear();
                    break;
                case "cancel":
                    cancellation?.Cancel();
                    status = "Cancelling…";
                    break;
                case "previous":
                    page = Math.Max(0, page - 1);
                    break;
                case "next":
                    page = Math.Min((books.Count - 1) / PageSize, page + 1);
                    break;
                default:
                    if (action?.StartsWith("select:", StringComparison.Ordinal) == true)
                        SelectBook(action[7..]);
                    break;
            }
        }
        catch (Exception exception)
        {
            status = ErrorMessage(exception);
        }
        Host.Invalidate();
    }

    protected override bool OnInput(WindowsUiInputEvent input) 
    {
        if (prompting && input.Kind == WindowsUiInputKind.Character)
        {
            if (!char.IsControl(input.Character) && passphrase.Length < 1024) passphrase.Append(input.Character);
            return true;
        }
        if (prompting && input.Kind == WindowsUiInputKind.KeyDown)
        {
            switch (input.Key)
            {
                case WindowsUiKey.Backspace:
                    if (passphrase.Length > 0) passphrase.Length--;
                    break;
                case WindowsUiKey.Escape:
                    prompting = false;
                    passphrase.Clear();
                    break;
                case WindowsUiKey.Enter:
                    DecryptBook();
                    break;
                case WindowsUiKey.V when input.Control:
                    string? pasted = new WindowsTextClipboard().ReadText();
                    if (pasted is not null)
                        foreach (char character in pasted.Where(character => !char.IsControl(character)).Take(1024 - passphrase.Length))
                            passphrase.Append(character);
                    break;
            }
            return true;
        }
        if (input.Kind is WindowsUiInputKind.FocusLost or WindowsUiInputKind.PointerCaptureLost)
        {
            draggingWindow = false;
            pressedElementPath = null;
        }
        if (input.PresentedFrame is not { } frame) return false;
        
        if (input.Kind == WindowsUiInputKind.PointerDown)
        {
            var headerDragPath = frame.Elements.SingleOrDefault(element => element.Id == "header-drag-region")?.Path;


            if (input.ElementPath == headerDragPath)
            {
                draggingWindow = true;
                lastDragX = input.ClientX;
                lastDragY = input.ClientY;
                return true;
            }
        }

        if (input.Kind == WindowsUiInputKind.PointerMoved && draggingWindow)
        {
            int deltaX = input.ClientX - lastDragX;
            int deltaY = input.ClientY - lastDragY;
            bool moved = windowState.MoveByPixels(deltaX, deltaY, Host.SetBounds);
            if (moved)
            {
                lastDragX = input.ClientX - deltaX;
                lastDragY = input.ClientY - deltaY;
            }
            else
            {
                lastDragX = input.ClientX;
                lastDragY = input.ClientY;
            }

            return moved;
        }

        if (input.Kind == WindowsUiInputKind.PointerUp)
        {
            if (draggingWindow)
            {
                draggingWindow = false;
                pressedElementPath = null;
                return true;
            }

            if (pressedElementPath is not null)
            {
                feedbackElementPath = pressedElementPath;
                pressedElementPath = null;
            }
        }

        return false;
    }

    
    private void DescribeBook(UiBuilder ui)
    {
        if (SelectedBook is not { } book)
        {
            Label(ui, "empty", "Add an LCPL license to begin", TextStyles.HeadingStyle, ColorPalette.Foreground);
            Label(ui, "explanation", "Imported licenses are copied into your local library. Select a book to download its publication.",
                TextStyles.BodyStyle, ColorPalette.Muted, growWidth: true, wrap: true);
        }
        else
        {
            using (ui.OpenElement("book-summary", new()
                   {
                       Layout = new(ElementDirection.Row, Gap: 16) { Width = ElementSize.Grow, Height = ElementSize.Fixed(190) }
                   }))
            {
                DescribeCover(ui, book);
                using (ui.OpenElement("book-metadata", new()
                       {
                           Layout = new(ElementDirection.Column, Gap: 10) { Width = ElementSize.Grow, Height = ElementSize.Grow }
                       }))
                {
                    Label(ui, "book-title", Shorten(book.Title, 65), TextStyles.HeadingStyle, ColorPalette.Foreground, growWidth: true, wrap: true);
                    Label(ui, "publisher", "Publisher: " + Shorten(book.Publisher ?? book.Provider, 65), TextStyles.BodyStyle, ColorPalette.Muted, growWidth: true, wrap: true);
                    if (book.Authors is not null)
                        Label(ui, "authors", Shorten(book.Authors, 65), TextStyles.BodyStyle, ColorPalette.Muted, growWidth: true, wrap: true);
                }
            }
            if (book.MetadataWarning is not null)
                Label(ui, "metadata-warning", book.MetadataWarning, TextStyles.DetailStyle, ColorPalette.Muted, growWidth: true, wrap: true);

            if (prompting)
            {
                Label(ui, "passphrase-heading", "Unlock publication", TextStyles.BodyStyle, ColorPalette.Foreground);
                Label(ui, "hint", "Hint: " + Shorten(string.IsNullOrWhiteSpace(book.PassphraseHint) ? "No hint supplied." : book.PassphraseHint, 180),
                    TextStyles.DetailStyle, ColorPalette.Muted, growWidth: true, wrap: true);
                Label(ui, "passphrase", passphrase.Length == 0 ? "Type passphrase…" : new string('●', Math.Min(32, passphrase.Length)) + " |",
                    TextStyles.BodyStyle, ColorPalette.Foreground, growWidth: true);
                Label(ui, "passphrase-help", "Type or Ctrl+V to paste · Backspace to erase · Enter to unlock · Esc to cancel",
                    TextStyles.DetailStyle, ColorPalette.Muted, growWidth: true, wrap: true);
                using (ui.OpenElement("passphrase-actions", new() { Layout = new(ElementDirection.Row, Gap: 10) { Height = ElementSize.Fixed(40) } }))
                {
                    Button(ui, "confirm-passphrase", "Unlock and save…", "confirm-passphrase", ColorPalette.PanelBorder, 40);
                    Button(ui, "dismiss-passphrase", "Cancel", "dismiss-passphrase", ColorPalette.PanelBorder, 40);
                }
            }
            else if (pending is null)
            {
                Button(ui, "download", book.Downloaded ? "Download again" : "Download publication", "download", ColorPalette.PanelBorder, 40);
                if (book.Downloaded)
                    Button(ui, "decrypt", "Decrypt and export…", "decrypt", ColorPalette.PanelBorder, 40);
            }
        }

        if (pending is not null)
        {
            Label(ui, "operation", downloading ? "Downloading publication…" : status, TextStyles.BodyStyle, ColorPalette.Foreground, growWidth: true, wrap: true);
            if (downloading)
            {
                DownloadProgress progress = displayedProgress ?? new(0, null);
                string text = progress.TotalBytes is > 0 and var total
                    ? $"{progress.Fraction:P0} · {FormatBytes(progress.ReceivedBytes)} / {FormatBytes(total)}"
                    : $"{FormatBytes(progress.ReceivedBytes)} received · total unknown";
                Label(ui, "download-progress", text, TextStyles.BodyStyle, ColorPalette.Muted);
                using (ui.OpenElement("progress-track", new()
                       {
                           Layout = new(ElementDirection.Row) { Width = ElementSize.Fixed(320), Height = ElementSize.Fixed(8) },
                           Background = new(ColorPalette.PanelBorder, 4)
                       }))
                {
                    if (progress.Fraction is null)
                        using (ui.OpenElement("progress-offset", new()
                               {
                                   Layout = new() { Width = ElementSize.Fixed((float)(progressTime % 1.5 / 1.5 * 296)), Height = ElementSize.Grow }
                               })) { }
                    using (ui.OpenElement("progress-fill", new()
                           {
                               Layout = new() { Width = ElementSize.Fixed(progress.Fraction is { } fraction ? (float)fraction * 320 : 24), Height = ElementSize.Grow },
                               Background = new(new DrawColor(.35f, .68f, .87f), 4)
                           })) { }
                }
            }
            Button(ui, "cancel-operation", cancellation?.IsCancellationRequested == true ? "Cancelling…" : "Cancel", "cancel", new(.45f, .22f, .25f), 40);
        }
    }

    private static string FormatBytes(long bytes) => bytes >= 1024 * 1024
        ? $"{bytes / (1024d * 1024):F1} MiB" : $"{bytes / 1024d:F1} KiB";

    private static string Shorten(string text, int limit) => text.Length <= limit ? text : text[..(limit - 1)] + "…";

    private void DescribeCover(UiBuilder ui, Book book)
    {
        using (ui.OpenElement("cover", new()
               {
                   Layout = new() { Width = ElementSize.Fixed(100), Height = ElementSize.Fixed(135) },
                   Background = new(ColorPalette.PanelBorder, 5),
                   Text = coverImage is null ? new("EPUB", TextStyles.HeadingStyle, ColorPalette.Muted) : null
               }))
        {
            if (coverImage is { } image)
            {
                float scale = Math.Min(100f / image.Width, 135f / image.Height);
                using (ui.OpenElement("cover-image", new()
                       {
                           Layout = new() { Width = ElementSize.Fixed(image.Width * scale), Height = ElementSize.Fixed(image.Height * scale) },
                           Image = new(image)
                       })) { }
            }
        }
    }

    private PixelImage? ReadCover(Book? book)
    {
        if (book is null || workflow.CoverPath(book) is not { } path) return null;
        try { return WindowsImageDecoder.Decode(File.ReadAllBytes(path)); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or
                                         System.Runtime.InteropServices.COMException or NotSupportedException)
        { return null; }
    }

    private void SelectBook(string key)
    {
        selectedKey = key;
        coverImage = null;
        if (SelectedBook is { CoverFileName: not null } book)
            StartOperation(_ => Task.FromResult(new WorkResult(SelectedKey: book.Key, Cover: ReadCover(book))), "Loading cover…");
    }

    protected override void OnStarted() => LoadLibrary();

    private void LoadLibrary()
    {
        StartOperation(async token =>
        {
            IReadOnlyList<Book> loaded = await store.LoadBooksAsync(token);
            return new(Books: loaded, SelectedKey: loaded.FirstOrDefault()?.Key, Message: "Library loaded.", Cover: ReadCover(loaded.FirstOrDefault()));
        }, "Loading library…");
    }

    private void ImportBook()
    {
        if (!catalogLoaded) return;
        string? path = Host.ShowOpenFileDialog("Add LCPL license", [new("LCPL license", "*.lcpl")]);
        if (path is null) return;
        IReadOnlyList<Book> snapshot = books;
        StartOperation(async token =>
        {
            Book book = await workflow.ImportAsync(path, snapshot, token);
            IReadOnlyList<Book> updated = snapshot.Any(item => item.Key == book.Key) ? snapshot : [.. snapshot, book];
            await store.SaveBooksAsync(updated, token);
            return new(Books: updated, SelectedKey: book.Key, Message: "License imported. Download the publication to read its metadata.", Cover: ReadCover(book));
        }, "Importing license…");
    }

    private void DownloadBook()
    {
        if (SelectedBook is not { } book) return;
        IReadOnlyList<Book> snapshot = books;
        StartOperation(async token =>
        {
            Book downloaded = await workflow.DownloadAsync(book, new ProgressSink(value => Interlocked.Exchange(ref workerProgress, value)), token);
            IReadOnlyList<Book> updated = snapshot.Select(item => item.Key == downloaded.Key ? downloaded : item).ToArray();
            await store.SaveBooksAsync(updated, token);
            return new(Books: updated, SelectedKey: book.Key, Message: "Download complete. Decrypt and export when ready.", Cover: ReadCover(downloaded));
        }, "Downloading publication…", isDownload: true);
    }

    private void DecryptBook()
    {
        if (SelectedBook is not { } book || pending is not null) return;
        string secret = passphrase.ToString();
        passphrase.Clear();
        prompting = false;
        StartOperation(async token => new(Plaintext: await workflow.DecryptAsync(book, secret, token)), "Decrypting publication…");
    }

    private void StartOperation(Func<CancellationToken, Task<WorkResult>> operation, string message, bool isDownload = false)
    {
        if (pending is not null) return;
        cancellation = new();
        CancellationToken token = cancellation.Token;
        downloading = isDownload;
        workerProgress = null;
        displayedProgress = null;
        status = message;
        pending = Task.Run(() => operation(token));
        Host.Invalidate();
    }

    protected override bool HasActiveAnimations() => pending is not null;

    protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds)
    {
        progressTime = elapsedSeconds;
        displayedProgress = Volatile.Read(ref workerProgress);
        if (pending is not { IsCompleted: true } completed) return;
        pending = null;
        downloading = false;
        bool canceled = cancellation?.IsCancellationRequested == true;
        cancellation?.Dispose();
        cancellation = null;
        try
        {
            WorkResult result = completed.GetAwaiter().GetResult();
            if (result.Books is not null)
            {
                books = result.Books;
                selectedKey = result.SelectedKey;
                page = Math.Max(0, books.ToList().FindIndex(book => book.Key == selectedKey)) / PageSize;
                catalogLoaded = true;
            }
            if (result.Books is not null || result.SelectedKey is not null) coverImage = result.Cover;
            status = result.Message;
            if (result.Plaintext is { } plaintext)
            {
                if (canceled) { plaintext.Dispose(); status = "Cancelled."; return; }
                ExportPublication(plaintext);
            }
        }
        catch (OperationCanceledException) { status = "Cancelled. Your imported license is still available."; }
        catch (Exception exception) { status = ErrorMessage(exception); }
    }

    private void ExportPublication(TemporaryPublication plaintext)
    {
        try
        {
            string title = SelectedBook?.Title ?? "Publication";
            string fileName = string.Concat(title.Select(character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));
            string? destination = Host.ShowSaveFileDialog("Save decrypted EPUB", [new("EPUB publication", "*.epub")], Shorten(fileName, 100) + ".epub", "epub");
            StartOperation(async token =>
            {
                await workflow.ExportAsync(plaintext, destination, token);
                return new(Message: destination is null ? "Export cancelled; temporary decrypted copy removed." : "EPUB saved; temporary decrypted copy removed.");
            }, "Saving EPUB…");
        }
        catch
        {
            plaintext.Dispose();
            throw;
        }
    }

    private static string ErrorMessage(Exception exception) => exception switch
    {
        CryptographicException => "Could not unlock this publication. Check the passphrase and try again.",
        HttpRequestException => "Download failed. Check your connection and the license publication link, then retry.",
        FileNotFoundException => "A cached file is missing. Import or download the book again.",
        UnauthorizedAccessException => "Access denied. Choose a writable location and retry.",
        _ => "Operation failed. The file may be invalid, unsupported, or unavailable; retry with a valid LCPL/EPUB."
    };

    protected override void DisposeApplicationResources()
    {
        passphrase.Clear();
        cancellation?.Cancel();
        try
        {
            if (pending is not null)
            {
                TemporaryPublication? plaintext = null;
                try { plaintext = pending.GetAwaiter().GetResult().Plaintext; }
                catch (OperationCanceledException) { }
                catch (Exception) { /* Observed here; operation errors normally appear in the window. */ }
                plaintext?.Dispose();
            }
        }
        finally
        {
            cancellation?.Dispose();
            workflow.Dispose();
        }
    }

    private sealed class ProgressSink(Action<DownloadProgress> report) : IProgress<DownloadProgress>
    {
        public void Report(DownloadProgress value) => report(value);
    }

    private static void Button(UiBuilder ui, string id, string label, string action, DrawColor color,
        float? height = null)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new(ElementDirection.Row, Padding: 10)
                   {
                       Width = ElementSize.Fit,
                       Height = height is { } fixedHeight ? ElementSize.Fixed(fixedHeight) : ElementSize.Grow
                   },
                   Background = new(color, 7),
                   Interaction = new(action, 7)
               }))
        {
            Label(ui, "label", label, TextStyles.ButtonStyle, ColorPalette.Foreground);
        }
    }
    
    private static void Label(UiBuilder ui, string id, string content, TextStyle style, DrawColor color,
        bool growWidth = false, bool wrap = false, float? fixedWidth = null)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new()
                   {
                       Width = fixedWidth is { } width
                           ? ElementSize.Fixed(width)
                           : wrap
                               ? ElementSize.Fixed(DetailTextWidth)
                               : growWidth
                                   ? ElementSize.Grow
                                   : ElementSize.Fit
                   },
                   Text = new(content, style, color, wrap)
               }))
        {
        }
    }

    private static void Spacer(UiBuilder ui, string id, bool growHeight = false)
    {
        using (ui.OpenElement(id, new()
               {
                   Layout = new()
                   {
                       Width = growHeight ? ElementSize.Fit : ElementSize.Grow,
                       Height = growHeight ? ElementSize.Grow : ElementSize.Fit
                   }
               }))
        {
        }
    }
}

static class ColorPalette
{
    public static readonly DrawColor Foreground = new(.93f, .95f, .99f);
    public static readonly DrawColor Muted = new(.66f, .72f, .82f);
    public static readonly DrawColor Surface = new(.07f, .09f, .14f);
    public static readonly DrawColor ViewportSurface = new(.035f, .045f, .075f);
    public static readonly DrawColor PanelBorder = new(.20f, .25f, .36f);
}

static class TextStyles
{
    public static readonly TextStyle HeadingStyle = new("Segoe UI", 23, 600);
    public static readonly TextStyle BodyStyle = new("Segoe UI", 15);
    public static readonly TextStyle DetailStyle = new("Segoe UI", 12);
    public static readonly TextStyle ButtonStyle = new("Segoe UI", 13, 600);

}