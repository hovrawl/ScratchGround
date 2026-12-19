# Platform backends without hurting Windows

Research notes, 2026-12-19. Builds on [WASM backend](wasm-backend.md) and [ScratchGround on iPad and Mac](apple-ipad-and-mac.md).
Not a commitment to build either backend. Checked against `main` at 30df50d.

## The short version

- **Windows stays the reference platform.** Nothing a Windows app can do today is removed, renamed or made slower to
  make room for another platform. Every step is measured against Windows before it lands.
- **Share the pipeline, not the window.** What every platform has in common is describe, Clay layout, presentation,
  hit testing and the `DrawCommand` list. A "window" is different on each platform (a borderless HWND, an iPad scene,
  a canvas in a page), so each platform gets its own bespoke host project that owns its surface, input, renderer and
  text, and reuses the shared pipeline.
- **The library is a surface the app mounts, never the app shell.** On Windows the app already owns `Main` and decides
  where its windows go. The same holds elsewhere: on the web the app owns its web server and its page and mounts
  ScratchGround onto a canvas; on iPad the app owns its app delegate and scenes and places a ScratchGround view. No
  ScratchGround dev server, page template, `index.html` or app delegate that the app has to live inside.
- **Platform features stay on platform types.** Global hotkeys, app-placed borderless windows and DirectComposition
  surface animation stay on the Windows host. Pencil, scene sizing and the software keyboard live on the iOS host.
  Page visibility and the browser's clipboard rules live on the browser host. No shared interface pretends they are
  the same, and no shared interface has "optional, may be unsupported" members.
