# ScratchGround.Ui.Browser

The browser host for ScratchGround: it draws `ScratchGround.Ui.Core` scenes on a `<canvas>` that the app's own page
places, on .NET's own WebAssembly runtime (`browser-wasm`, `Microsoft.NET.Sdk.WebAssembly`).

- Targets: `net11.0`, and `net10.0` for NetWasm, which only compiles apps for `net10.0-netwasm`. Runs in Chrome,
  Edge, Firefox and Safari; no workload needed to build.
- The library and one JavaScript module (`wwwroot/scratchground.js`, served at
  `_content/ScratchGround.Ui.Browser/scratchground.js`). No page, template or dev server: the app owns those.
- Brings `ScratchGround.Ui.Core` and the SGUI build rules.

```csharp
var canvas = new MyCanvas();   // : BrowserUiCanvas(new BrowserUiHostOptions("app"))
await canvas.MountAsync();
```

| File | What it holds |
| --- | --- |
| `BrowserUiCanvas.cs` | The scene base class apps subclass, with the same hooks as `WindowsUiWindow` |
| `BrowserUiHost.cs` | Mounting, frames from `requestAnimationFrame`, input dispatch through the shared `FrameCore`, cursor, capture, caret timer, errors |
| `BrowserUiHostOptions.cs` | Canvas id, layout capacity, module URL, clear colour, caret interval |
| `BrowserInterop.cs` | Every call between C# and `scratchground.js`: imports only, plus the two callbacks handed over at mount |
| `BrowserEvents.cs` | The event kinds and numbers the module sends through the event callback |
| `BrowserFonts.cs` | CSS font strings and the canvas run measure that Core's line breaking (`TextLineLayout`) uses |
| `BrowserCommandEncoder.cs` | Draw commands to one op buffer and string table per frame |
| `BrowserImageCache.cs` | Uploads `PixelImage` pixels once per version |
| `BrowserKeys.cs` | DOM `KeyboardEvent.code` to `UiKey` |
| `wwwroot/scratchground.js` | Canvas, input and hidden text field listeners, frame scheduling, measuring, replaying the op buffer |

Read [The browser host](../docs/ui/browser-host.md) for setup and behaviour, and
ScratchGround.Web in [ScratchGround.Apps](https://github.com/hovrawl/ScratchGround.Apps) for a running example.
