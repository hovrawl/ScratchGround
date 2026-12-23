using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Scratch.Library.Models;
using Scratch.Library.Services;
using ScratchGround;

namespace Scratch.Library;

/// <summary>
/// The library app itself, shared by the Windows window and the browser canvas: its state, what each button does, and
/// (in the partial files) how it is laid out. Hosts pass their hooks straight through: <see cref="Describe"/>,
/// <see cref="Activate"/>, <see cref="HandleInput"/>, <see cref="HasActiveAnimations"/>, <see cref="Advance"/> and
/// <see cref="PresentFrame"/>.
/// </summary>
/// <remarks>
/// One piece of work runs at a time (loading, importing, a download, a lookup, saving a group, decrypting), on
/// <see cref="Task.Run(Func{Task})"/>; its result is picked up on the UI thread in <see cref="Advance"/>, which the host
/// keeps calling while <see cref="HasActiveAnimations"/> is true. Loading and importing block the scene behind a
/// loader; a download or lookup shows on its own card and leaves the rest readable.
/// </remarks>
public sealed partial class LibraryScene : IDisposable
{
    private const int MaxCachedCovers = 48;

    private readonly ILibraryPlatform platform;
    private readonly BookWorkflow workflow;
    private readonly BookLibraryStore store;
    private readonly Dictionary<string, CachedCover> coverCache = new(StringComparer.Ordinal);

    private IReadOnlyList<Book> books = [];
    private string? selectedKey;
    private string selectedGroupKey = "all";
    private bool catalogLoaded;

    private Task<WorkResult>? pending;
    private CancellationTokenSource? cancellation;
    private DownloadProgress? workerProgress;
    private DownloadProgress? displayedProgress;
    private string? downloadKey;
    private string? metadataLookupKey;
    private Task<IReadOnlyDictionary<string, CachedCover>>? pendingCovers;
    private CancellationTokenSource? coverCancellation;
    private double now;

    private sealed record CachedCover(string FileName, PixelImage? Image);

    private sealed record WorkResult(
        IReadOnlyList<Book>? Books = null,
        string? SelectedKey = null,
        TemporaryPublication? Plaintext = null,
        string? Message = null,
        IReadOnlyDictionary<string, CachedCover>? Covers = null,
        string? MetadataLookupKey = null,
        bool IsError = false,
        string? FailedDownloadKey = null,
        Uri? FailedDownloadLink = null);

    // Books whose download the publisher's server refused to a browser, with the address to download them by hand.
    private readonly Dictionary<string, Uri?> failedDownloads = new(StringComparer.Ordinal);

    /// <summary>Creates the scene. Nothing is read until <see cref="Started"/>.</summary>
    /// <param name="platform">The host's file pickers, image decoder, storage and window.</param>
    /// <param name="directory">Where licenses, publications, covers and the catalog are kept; null for the desktop
    /// default under the local application data folder.</param>
    /// <param name="client">The HTTP client for downloads and lookups; null for one of the scene's own.</param>
    public LibraryScene(ILibraryPlatform platform, string? directory = null, HttpClient? client = null)
    {
        ArgumentNullException.ThrowIfNull(platform);
        this.platform = platform;
        workflow = new BookWorkflow(directory, client);
        store = new BookLibraryStore(directory);
        touchSizes = platform.TouchFirst;
    }

    private Book? SelectedBook => books.FirstOrDefault(book => book.Key == selectedKey);

    private bool IsWorking => pending is not null;

    /// <summary>True while a dialog with a text field is open, so the host keeps the caret blinking and (in a browser)
    /// the on-screen keyboard up.</summary>
    public bool IsTextEditorFocused => dialog is DialogKind.Group or DialogKind.Passphrase;

    /// <summary>True while work or cover loading is still running, for tests.</summary>
    internal bool IsWorkPending => pending is not null || pendingCovers is not null;

    /// <summary>The books shown, for tests.</summary>
    internal IReadOnlyList<Book> Books => books;