- **Hosts are named by platform, after what each toolkit hands an app.** `WindowsUiHost` with a `WindowsUiWindow`,
  `MacUiHost` with a `MacUiWindow` (AppKit gives windows, like Win32), `IosUiHost` with an `IosUiView` (UIKit gives
  views inside system-sized windows, on iPad and iPhone), and `BrowserUiHost` with a `BrowserUiCanvas` (a canvas in
  the app's page). See Naming below.
- **Suggested order:** measure Windows first, then pull the host-agnostic frame logic out of `WindowsUiHost` with no
  public API change, then prove the split with a browser host (no Mac or signing needed), then Apple.

## What "not making Windows worse" means

These are the checks each step has to pass before it merges.

| Area | Rule | How it is checked |
| --- | --- | --- |
| Public API | Existing `WindowsUi*` types, hooks and options keep their names and behaviour. New shared types are added beside them, never in their place, until a deliberate breaking release. | API diff of `ScratchGround.Ui.xml`; example apps and passenger-scratch build unchanged |
| Behaviour | Focus, input order, caret blink, hotkeys, Ctrl character dropping, capture, DPI, device-loss recovery, surface animation unchanged | Existing tests, plus the manual Windows checklist on Dock, Emoter, Library and Passenger Scratch |
| Speed | No added per-command cost: the renderer still receives the command list and draws it in one loop; hosts are sealed classes; no interface call per draw command or per element | Frame time and allocations per frame on Dock and Passenger Scratch, before and after (BenchmarkDotNet on layout and frame build; a frame-time log on the real window) |
| AOT | Zero trim and AOT warnings stay zero; the SGUI build rules keep working | `IsAotCompatible`, Native AOT publish of Dock and Emoter |
| Packaging | A Windows app still references one package and gets the analyzers | `ScratchGround.Ui` package keeps working for Windows apps; see Packages below |

## Layers

| Layer | Project | Target | Holds |
| --- | --- | --- | --- |
| Shared pipeline | `ScratchGround.Ui.Core` (or today's `ScratchGround.Ui`, see Packages) | `net11.0` | `UiBuilder` and elements, `ClayLayoutAdapter`, `ElementFrame` and hit testing, presentation and animation maths, `DrawCommand` and `FrameDirtyRegion`, `TextEditor` and the text contracts, `GlyphAtlasPacker`, and a new frame core (below) |
| Windows host | `ScratchGround.Ui.Windows` | `net11.0-windows` | Everything in `ScratchGround.Ui/Windows` today: HWND, message loop, Direct2D, DirectWrite, DirectComposition, WIC, hotkeys, monitors, clipboard, file drop |
| Browser host | `ScratchGround.Ui.Browser` | `net11.0` (`browser-wasm`) | Canvas surface, browser input, Canvas 2D renderer, browser text measuring, a small JS module |
| Mac host | `ScratchGround.Ui.Mac` | `net11.0-macos` | AppKit: `NSWindow` (borderless, app-placed), mouse, trackpad and keyboard, `NSTextInputClient`, global hotkeys and a menu bar icon later |
| iOS host | `ScratchGround.Ui.Ios` | `net11.0-ios` | UIKit: a `UIView` the app places, touch, Pencil, trackpad, hardware keyboard and `UITextInput` |
| Apple drawing (internal) | shared source compiled into Mac and iOS | | Core Graphics then Metal renderer, Core Text, ImageIO. Both Apple toolkits draw into a layer the same way, so this is written once. |

### Naming

Each host is named after its platform, and its surface after what that platform's own toolkit gives an app. The
library supplies the lowest-level plumbing between that surface and the shared draw commands; the app builds
everything around it the way that platform expects.

| Platform | Toolkit | What the toolkit hands an app | Package | Target | Host | Surface the app uses | The app owns |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Windows | Win32 | A window (HWND) the app creates, places and sizes | `ScratchGround.Ui.Windows` | `net11.0-windows` | `WindowsUiHost` | `WindowsUiWindow` (as today) | `Main`, window placement, chrome, tray |
| macOS | AppKit | A window (`NSWindow`, content in an `NSView`) the app creates, places and sizes; can be borderless | `ScratchGround.Ui.Mac` | `net11.0-macos` | `MacUiHost` | `MacUiWindow` | App delegate, menu bar, window placement |
| iPadOS and iOS | UIKit | A view (`UIView`) inside a view controller; the system sizes the window (`UIWindowScene`) | `ScratchGround.Ui.Ios` | `net11.0-ios` | `IosUiHost` | `IosUiView` | App and scene delegates, view controllers, document picker |
| Web | The DOM | A canvas element in a page | `ScratchGround.Ui.Browser` | `net11.0`, `browser-wasm` | `BrowserUiHost` | `BrowserUiCanvas` | The web server, the page, loading, routing, sign-in |

- **Why not "Mobile":** Android also builds apps from views, but its toolkit (`View`, `SurfaceView`) shares nothing
  with UIKit. A later Android host would be `AndroidUiHost` with an `AndroidUiView`. Platform names also match .NET's
  own target names (`windows`, `macos`, `ios`, `browser`).
- **`Ios`, not `iOS`:** .NET identifier casing turns a short platform name into `Ios`. `iOS` in type names reads
  better to some; it's a one-time choice (see Open decisions).
- **iPad and iPhone are one host.** UIKit is the same on both; the app decides its layout from the view's size.
  The same `IosUiView` can also run on a Mac through Mac Catalyst, but `MacUiHost` is the natural Mac host because it
  matches the Windows model (app-placed, borderless windows).
- **Host and surface, as on Windows today:** the app subclasses or places the surface (`WindowsUiWindow`,
  `MacUiWindow`, `IosUiView`, `BrowserUiCanvas`), which holds one scene and owns one host. The host is the plumbing:
  surface, input, renderer, text and frame clock.

What every host still does, because each toolkit forces it and apps shouldn't repeat it (the same way the Windows host
drops the control character Windows types after a Ctrl shortcut):

- **Frame clock:** the Windows compositor clock, a display link on Mac and iOS, `requestAnimationFrame` in the browser.
- **Text input:** keyboard text and IME composition through each toolkit's own route (`WM_CHAR` today and TSF later,
  `NSTextInputClient`, `UITextInput`, a hidden text area at the caret in the browser).
