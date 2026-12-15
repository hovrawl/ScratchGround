using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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
    private string selectedGroupKey = "all";
    private int page;
    private int bookPage;
    private const int PageSize = 7;
    private const int CardsPerPage = 2;
    private const float CardTextWidth = 205;
    private Task<WorkResult>? pending;
    private CancellationTokenSource? cancellation;
    private DownloadProgress? workerProgress;
    private DownloadProgress? displayedProgress;
    private bool downloading;
    private string? metadataLookupKey;
    private double progressTime;
    private bool catalogLoaded;
    private bool prompting;
    private readonly StringBuilder passphrase = new();
    private bool groupingPrompting;
    private string? groupingBookKey;
    private readonly StringBuilder groupName = new();
    private string status = "Loading library…";
    private const int MaxCachedCovers = 24;
    private readonly Dictionary<string, CachedCover> coverCache = new(StringComparer.Ordinal);
    private Task<IReadOnlyDictionary<string, CachedCover>>? pendingCovers;
    private CancellationTokenSource? coverCancellation;
    private Book? SelectedBook => books.FirstOrDefault(book => book.Key == selectedKey);

    private sealed record CachedCover(string FileName, PixelImage? Image);

    private sealed record WorkResult(
        IReadOnlyList<Book>? Books = null,
        string? SelectedKey = null,
        TemporaryPublication? Plaintext = null,
        string Message = "Ready.",
        IReadOnlyDictionary<string, CachedCover>? Covers = null,
        string? MetadataLookupKey = null);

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
            using (ui.OpenElement("content", new()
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
                IReadOnlyList<BookGroup> groups = BookGrouping.GetGroups(books);
                string visibleGroupKey = groups.Any(group => group.Key == selectedGroupKey) ? selectedGroupKey : "all";
                using (ui.OpenElement("left-nav", new()
                       {
                           Layout = new(ElementDirection.Column, Padding: 12, Gap: 10)
                           {
                               Width = ElementSize.Fixed(300),
                               Height = ElementSize.Grow
                           },
                           Border = new ElementBorder(ColorPalette.PanelBorder),
                           Background = new(new DrawColor(.187f, .167f, .255f))
                       }))
                {
                    Label(ui, "library-heading", "Groups", TextStyles.HeadingStyle, ColorPalette.Foreground);
                    if (pending is null && !prompting && !groupingPrompting)
                        Button(ui, "add-book", catalogLoaded ? "Add LCPL…" : "Retry library load",
                            catalogLoaded ? "add-book" : "reload", ColorPalette.PanelBorder, 40);
                    Label(ui, "count", $"{books.Count} imported", TextStyles.DetailStyle, ColorPalette.Muted);
                    if (SelectedBook is { } selected && pending is null && !prompting && !groupingPrompting)
                        Button(ui, "set-manual-group",
                            selected.ManualGroup is null ? "Set group for selected…" : "Change selected group…",
                            "set-group:" + selected.Key, ColorPalette.PanelBorder, 40);
                    if (SelectedBook is { ManualGroup: not null } grouped && pending is null && !prompting &&
                        !groupingPrompting)
                        Button(ui, "remove-manual-group", "Remove selected group", "clear-group:" + grouped.Key,
                            ColorPalette.PanelBorder, 40);
                    if (groupingPrompting)
                    {
                        Label(ui, "group-name", groupName.Length == 0 ? "Type a group name…" : groupName.ToString(),
                            TextStyles.BodyStyle, ColorPalette.Foreground, growWidth: true, wrap: true,
                            fixedWidth: 250);
                        Label(ui, "group-help", "Enter saves · Esc cancels · Backspace edits",
                            TextStyles.DetailStyle, ColorPalette.Muted, fixedWidth: 250);
                        using (ui.OpenElement("group-actions", new()
                                   { Layout = new(ElementDirection.Row, Gap: 8) { Height = ElementSize.Fixed(38) } }))
                        {
                            Button(ui, "save-group", "Save", "save-group", ColorPalette.PanelBorder, 36);
                            Button(ui, "dismiss-group", "Cancel", "dismiss-group", ColorPalette.PanelBorder, 36);
                        }
                    }

                    BookGroup[] visibleGroups = groups.Skip(page * PageSize).Take(PageSize).ToArray();
                    for (int index = 0; index < visibleGroups.Length; index++)
                    {
                        BookGroup group = visibleGroups[index];
                        Button(ui, "group-choice-" + (page * PageSize + index),
                            $"{Shorten(group.Name, 23)} ({group.Count})",
                            "group:" + group.Key,
                            group.Key == visibleGroupKey ? new(.24f, .34f, .49f) : ColorPalette.Surface, 42);
                    }

                    Spacer(ui, "nav-space", growHeight: true);
                    using (ui.OpenElement("group-pages", new()
                           {
                               Layout = new(ElementDirection.Row, Gap: 8)
                                   { Width = ElementSize.Grow, Height = ElementSize.Fixed(40) }
                           }))
                    {
                        if (page > 0)
                            Button(ui, "previous-groups", "Previous", "previous-groups", ColorPalette.PanelBorder, 36);
                        if ((page + 1) * PageSize < groups.Count)
                            Button(ui, "next-groups", "Next", "next-groups", ColorPalette.PanelBorder, 36);
                    }
                }

                using (ui.OpenElement("right-container", new()
                       {
                           Layout = new(ElementDirection.Column)
                               { Width = ElementSize.Grow, Height = ElementSize.Grow },
                           Border = new ElementBorder(ColorPalette.PanelBorder)
                       }))
                {
                    using (ui.OpenElement("book-list", new()
                           {
                               Layout = new(ElementDirection.Column, Padding: 18, Gap: 12)
                                   { Width = ElementSize.Grow, Height = ElementSize.Grow },
                               Border = new ElementBorder(ColorPalette.PanelBorder)
                           }))
                    {
                        DescribeBookCards(ui,
                            groups.FirstOrDefault(group => group.Key == visibleGroupKey)?.Name ?? "All",
                            visibleGroupKey);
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
        if (groupingPrompting && action is not ("close" or "minimize" or "save-group" or "dismiss-group")) return;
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
                case "set-group":
                    StartGroupPrompt(selectedKey);
                    break;
                case "decrypt":
                    prompting = true;
                    passphrase.Clear();
                    break;
                case "save-group":
                    SaveManualGroup();
                    break;
                case "dismiss-group":
                    groupingPrompting = false;
                    groupingBookKey = null;
                    groupName.Clear();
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
                case "previous-groups":
                    page = Math.Max(0, page - 1);
                    break;
                case "next-groups":
                    page = Math.Min((BookGrouping.GetGroups(books).Count - 1) / PageSize, page + 1);
                    break;
                default:
                    if (action?.StartsWith("group:", StringComparison.Ordinal) == true)
                    {
                        selectedGroupKey = action[6..];
                        page = Math.Max(0,
                                   BookGrouping.GetGroups(books).ToList()
                                       .FindIndex(group => group.Key == selectedGroupKey)) /
                               PageSize;
                        bookPage = 0;
                        EnsureVisibleCoversLoaded();
                    }
                    else if (action?.StartsWith("select:", StringComparison.Ordinal) == true)
                        SelectBook(action[7..]);
                    else if (action?.StartsWith("download:", StringComparison.Ordinal) == true)
                        DownloadBook(action[9..]);
                    else if (action?.StartsWith("decrypt:", StringComparison.Ordinal) == true)
                        BeginPassphrasePrompt(action[8..]);
                    else if (action?.StartsWith("set-group:", StringComparison.Ordinal) == true)
                        StartGroupPrompt(action[10..]);
                    else if (action?.StartsWith("clear-group:", StringComparison.Ordinal) == true)
                        SaveManualGroup(action[12..], null);
                    else if (action == "previous-books")
                    {
                        bookPage = Math.Max(0, bookPage - 1);
                        EnsureVisibleCoversLoaded();
                    }
                    else if (action == "next-books")
                    {
                        bookPage = Math.Min((BookGrouping.Filter(books, selectedGroupKey).Count - 1) / CardsPerPage,
                            bookPage + 1);
                        EnsureVisibleCoversLoaded();
                    }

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
        if (groupingPrompting && input.Kind == WindowsUiInputKind.Character)
        {
            if (!char.IsControl(input.Character) && groupName.Length < 64) groupName.Append(input.Character);
            return true;
        }

        if (groupingPrompting && input.Kind == WindowsUiInputKind.KeyDown)
        {
            switch (input.Key)
            {
                case WindowsUiKey.Backspace:
                    if (groupName.Length > 0) groupName.Length--;
                    break;
                case WindowsUiKey.Escape:
                    groupingPrompting = false;
                    groupingBookKey = null;
                    groupName.Clear();
                    break;
                case WindowsUiKey.Enter:
                    SaveManualGroup();
                    break;
                case WindowsUiKey.V when input.Control:
                    string? pasted = new WindowsTextClipboard().ReadText();
                    if (pasted is not null)
                        foreach (char character in pasted.Where(character => !char.IsControl(character))
                                     .Take(64 - groupName.Length))
                            groupName.Append(character);
                    break;
            }

            return true;
        }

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
                        foreach (char character in pasted.Where(character => !char.IsControl(character))
                                     .Take(1024 - passphrase.Length))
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


    private void DescribeBookCards(UiBuilder ui, string groupName, string groupKey)
    {
        IReadOnlyList<Book> filtered = BookGrouping.Filter(books, groupKey);
        Label(ui, "group-heading", $"{groupName} · {filtered.Count} books", TextStyles.HeadingStyle,
            ColorPalette.Foreground);
        IReadOnlyList<Book> visible = filtered.Skip(bookPage * CardsPerPage).Take(CardsPerPage).ToArray();
        if (visible.Count == 0)
        {
            Label(ui, "empty", books.Count == 0 ? "Add an LCPL license to begin" : "No books in this group",
                TextStyles.BodyStyle, ColorPalette.Muted);
        }
        else
        {
            using (ui.OpenElement("book-cards", new()
                   {
                       Layout = new(ElementDirection.Row, Gap: 12)
                           { Width = ElementSize.Grow, Height = ElementSize.Fixed(300) }
                   }))
            {
                foreach (Book book in visible) DescribeBookCard(ui, book);
            }
        }

        using (ui.OpenElement("book-pages", new()
               {
                   Layout = new(ElementDirection.Row, Gap: 8)
                       { Width = ElementSize.Grow, Height = ElementSize.Fixed(38) }
               }))
        {
            if (bookPage > 0) Button(ui, "previous-books", "Previous", "previous-books", ColorPalette.PanelBorder, 36);
            Spacer(ui, "book-page-space");
            Label(ui, "book-page",
                filtered.Count == 0
                    ? "0 items"
                    : $"Page {bookPage + 1} of {(filtered.Count + CardsPerPage - 1) / CardsPerPage}",
                TextStyles.DetailStyle, ColorPalette.Muted);
            if ((bookPage + 1) * CardsPerPage < filtered.Count)
                Button(ui, "next-books", "Next", "next-books", ColorPalette.PanelBorder, 36);
        }

        if (prompting && SelectedBook is { } selected) DescribePassphrasePrompt(ui, selected);
        if (pending is not null) DescribeOperation(ui);
    }

    private void DescribeBookCard(UiBuilder ui, Book book)
    {
        using (ui.OpenElement("card-" + book.Key, new()
               {
                   Layout = new(ElementDirection.Column, Padding: 12, Gap: 8)
                       { Width = ElementSize.Grow, Height = ElementSize.Grow },
                   Background = new(book.Key == selectedKey ? new(.11f, .15f, .23f) : ColorPalette.ViewportSurface, 10),
                   Border = new ElementBorder(ColorPalette.PanelBorder),
                   Interaction = new("select:" + book.Key, 10)
               }))
        {
            using (ui.OpenElement("card-summary-" + book.Key, new()
                   {
                       Layout = new(ElementDirection.Row, Gap: 10)
                           { Width = ElementSize.Grow, Height = ElementSize.Fixed(128) }
                   }))
            {
                DescribeCardCover(ui, book);
                using (ui.OpenElement("card-metadata-" + book.Key, new()
                       {
                           Layout = new(ElementDirection.Column, Gap: 5)
                               { Width = ElementSize.Grow, Height = ElementSize.Grow }
                       }))
                {
                    Label(ui, "card-title-" + book.Key, Shorten(book.Title, 55), TextStyles.BodyStyle,
                        ColorPalette.Foreground,
                        wrap: true, fixedWidth: CardTextWidth);
                    string organization = book.Publisher is null
                        ? "Provider: " + book.Provider
                        : "Publisher: " + book.Publisher;
                    Label(ui, "card-publisher-" + book.Key, Shorten(organization, 50),
                        TextStyles.DetailStyle, ColorPalette.Muted, wrap: true, fixedWidth: CardTextWidth);
                    if (book.Authors is not null)
                        Label(ui, "card-authors-" + book.Key, "Author: " + Shorten(book.Authors, 42),
                            TextStyles.DetailStyle, ColorPalette.Muted, wrap: true, fixedWidth: CardTextWidth);
                }
            }

            if (metadataLookupKey == book.Key)
            {
                Label(ui, "metadata-loading-" + book.Key, "Loading item information online…",
                    TextStyles.DetailStyle, ColorPalette.Muted);
                using (ui.OpenElement("metadata-progress-" + book.Key, new()
                       {
                           Layout = new(ElementDirection.Row)
                               { Width = ElementSize.Fixed(210), Height = ElementSize.Fixed(6) },
                           Background = new(ColorPalette.PanelBorder, 3)
                       }))
                {
                    using (ui.OpenElement("metadata-progress-offset-" + book.Key, new()
                           {
                               Layout = new()
                               {
                                   Width = ElementSize.Fixed((float)(progressTime % 1.8 / 1.8 * 162)),
                                   Height = ElementSize.Grow
                               }
                           }))
                    {
                    }

                    using (ui.OpenElement("metadata-progress-fill-" + book.Key, new()
                           {
                               Layout = new() { Width = ElementSize.Fixed(48), Height = ElementSize.Grow },
                               Background = new(new DrawColor(.35f, .68f, .87f), 3)
                           }))
                    {
                    }
                }
            }
            else if (book.MetadataWarning is not null)
                Label(ui, "metadata-warning-" + book.Key, Shorten(book.MetadataWarning, 90),
                    TextStyles.DetailStyle, ColorPalette.Muted, wrap: true, fixedWidth: 315);
            else if (book.Publisher is null && book.Authors is null && !book.Downloaded)
                Label(ui, "metadata-placeholder-" + book.Key, "Details may be available after download.",
                    TextStyles.DetailStyle, ColorPalette.Muted, wrap: true, fixedWidth: 315);

            Label(ui, "manual-group-" + book.Key, "Group: " + (book.ManualGroup ?? "None"),
                TextStyles.DetailStyle, ColorPalette.Muted, fixedWidth: 315);
            if (pending is null && !prompting && !groupingPrompting)
            {
                using (ui.OpenElement("card-actions-" + book.Key, new()
                       {
                           Layout = new(ElementDirection.Row, Gap: 8)
                               { Width = ElementSize.Grow, Height = ElementSize.Fixed(40) }
                       }))
                {
                    Button(ui, "download-" + book.Key, book.Downloaded ? "Download again" : "Download",
                        "download:" + book.Key, ColorPalette.PanelBorder, 38);
                    if (book.Downloaded)
                        Button(ui, "decrypt-" + book.Key, "Decrypt…", "decrypt:" + book.Key, ColorPalette.PanelBorder,
                            38);
                }
            }
        }
    }

    private void DescribeCardCover(UiBuilder ui, Book book)
    {
        PixelImage? image = book.CoverFileName is { } fileName &&
                            coverCache.TryGetValue(book.Key, out CachedCover? cached) &&
                            string.Equals(cached.FileName, fileName, StringComparison.Ordinal)
            ? cached.Image
            : null;
        using (ui.OpenElement("cover-" + book.Key, new()
               {
                   Layout = new() { Width = ElementSize.Fixed(78), Height = ElementSize.Fixed(106) },
                   Background = new(ColorPalette.PanelBorder, 5),
                   Text = image is null ? new("EPUB", TextStyles.DetailStyle, ColorPalette.Muted) : null
               }))
        {
            if (image is { } pixels)
            {
                float scale = Math.Min(74f / pixels.Width, 102f / pixels.Height);
                using (ui.OpenElement("cover-image-" + book.Key, new()
                       {
                           Layout = new()
                           {
                               Width = ElementSize.Fixed(pixels.Width * scale),
                               Height = ElementSize.Fixed(pixels.Height * scale)
                           },
                           Image = new(pixels)
                       }))
                {
                }
            }
        }
    }

    private void DescribePassphrasePrompt(UiBuilder ui, Book book)
    {
        Label(ui, "passphrase-heading", "Unlock publication", TextStyles.BodyStyle, ColorPalette.Foreground);
        Label(ui, "hint",
            "Hint: " + Shorten(
                string.IsNullOrWhiteSpace(book.PassphraseHint) ? "No hint supplied." : book.PassphraseHint, 180),
            TextStyles.DetailStyle, ColorPalette.Muted, growWidth: true, wrap: true);
        Label(ui, "passphrase",
            passphrase.Length == 0 ? "Type passphrase…" : new string('●', Math.Min(32, passphrase.Length)) + " |",
            TextStyles.BodyStyle, ColorPalette.Foreground, growWidth: true);
        Label(ui, "passphrase-help", "Type or Ctrl+V to paste · Backspace to erase · Enter to unlock · Esc to cancel",
            TextStyles.DetailStyle, ColorPalette.Muted, growWidth: true, wrap: true);
        using (ui.OpenElement("passphrase-actions",
                   new() { Layout = new(ElementDirection.Row, Gap: 10) { Height = ElementSize.Fixed(40) } }))
        {
            Button(ui, "confirm-passphrase", "Unlock and save…", "confirm-passphrase", ColorPalette.PanelBorder, 40);
            Button(ui, "dismiss-passphrase", "Cancel", "dismiss-passphrase", ColorPalette.PanelBorder, 40);
        }
    }

    private void DescribeOperation(UiBuilder ui)
    {
        string operation = metadataLookupKey is not null ? "Loading item information online…" :
            downloading ? "Downloading publication…" : status;
        Label(ui, "operation", operation, TextStyles.BodyStyle, ColorPalette.Foreground, growWidth: true, wrap: true);
        if (downloading)
        {
            DownloadProgress progress = displayedProgress ?? new(0, null);
            string text = progress.TotalBytes is > 0 and var total
                ? $"{progress.Fraction:P0} · {FormatBytes(progress.ReceivedBytes)} / {FormatBytes(total)}"
                : $"{FormatBytes(progress.ReceivedBytes)} received · total unknown";
            Label(ui, "download-progress", text, TextStyles.BodyStyle, ColorPalette.Muted);
            using (ui.OpenElement("progress-track", new()
                   {
                       Layout = new(ElementDirection.Row)
                           { Width = ElementSize.Fixed(320), Height = ElementSize.Fixed(8) },
                       Background = new(ColorPalette.PanelBorder, 4)
                   }))
            {
                if (progress.Fraction is null)
                    using (ui.OpenElement("progress-offset", new()
                           {
                               Layout = new()
                               {
                                   Width = ElementSize.Fixed((float)(progressTime % 1.5 / 1.5 * 296)),
                                   Height = ElementSize.Grow
                               }
                           }))
                    {
                    }

                using (ui.OpenElement("progress-fill", new()
                       {
                           Layout = new()
                           {
                               Width =
                                   ElementSize.Fixed(progress.Fraction is { } fraction ? (float)fraction * 320 : 24),
                               Height = ElementSize.Grow
                           },
                           Background = new(new DrawColor(.35f, .68f, .87f), 4)
                       }))
                {
                }
            }
        }

        Button(ui, "cancel-operation", cancellation?.IsCancellationRequested == true ? "Cancelling…" : "Cancel",
            "cancel", new(.45f, .22f, .25f), 40);
    }

    private static string FormatBytes(long bytes) => bytes >= 1024 * 1024
        ? $"{bytes / (1024d * 1024):F1} MiB"
        : $"{bytes / 1024d:F1} KiB";

    private static string Shorten(string text, int limit) => text.Length <= limit ? text : text[..(limit - 1)] + "…";

    private PixelImage? ReadCover(Book? book)
    {
        if (book is null || workflow.CoverPath(book) is not { } path) return null;
        try
        {
            return WindowsImageDecoder.Decode(File.ReadAllBytes(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException
                                              or
                                              System.Runtime.InteropServices.COMException or NotSupportedException)
        {
            return null;
        }
    }

    private IReadOnlyList<Book> VisibleBooks()
    {
        IReadOnlyList<BookGroup> groups = BookGrouping.GetGroups(books);
        string visibleGroupKey = groups.Any(group => group.Key == selectedGroupKey) ? selectedGroupKey : "all";
        IReadOnlyList<Book> filtered = BookGrouping.Filter(books, visibleGroupKey);
        return filtered.Skip(bookPage * CardsPerPage).Take(CardsPerPage).ToArray();
    }

    private IReadOnlyDictionary<string, CachedCover> ReadCovers(IEnumerable<Book> targets,
        CancellationToken token = default)
    {
        var loaded = new Dictionary<string, CachedCover>(StringComparer.Ordinal);
        foreach (Book book in targets)
        {
            token.ThrowIfCancellationRequested();
            if (book.CoverFileName is { } fileName)
                loaded[book.Key] = new(fileName, ReadCover(book));
        }

        return loaded;
    }

    private void ApplyCovers(IReadOnlyDictionary<string, CachedCover>? loaded)
    {
        if (loaded is null || loaded.Count == 0) return;
        foreach ((string key, CachedCover cover) in loaded) coverCache[key] = cover;
        if (coverCache.Count <= MaxCachedCovers) return;
        HashSet<string> visibleKeys = VisibleBooks().Select(book => book.Key).ToHashSet(StringComparer.Ordinal);
        foreach (string key in coverCache.Keys.Where(key => !visibleKeys.Contains(key)).ToArray())
        {
            coverCache.Remove(key);
            if (coverCache.Count <= MaxCachedCovers) break;
        }
    }

    private void EnsureVisibleCoversLoaded()
    {
        Book[] missing = VisibleBooks()
            .Where(book => book.CoverFileName is { } fileName &&
                           (!coverCache.TryGetValue(book.Key, out CachedCover? cached) ||
                            !string.Equals(cached.FileName, fileName, StringComparison.Ordinal)))
            .ToArray();
        if (missing.Length == 0 || pendingCovers is not null) return;
        coverCancellation = new();
        CancellationToken token = coverCancellation.Token;
        pendingCovers = Task.Run(() => ReadCovers(missing, token));
        Host.Invalidate();
    }

    private void SelectBook(string key)
    {
        if (selectedKey == key) return;
        selectedKey = key;
        EnsureVisibleCoversLoaded();
    }

    private void BeginPassphrasePrompt(string key)
    {
        selectedKey = key;
        prompting = true;
        passphrase.Clear();
    }

    protected override void OnStarted() => LoadLibrary();

    private void LoadLibrary()
    {
        StartOperation(async token =>
        {
            IReadOnlyList<Book> loaded = await store.LoadBooksAsync(token);
            return new(Books: loaded, SelectedKey: loaded.FirstOrDefault()?.Key, Message: "Library loaded.",
                Covers: ReadCovers(loaded.Take(CardsPerPage), token));
        }, "Loading library…");
    }

    private void ImportBook()
    {
        if (!catalogLoaded) return;
        string? path = Host.ShowOpenFileDialog("Add LCPL license", [new("LCPL license", "*.lcpl")]);
        if (path is null) return;
        IReadOnlyList<Book> snapshot = books;
        selectedGroupKey = "all";
        page = 0;
        bookPage = 0;
        StartOperation(async token =>
        {
            Book book = await workflow.ImportAsync(path, snapshot, token);
            IReadOnlyList<Book> updated = snapshot.Any(item => item.Key == book.Key) ? snapshot : [.. snapshot, book];
            await store.SaveBooksAsync(updated, token);
            return new(Books: updated, SelectedKey: book.Key, Message: "Item added. Loading its available information.",
                Covers: ReadCovers([book], token), MetadataLookupKey: book.Key);
        }, "Importing license…");
    }

    private void DownloadBook(string? key = null)
    {
        Book? book = books.FirstOrDefault(item => item.Key == key) ?? SelectedBook;
        if (book is null) return;
        selectedKey = book.Key;
        IReadOnlyList<Book> snapshot = books;
        StartOperation(async token =>
        {
            Book downloaded = await workflow.DownloadAsync(book,
                new ProgressSink(value => Interlocked.Exchange(ref workerProgress, value)), token);
            IReadOnlyList<Book> updated =
                snapshot.Select(item => item.Key == downloaded.Key ? downloaded : item).ToArray();
            await store.SaveBooksAsync(updated, token);
            return new(Books: updated, SelectedKey: book.Key,
                Message: "Download complete. Decrypt and export when ready.",
                Covers: ReadCovers([downloaded], token));
        }, "Downloading publication…", isDownload: true);
    }

    private void StartMetadataLookup(string key)
    {
        Book? book = books.FirstOrDefault(item => item.Key == key);
        if (book is null) return;
        IReadOnlyList<Book> snapshot = books;
        StartOperation(async token =>
        {
            Book updatedBook;
            string message;
            try
            {
                Book? metadata = await workflow.LookupMetadataAsync(book, token);
                updatedBook = metadata ?? book with
                {
                    MetadataWarning =
                    "No lightweight metadata was available; download the publication to inspect its details."
                };
                message = metadata is null
                    ? "No lightweight metadata was available. Download remains available."
                    : "Item details loaded.";
            }
            catch (Exception exception) when (!token.IsCancellationRequested &&
                                              exception is HttpRequestException or InvalidDataException or IOException
                                                  or JsonException or OperationCanceledException)
            {
                updatedBook = book with
                {
                    MetadataWarning = "Online details could not be loaded; download remains available."
                };
                message = "Item added, but online details could not be loaded. Download remains available.";
            }

            IReadOnlyList<Book> updated =
                snapshot.Select(item => item.Key == updatedBook.Key ? updatedBook : item).ToArray();
            await store.SaveBooksAsync(updated, token);
            return new(Books: updated, SelectedKey: updatedBook.Key, Message: message);
        }, "Loading item information…", metadataKey: key);
    }

    private void StartGroupPrompt(string? key)
    {
        if (key is null || books.All(book => book.Key != key)) return;
        selectedKey = key;
        groupingBookKey = key;
        groupName.Clear();
        if (books.First(book => book.Key == key).ManualGroup is { } currentGroup) groupName.Append(currentGroup);
        groupingPrompting = true;
    }

    private void SaveManualGroup()
    {
        if (string.IsNullOrWhiteSpace(groupName.ToString()))
        {
            status = "Enter a group name, or remove the selected group from the navigation panel.";
            return;
        }

        string value = groupName.ToString().Trim();
        SaveManualGroup(groupingBookKey, value);
        groupingPrompting = false;
        groupingBookKey = null;
        groupName.Clear();
    }

    private void SaveManualGroup(string? key, string? value)
    {
        if (key is null || pending is not null) return;
        Book? target = books.FirstOrDefault(book => book.Key == key);
        if (target is null) return;
        string? normalized = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        IReadOnlyList<Book> updated =
            books.Select(book => book.Key == key ? book with { ManualGroup = normalized } : book).ToArray();
        selectedKey = key;
        selectedGroupKey = "all";
        page = 0;
        bookPage = 0;
        StartOperation(async token =>
        {
            await store.SaveBooksAsync(updated, token);
            return new(Books: updated, SelectedKey: key,
                Message: normalized is null ? "Manual group removed." : $"Added to {normalized}.");
        }, "Saving group…");
    }

    private void DecryptBook()
    {
        if (SelectedBook is not { } book || pending is not null) return;
        string secret = passphrase.ToString();
        passphrase.Clear();
        prompting = false;
        StartOperation(async token => new(Plaintext: await workflow.DecryptAsync(book, secret, token)),
            "Decrypting publication…");
    }

    private void StartOperation(Func<CancellationToken, Task<WorkResult>> operation, string message,
        bool isDownload = false, string? metadataKey = null)
    {
        if (pending is not null) return;
        cancellation = new();
        CancellationToken token = cancellation.Token;
        downloading = isDownload;
        metadataLookupKey = metadataKey;
        workerProgress = null;
        displayedProgress = null;
        status = message;
        pending = Task.Run(() => operation(token));
        Host.Invalidate();
    }

    protected override bool HasActiveAnimations() => pending is not null || pendingCovers is not null;

    protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds)
    {
        progressTime = elapsedSeconds;
        displayedProgress = Volatile.Read(ref workerProgress);
        if (pendingCovers is { IsCompleted: true } completedCovers)
        {
            pendingCovers = null;
            bool coversCanceled = coverCancellation?.IsCancellationRequested == true;
            coverCancellation?.Dispose();
            coverCancellation = null;
            try
            {
                IReadOnlyDictionary<string, CachedCover> loadedCovers = completedCovers.GetAwaiter().GetResult();
                if (!coversCanceled) ApplyCovers(loadedCovers);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
                /* Best-effort cover decode; missing covers fall back to the EPUB placeholder. */
            }

            EnsureVisibleCoversLoaded();
        }

        if (pending is not { IsCompleted: true } completed) return;
        pending = null;
        downloading = false;
        metadataLookupKey = null;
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
                catalogLoaded = true;
                SyncPagesForSelection();
            }

            ApplyCovers(result.Covers);
            EnsureVisibleCoversLoaded();
            status = result.Message;
            if (result.MetadataLookupKey is { } metadataKey) StartMetadataLookup(metadataKey);
            if (result.Plaintext is { } plaintext)
            {
                if (canceled)
                {
                    plaintext.Dispose();
                    status = "Cancelled.";
                    return;
                }

                ExportPublication(plaintext);
            }
        }
        catch (OperationCanceledException)
        {
            status = "Cancelled. Your imported license is still available.";
        }
        catch (Exception exception)
        {
            status = ErrorMessage(exception);
        }
    }

    private void SyncPagesForSelection()
    {
        IReadOnlyList<BookGroup> groups = BookGrouping.GetGroups(books);
        if (!groups.Any(group => group.Key == selectedGroupKey)) selectedGroupKey = "all";
        int groupIndex = groups.ToList().FindIndex(group => group.Key == selectedGroupKey);
        page = Math.Max(0, groupIndex) / PageSize;
        IReadOnlyList<Book> filtered = BookGrouping.Filter(books, selectedGroupKey);
        int selectedIndex = filtered.ToList().FindIndex(book => book.Key == selectedKey);
        int lastPage = Math.Max(0, (filtered.Count - 1) / CardsPerPage);
        bookPage = selectedIndex >= 0 ? selectedIndex / CardsPerPage : Math.Min(bookPage, lastPage);
    }

    private void ExportPublication(TemporaryPublication plaintext)
    {
        try
        {
            string title = SelectedBook?.Title ?? "Publication";
            string fileName = string.Concat(title.Select(character =>
                Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));
            string? destination = Host.ShowSaveFileDialog("Save decrypted EPUB", [new("EPUB publication", "*.epub")],
                Shorten(fileName, 100) + ".epub", "epub");
            StartOperation(async token =>
            {
                await workflow.ExportAsync(plaintext, destination, token);
                return new(Message: destination is null
                    ? "Export cancelled; temporary decrypted copy removed."
                    : "EPUB saved; temporary decrypted copy removed.");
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
        coverCancellation?.Cancel();
        try
        {
            if (pendingCovers is not null)
            {
                try
                {
                    pendingCovers.GetAwaiter().GetResult();
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception)
                {
                }
            }

            if (pending is not null)
            {
                TemporaryPublication? plaintext = null;
                try
                {
                    plaintext = pending.GetAwaiter().GetResult().Plaintext;
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception)
                {
                    /* Observed here; operation errors normally appear in the window. */
                }

                plaintext?.Dispose();
            }
        }
        finally
        {
            coverCancellation?.Dispose();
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