    /// <summary>Puts books on the shelf directly, for tests and screenshots.</summary>
    internal void SetBooks(IReadOnlyList<Book> value, string? selected = null)
    {
        books = value;
        selectedKey = selected;
        catalogLoaded = true;
    }

    /// <summary>Loads the library. Hosts call it once after the first frame.</summary>
    public void Started() => LoadLibrary();

    /// <summary>Runs a button's action.</summary>
    /// <param name="action">The action of the activated element (<see cref="ElementInteraction.Action"/>).</param>
    public void Activate(string? action)
    {
        if (action is null)
        {
            return;
        }

        if (HandleNoticeAction(action) || HandleDialogAction(action))
        {
            platform.Invalidate();
            return;
        }

        if (IsBusy || dialog != DialogKind.None)
        {
            return;
        }

        try
        {
            switch (action)
            {
                case "close":
                    platform.CloseWindow();
                    break;
                case "minimize":
                    platform.MinimizeWindow();
                    break;
                case "reload":
                    LoadLibrary();
                    break;
                case "add-book":
                    _ = ImportBookAsync();
                    break;
                case "add-samples":
                    AddSamples();
                    break;
                case "remove-samples":
                    RemoveSamples();
                    break;
                case "cancel":
                    cancellation?.Cancel();
                    break;
                default:
                    ActivateWithArgument(action);
                    break;
            }
        }
        catch (Exception exception)
        {
            Notify(ErrorMessage(exception), isError: true);
        }

        platform.Invalidate();
    }

    private void ActivateWithArgument(string action)
    {
        int colon = action.IndexOf(':');
        if (colon < 0)
        {
            return;
        }

        string verb = action[..colon];
        string argument = action[(colon + 1)..];
        switch (verb)
        {
            case "group":
                selectedGroupKey = argument;
                content.Model.ScrollTo(0);
                EnsureVisibleCoversLoaded();
                break;
            case "select":
                SelectBook(argument);
                break;
            case "download":
                if (!IsWorking)
                {
                    DownloadBook(argument);
                }

                break;
            case "decrypt":
                if (!IsWorking && platform.CanExport)
                {
                    OpenDialog(DialogKind.Passphrase, argument);
                }

                break;
            case "attach":
                _ = AttachPublicationAsync(argument);
                break;
            case "open-link":
                if (failedDownloads.TryGetValue(argument, out Uri? link) && link is not null)
                {
                    platform.OpenLink(link);
                }

                break;
            case "remove":
                if (!IsWorking)
                {
                    OpenDialog(DialogKind.Remove, argument);
                }

                break;
            case "set-group":
                if (!IsWorking)
                {
                    OpenDialog(DialogKind.Group, argument);
                }

                break;
        }
    }

    /// <summary>Takes input before the host's own handling.</summary>
    /// <returns>True when the scene changed and must be drawn again.</returns>
    public bool HandleInput(UiInputEvent input)
    {
        now = Math.Max(now, input.TimeSeconds);
        bool changed = TrackPointer(input);
        if (dialog != DialogKind.None)
        {
            return HandleDialogInput(input) || changed;
        }

        if (IsBusy)
        {
            return changed;
        }

        if (HandleScrolling(input))
        {
            hoveredPath = null;
            pressedPath = null;
            return true;
        }

        return HandleWindowDrag(input) || changed;
    }

    /// <summary>True while work, a fling, a notice or the caret needs frames.</summary>
    public bool HasActiveAnimations() =>
        pending is not null || pendingCovers is not null || IsFlinging || notices.Count > 0 || busyMessage is not null ||
        flashPath is not null;

    /// <summary>Moves the scene's clock on and picks up finished work.</summary>
    public void Advance(double elapsedSeconds)
    {
        now = Math.Max(now, elapsedSeconds);
        AdvanceScrolling(elapsedSeconds);
        AdvanceNotices();
        if (flashPath is not null && now >= flashUntil)
        {
            flashPath = null;
        }

        displayedProgress = Volatile.Read(ref workerProgress);
        PickUpCovers();
        PickUpWork();
    }