- **Scale:** turning the platform's pixel scale into DIPs, so scenes never see physical pixels.
- **Platform quirks:** whatever each platform does that apps shouldn't see, such as the Allow Paste prompt on iOS
  (paste goes through UIKit's own paste action) or the browser's asynchronous clipboard.

### The frame core

Today `WindowsUiHost` (about 2,700 lines) mixes two jobs: Win32 plumbing, and frame logic that any platform needs
(call `Describe`, run layout, run `PresentFrame`, keep the presented frame, hit test input against it, track the
pressed element and activation, decide when a frame is needed, track dirty regions). The second job moves into the
shared layer as a plain class with no loop and no thread of its own, roughly:

- `Size` and `Scale` in, from the host;
- `BuildFrame(measurer)` returns the presented `ElementFrame` and its draw commands;
- `HitTest(point)` and the activation bookkeeping (press and release on the same interactive element);
- `NeedsFrame`, set by invalidation, input that returns true, or running animations.

Each host drives it from its own clock: the Windows message loop and compositor clock as now, `requestAnimationFrame`
in the browser, a display link on Apple. Because it is plain code, it gets unit tests that today need a window.

This is an internal move first. `WindowsUiWindow` and `WindowsUiHost` keep their public shape and call into the frame
core; a Windows app sees no difference. That move is the riskiest step for Windows and the most valuable for every
other platform, so it goes first and alone, with the checks above.

### Window, surface and scene

The platforms disagree about what a window is, so the shared layer shouldn't define one.

| | Windows | macOS | iPad | Web |
| --- | --- | --- | --- | --- |
| What the app gets | A borderless HWND it places and sizes | A borderless `NSWindow` it places and sizes | A `UIWindowScene` the system sizes; split view, Stage Manager | A `<canvas>` in a page the app wrote |
| Who decides size | The app (`SetBounds`, monitor queries) | The app (screen queries) | The system; the app can only ask | The page's layout (CSS); the host follows with a resize observer |
| Several at once | Several windows, each its own HWND | Several windows | Several scenes | Several canvases in one page, or one canvas with app-drawn panels |
| Lifetime | `Run()` until closed | Until closed; the app keeps running | Scenes come and go; the app is suspended in the background | The page's lifetime; tabs can be hidden and throttled |

So the shared unit is a **scene**: the thing that describes content for one surface (today, the `Describe`,
`OnActivate`, `OnInput`, `AdvanceAnimations` and `PresentFrame` hooks on `WindowsUiWindow`). Each host has its own
surface type that holds one scene: `WindowsUiWindow` on Windows (unchanged), `MacUiWindow` on macOS, `IosUiView` on
iPad and iPhone, `BrowserUiCanvas` on the web. Placement, chrome, window count and lifetime stay with the platform host and the app.

An app that wants to run on several platforms then looks like this, using Passenger Scratch as the example:

| Project | Target | Holds |
| --- | --- | --- |
| `Passenger.Scratch.Views` | `net11.0` | The scenes: editor, explorer, tabs, panels. Shared by every platform. |
| `Passenger.Scratch` (Windows) | `net11.0-windows` | `Main`, window placement, title bar chrome, hotkeys, Windows-only tools |
| `Passenger.Scratch.iPad` | `net11.0-ios` | App delegate, scenes, document picker, connection to the agent |
| `Passenger.Scratch.Web` | `net11.0` | An ASP.NET Core app the developer owns: serves the page, the wasm files and the agent's WebSocket from one server |

The Windows app is the same app it is today; it just moves its scene code into a shared project when there is a
second platform to share with.

### Input

Apps write `OnInput` against `WindowsUiInputEvent` today. Two choices keep Windows intact:

1. **Add a shared `UiInput` beside it.** Pointer (with kind: mouse, touch, pen; positions in DIPs; pen pressure and
   tilt), key down and up with a platform-neutral key, text, scroll with a precise flag, focus lost, caret blink.
   Scenes written against `UiInput` run anywhere. The Windows host fills both: a Windows-only window keeps using
   `WindowsUiInputEvent` with nothing lost.
2. **Keep platform extras on platform hooks.** Hotkeys stay `OnGlobalHotKeyPressed` on the Windows host. Pencil double
   tap or squeeze, and page visibility, get hooks on their own hosts. A shared scene never sees an event that only
   exists on one platform.

Text input needs one shared addition that also helps Windows: a composition model on `TextEditor` (marked text,
replace range, caret and selection rectangles). iPad and the web need it for the software keyboard and IME, and the
Windows host can use it later for IME through TSF, which the README lists as not implemented.

### Fonts

`TextStyle("Segoe UI", 14)` doesn't exist off Windows. A small alias table in the shared layer (for example `ui`,
`mono`, `emoji`) that each host resolves (Segoe UI and Cascadia on Windows; the system font and SF Mono on Apple; a
web font or `system-ui` in the browser) lets shared scenes name fonts once. Windows apps that name Segoe UI directly
keep working.

### Renderers

Each host owns its renderer and receives the same `DrawCommand` list. Windows keeps Direct2D exactly as it is. The
browser replays the list in JS onto Canvas 2D from a buffer in wasm memory (one crossing per frame, not per command).
Apple starts with Core Graphics, the closest match to Direct2D, and moves to Metal later. A new draw command is added
to the shared list only when every host can draw it, or when hosts that can't draw it have a defined fallback.

## The web host: the app owns the server

The concern with framework web templates is that they own the server, the page and the loading experience, so an
app can't control headers, caching, routing, auth, the HTML around the canvas or how loading looks. The browser host
should be shaped so that never happens.

- **What ScratchGround.Ui.Browser ships:** a library and a small ES module (for example
  `scratchground.js` with `mount(canvas, options)` and `unmount()`). Nothing else: no `index.html`, no dev server
  the app depends on, no routing.
- **What the app's build produces:** a .NET WebAssembly browser app publishes to static files (`_framework/` with
  `dotnet.js`, the runtime and the trimmed assemblies, compressed with gzip and Brotli). The app's own entry script
  starts the runtime with `dotnet.create()`, gets its exports, and calls `mount` on a canvas it placed itself.
  The `WasmAppHost` that `dotnet run` starts is only for local development.
