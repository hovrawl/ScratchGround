# WASM backend research for ScratchGround.Ui

Research notes, 2026-12-16. Not a commitment to build a browser backend.

> **Since this was written (2026-12-19):** layout now uses the managed Clay port (`Hovrawl.Clay.Net` 0.6.0), so the
> points below about shipping Clay as a wasm32 or Emscripten archive and the Windows x64 guard in
> `ClayLayoutAdapter` no longer apply: Clay needs no native build for the browser. `WindowsUiHost.cs` is now about
> 2,700 lines. The neutral host core described here is the same first step as in
> [ScratchGround on iPad and Mac](apple-ipad-and-mac.md).

## Summary and recommendation

A browser backend is feasible without rewriting the library: about two thirds of `ScratchGround.Ui` (description, Clay layout, presentation, animation, text editing model, draw commands) is already platform-neutral. The work is a second implementation of three seams that today live only in `ScratchGround.Ui/Windows`: the host (window, input, frame loop), the command renderer, and the text shaping service.

Recommended path, cheapest first:

1. **Runtime: official .NET `browser-wasm` (Mono) first, NetWasm second.** Mono is Microsoft's supported browser runtime in .NET 11 and links Clay as a native archive today. NetWasm is the more interesting long-term target (one small `.wasm`, faster async, `[LibraryImport]` to static `.a` archives) but it is pre-1.0, has no managed threads, and its compiler is under a community licence.
2. **Window: one `<canvas>` per host, driven by `requestAnimationFrame`.** The browser owns the real window; a ScratchGround "window" becomes a canvas region. The blocking `Run()` message loop must become a callback-driven loop.
3. **Renderer: Canvas 2D first, WebGPU later.** Canvas 2D maps almost one to one onto the existing `DrawCommand` set (rounded rects, paths, arcs, clips, images, text) and gives text measurement that matches drawing for free. WebGPU (now in all major browsers) is the performance path once the seams are proven.
4. **Text: Canvas 2D `measureText` behind the existing `ITextEditorLayout`,** with a hidden textarea (or `EditContext` on Chromium) for keyboard, IME and clipboard.

The main risk is not compilation; it is that `WindowsUiHost` (2,317 lines) mixes Win32 concerns with host-agnostic frame logic, and `WindowsUiInputEvent` / `WindowsUiKey` are Windows-named public types every app consumes. A small refactor to extract a neutral host core is the real prerequisite.

## Where ScratchGround is Windows-bound today

The pipeline is describe, Clay layout, `ElementFrame`, presentation, then a `DrawCommand` list. Only the ends of that pipeline touch Windows. Checked against the repo at `1de7d94`.

| Area | Files | Portable as is? | What a browser backend needs |
| --- | --- | --- | --- |
| Draw command model | `Rendering/Drawing.cs`, `RenderCommandBuffer.cs`, `FrameDirtyRegion.cs` | Yes | Nothing. Already DIP-based and renderer-neutral. |
| Layout | `Layout/ClayLayoutAdapter.cs` | Almost | Remove the Windows x64 guard (line 60) and ship Clay as a wasm32 archive. Clay is plain C with no libc and already builds to wasm upstream. |
| Text model and editor | `Text/*` | Yes | A new `ITextEditorLayout` implementation; the interfaces already hide DirectWrite. |
| Animation, presentation, authoring | `Animation/*`, `Presentation/*`, `Authoring/*` | Yes | Nothing, apart from the frame clock source. |
| Glyph atlas packing | `Rendering/GlyphAtlasPacker.cs` | Yes | Reusable for a WebGPU text path. |
| Shared GPU texture | `Rendering/SharedTextureSurface.cs` | No | DXGI NT handles. Exclude from the browser build or replace with an `ImageBitmap`/`VideoFrame` equivalent. |
| Host, input, frame loop | `Windows/WindowsUiHost.cs` (2,317 lines), `WindowsUiInput.cs`, `WindowsUiWindow.cs` | No | A browser host. `Run()` blocks on a message pump, which the browser main thread cannot do. |
| Renderer | `Windows/WindowsCommandRenderer.cs`, `WindowsGraphicsDevice.cs`, `WindowsGlyphAtlas.cs` | No | A Canvas 2D or WebGPU command renderer. |
| Text shaping | `Windows/WindowsTextService.cs` | No | Browser text measurement and hit testing. |
| Desktop integration | monitors, hotkeys, clipboard, DirectComposition surface animation, file dialogs | No | Mostly no browser equivalent. Treat as optional host capabilities. |