    private void PickUpCovers()
    {
        if (pendingCovers is not { IsCompleted: true } completedCovers)
        {
            return;
        }

        pendingCovers = null;
        bool canceled = coverCancellation?.IsCancellationRequested == true;
        coverCancellation?.Dispose();
        coverCancellation = null;
        try
        {
            IReadOnlyDictionary<string, CachedCover> loaded = completedCovers.GetAwaiter().GetResult();
            if (!canceled)
            {
                ApplyCovers(loaded);
            }
        }
        catch (Exception)
        {
            // Covers are best effort: a book without one gets a generated cover.
        }

        EnsureVisibleCoversLoaded();
    }

    private void PickUpWork()
    {
        if (pending is not { IsCompleted: true } completed)
        {
            return;
        }

        pending = null;
        downloadKey = null;
        metadataLookupKey = null;
        EndBusy();
        bool canceled = cancellation?.IsCancellationRequested == true;
        cancellation?.Dispose();
        cancellation = null;
        try
        {
            WorkResult result = completed.GetAwaiter().GetResult();
            if (result.Books is not null)
            {
                books = result.Books;
                selectedKey = result.SelectedKey ?? selectedKey;
                catalogLoaded = true;
                if (BookGrouping.GetGroups(books).All(group => group.Key != selectedGroupKey))
                {
                    selectedGroupKey = "all";
                }
            }

            ApplyCovers(result.Covers);
            EnsureVisibleCoversLoaded();
            foreach (string key in failedDownloads.Keys.ToArray())
            {
                if (key != result.FailedDownloadKey && books.FirstOrDefault(book => book.Key == key) is not { Downloaded: false })
                {
                    failedDownloads.Remove(key);
                }
            }

            if (result.FailedDownloadKey is { } failedKey)
            {
                failedDownloads[failedKey] = result.FailedDownloadLink;
            }

            if (result.Message is { } message)
            {
                Notify(message, result.IsError);
            }

            if (result.MetadataLookupKey is { } metadataKey)
            {
                StartMetadataLookup(metadataKey);
            }

            if (result.Plaintext is { } plaintext)
            {
                if (canceled)
                {
                    plaintext.Dispose();
                    Notify("Cancelled.");
                    return;
                }

                _ = ExportPublicationAsync(plaintext);
            }
        }
        catch (OperationCanceledException)
        {
            Notify("Cancelled. Your imported license is still here.");
        }
        catch (Exception exception)
        {
            Notify(ErrorMessage(exception), isError: true);
        }
    }

    private void LoadLibrary()
    {
        StartOperation(async token =>
        {
            IReadOnlyList<Book> loaded = await store.LoadBooksAsync(token);
            return new WorkResult(Books: loaded, SelectedKey: loaded.FirstOrDefault()?.Key,
                Covers: await ReadCoversAsync(loaded.Take(12), token));
        }, blockingMessage: "Opening your library…");
    }

    private async Task ImportBookAsync()
    {
        if (!catalogLoaded || IsWorking)
        {
            return;
        }

        PickedFile? file = await platform.PickLicenseAsync();
        if (file is null)
        {
            return;
        }

        IReadOnlyList<Book> snapshot = books;
        selectedGroupKey = "all";
        StartOperation(async token =>
        {
            Book book = await workflow.ImportAsync(file.Name, file.Bytes, snapshot, token);
            bool duplicate = snapshot.Any(item => item.Key == book.Key);
            IReadOnlyList<Book> updated = duplicate ? snapshot : [.. snapshot, book];
            await store.SaveBooksAsync(updated, token);
            await platform.SaveChangesAsync();
            return new WorkResult(Books: updated, SelectedKey: book.Key,
                Message: duplicate ? "That book is already in your library." : $"Added “{Shorten(book.Title, 60)}”.",
                Covers: await ReadCoversAsync([book], token), MetadataLookupKey: duplicate ? null : book.Key);
        }, blockingMessage: "Adding the license…");
        platform.Invalidate();
    }

