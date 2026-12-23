using System.Diagnostics;
using ScratchGround;

namespace Scratch.Library;

/// <summary>The Windows side of <see cref="ILibraryPlatform"/>: the window's own dialogs, the Windows image decoder, the
/// clipboard, and moving, minimizing and closing the borderless window. Files are already on disk, under
/// <c>%LOCALAPPDATA%\ScratchGround\Library</c>.</summary>
internal sealed class WindowsLibraryPlatform(LibraryWindow window, WindowState windowState) : ILibraryPlatform
{
    private readonly WindowsTextClipboard clipboard = new();

    public bool HasWindowControls => true;

    public bool CanExport => true;

    public bool TouchFirst => false;

    public ITextClipboard? Clipboard => clipboard;

    public void Invalidate() => window.Host.Invalidate();

    public Task<PickedFile?> PickLicenseAsync() =>
        Pick("Add LCPL license", new WindowsUiFileDialogFilter("LCPL license", "*.lcpl"));

    public Task<PickedFile?> PickPublicationAsync() =>
        Pick("Add the downloaded publication", new WindowsUiFileDialogFilter("EPUB publication", "*.epub"));

    private async Task<PickedFile?> Pick(string title, WindowsUiFileDialogFilter filter)
    {
        string? path = window.Host.ShowOpenFileDialog(title, [filter]);
        return path is null ? null : new PickedFile(Path.GetFileName(path), await File.ReadAllBytesAsync(path));
    }

    public async Task<string?> SaveFileAsync(string suggestedFileName, string sourcePath)
    {
        string? destination = window.Host.ShowSaveFileDialog("Save the unlocked EPUB",
            [new WindowsUiFileDialogFilter("EPUB publication", "*.epub")], suggestedFileName, "epub");
        if (destination is null)
        {
            return null;
        }

        string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            await Task.Run(() => File.Copy(sourcePath, temporary, overwrite: true));
            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }

        return Path.GetFileName(destination);
    }

    public Task<PixelImage?> DecodeImageAsync(byte[] bytes) => Task.FromResult<PixelImage?>(WindowsImageDecoder.Decode(bytes));

    public Task SaveChangesAsync() => Task.CompletedTask;

    public void OpenLink(Uri address) => Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true });

    public void CloseWindow() => window.Host.Close();

    public void MinimizeWindow() => window.Host.Minimize();

    public bool MoveWindowBy(float deltaX, float deltaY)
    {
        uint dpi = window.Host.Dpi;
        return windowState.MoveByPixels(LibraryInput.ToPixels(deltaX, dpi), LibraryInput.ToPixels(deltaY, dpi),
            window.Host.SetBounds);
    }
}
