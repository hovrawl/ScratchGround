# The browser host

`ScratchGround.Ui.Browser` draws ScratchGround scenes on a `<canvas>` in a web page, on .NET's own WebAssembly runtime
(`browser-wasm`). This page covers project setup, how the page starts the runtime, `BrowserUiCanvas` and its hooks,
input, text, drawing, and what isn't done yet. The example is [ScratchGround.Web](../examples.md#scratchgroundweb).

The browser host is the second host beside [the Windows host](windows-host.md). Both build on
`ScratchGround.Ui.Core`, so describing UI, layout, presentation, animation and `TextEditor` work the same way; only the
host's own types differ.

## The app owns the page and the server

ScratchGround ships no page, template, dev server or loading screen. The browser host is a library plus one small
JavaScript module (`_content/ScratchGround.Ui.Browser/scratchground.js`) that it loads itself. The app decides:

- which server serves the files, and its headers (content security policy, caching, compression);
- the HTML around the canvas, and the canvas's size and position (with CSS);
- how the runtime starts and what the page shows while it loads;
- routes, sign-in and any other endpoints.

The host only needs the canvas's id and the published `_framework/` and `_content/` folders reachable from the page.
Several canvases on one page each get their own `BrowserUiCanvas`.

## Project setup

Two projects, the way `ScratchGround.Web.Client` and `ScratchGround.Web.Server` in [ScratchGround.Apps](https://github.com/hovrawl/ScratchGround.Apps) do it:

```xml
<!-- The WebAssembly app: only builds _framework/ and _content/. -->
<Project Sdk="Microsoft.NET.Sdk.WebAssembly">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <OutputType>Exe</OutputType>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="ScratchGround.Ui.Browser" Version="0.3.0" />
  </ItemGroup>
</Project>
```

No workload is needed: the runtime comes from NuGet. Publish it with
`dotnet publish -c Release -o <folder>`; the files to serve are in `<folder>/wwwroot`, with Brotli and gzip copies next
to each file.

The page starts the runtime and runs `Main`:

```html
<canvas id="app"></canvas>
<script type="module">
  import { dotnet } from "./_framework/dotnet.js";
  const runtime = await dotnet.create();
  await runtime.runMain();
</script>
```

`Main` mounts the scene and may return; the runtime keeps running and the host keeps drawing:

```csharp
var canvas = new MyCanvas();   // a BrowserUiCanvas built with new BrowserUiHostOptions("app")
await canvas.MountAsync();
```

A strict content security policy works: `script-src 'self' 'wasm-unsafe-eval'` with no inline script (put the page's
script in its own file). Serve `.wasm` as `application/wasm`, and `.dat` and `.webcil` files as binary.

## BrowserUiCanvas

`BrowserUiCanvas` is the browser's `WindowsUiWindow`: subclass it and override the same hooks, called in the same order.

| Hook | When it runs |
| --- | --- |
| `Describe(UiBuilder, ITextLayoutMeasurer)` | The first frame and every redraw, writing into the host-owned `UiBuilder`. The measurer also implements `ITextEditorLayout`. |
| `OnActivate(ArrangedElement)` | A primary press and release (click or tap) on the same interactive element. |
| `OnInput(UiInputEvent)` | Every input event. Return true to redraw; for keys, text and wheel, true also stops the browser's own handling. |
| `IsTextEditorFocused()` | Checked after input. While true and the canvas has focus, `CaretBlink` ticks arrive and text goes through the host's hidden text field. |
| `HasActiveAnimations()` / `AdvanceAnimations(elapsed, delta)` | Animation frames, on `requestAnimationFrame`, only while it returns true. |
| `PresentFrame(ElementFrame)` | Map the arranged frame for animation, or put editor snapshots and extra draw commands into it. |
| `OnStarted()` | Once, after the first frame. |
| `DisposeApplicationResources()` | Once, from `Dispose`, after the host has unmounted. |

`Host` (a `BrowserUiHost`) gives `Invalidate()`, `TrimCaches()`, `Focus()`, `CapturePointer()` and `ReleasePointerCapture()`,
`SetCursorOverride`, `Width`, `Height` and `DevicePixelRatio`, `NowSeconds`, `TextLayout` and `Clipboard`.
`Stopped` completes when the canvas unmounts, or faults with the exception that stopped it.

Frames are drawn only when something changed: an input hook that returned true, an activation, `Invalidate()`, a
resize or running animations. There is no loop while idle. Each frame is one call into JavaScript, which replays the
frame's draw commands on the canvas's 2D context, clipped to the area that changed, or with WebGL (see
[Renderers](#renderers-canvas-2d-or-webgl)).

## Input

Input arrives as the platform-neutral `UiInputEvent` from `ScratchGround.Ui.Core`, not the Windows host's
`WindowsUiInputEvent`. The kinds and fields mirror the Windows ones, with these differences:

- **Positions are in DIPs** (CSS pixels) in `X` and `Y`, the same units as layout, so hit test with
  `ElementFrame.HitTest(x, y)` and pass them straight to `TextEditor.PointerDown`.
- **Text, not characters.** `UiInputKind.Text` carries a string: typed text, a committed IME composition, an emoji
  from the system picker, or pasted text. Control characters are never sent, so Enter arrives only as a `KeyDown`; a
  multi-line editor app calls `editor.Character('\r', layout)` for it.
- **Keys** are `UiKey`, with the same names as `WindowsUiKey` plus `Meta` (the Windows key, or Command on a Mac).
  `UiInputEvent.Meta` is set while it's held; Mac users expect Command shortcuts where Windows uses Ctrl.
- **Pointer kinds:** `PointerKind` says mouse, touch or pen. Touch and pen press as the primary button. The canvas
  sets `touch-action: none`, so the page itself doesn't scroll under a finger; `ScrollArea.HandleTouch` drags and
  flings the scene's own scroll areas instead. A finger or pen that moves more than 10 DIPs drops its press, so a
  drag never clicks.
- **Pinch:** a second finger on the canvas cancels the first finger's press and turns the pair into
  `UiInputKind.Pinch` events: `Scale` is the change in the distance between the fingers since the last one, the position
  is the midpoint, and `IsRepeat` is false on the first event of a pinch. Neither finger sends pointer events again
  until both lift. Safari's trackpad pinch (its gesture events) arrives the same way; Chrome and Edge send a trackpad
  pinch as Ctrl+wheel. What a pinch does is the app's choice.
- **Separate fingers (`BrowserUiHostOptions.MultiTouch`):** off by default. With it on, a second finger is not turned
  into a pinch: every finger sends its own pointer events, told apart by `UiInputEvent.PointerId`, and the app does any
  two-finger gesture itself. The first finger down on an interactive element presses it as usual; while it holds that
  press, other fingers report where they are (and the element under them) but press nothing, so one hand can hold a
  drag on open ground while the other taps a button. A cancelled finger sends `PointerCaptureLost` with its id, and a
  lifted finger sends no `PointerLeft`. Safari's trackpad pinch still arrives as `Pinch`, but its gesture events from
  fingers on a touch screen are dropped, since each finger already reports itself.
- **On-screen keyboard:** the host follows `window.visualViewport` and gives `Describe` how much of the canvas the
  keyboard covers as `ui.Viewport.BottomInset`.
- **Light and dark mode:** the host follows `prefers-color-scheme` and gives `Describe` the user's choice as
  `ui.Appearance`, describing again when it changes.
- **Wheel** deltas are converted to Windows units (120 per notch, positive up), so `TextEditor.Scroll` works as is.
- **Capture** ends when the pointer is released; browsers don't keep it across presses.
- **No file drops** yet.

The canvas takes keys while no text editor is focused. While `IsTextEditorFocused()` returns true, keys and text go
through a hidden `<textarea>` the host places next to the canvas, so input methods, dead keys, on-screen keyboards on
phones and tablets, dictation and paste all work. Clipboard shortcuts (Ctrl or Command with C, X or V) keep the
browser's default action so copy and paste events still happen.

## Text

Text is measured with the canvas's own `measureText` and drawn with `fillText`, so measurements match drawing. The
browser has no text layout that reports rows or hit tests, so the host uses ScratchGround's own line breaking (in the
core library since 0.3.0, see [Text and editing](text-and-editing.md#where-rows-break)) over measured widths: rows
break at line feeds and, when wrapping, after spaces (or inside a word wider than the row). Caret positions, hit tests
and selection rectangles come from the same rows. Measurements and layouts are cached.

Font families fall back to the system's own: `"Segoe UI"` becomes `"Segoe UI", system-ui, ...`, a name with Mono,
Consolas or Cascadia falls back to the system monospace font, and an emoji family to the system emoji font. A web
font the page loads with CSS can be named directly; load it before the first frame, or measurements taken before it
arrived stay cached.

## Drawing

Every draw command the Windows host draws is drawn here, with these exceptions:

- `SharedTextureCommand` draws nothing (shared GPU textures are Windows handles).
- Styled text runs draw their colour, background, underline and strikethrough; their weight and italic don't change
  the drawn font yet, because layout measures the whole row in one font.
- Images are uploaded to the browser once per `PixelImage` version and drawn scaled with smoothing.

Transforms use the canvas's own transform, so text, images and clips turn and skew with their element.

## Renderers: Canvas 2D or WebGL

`BrowserUiHostOptions.Renderer` picks what draws the canvas, once, when the host mounts:

```csharp
var canvas = new MyCanvas(new BrowserUiHostOptions("app") { Renderer = BrowserRenderer.WebGL });
```

- **`BrowserRenderer.Canvas2D`** (the default) replays each frame on the canvas's 2D context and redraws only the
  area that changed.
- **`BrowserRenderer.WebGL`** draws the whole scene with WebGL 2, flat UI included: there are no 2D layers mixed in.
  The module `scratchground-webgl.js` is loaded only then. It replays the same draw list: rectangles, borders,
  ellipses and lines are quads whose shader works out their edges (smooth at any transform), a path that is one
  convex outline and any opaque stroke join the same batch as plain triangles, other paths and see-through strokes
  are filled through the stencil buffer, images are textures, and clips are tested in the shader, so a clip turned by a
  transform stays exact. Text is rasterized by the browser once per string, font and drawn scale into a 2048 × 2048
  atlas, so it shapes and kerns exactly as on Canvas 2D, and is then drawn as a tinted quad, on whole pixels when it
  isn't transformed. Every frame redraws the whole canvas. Positions are homogeneous (`x, y, z, w`), so a perspective
  transform can be added later without changing the pipeline.

A browser without WebGL 2 falls back to Canvas 2D; `Host.ActiveRenderer` says which one is drawing.
`Host.DrawStats()` gives the frames drawn and the milliseconds spent drawing them in JavaScript, for comparing the two
(the GPU's own time isn't included).

Differences on WebGL to know about:

- Paths have smooth edges only where the browser gives the canvas multisampling (most do); without it they are
  jagged. Strokes have flat ends and mitred joins (bevelled past a miter of 10), like Canvas 2D's defaults.
- More than two turned or skewed clips open at once: the third is replaced by the upright box around it.
- When the GPU drops the context (a phone under memory pressure), the host draws everything again once it comes back;
  images are kept on the JavaScript side to upload again.
- Text scaled past 8 device pixels per logical unit is stretched from its atlas copy, so it softens.

## Not done yet

- IME composition text is shown by the system's candidate window only, not inline in the editor.
- No accessibility tree: screen readers see the canvas and its `aria-label`.
- Bold and italic text runs (see Drawing).
- File drops, the async clipboard read, and drag and drop between the page and the canvas.
- WebGL on NetWasm: the WebGL module is imported by scratchground.js from beside itself, which hasn't been checked on
  NetWasm.
- NetWasm is an example, not yet a supported runtime: `ScratchGround.Web.NetWasm` in ScratchGround.Apps runs the demo on it, and
  [supporting NetWasm beside dotnet wasm](../research/netwasm-plan.md) lists what is still to check.