Two API-shape issues matter more than any single file. First, the input contract every app uses is Windows-named (`WindowsUiInputEvent`, `WindowsUiKey`, `WindowsUiHostCallbacks`) even though its fields are already neutral. Second, the project targets `net11.0-windows` and pulls CsWin32, so a browser build needs either multi-targeting or a split into a core package plus `ScratchGround.Ui.Windows` and `ScratchGround.Ui.Browser`.

## Compilation and runtime options

Two runtimes are realistic today; pick Mono browser-wasm to prove the seams and keep NetWasm as the size and speed upgrade.

|  | .NET `browser-wasm` (Mono) | NetWasm |
| --- | --- | --- |
| Status | Supported by Microsoft. .NET 11 keeps Mono for WebAssembly ([.NET blog](https://devblogs.microsoft.com/dotnet/coreclr-progress-and-mono-timeline-dotnet-maui/)). | Pre-1.0, on NuGet (0.17.1 the newest stable release on 2026-12-20; see the [NetWasm plan](netwasm-plan.md)). |
| Output | `dotnet.js` + runtime + app assemblies, optionally AOT-compiled | One `.wasm` with only reachable code and its own GC |
| JS interop | `[JSImport]` / `[JSExport]` | Same attributes, generates a typed JS module |
| Native C (Clay) | `NativeFileReference` + Emscripten via the `wasm-tools` workload ([docs](https://learn.microsoft.com/en-us/aspnet/core/blazor/webassembly-native-dependencies)) | `[LibraryImport]` to a static `.a` via a `NativeLibrary` item; no Emscripten needed to consume a prebuilt archive |
| Callbacks from C | Supported | `[UnmanagedCallersOnly]` and `delegate* unmanaged` supported; delegate marshalling is not |
| Threads | Experimental (`WasmEnableThreads`) | None: no managed threads, no thread pool, no blocking waits |
| Reflection | Works, trimming warns | Excluded by design; ScratchGround.Ui is already AOT-clean, so this matters less |
| Licence | MIT | Runtime and CoreLib MIT; compiler free under 250 staff and USD 10M revenue |

What this means for ScratchGround:

- **The AOT work already done pays off.** `ScratchGround.Ui` is `IsAotCompatible` with zero trimmer warnings and uses static `[UnmanagedCallersOnly]` callbacks, which is exactly the profile NetWasm supports.
- **Clay.Net needs a wasm build.** `Hovrawl.Clay.Net` currently ships `win-x64/Clay.dll`. Add a `browser-wasm` (Emscripten `.a`) asset, or for NetWasm a wasm32 `.a`. The text-measure callback is already a cdecl function pointer, which both runtimes accept.
- **No threads.** Any background work (Library downloads, Visualiser Roslyn loads) must become async or move to a Web Worker. The UI library itself is single-threaded already, so this mainly affects apps.
- NetWasm's [DOM and Canvas guide](https://github.com/zion-sati/NetWasm/blob/main/docs/dom-and-canvas.md) is the closest worked example: a C# frame handler called from `requestAnimationFrame`, drawing to a canvas, with primitive-only imports that cross into JS without marshalling. That is the pattern a ScratchGround browser host should copy.

## Windowing in the browser

The browser tab is the only real window, so a ScratchGround window becomes a `<canvas>` the page places, and the host loop inverts from "pump messages" to "handle a callback". Every mature cross-platform toolkit (sokol_app, SDL3's Emscripten backend, winit, egui's eframe, Avalonia.Browser) makes this same move.

| Win32 concept in `WindowsUiHost` | Browser equivalent |
| --- | --- |
| `Run()` blocking `GetMessage` loop | Return immediately; JS calls a C# `Frame(time)` export from `requestAnimationFrame`, and input handlers call C# exports. |
| `Invalidate` / `PostInvalidate` | Set a dirty flag and request one animation frame; no frame is requested while idle, which keeps the "no busy loop" rule. |
| Animation timer, compositor clock | `requestAnimationFrame` timestamp (one clock, vsync-aligned). |
| HWND bounds, DPI, `WM_DPICHANGED` | Canvas CSS size × `devicePixelRatio`, watched with `ResizeObserver` and a `matchMedia` resolution query. |
| Pointer messages, capture | Pointer Events plus `setPointerCapture`; wheel via `wheel` with `deltaMode` normalised. |
| `WM_KEYDOWN`, `WM_CHAR` | `keydown` with `event.code` for `WindowsUiKey` mapping, and text from a focused hidden input (see Text). |
| Cursor override | CSS `cursor` on the canvas. |
| Clipboard | `navigator.clipboard` (async and permission-gated, so the sync `ITextClipboard.ReadText` needs an async variant or paste-event capture). |
| Borderless app-controlled move and resize | Native fit: the page owns layout. Inside one canvas, "windows" become app-drawn panels. |
| Popups, Visualiser's budding menu | Draw inside the same canvas; no separate HWND needed. |
| Monitors, topmost, global hotkeys, tray, minimise | No equivalent. Expose as optional capabilities that report unsupported. |

Suggested shape: a neutral `UiHost` core that owns describe, layout, presentation, hit testing, focus of the pressed path, and dirty tracking, fed by a small platform interface (`RequestFrame`, `SetCursor`, `CapturePointer`, `Clipboard`, `ClientSize`, `Scale`). `WindowsUiHost` and a new `BrowserUiHost` each implement the platform side. `WindowsUiWindow`'s virtual hooks (`Describe`, `OnActivate`, `CreateCallbacks`) already look like this core's public face.

## Rendering options

Start with Canvas 2D because it is the closest match to Direct2D and needs no shaders; move to WebGPU only when profiling shows the per-command JS calls are the bottleneck.

| Option | Fit with `DrawCommand` set | Text | Cost to build | Notes |
| --- | --- | --- | --- | --- |
| Canvas 2D | Direct: `roundRect`, `Path2D` beziers and arcs, `ellipse`, `clip` with `save`/`restore`, `drawImage`, `fillText` | `measureText` matches `fillText` exactly | Low | One JS call per command; batch commands into a shared buffer and replay in JS to keep crossings low. Clay ships a [canvas2d renderer](https://github.com/nicbarker/clay/tree/main/renderers/web/canvas2d) that does this from wasm memory. |
| WebGPU | Needs SDF shaders for rounded rects and borders, tessellation or stencil for paths, a glyph atlas for text | Rasterise glyphs via an `OffscreenCanvas` into the atlas; `GlyphAtlasPacker` is reusable | High | Supported in Chrome/Edge, Firefox (Windows, Apple-silicon macOS) and Safari 26 ([web.dev](https://web.dev/blog/webgpu-supported-major-browsers)); Linux and Android still rolling out, so keep a fallback. |
| WebGL 2 | Same as WebGPU | Same | High | Universal support; Avalonia's default browser mode. Only worth it if WebGPU coverage is a blocker. |
| SkiaSharp (wasm) | Good; Skia covers paths, clips, text | Skia + HarfBuzz text | Medium | Large download (several MB) and the repo rules exclude Skia without a direction change. |
| HTML/DOM elements | Poor for custom drawing | Native | Low | Clay's [HTML renderer](https://github.com/nicbarker/clay/tree/main/renderers/web/html) shows it; loses the "we draw every pixel" model. |

The existing renderer-neutral design makes a per-backend renderer roughly a 400-line translation, the same size as `WindowsCommandRenderer.cs`. `FrameDirtyRegion` and the previous-frame diff carry over, so a Canvas 2D backend can redraw only dirty rectangles. DirectComposition surface animation (`WindowsUiSurfaceAnimation`) has a natural browser analogue in CSS transforms or the Web Animations API on the canvas element itself.

## Text measurement and editing

Text is the hardest seam, because `ITextEditorLayout` needs hit testing, caret positions, range rectangles and wrapping that exactly match what is drawn. DirectWrite gives all of this today; the browser gives only single-line `measureText`.

- **Measurement.** Canvas `measureText` covers `ITextMeasurer`. For wrapping, caret and hit testing, ScratchGround needs its own line breaker over measured segments. [Pretext](https://github.com/chenglou/pretext) is a JS library that does exactly this (segment, measure once with canvas, then lay out with arithmetic) and is a good reference or dependency.
- **Call cost.** Clay calls the measure callback per text element per layout. Each call is a wasm-to-JS crossing, so cache by (text, style) in C# as Clay's own web example does.
- **Fonts.** `Segoe UI` and `Segoe UI Emoji` are not available off Windows. Ship a web font (or use `system-ui`) and wait for `document.fonts.ready` before the first layout, or measurements will be wrong.
- **Keyboard text and IME.** Canvas cannot receive text input. Use a hidden, focused `<textarea>` positioned at the caret, as eframe's [text agent](https://docs.rs/crate/eframe/latest/source/src/web/text_agent.rs) does, to get `input`, composition events, mobile keyboards and paste. The [EditContext API](https://developer.chrome.com/blog/introducing-editcontext-api?hl=en) is cleaner but Chromium-only ([caniuse](https://caniuse.com/mdn-api_editcontext)); Firefox and Safari do not ship it.
- **Clipboard.** Copy works from a user gesture; reading needs permission or a `paste` event. `ITextClipboard.ReadText()` is synchronous, so the browser side should push pasted text in as an input event instead.

## Repos to study

Ordered by how directly each answers a ScratchGround question. Paths were checked against each repo's default branch on 2026-12-16.

| Repo | Look at | What to take from it |
| --- | --- | --- |
| [zion-sati/NetWasm](https://github.com/zion-sati/NetWasm) | `docs/dom-and-canvas.md`, `docs/static-native-interop.md`, `docs/LIMITATIONS.md` | The rAF-driven C# frame loop, zero-copy pixel hand-off, linking a C `.a` (Clay) with `[LibraryImport]`. |
| [AvaloniaUI/Avalonia](https://github.com/AvaloniaUI/Avalonia) | `src/Browser/Avalonia.Browser` | The most complete .NET browser host: `BrowserInputHandler`, `KeyInterop`, `BrowserTextInputMethod` (IME), `BrowserSingleThreadedDispatcherImpl`, `ClipboardImpl`, `Cursor`, WebGL/Canvas 2D fallback in `Rendering`. Closest model for `BrowserUiHost`. |
| [nicbarker/clay](https://github.com/nicbarker/clay) | `renderers/web/canvas2d`, `renderers/web/html`, `examples/clay-official-website/build.sh` | Clay compiled with `clang --target=wasm32 -nostdlib`, and a canvas renderer that reads render commands straight from wasm memory. |
| [emilk/egui](https://github.com/emilk/egui) | `crates/eframe/src/web` (`text_agent.rs`, `events.rs`, `web_painter_wgpu.rs`, `canvas_glyphs.rs`) | An immediate-mode library's web backend: hidden-input text agent, event mapping, WebGPU painter. Same API philosophy as ScratchGround. |
| [ocornut/imgui](https://github.com/ocornut/imgui) | `examples/example_glfw_wgpu`, `example_sdl3_wgpu` | Dear ImGui on WebGPU under Emscripten; the minimal "one backend file per platform" split. |
| [floooh/sokol](https://github.com/floooh/sokol) | `sokol_app.h` | One app/window API over Win32 and Emscripten in a single header; a clean template for the neutral host interface. |
| [libsdl-org/SDL](https://github.com/libsdl-org/SDL) | `src/video/emscripten` | How SDL3 maps a "window" onto a canvas, including DPI and fullscreen. |
| [wieslawsoltes/ProGPU](https://github.com/wieslawsoltes/ProGPU) | `docs/presentations/progpu-browser-rendering-level-400`, ProGPU.Browser package | A .NET GPU-first UI renderer running on WebGPU in the browser (MIT). Uses Silk.NET, so read it for technique rather than as a dependency. |
| [chenglou/pretext](https://github.com/chenglou/pretext) | README and core layout | Wrapping, line breaking and hit testing on top of canvas measurement, without the DOM. |
| [matengo/NetWasm.UI](https://github.com/matengo/NetWasm.UI) | Whole repo | A UI framework built on NetWasm; shows what NetWasm interop looks like at app scale (DOM-based, so less relevant for rendering). |
| [dotnet/runtime](https://github.com/dotnet/runtime) | `src/mono/browser` | The official browser runtime, `JSImport`/`JSExport`, and native linking if you go the Mono route. |

## Suggested spike and open questions

If this moves past research, the smallest spike that proves or kills the idea is "one Dock-like scene in a browser tab", without touching the Windows host:

1. Build Clay for wasm (Emscripten `.a` for Mono, or wasm32 `.a` for NetWasm) and call it from a console-free wasm app. This is the cheapest kill test.
2. Add a throwaway `BrowserUiHost` in a separate project that reuses `ClayLayoutAdapter`, `ElementFrame` and the `DrawCommand` list, with a Canvas 2D renderer in JS replaying a command buffer once per `requestAnimationFrame`.
3. Implement `ITextLayoutMeasurer` over `measureText` with a C# cache. Leave editing out.
4. Map pointer events to the existing input kinds and confirm hover, press and hit testing against the presented frame.
5. Only then decide on the neutral host core and package split, using what the spike showed.

Open questions for you:

- Is the target "the same app runs in a browser" or "a browser-only deployment of selected apps"? Dock, Emoter and the browsers are deeply desktop-bound; Visualiser and Designer previews are the likely web candidates.
- Are you willing to rename the public `WindowsUi*` input types to neutral names (breaking for consumers), or should the browser host adapt to them?
- Is a non-MIT compiler licence (NetWasm's community licence) acceptable for the library's build toolchain?
- Does WebGPU's patchy Linux and Android coverage matter, or is Windows and macOS browsers enough?

## Sources

- [NetWasm](https://github.com/zion-sati/NetWasm) (cloned and read at its `main` branch)
- [CoreCLR progress and Mono timeline](https://devblogs.microsoft.com/dotnet/coreclr-progress-and-mono-timeline-dotnet-maui/), .NET blog
- [Avalonia WebAssembly docs](https://docs.avaloniaui.net/docs/guides/platforms/how-to-use-web-assembly)
- [Blazor WebAssembly native dependencies](https://learn.microsoft.com/en-us/aspnet/core/blazor/webassembly-native-dependencies)
- [WebGPU supported in major browsers](https://web.dev/blog/webgpu-supported-major-browsers), web.dev, 25 Nov 2025
- [EditContext support](https://caniuse.com/mdn-api_editcontext), caniuse
- [ProGPU.Browser](https://www.nuget.org/packages/ProGPU.Browser/), NuGet