    private void AddSamples()
    {
        IReadOnlyList<Book> snapshot = books;
        Book[] samples = SampleBooks.Create().Where(sample => snapshot.All(book => book.Key != sample.Key)).ToArray();
        if (samples.Length == 0)
        {
            Notify("The sample books are already on your shelf.");
            return;
        }

        IReadOnlyList<Book> updated = [.. snapshot, .. samples];
        StartOperation(async token =>
        {
            await store.SaveBooksAsync(updated, token);
            await platform.SaveChangesAsync();
            return new WorkResult(Books: updated, SelectedKey: samples[0].Key,
                Message: $"Added {samples.Length} sample books. They're made up, with nothing to download.");
        });
    }

    private void RemoveSamples()
    {
        IReadOnlyList<Book> updated = books.Where(book => !SampleBooks.IsSample(book)).ToArray();
        StartOperation(async token =>
        {
            await store.SaveBooksAsync(updated, token);
            await platform.SaveChangesAsync();
            return new WorkResult(Books: updated, SelectedKey: updated.FirstOrDefault()?.Key,
                Message: "Removed the sample books.");
        });
    }

    private void DownloadBook(string key)
    {
        Book? book = books.FirstOrDefault(item => item.Key == key);
        if (book is null || SampleBooks.IsSample(book))
        {
            return;
        }

        selectedKey = book.Key;
        IReadOnlyList<Book> snapshot = books;
        downloadKey = book.Key;
        failedDownloads.Remove(book.Key);
        StartOperation(async token =>
        {
            Book downloaded;
            try
            {
                downloaded = await workflow.DownloadAsync(book,
                    new ProgressSink(value => Interlocked.Exchange(ref workerProgress, value)), token);
            }
            catch (HttpRequestException) when (!token.IsCancellationRequested)
            {
                // In a browser this is usually the publisher's server not letting another site's page fetch the book.
                Uri? link = await workflow.PublicationLinkAsync(book, token);
                return new WorkResult(IsError: true, FailedDownloadKey: book.Key, FailedDownloadLink: link,
                    Message: link is null
                        ? "The download didn't work. Check your connection, then try again."
                        : "The publisher's server didn't let this page download the book. Open its link to download it, then use Add file.");
            }

            IReadOnlyList<Book> updated = snapshot.Select(item => item.Key == downloaded.Key ? downloaded : item).ToArray();
            await store.SaveBooksAsync(updated, token);
            await platform.SaveChangesAsync();
            return new WorkResult(Books: updated, SelectedKey: book.Key,
                Message: $"Downloaded “{Shorten(downloaded.Title, 60)}”.",
                Covers: await ReadCoversAsync([downloaded], token));
        });
    }

    private async Task AttachPublicationAsync(string key)
    {
        Book? book = books.FirstOrDefault(item => item.Key == key);
        if (book is null || IsWorking)
        {
            return;
        }

        PickedFile? file = await platform.PickPublicationAsync();
        if (file is null)
        {
            return;
        }

        selectedKey = key;
        IReadOnlyList<Book> snapshot = books;
        StartOperation(async token =>
        {
            Book attached = await workflow.AttachPublicationAsync(book, file.Bytes, token);
            IReadOnlyList<Book> updated = snapshot.Select(item => item.Key == attached.Key ? attached : item).ToArray();
            await store.SaveBooksAsync(updated, token);
            await platform.SaveChangesAsync();
            return new WorkResult(Books: updated, SelectedKey: key, Message: $"Added the file for “{Shorten(attached.Title, 60)}”.",
                Covers: await ReadCoversAsync([attached], token));
        }, blockingMessage: "Adding the publication…");
        platform.Invalidate();
    }

