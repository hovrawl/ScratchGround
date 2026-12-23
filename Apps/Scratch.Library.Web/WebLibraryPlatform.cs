using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization;
using ScratchGround;

namespace Scratch.Library.Web;

/// <summary>
/// The browser's side of <see cref="ILibraryPlatform"/>: a file picker, the browser's image decoder, and browser
/// storage for the library's files. Every call into wwwroot/library-web.js is here.
/// </summary>
/// <remarks>
/// The scene reads and writes ordinary files under <see cref="LibraryFolder"/>, which is .NET's in-memory file system
/// while the page is open. After each change the files that changed are copied into IndexedDB, and on the next visit
/// they are copied back before the scene starts, so the library is still there after a reload. Decrypting and saving
/// an EPUB isn't offered on the web.
/// </remarks>
internal sealed partial class WebLibraryPlatform(BrowserUiHost host) : ILibraryPlatform
{
    internal const string ModuleName = "Scratch.Library.Web";
    internal const string ModuleUrl = "../library-web.js";
    internal const string LibraryFolder = "/library";
    private const string IndexKey = "index";
    private const string FilePrefix = "file:";

    // What was last stored, by path relative to the library folder, so only changed files are written again.
    private static readonly Dictionary<string, (long Length, DateTime Written)> Stored = new(StringComparer.Ordinal);
    private static readonly SemaphoreSlim SaveLock = new(1, 1);

    public bool HasWindowControls => false;

    // Unlocking strips a book's protection, so it's only built into a copy of the page that sits behind a login
    // (dotnet publish -p:LibraryUnlock=true); the public build leaves it out.
#if LIBRARY_UNLOCK
    public bool CanExport => true;
#else
    public bool CanExport => false;
#endif

    public bool TouchFirst { get; } = IsTouchFirst();

    public ITextClipboard? Clipboard => null;

    public void Invalidate() => host.Invalidate();

    public Task<PickedFile?> PickLicenseAsync() => PickAsync(".lcpl,application/vnd.readium.lcp.license.v1.0+json");

    public Task<PickedFile?> PickPublicationAsync() => PickAsync(".epub,application/epub+zip");

    private static async Task<PickedFile?> PickAsync(string accept)
    {
        string picked = await PickFileAsync(accept);
        if (picked.Length == 0)
        {
            return null;
        }

        PickedJson? file = JsonSerializer.Deserialize(picked, WebJson.Default.PickedJson);
        return file is null ? null : new PickedFile(file.Name, Convert.FromBase64String(file.Base64));
    }

    public async Task<string?> SaveFileAsync(string suggestedFileName, string sourcePath)
    {
        // A browser can't write to a chosen folder everywhere, so the file goes to the person's downloads.
        Download(suggestedFileName, Convert.ToBase64String(await File.ReadAllBytesAsync(sourcePath)));
        return suggestedFileName;
    }

    public void OpenLink(Uri address)
    {
        if (address.Scheme is "http" or "https")
        {
            OpenLinkInBrowser(address.AbsoluteUri);
        }
    }

    public async Task<PixelImage?> DecodeImageAsync(byte[] bytes)
    {
        string decoded = await DecodeImageAsync(Convert.ToBase64String(bytes), 320);
        if (decoded.Length == 0)
        {
            return null;
        }

        ImageJson? image = JsonSerializer.Deserialize(decoded, WebJson.Default.ImageJson);
        if (image is null || image.Width <= 0 || image.Height <= 0)
        {
            return null;
        }

        // The canvas gives straight (not premultiplied) RGBA; PixelImage wants premultiplied BGRA.
        byte[] pixels = Convert.FromBase64String(image.Rgba);
        for (int i = 0; i + 3 < pixels.Length; i += 4)
        {
            byte r = pixels[i], g = pixels[i + 1], b = pixels[i + 2], a = pixels[i + 3];
            pixels[i] = (byte)(b * a / 255);
            pixels[i + 1] = (byte)(g * a / 255);
            pixels[i + 2] = (byte)(r * a / 255);
        }

        return new PixelImage(image.Width, image.Height, pixels);
    }

    public Task SaveChangesAsync() => StoreFilesAsync();