- **What the app controls:** which server serves those files (its own ASP.NET Core app, nginx, a CDN), headers
  (content security policy, caching, `Cross-Origin-Opener-Policy` and `Cross-Origin-Embedder-Policy` if it uses
  threads), the page and its HTML around the canvas, the loading screen, routes, sign-in, service worker, and any
  server endpoints (for Passenger, the agent's WebSocket on the same origin).
- **Several canvases per page** are allowed, each with its own scene, because mounting is per canvas.
- **Accessibility and text input:** the host adds only what it needs next to its canvas (a hidden text area at the
  caret for the keyboard, IME and paste), inside an element the app gives it.

The spike should prove this with a sample: a plain ASP.NET Core minimal API project that serves its own page and the
published wasm files and mounts one Dock-like scene, with no WebAssembly project template involved in serving.

## The Mac and iOS hosts: the app owns the app

Same principle. On macOS, `MacUiWindow` is a window the app creates and places, like `WindowsUiWindow`; the app keeps
its own application delegate and menu bar. On iPad and iPhone, `IosUiView` is a view the app puts in its own view
controller; the app writes its own app delegate and scene delegate, uses the document picker, and decides how many
scenes it has. Neither host takes over `NSApplicationMain` or `UIApplicationMain`. Both drive their scene from a
display link and draw through the shared Apple drawing code.

## Packages

The question is how to split without making Windows apps change their references.

| Option | Windows app references | Change for existing apps | Notes |
| --- | --- | --- | --- |
| A. Keep `ScratchGround.Ui` as the Windows package; add `ScratchGround.Ui.Core` under it | `ScratchGround.Ui` (brings Core) | None | Suggested. Mac, iOS and Browser packages reference Core only. |
| B. `ScratchGround.Ui` becomes the core; add `ScratchGround.Ui.Windows` | `ScratchGround.Ui` and `ScratchGround.Ui.Windows` | Add one package reference | Cleaner names, one breaking step for consumers |
| C. One package that multi-targets `net11.0-windows`, `net11.0-ios` and the browser | `ScratchGround.Ui` | None | One package, but every platform's code in one project; harder to keep Windows untouched |

## Order of work

1. **Baselines (Windows only).** Frame time and allocations per frame for Dock and Passenger Scratch, the manual
   Windows checklist written down, an API snapshot of `ScratchGround.Ui.xml`.
2. **Frame core, internal only.** Move frame logic out of `WindowsUiHost` into the shared layer; no public API change;
   all checks above pass against the baselines.
3. **Shared types added beside Windows ones.** `UiInput`, font aliases, the composition model on `TextEditor`. The
   Windows host fills them; nothing existing changes.
4. **Package split** (option A or B).
5. **Browser host spike** with the app-owned ASP.NET Core sample. Cheapest proof of the split: no Mac, no signing.
6. **Mac and iOS hosts** on the shared Apple drawing code. `MacUiHost` is closest to the Windows model;
   `IosUiHost` covers iPad and iPhone. Which goes first depends on which app is wanted first (an iPad Passenger needs
   iOS). Both need a Mac with a current Xcode to build.

Each step is one pull request, reviewed on Windows before the next starts.

## Open decisions

1. Package shape: A (suggested), B or C. *Built as A on 2026-12-19 (branch `refactor/core-split`):
   `ScratchGround.Ui.Core` under `ScratchGround.Ui`; still open to switching to B.*
2. Whether shared scenes use the new `UiInput` only, or whether the Windows-only `WindowsUiInputEvent` should become a
   view over it in a later breaking release.
3. Which platform proves the split first: browser (suggested, cheapest) or iPad.
4. Type name casing: `IosUiHost` (.NET casing) or `iOSUiHost`.
5. What counts as a speed regression on Windows (for example, any increase in allocations per frame, or frame time
   more than 5% worse).

## Sources

- Microsoft, [Run .NET from JavaScript](https://learn.microsoft.com/en-us/aspnet/core/client-side/dotnet-interop)
  (`JSImport`, `JSExport`, static asset paths under `_framework`)
- Andrew Lock, [Running .NET in the browser without Blazor](https://andrewlock.net/running-dotnet-in-the-browser-without-blazor)
  (publish output, `dotnet.create()`, `WasmAppHost` for development)
- The two earlier notes in this folder for the platform details behind each host.

Not verified: serving the published wasm files from a separate ASP.NET Core project with no WebAssembly hosting
package (the spike's first check), and the frame-time cost of the frame core move (measured in step 2).