    private void StartMetadataLookup(string key)
    {
        Book? book = books.FirstOrDefault(item => item.Key == key);
        if (book is null)
        {
            return;
        }

        IReadOnlyList<Book> snapshot = books;
        metadataLookupKey = key;
        StartOperation(async token =>
        {
            Book updatedBook;
            string? message = null;
            try
            {
                Book? metadata = await workflow.LookupMetadataAsync(book, token);
                updatedBook = metadata ?? book with
                {
                    MetadataWarning = "No details were published online; downloading the book may show them."
                };
            }
            catch (Exception exception) when (!token.IsCancellationRequested &&
                                              exception is HttpRequestException or InvalidDataException or IOException
                                                  or JsonException or OperationCanceledException)
            {
                updatedBook = book with
                {
                    MetadataWarning = "Online details couldn't be loaded. You can still download the book."
                };
                message = "Couldn't load the book's details online. You can still download it.";
            }

            IReadOnlyList<Book> updated = snapshot.Select(item => item.Key == updatedBook.Key ? updatedBook : item).ToArray();
            await store.SaveBooksAsync(updated, token);
            await platform.SaveChangesAsync();
            return new WorkResult(Books: updated, SelectedKey: updatedBook.Key, Message: message);
        });
    }

    private void SaveManualGroup(string? key, string? value)
    {
        if (key is null || IsWorking)
        {
            return;
        }

        Book? target = books.FirstOrDefault(book => book.Key == key);
        if (target is null)
        {
            return;
        }

        string? normalized = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        IReadOnlyList<Book> updated = books.Select(book => book.Key == key ? book with { ManualGroup = normalized } : book)
            .ToArray();
        selectedKey = key;
        StartOperation(async token =>
        {
            await store.SaveBooksAsync(updated, token);
            await platform.SaveChangesAsync();
            return new WorkResult(Books: updated, SelectedKey: key,
                Message: normalized is null ? "Removed from its group." : $"Added to {normalized}.");
        });
    }

    private void RemoveBook(string? key)
    {
        Book? book = books.FirstOrDefault(item => item.Key == key);
        if (book is null || IsWorking)
        {
            return;
        }

        IReadOnlyList<Book> updated = books.Where(item => item.Key != book.Key).ToArray();
        coverCache.Remove(book.Key);
        failedDownloads.Remove(book.Key);
        StartOperation(async token =>
        {
            // The catalog is saved first, so a failure part way through never leaves a book listed without its files.
            await store.SaveBooksAsync(updated, token);
            if (!SampleBooks.IsSample(book))
            {
                workflow.Remove(book);
            }

            await platform.SaveChangesAsync();
            return new WorkResult(Books: updated, SelectedKey: updated.FirstOrDefault()?.Key,
                Message: $"Removed “{Shorten(book.Title, 60)}”.");
        });
    }

    private void DecryptBook(string key, string secret)
    {
        Book? book = books.FirstOrDefault(item => item.Key == key);
        if (book is null || IsWorking || !platform.CanExport)
        {
            return;
        }

        selectedKey = key;
        StartOperation(async token => new WorkResult(Plaintext: await workflow.DecryptAsync(book, secret, token)),
            blockingMessage: "Unlocking the publication…");
    }

    private async Task ExportPublicationAsync(TemporaryPublication plaintext)
    {
        using (plaintext)
        {
            try
            {
                string title = SelectedBook?.Title ?? "Publication";
                string fileName = string.Concat(title.Select(character =>
                    Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));
                string? saved = await platform.SaveFileAsync(Shorten(fileName, 100) + ".epub", plaintext.Path);
                Notify(saved is null
                    ? "Not saved. The unlocked copy was removed."
                    : $"Saved {saved}. The temporary unlocked copy was removed.");
            }
            catch (Exception exception)
            {
                Notify(ErrorMessage(exception), isError: true);
            }
        }

        platform.Invalidate();
    }

    private void StartOperation(Func<CancellationToken, Task<WorkResult>> operation, string? blockingMessage = null)
    {
        if (pending is not null)
        {
            return;
        }

        cancellation = new CancellationTokenSource();
        CancellationToken token = cancellation.Token;
        workerProgress = null;
        displayedProgress = null;
        if (blockingMessage is not null)
        {
            ShowBusy(blockingMessage);
        }

        pending = Task.Run(() => operation(token));
        platform.Invalidate();
    }

