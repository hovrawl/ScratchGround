# Scratch.Library

An example app for ScratchGround.Ui. It references the library as a project, so it always builds against
the library in the same commit; your own app would use the `ScratchGround.Ui` package and the same code.

A small e-book library for LCP-protected publications. Add an `.lcpl` license file and the app shows the title at
once, looks up typed metadata links in the background, downloads the publication with progress and Cancel, reads the
cover, author and publisher from the EPUB, and groups books by All, author, publisher and your own groups. To export,
you type the passphrase and choose where to save a decrypted EPUB.

```powershell
dotnet run --project Apps\Scratch.Library
```

Licenses and encrypted publications are kept under `%LOCALAPPDATA%\ScratchGround\Library`. The passphrase is never
saved, and temporary decrypted files are deleted after export, cancel, failure or shutdown. The LCP support covers a
subset of license profiles, not all of them.

| Feature | Where to look |
| --- | --- |
| A whole app in one `WindowsUiWindow` subclass with an inline `Describe` (the Designer can open it as a view) | `LibraryWindow.cs` |
| Loading data in `OnStarted` | `LibraryWindow.OnStarted` |
| Running work on `Task.Run` and picking up results on the UI thread: `HasActiveAnimations` returns true while work is pending, so the host keeps calling `AdvanceAnimations`, which checks the task | `LibraryWindow.HasActiveAnimations`, `LibraryWindow.AdvanceAnimations` |
| Download progress written by a worker and read with `Volatile.Read` on the UI thread | `LibraryWindow.AdvanceAnimations` |
| Decoding cover images with `WindowsImageDecoder` into `PixelImage` | `LibraryWindow.ReadCover` |
| Open and save file dialogs | `LibraryWindow.cs` (`Host.ShowOpenFileDialog`, `Host.ShowSaveFileDialog`) |
| A masked passphrase field built from raw `Character` and `KeyDown` input instead of `TextEditor` | `LibraryWindow.OnInput`, `LibraryWindow.DescribePassphrasePrompt` |
| Grouping and paging app data before describing it | `Services/BookGrouping.cs` |

> **Warning:** Never touch the UI or call `Host.Invalidate` from a worker thread. The Library only reads results on
> the UI thread, as shown above. See [The Windows host](../../docs/ui/windows-host.md).

More example apps: [Example apps](../../docs/examples.md#scratchlibrary).
