# Scratch.Library

The library app on Windows: a borderless window that hands every hook to the shared scene in
[Scratch.Library.Core](../Scratch.Library.Core/). It references the library as a project, so it always builds against
the library in the same commit; your own app would use the `ScratchGround.Ui` package and the same code.

```powershell
dotnet run --project Apps\Scratch.Library
```

| File | What it holds |
| --- | --- |
| `LibraryWindow.cs` | The `WindowsUiWindow` that passes `Describe`, activation, input, animation and presentation to `LibraryScene` |
| `WindowsLibraryPlatform.cs` | The Windows side: open and save dialogs, `WindowsImageDecoder`, the clipboard, moving and closing the window |
| `LibraryInput.cs` | Windows input to the core's `UiInputEvent` (pixels to DIPs) |
| `WindowState.cs` | Moving the borderless window by whole pixels |

Licenses and encrypted publications are kept under `%LOCALAPPDATA%\ScratchGround\Library`. Unlocking (decrypting a
book with its passphrase and saving a plain EPUB) is offered here. The browser app is
[Scratch.Library.Web](../Scratch.Library.Web/); see [Example apps](../../docs/examples.md#scratchlibrary).
