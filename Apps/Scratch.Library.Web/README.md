# Scratch.Library.Web

The library app in a browser, on .NET's own WebAssembly runtime: the shared scene from
[Scratch.Library.Core](../Scratch.Library.Core/) on the browser host, with its own page in `wwwroot`.

```bash
dotnet publish Apps/Scratch.Library.Web -c Release -o artifacts/library-web
# serve artifacts/library-web/wwwroot with any static file server
```

| File | What it holds |
| --- | --- |
| `LibraryCanvas.cs` | The `BrowserUiCanvas` that passes every hook to `LibraryScene` |
| `WebLibraryPlatform.cs` | The browser side: file pickers, downloads, `createImageBitmap` decoding, IndexedDB storage, opening links |
| `wwwroot/library-web.js` | The JavaScript those calls go to |
| `wwwroot/index.html`, `app.js`, `app.css` | The page: one canvas filling the window, and the runtime's start |

The scene reads and writes files under `/library` in .NET's in-memory file system; after each change the files that
changed are copied to IndexedDB, and copied back before the scene starts, so the library survives a reload.

- **Downloads:** most publishers' servers don't let another site's page fetch a book. When that happens the card
  offers **Open link** (download it yourself) and **Add file** (bring the downloaded .epub in).
- **Unlocking** removes a book's protection, so it is built in only with `-p:LibraryUnlock=true`, for a copy behind a
  login. See [deploy/library-web](../../deploy/library-web/README.md).
