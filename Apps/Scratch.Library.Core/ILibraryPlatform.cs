using ScratchGround;

namespace Scratch.Library;

/// <summary>A file the person picked: its name and contents.</summary>
/// <param name="Name">The file's name, without a folder.</param>
/// <param name="Bytes">The file's contents.</param>
public sealed record PickedFile(string Name, byte[] Bytes);

/// <summary>
/// What the library scene needs from the platform it runs on. The Windows app and the browser app each supply one;
/// everything else (the layout, the books, the work) is shared.
/// </summary>
public interface ILibraryPlatform
{
    /// <summary>Asks the host for another frame.</summary>
    void Invalidate();

    /// <summary>True when the scene draws its own window controls (minimize, close) and a drag region, as the
    /// borderless Windows window does. A web page has none.</summary>
    bool HasWindowControls { get; }

    /// <summary>True when decrypting a publication and saving it as a plain EPUB is offered here.</summary>
    bool CanExport { get; }

    /// <summary>True when the main pointer is a finger, so controls start at touch size.</summary>
    bool TouchFirst { get; }

    /// <summary>The clipboard, where the platform lets the scene read it; null where it can't.</summary>
    ITextClipboard? Clipboard { get; }

    /// <summary>Asks for an LCPL license file. Resolves to null when the person cancels.</summary>
    Task<PickedFile?> PickLicenseAsync();

    /// <summary>Asks for a publication (.epub) the person downloaded themselves. Resolves to null when they cancel.
    /// </summary>
    Task<PickedFile?> PickPublicationAsync();

    /// <summary>Saves a file the scene made (an unlocked EPUB) where the person chooses: a save dialog on the desktop,
    /// a download in a browser. Resolves to the name it was saved under, or null when they cancel. Only called where
    /// <see cref="CanExport"/> is true, and on the UI thread.</summary>
    Task<string?> SaveFileAsync(string suggestedFileName, string sourcePath);

    /// <summary>Opens a web address in the browser, from a button press.</summary>
    void OpenLink(Uri address);

    /// <summary>Decodes an image file (JPEG, PNG, GIF, WebP) into pixels, or null when it can't.</summary>
    Task<PixelImage?> DecodeImageAsync(byte[] bytes);

    /// <summary>Called after the library's files change, so a platform that keeps them elsewhere (browser storage)
    /// can store them. Desktop files are already on disk.</summary>
    Task SaveChangesAsync();

    /// <summary>Closes the window. Only called where <see cref="HasWindowControls"/> is true.</summary>
    void CloseWindow();

    /// <summary>Minimizes the window. Only called where <see cref="HasWindowControls"/> is true.</summary>
    void MinimizeWindow();

    /// <summary>Moves the window by a distance in DIPs; returns whether it moved. Only called where
    /// <see cref="HasWindowControls"/> is true.</summary>
    bool MoveWindowBy(float deltaX, float deltaY);
}