    private void SelectBook(string key)
    {
        if (selectedKey == key)
        {
            return;
        }

        selectedKey = key;
        EnsureVisibleCoversLoaded();
    }

    private async Task<IReadOnlyDictionary<string, CachedCover>> ReadCoversAsync(IEnumerable<Book> targets,
        CancellationToken token = default)
    {
        var loaded = new Dictionary<string, CachedCover>(StringComparer.Ordinal);
        foreach (Book book in targets)
        {
            token.ThrowIfCancellationRequested();
            if (book.CoverFileName is { } fileName)
            {
                loaded[book.Key] = new CachedCover(fileName, await ReadCoverAsync(book));
            }
        }

        return loaded;
    }

    private async Task<PixelImage?> ReadCoverAsync(Book book)
    {
        if (workflow.CoverPath(book) is not { } path || !File.Exists(path))
        {
            return null;
        }

        try
        {
            return await platform.DecodeImageAsync(await File.ReadAllBytesAsync(path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException
                                              or NotSupportedException or InvalidOperationException
                                              or System.Runtime.InteropServices.ExternalException)
        {
            return null;
        }
    }

    private void ApplyCovers(IReadOnlyDictionary<string, CachedCover>? loaded)
    {
        if (loaded is null || loaded.Count == 0)
        {
            return;
        }

        foreach ((string key, CachedCover cover) in loaded)
        {
            coverCache[key] = cover;
        }

        if (coverCache.Count <= MaxCachedCovers)
        {
            return;
        }

        HashSet<string> visible = VisibleBooks().Select(book => book.Key).ToHashSet(StringComparer.Ordinal);
        foreach (string key in coverCache.Keys.Where(key => !visible.Contains(key)).ToArray())
        {
            coverCache.Remove(key);
            if (coverCache.Count <= MaxCachedCovers)
            {
                break;
            }
        }
    }

    private void EnsureVisibleCoversLoaded()
    {
        Book[] missing = VisibleBooks()
            .Where(book => book.CoverFileName is { } fileName &&
                           (!coverCache.TryGetValue(book.Key, out CachedCover? cached) ||
                            !string.Equals(cached.FileName, fileName, StringComparison.Ordinal)))
            .Take(12)
            .ToArray();
        if (missing.Length == 0 || pendingCovers is not null)
        {
            return;
        }

        coverCancellation = new CancellationTokenSource();
        CancellationToken token = coverCancellation.Token;
        pendingCovers = Task.Run(() => ReadCoversAsync(missing, token));
        platform.Invalidate();
    }

    private IReadOnlyList<Book> VisibleBooks()
    {
        string groupKey = BookGrouping.GetGroups(books).Any(group => group.Key == selectedGroupKey)
            ? selectedGroupKey
            : "all";
        return BookGrouping.Filter(books, groupKey);
    }

    private static string ErrorMessage(Exception exception) => exception switch
    {
        CryptographicException => "Couldn't unlock this publication. Check the passphrase and try again.",
        HttpRequestException => "The download didn't work. Check your connection and the license's link, then try again.",
        FileNotFoundException => "A saved file is missing. Add or download the book again.",
        UnauthorizedAccessException => "That place can't be written to. Choose another and try again.",
        PlatformNotSupportedException => "This step isn't available here.",
        _ => "That didn't work. The file may be invalid or unsupported; try again with a valid LCPL license."
    };

    internal static string Shorten(string text, int limit) => text.Length <= limit ? text : text[..(limit - 1)] + "…";

    /// <summary>Cancels running work and removes any temporary unlocked copy.</summary>
    public void Dispose()
    {
        ClearField();
        cancellation?.Cancel();
        coverCancellation?.Cancel();
        try
        {
            if (pending is not null)
            {
                try
                {
                    pending.GetAwaiter().GetResult().Plaintext?.Dispose();
                }
                catch (Exception)
                {
                    // Observed here; errors normally show as notices.
                }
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
}
