# ScratchGround.Designer.Web

The Designer in a browser: the shared engine ([ScratchGround.Designer.Core](../ScratchGround.Designer.Core/)) drawn on
a canvas by the browser host ([ScratchGround.Ui.Browser](../ScratchGround.Ui.Browser/)), on .NET's WebAssembly runtime.
The page and everything around the canvas are this project's own, in `wwwroot/`.

## Run it locally

Publish it, then serve the output folder as static files:

```
dotnet publish ScratchGround.Designer.Web -c Release -o artifacts/designer-web -p:CompressionEnabled=false
```

[ScratchGround.Web.AppHost](../Apps/ScratchGround.Web.AppHost/README.md) does this for you and serves it at
`/designer/` on the example server, next to the browser demos (the dashboard links it as "Designer").

## What it does

The whole editor works as on the desktop: New Blank Scene, the starter sample, the hierarchy and inspector, Preview,
the Animation Studio, Shape Studio, Sizes and the code view. Projects (`.csproj`) can't be opened yet; they will come
from a GitHub repository or the Designer agent.

| Action | In the browser |
| --- | --- |
| Open | A file picker. In Chrome and Edge it remembers the file, so Save writes back to it. |
| Save | Back to the opened file where the browser allows it (Chrome, Edge); otherwise a save picker or a download. |
| Save As | Always asks for a new file (a download where there is no save picker). |
| Export C# | Downloads the generated `.cs` file (and its companion with the partial split). |
| Unsaved work | Kept in the browser (IndexedDB) a moment after each change, and reopened when the page loads again. |
| Shortcuts | As on the desktop; on a Mac or iPad, Command works where the desktop uses Ctrl. |

The engine reads and writes files with `System.IO`; in the browser those land in .NET's in-memory file system under
`/work`, and `DesignerCanvas` copies picked files in and saved files out. No window buttons are shown, since the page
owns the browser window.

## Size

No compiler is loaded, so the publish is trimmed, with the engine and Roslyn's syntax assemblies kept whole (the
engine's scene files use reflection-based JSON, and the importers use Roslyn). About 26 MB on disk and 8.3 MB with
Brotli, most of it Roslyn (3.3 MB) and the runtime (1.1 MB).

## Files

| File | What it holds |
| --- | --- |
| `Program.cs` | Loads `designer-web.js`, mounts the Designer and restores unsaved work. |
| `DesignerCanvas.cs` | The browser shell: file actions, unsaved-work storage, input tweaks. |
| `WebFiles.cs` | The calls into `designer-web.js`. |
| `wwwroot/index.html`, `app.js`, `app.css` | The page and its entry script. |
| `wwwroot/designer-web.js` | File pickers, downloads and IndexedDB storage. |