    public void CloseWindow()
    {
    }

    public void MinimizeWindow()
    {
    }

    public bool MoveWindowBy(float deltaX, float deltaY) => false;

    /// <summary>Copies the library's files back from browser storage into the in-memory folder.</summary>
    internal static async Task RestoreFilesAsync()
    {
        Directory.CreateDirectory(LibraryFolder);
        try
        {
            string index = await StoreGetAsync(IndexKey);
            if (index.Length == 0)
            {
                return;
            }

            foreach (string relative in JsonSerializer.Deserialize(index, WebJson.Default.StringArray) ?? [])
            {
                if (!IsSafeRelativePath(relative))
                {
                    continue;
                }

                string base64 = await StoreGetAsync(FilePrefix + relative);
                if (base64.Length == 0)
                {
                    continue;
                }

                string path = Path.Combine(LibraryFolder, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllBytesAsync(path, Convert.FromBase64String(base64));
                var info = new FileInfo(path);
                Stored[relative] = (info.Length, info.LastWriteTimeUtc);
            }
        }
        catch (Exception exception) when (exception is JSException or JsonException or FormatException or IOException)
        {
            // A damaged store starts an empty library rather than stopping the page.
            Console.Error.WriteLine($"Couldn't restore the library from browser storage: {exception.Message}");
        }
    }

    private static async Task StoreFilesAsync()
    {
        await SaveLock.WaitAsync();
        try
        {
            Directory.CreateDirectory(LibraryFolder);
            var current = new List<string>();
            foreach (string path in Directory.EnumerateFiles(LibraryFolder, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(LibraryFolder, path).Replace('\\', '/');
                // Half-written downloads and temporary unlocked copies are never stored.
                if (relative.EndsWith(".partial", StringComparison.Ordinal) ||
                    relative.EndsWith(".plaintext.epub", StringComparison.Ordinal))
                {
                    continue;
                }

                current.Add(relative);
                var info = new FileInfo(path);
                if (Stored.TryGetValue(relative, out (long Length, DateTime Written) seen) &&
                    seen.Length == info.Length && seen.Written == info.LastWriteTimeUtc)
                {
                    continue;
                }

                await StorePutAsync(FilePrefix + relative, Convert.ToBase64String(await File.ReadAllBytesAsync(path)));
                Stored[relative] = (info.Length, info.LastWriteTimeUtc);
            }

            foreach (string gone in Stored.Keys.Except(current, StringComparer.Ordinal).ToArray())
            {
                await StoreDeleteAsync(FilePrefix + gone);
                Stored.Remove(gone);
            }

            await StorePutAsync(IndexKey, JsonSerializer.Serialize(current.ToArray(), WebJson.Default.StringArray));
        }
        finally
        {
            SaveLock.Release();
        }
    }

    private static bool IsSafeRelativePath(string relative) =>
        relative.Length > 0 && !Path.IsPathRooted(relative) &&
        !relative.Split('/', '\\').Any(part => part is "" or "." or "..");


    [JSImport("pickFile", ModuleName)]
    private static partial Task<string> PickFileAsync(string accept);

    [JSImport("download", ModuleName)]
    private static partial void Download(string name, string base64);

    [JSImport("openLink", ModuleName)]
    private static partial void OpenLinkInBrowser(string url);

    [JSImport("decodeImage", ModuleName)]
    private static partial Task<string> DecodeImageAsync(string base64, int maxHeight);

    [JSImport("storeGet", ModuleName)]
    private static partial Task<string> StoreGetAsync(string key);

    [JSImport("storePut", ModuleName)]
    private static partial Task StorePutAsync(string key, string value);

    [JSImport("storeDelete", ModuleName)]
    private static partial Task StoreDeleteAsync(string key);

    [JSImport("isTouchFirst", ModuleName)]
    private static partial bool IsTouchFirst();
}

internal sealed record PickedJson(string Name, string Base64);

internal sealed record ImageJson(int Width, int Height, string Rgba);

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(PickedJson))]
[JsonSerializable(typeof(ImageJson))]
[JsonSerializable(typeof(string[]))]
internal sealed partial class WebJson : JsonSerializerContext;
