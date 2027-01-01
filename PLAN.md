# ScratchGround implementation and experiment plan

## Objective

Build a reusable Windows .NET GUI library and consumer applications collaboratively in understandable increments. The desired approach removes repeated Win32, rendering, layout, editing, and animation boilerplate while keeping each application's state, interface composition, and interaction policy bespoke.

The project is a focused Windows-only library experiment, not a component catalog or production-complete framework. A milestone may lead to a documented decision not to pursue a technology. Do not build abstractions for hypothetical backends or promise toolkit features without a concrete consumer need.

Read `AGENTS.md` for collaboration rules and `scratch.md` for the original goals.

## Status and immediate next step

| Stage | Status | Outcome |
| --- | --- | --- |
| 1. Native-window bootstrap | Complete | Borderless HWND and message loop |
| 2. Window roles and placement | Proven | Status bar (hover-summoned) and dock (Win+Space) work with tray icons. Taskbar/Alt+Tab setting, display/DPI change handling, drag/resize, and device loss are left for a production application (user decision). |
| 3. Composition presentation and first drawing | Initial host, dock interaction, and optional presentation padding accepted | `ScratchGround.Dock` exercises the library host with the six-slot scene, custom input, managed element-animation callbacks, and native DirectComposition surface animation. A separately padded, click-through composition window provides app-selected overscan while the content-sized HWND retains input ownership. The original app spike remains unchanged. |
| 4. First interactive element | Complete | A clickable button in the dock: hover, press, capture, activation, partial redraw, and budding-dot animation (user-verified) |
| 5. Text and a minimal drawing vocabulary | Library editor committed; dock desktop checks pending | `ScratchGround.Ui` owns reusable text editing, DirectWrite hit-testing/selection/caret drawing, and the renderer command; the dock demonstrates single-line and per-tile multi-line fields. The original experiment is retained under `archive/ScratchGround`; detailed dock appearance/input checks await the user. |
| 6. Layout experiment | Library extraction, hierarchical targeting, and custom paint aspects implemented; observed layout accepted | App-owned description/state/input -> `ScratchGround.Ui` scoped API and Clay geometry -> managed resting frames -> default or overridden aspects -> addressable elements and derived presentation; drawing and hit-testing share the presented frame. |
| 7. Animation and frame scheduling | In progress (element and surface animation accepted) | `BoundsTransition` provides reusable four-axis motion and `ScalarKeyframeCurve` provides stateless multi-stage scalar evaluation. The dock owns budding/reflow/press-release policy and supplies optional callbacks to the library host, which ticks only while content animation is active; `RenderFrame` rechecks after presenting/drawing because that callback may start a transition. Surface-only motion uses DirectComposition tracks and a completion wakeup, not the content timer. |
| 8. Compositor-driven animation and alternatives | DirectComposition surface tracks and app-selected padded viewport user-accepted | The user reports the original-style summon/dismiss/recovery and click-through presentation padding work as intended. Each application chooses headroom for its own animation envelope; automatic padding calculation is not a goal. No alternate backend or Windows.UI.Composition evaluation is required currently. |
| 9. Integration and findings | Planned | End-to-end demo and documented conclusions |
| 10. CodeVis Real debugger slice | Implemented; desktop validation pending | Consented launch of one prebuilt target, source breakpoint, observed physical stack, thread selection, stepping, continue, and owned-session stop through external `netcoredbg`; no bundling, attach, recording, or verified source/build mapping. |
| 11. Visual Scene Designer (`ScratchGround.Designer`) | Implemented (Stages 1–8 + Vector Shapes, Widget Toolbox, Live `.csproj` Project Workspace, Animation Designer Studio, Roslyn Compile Harness, Live Compiled Preview/Watcher, Collection Repeaters & Shape Round-Trip); desktop validation pending | Standalone `WindowsUiWindow` visual scene designer with isolated `ClayLayoutAdapter` live preview, hierarchy & property inspector, component templates, `[UiWidget]` Roslyn project scanner & Toolbox, real `.csproj` Project Workspace (convention + optional `[UiScene]`/`[UiModel]`/`[UiShape]`/`[UiAnimation]` discovery, debounced `FileSystemWatcher` auto-refresh, shadow-copied collectible `AssemblyLoadContext` live `[UiWidget]` & `ElementAspectRenderer` preview, C# domain model binding with collection repeaters, dotted string templates, live sample preview and strongly-typed `Model.*` / `foreach` codegen, Roslyn `Describe` & shape AST importers, Partial `.Designer.cs` + JSON and Direct C# AST Rewrite write-back, and new Scene/Window/Shape/Animation scaffolding), Visual Shape Studio (with project shape attachment and `.cs` round-trip re-opening), interactive Animation Designer Studio (draggable keyframes, multi-track timeline, custom `[UiAnimation]` attachment), undo/redo, pan/zoom, `.sgscene.json` persistence, C# code generation, and in-memory Roslyn compile-and-execute verification against `ScratchGround.Ui`. |
| 12. Starling Browser UI (`ScratchGround.Browser.Starling`) | Updated to `starling` submodule (`e5fa1586`, `v0.10.0-49`) `PageSession` (`BitmapOutput`) + event-driven invalidation + `PixelSurface` CPU pipeline; desktop validation pending | `WindowsUiWindow` browser hosted over Starling's `PageSession` (`StarlingPageSessionAdapter`) with `SessionClipboard` bridged to `WindowsTextClipboard`, thread-safe `WindowsUiHost.PostInvalidate()` eliminating the permanent 60 FPS UI polling loop, coalesced resize/scale and adaptive idle tick backoff in `TabWorker`, double-buffered worker BGRA conversion with SIMD opaque fast path (`PixelFrameConverter.WritePremultipliedBgra`) + UI-thread `PixelSurface` in-place Direct2D upload (`TabModel`), `Ctrl`/`Alt` shortcut forwarding in `BrowserViewportController`, collapsible vertical tab rail, command palette, and 4-state tab lifecycle. |
| 13. Native AOT compatibility (`ScratchGround.Ui`, `Consumer`, `Dock`) & GitHub Packages | Implemented (`347301a`); `Consumer` native-verified, `Dock` desktop validation pending | `ScratchGround.Ui` builds with `<IsAotCompatible>true</IsAotCompatible>` and 0 warnings using CsWin32 `"allowMarshaling": false` raw COM pointers, `[UnmanagedCallersOnly]` `WndProc` trampolines, and `Hovrawl.Clay.Net` `0.4.1` from GitHub Packages (built from standalone private `hovrawl/Clay.Net` submodule). Both `Hovrawl.Clay.Net` and `ScratchGround.Ui` have GitHub Actions NuGet publish workflows; `ScratchGround.Consumer` and `ScratchGround.Dock` publish cleanly as `win-x64` Native AOT binaries via `publish.ps1` into `Publish\`. |
| 14. Ladybird Browser Engine Interop (`native/ladybird-bridge` & `ScratchGround.Browser.Ladybird`) | Checkpoints 1–3 (`db9346f`), frame-pipeline optimization (`e23f9b7`), cursor support & multi-tab rail (`5c49634`), zero-copy GPU pass (`1b83e1a`, user-verified), and window drag/resize + browser polish complete; desktop validation pending | Shallow `ladybird` submodule (`b6a9c6ad`) built natively on Windows (`ladybird\Build\release\bin\ladybird.exe`, user-verified). Qt-free C ABI bridge `native/ladybird-bridge/build/ladybird_bridge.dll` supports zero-copy Windows D3D shared NT handles (`lb_view_set_gpu_presentation`, `lb_view_acquire_gpu_frame`), CPU premultiplied BGRA8888 fallback, hovered-URL & new-tab callbacks, page zoom, and native Windows clipboard sync. `ScratchGround.Ui` provides `UiCursor` authoring, explicit pointer capture (`CapturePointer`/`ReleasePointerCapture`), middle-click & zoom/tab shortcut keys, and reusable zero-copy `SharedTextureSurface` / `ElementSharedTexture` rendering via `ID3D11Device1::OpenSharedResource1` -> `ID2D1DeviceContext::CreateBitmapFromDxgiSurface`. `ScratchGround.Browser.Ladybird` provides fixed screen-anchored window drag (with double-click maximize & Alt+drag), explicit 8-direction window resizing, multi-tab management with semi-translucent left rail overlay, middle-click tab close, `Ctrl+Shift+T` reopen, link hover preview, new-tab link opening, and page zoom. |
| 15. Native AOT Emoji Picker (`ScratchGround.Emoter`) | Implemented & Native AOT published; desktop validation pending | Lightweight `WinExe` background emoji picker on `ScratchGround.Ui` with `[UnmanagedCallersOnly]` `WH_KEYBOARD_LL` interception of `Win+.`/`Win+;` (with `VK_E8` Start-menu mask), system tray icon (`Open`/`Quit`), offline 1,923-entry Unicode CLDR catalog + fuzzy search, source-generated JSON MRU recents (`%LOCALAPPDATA%\ScratchGround\Emoter\recents.json`), row-windowed virtualized 8×6 grid (`EmojiGridViewport`), signed multi-monitor cursor placement (`CursorPlacement`), and `SendInput` (`KEYEVENTF_UNICODE`) insertion with automatic `WindowsTextClipboard` UIPI fallback. |
| 16. Repository layout refactor (`Apps/`) | Complete (uncommitted) | Moved all 7 consumer applications into `Apps/` on disk to match `<Folder Name="/Apps/">` in `ScratchGround.slnx`, keeping `ScratchGround.Ui`, `ScratchGround.Ui.Analyzers`, `ScratchGround.Designer`, and `ScratchGround.Tests` at the root and `archive/ScratchGround` under `archive/`. |
| 17. Application icons & Win32 icon wiring | Implemented (uncommitted); desktop validation pending | Added cohesive vibrant gradient tile `app.ico` files (16/24/32/48/64/256 px PNG-in-ICO) and `<ApplicationIcon>` to all 7 GUI apps, upgraded `WindowsUiHost` to `WNDCLASSEXW` loading large/small icons from the EXE resource, and updated `EmoterTrayIcon` to use Emoter's icon. |
| 18. Scrolling clips (`ElementClip` offsets, clip-aware hit-testing, `ScrollArea`) | Implemented on branch `scroll-offset`; not compiled or run yet | Clay `childOffset` scrolling for clipped elements, hit-testing cut by clipping ancestors, and an optional vertical `ScrollArea` helper over `ScrollModel`. |
| 19. Managed Clay port (`Hovrawl.Clay.Net` 0.6.0) | Merged to main (`73e4e74`); ScratchGround tests pass on Linux, Windows app checks pending | `ClayLayoutAdapter` uses the C# port of Clay from the clay.net repository instead of the native binding. Fit text uses `SizingAxis.FitShrink` instead of a horizontal clip, so the 100 Fit-label limit is gone |
| 20. Documentation and build-time guards | In review (stacked PRs: `claude/docs-1-guards`, `-2-xml-comments`, `-3-guides`, `-4-readme`) | SGUI001–SGUI007 are build errors and ship inside the `ScratchGround.Ui` package; `WindowsUiHostOptions.LayoutCapacity`; XML docs on the whole public API (shipped as `ScratchGround.Ui.xml`); guides under `docs/`; a README in every project; the root README describes the solution and checkpoint status lives here |

## iOS host (`ios/*`) — stacked PRs; not run on a real device yet

- Why: The Adventurers Guild needs it for its iPhone and iPad app (that repository's `docs/ios/plan.md`).
- Checkpoint 1 (`ios/1-host`): `ScratchGround.Ui.Ios` draws shapes, pictures and clips with Metal and sends touches.
  `Fixtures/ScratchGround.IosCheck` draws one of everything, and `.github/workflows/ios.yml` runs it in the simulator
  and keeps the picture.
  - Decision: Metal at once, not Core Graphics first as planned before, because the Guild redraws about 1,700
    commands a frame, most of them pictures.
  - Nothing changes for the other hosts: the core only lets the new project see its internals.
  - Checks: `IosHostTests` (quads, batches, clips, texture sharing, touches).
- Checkpoint 2 (`ios/2-text`): text with Core Text, paths with Core Graphics, each drawn once into a picture and
  tinted; editors drawn as on the other hosts; circle arcs in the shader; the app's own fonts.
- Next: an app on it (the Guild's), then the keyboard and text input when an app needs them.

## App kit (`kit/*`) — stacked PRs; desktop validation pending

- Why: the apps across ScratchGround, ScratchGround.Browser, Passenger Scratch and HomeSpace repeat the same habits
  (theme palettes, icons, buttons, notices, window state, tray and single-instance code). The user chose to keep them
  out of the library as an opt-in kit (batteries not included) and to put only host-level baseline pieces in the
  library. Plan from the app patterns research (Claude Doc "ScratchGround: shared app patterns and feature updates").
- Checkpoint 1 (`kit/1-baseline`), library only:
  - `UiBuilder.Appearance` (`UiAppearance`, `UiColorScheme`): the system's light or dark choice. Windows reads
    `AppsUseLightTheme` when `Run` starts and on `WM_SETTINGCHANGE` `ImmersiveColorSet`, then describes again; the
    browser host follows `prefers-color-scheme` (event 9). `WindowsUiSystem.ReadAppearance()` and
    `IsColorSchemeChange` serve tray message windows. Files: `Authoring/UiAppearance.cs`, `Windows/WindowsUiSystem.cs`,
    `WindowsUiHost.cs`, `BrowserUiHost.cs`, `scratchground.js`.
  - `WindowsUiInputConversion`: `input.ToUiInputEvent()`, `key.ToUiKey()`, `key.TryGetEditorKey(...)`;
    `TextEditorKeys.TryFrom(UiKey, ...)` in core. Replaces five hand-written `TryMapKey` copies and the identical
    `LibraryInput`/`DesignerInput` converters (kept as one-line wrappers).
  - `TextFit.Ellipsize`: cuts text to a width with the host's measurer, between whole characters, for apps that need
    to know whether a label was cut. Element text already ellipsizes itself.
  - `WindowsUiHostOptions.AspectRenderer` and `BrowserUiHostOptions.AspectRenderer`: hosts can draw an app's own
    paint aspects, so icons and similar drawing no longer need a loop over the frame after layout.
  - The Windows renderer skips a `TextBoxCommand` with no room (zero or non-finite bounds) instead of throwing.
  - Checks: solution builds on Linux; tests as main (the 18 Windows-only failures stay); public API snapshots updated.
    Not run on Windows: a live light/dark switch in Settings.
- Checkpoint 2 (`kit/2-move-apps`), at the user's word: the example apps moved to the ScratchGround.Apps
  repository (which takes this one as a submodule), the e-book app is renamed ScratchGround.Library there, and
  `archive/` is deleted. `Fixtures/` keeps frozen copies of the Dock, Consumer and the browser demo's scene for the
  tests and benchmarks. Tests of the archived experiment went with it; tests of the moved apps went to
  ScratchGround.Apps. `ElementPresentationTests` uses a small `DemoPanelScene` in place of the archive's demo. The
  library web deploy workflow and `publish.ps1` moved too.
- Checkpoint 3 (`kit/3-kit-theme`): new `ScratchGround.Kit` project (`net10.0;net11.0` on `ScratchGround.Ui.Core`,
  packed with the library by `publish-ui.yml`).
  - Themes: `KitTheme` (27 colour slots, a type scale, two radii; `KitTheme.Slots` reads and writes slots by name;
    `EditorAppearance()`). `KitThemes.Light` (default), `Dark` (the Designer's and Library's navy), Catppuccin
    `Latte`, `Frappe`, `Macchiato`, `Mocha`; `Resolve(preference, ui.Appearance)`, light when unknown.
    `KitThemeJson` reads Passenger Scratch's palette shape (`base`, `light`/`dark`, `colors`) plus `type` and
    `family`, writes palettes and loads a folder. `KitColors`: hex, alpha, mix, WCAG contrast.
  - Type: `KitTypeScale.Comfortable()` (the Library's sizes) and `Compact()`; `ForTouch()` keeps fields at 16.
  - Icons: `KitIconShape` (16-unit grid, 1.5 strokes, cached per size and colour) with `KitIconPen`;
    23 stock `KitIcons`; `KitIconAspect` drawn by `KitAspectRenderer` inside the element's padding (underlay).
  - Contrast rules tested on every built-in theme: text 4.5:1, control edges, focus and progress 3:1; status colours
    3:1 on cards except Catppuccin Latte's green and yellow (Catppuccin's own palette).
  - Files: `ScratchGround.Kit/`, `docs/kit.md`, `ScratchGround.Tests/Kit/` (40 tests), Kit public API snapshot.
  - Checks: solution builds on Linux; 1236 tests pass, 1 Windows-only fails (`WicDecodesBmp`). Not seen on screen
    yet: the themes and icons drawn on Windows or in a browser.
- Checkpoint 4 (`kit/4-kit-controls`): Kit controls, and the Designer's notices and loader on them.
  - `KitPointer` (hover and press by action; no hover for a finger; a tap flashes for 0.18 s), `KitButtons`
    (`Describe` with `KitButton`: Normal, Accent, Danger, Quiet, icon-only squares; `Pill`; `Segmented`),
    `KitNotices` (4 s, 8 s for errors, 0.3 s fade, three at most, top or bottom right, tap to dismiss),
    `KitLoader` (scrim, card, `KitSpinnerAspect`), `KitDialog` (scrim and card scope centred above the keyboard,
    button row), `KitText` helpers. `KitAspectRenderer` also draws `KitLayerAspect` (overlay) and spinners.
  - `KitTheme.ControlHeight` (30) and `TouchControlHeight` (36), so the Designer keeps its 28 with a copy.
  - Designer: notices and loader are the Kit's (`DesignerScene.KitTheme` is Kit Dark at the compact scale);
    both hosts pass `DesignerScene.AspectRenderer`. Its own buttons stay as they are (they feed the status bar).
  - Tests: `KitControlTests` (11); Designer notice tests follow the Kit's element ids. 1248 pass, 1 Windows-only
    fails. Not seen on screen yet.
  - The Library (in ScratchGround.Apps) moves onto the Kit in a ScratchGround.Apps PR on this branch.
- Merged to main at the user's word (PRs 55 to 59, then the MIT licence as PR 60).
- Checkpoint 5 (`kit/5-kit-windows`): new `ScratchGround.Kit.Windows` (`net11.0-windows`, CsWin32, packed with the
  rest).
  - `KitWindowState` and `KitResizeEdge` (from Ladybird's window state: move, maximise, restore, resize edges,
    cursors, resized bounds with a minimum). The Designer now uses it in place of its own copy.
  - `KitWindows` (placement on the cursor's monitor, card chrome by theme), `KitCardWindow` (re-centres on
    `RequestFocus`, theme chrome, Kit aspect renderer), `KitWindowThread<TWindow>` (the Dock's STA window handle).
  - `KitSingleInstance` and `KitStartupRegistration` (the Bar's and Dock's code, named by app id), `KitTrayIcon`
    (the Bar's tray icon with a menu given as data), `KitSurfaceAnimations` (the Dock's summon and dismiss).
  - Tests: `KitWindowsTests` (20). The second-copy single-instance check runs on Windows only. 1268 pass, 1
    Windows-only fails. Not run on Windows yet: the tray icon, card windows and summon animations.
- Merged to main as PR 61 after its Windows run passed.
- Checkpoint 6 (`kit/6-kit-overlays`): overlays, fields, scrollbar and settings in `ScratchGround.Kit`.
  - `KitTooltips` (0.4 s rest, under the control or above it in the window's lower quarter, kept off the edges, none
    for a finger), `KitPopups` with `KitMenuItem` (one popup; closes on an outside press, Escape, focus loss or a
    second press on its control; `OpenCard` and `DescribeMenu`), `KitFields` (editors by id, `edit:` actions, caret
    blink, Enter and Escape end editing, multi-line Enter for both hosts, `Committed`), `KitScrollbar` (a
    `ScrollArea` thumb in `ScrollThumb`, 6 DIPs wide, 10 while hovered or dragged), `KitSettingsStore<T>`
    (versioned JSON in app data, atomic write, upgrade, a bad file set aside).
  - Tests: `KitOverlayTests` (9). 1277 pass, 1 Windows-only fails. Not seen on screen yet.
- Merged to main as PR 62 after its CI passed.
- Checkpoint 7 (`kit/7-kit-palette`): the command palette and the `dotnet new` templates.
  - `KitPalette` with `KitPaletteMode` and `KitPaletteItem` (prefix modes, fuzzy `Filter` and `Score`, recent ids,
    headings skipped, keys and details, arrows, Page Up and Down, Enter, Escape, a press outside closes).
  - `templates/`: `ScratchGround.Templates` with `scratchground-app`. `--platform windows|web|both`,
    `--structure scene|inline` (both platforms always use a scene), `--cloudflare` (Worker config and deploy
    workflow), `--scratchGroundVersion`. Packed by the publish workflow with the libraries.
  - Checked here: all four shapes generate and build against locally packed 0.3.0 packages, and the web app
    publishes (5 MB). Not run on Windows yet.
  - Tests: `KitPaletteTests` (5).

## Editor atoms (`feature/editor-atoms`) — draft PR, desktop validation pending

- Why: the HomeSpace Dock agent chat wants pasted blocks and attached items as inline pills in its composer, which
  needs ranges that edit as one unit. The library only asks the app for the ranges; what a pill is stays with the app.
- What changed: `TextEditor.Atoms` (`Func<string, TextRuns?>`, cached per text) makes each run one atom: the caret
  snaps out of it (in the direction of travel, or to the nearer edge for clicks), Backspace/Delete next to it remove
  it whole, Control+Backspace/Delete and any selection grow to cover it. `PasteTransform` rewrites Control+V text.
  `Select(start, length)` and `Insert(text, layout)` edit from code as one undoable step (empty text deletes the
  selection). `TextEditorSnapshot.Runs` (new last parameter, default null) carries the atoms' colour and background
  runs; `WindowsTextService.DrawEditor` fills their backgrounds under the selection and draws their colours.
  Atoms that set weight, italic, underline or strikethrough, or end past the text, throw `InvalidOperationException`.
- Files: `ScratchGround.Ui/Text/TextEditor.cs`, `ScratchGround.Ui/Windows/WindowsTextService.cs`,
  `docs/ui/text-and-editing.md`, `ScratchGround.Tests/TextEditorAtomTests.cs` (10 tests).
- Not checked yet: drawing on Windows (pill backgrounds, colours, selection over a pill). Atoms are not mapped for
  screen readers, like the rest of the editor.

## Build-time guards (`claude/docs-1-guards`) — in review

- Why: descriptions that throw at runtime end `WindowsUiHost.Run` (the host rethrows the first callback failure), so the
  app closes. The worst case under the native Clay binding was more than 100 clipped elements (Fit text used a
  measurement clip each) crashing with `CLAY_ERROR_TYPE_INTERNAL_ERROR`; the managed port removed that limit. What is
  left throws from `UiBuilder`, `ClayLayoutAdapter`, `WindowsTextService` and `TextRuns.Create`.
- Analyzer: SGUI001–SGUI005 are now errors (they were warnings). New `UiValueRulesAnalyzer`: SGUI006 (an
  `OpenElement` scope whose result is thrown away is never closed) and SGUI007 (constant sizes, border widths/radii,
  interaction radii, clip/floating offsets, text style family/size/weight and text run start/length/weight that the
  library rejects). Severities can be lowered per rule in `.editorconfig`.
- Package: `ScratchGround.Ui.nupkg` now carries `analyzers/dotnet/cs/ScratchGround.Ui.Analyzers.dll`, so package users
  get the rules. In this repository `Directory.Build.targets` still attaches it to project references.
- Host: `WindowsUiHostOptions.LayoutCapacity` (init, default `Standard`) is passed to the host's `ClayLayoutAdapter`;
  before this a `WindowsUiWindow` was fixed at 511 elements. The capacity error names `LayoutCapacity` and how to raise it.
- Tests: `UiValueAnalyzerTests` (4). Linux run: 1,437 passed, 26 failed (the same Windows-only Emoter/Library tests as
  `main`), 3 skipped. A fresh project referencing the packed package built cleanly and reported SGUI002/006/007 for a
  deliberately broken file.
- Follow-up (user decision 2026-12-18): `LayoutCapacity.Unlimited` is added and is now the default for
  `ClayLayoutAdapter` and `WindowsUiHostOptions`, since the managed port has no element limit of its own; the tiers stay
  as an opt-in cap. Package version 0.2.0. Rules stay build errors.

## Managed Clay port (`Hovrawl.Clay.Net`) — merged to main

- What changed: `ScratchGround.Ui` references `Hovrawl.Clay.Net` 0.6.0 (the C# port of Clay in the clay.net repository, `Clay.Net/`) instead of the native binding, which is now published as `Hovrawl.Clay.Net.C-Binding` (it was `Hovrawl.Clay.Net` up to 0.5.1; the port was briefly `Hovrawl.Clay` 0.1.0). `ClayLayoutAdapter` owns one `Clay.Net.ClayContext`: no arena, no process-global current context, no native error callback, no `NativeGate` lock and no Windows x64 check. Errors are recorded by a managed handler and thrown after `EndLayout`.
- Fit text: the fixed measurement child still supplies the preferred width, but the label now uses `SizingAxis.FitShrink()` (a port extension: shrink below content, down to 0) instead of a horizontal clip. Clay's 100-entry clip table no longer limits a pass, so the "100 Fit-text measurement clips" error is gone. Explicit `ElementClip`s are unchanged.
- `LayoutCapacity` remains as the authored-element cap (127/511/1023/2047); it no longer sizes an arena, so `ArenaMemoryBytes` was removed.
- Emoter no longer statically links `native/clay/win-x64/Clay.static.lib` (nothing calls native Clay). The file is left in place for now.
- Tests changed: `ClayLayoutTests` (arena-size test now checks the Compact cap only), `FitSizingEdgeTests` (300 Fit labels are accepted), `FitWrappedLayoutTests` (an extra Fit paragraph past 100 is accepted).
- Results (cloud, Linux, so Win32 calls are unavailable): `dotnet build ScratchGround.Ui` passed with 0 warnings. The ScratchGround test suite, built against the port with the Dock, Library, Designer, Visualiser, Emoter and archive projects, passed 1,351 of 1,363; 3 skipped; 9 failed only because `USER32.dll`/`OLE32.dll` cannot load on Linux (LibraryWindowLayoutTests, LibraryImageTests). `WindowsUiKeysTests` was left out because of a `VIRTUAL_KEY` clash between Emoter and Ui in that ad-hoc build. Starling/Ladybird browser tests were not built (submodule not available in the cloud).
- Awaiting the user on Windows: full `dotnet test`, and running the Dock, Emoter, Designer, Visualiser, Library and browser apps against the port; Native AOT publish of Emoter/Dock.
- Restore: `Hovrawl.Clay.Net` 0.6.0 comes from the `github-hovrawl` feed (published by clay.net's publish workflow), or packed locally from clay.net (`dotnet pack Clay.Net/Clay.Net.csproj -o <folder>`) and added as a local source.

## Scrolling clips and `ScrollArea` — implemented on branch `scroll-offset`; not yet compiled or run

- What changed: `ElementClip` gains `OffsetX`/`OffsetY`, the distance its children are scrolled. The adapter validates them as finite and passes them to Clay's `clip.childOffset` (negated: Clay adds it to child positions). An offset on an axis that isn't clipped is ignored. The clip itself, its `PushClipCommand` and the element's own bounds don't move.
- Hit-testing: `ArrangedElement.ClipAncestors` lists the paths of the clipping ancestors an element is drawn inside; layout fills it (floating subtrees start empty, as they paint after the clips close). `ElementFrame.HitTest`, `ResolveCursor` and floating pointer blocking only reach an element inside those ancestors' bounds in the same frame, so presentation transforms that move an ancestor move its clip. Hand-made elements have no clip ancestors and behave as before. This is a behaviour change for elements that extended outside a clipped parent: they were hit where they weren't drawn and now aren't.
- `ScrollArea` (`ScratchGround.Ui/Authoring/ScrollArea.cs`): an optional, additive vertical helper over `ScrollModel`. The app keeps one per region, puts `Clip()` on the viewport, calls `Measure(frame)` after arranging (content extent = what the viewport clips directly, plus padding), and routes `Wheel`, `EnsureVisible`, `ThumbBounds` and `BeginThumbDrag`/`DragThumbTo`/`EndThumbDrag`. It owns no input routing, painting or redraw policy.
- Consumer: requested for Passenger Scratch (Settings and the start pages scroll with it).
- Tests: `ScratchGround.Tests/ClipScrollTests.cs` (managed clip hit-testing and cursor cases; native layout cases for the offset, ignored unclipped offset, recorded clip ancestors, scrolled-away rows, a moved clip under `TranslateSubtree`, non-finite offsets, and `ScrollArea` measure/wheel/keep-in-view/thumb drag). Written in an environment without the .NET 11 SDK or Windows: nothing here has been compiled or run yet.
- Awaiting the user on Windows: `dotnet build` and `dotnet test`, then wheel and thumb scrolling in Passenger Scratch.

## Whole keyboard as keys — implemented on branch `keyboard`; desktop validation pending

- What changed: `WindowsUiKey` now names every ordinary key: all letters, F1–F24, Insert, Shift/Control/Alt on their own, the punctuation keys (named for a US layout), numpad `*` `/` `.`, the context-menu key, Pause, the lock keys and PrintScreen. New members come after `D9`, so the earlier keys keep their numbers.
- Owner: `ScratchGround.Ui/Windows/WindowsUiKeys.cs` is the one virtual-key table; `WindowsUiHost` reads key messages and registers global hotkeys through it (the old `TranslateKey`/`ToVirtualKey` switches are gone, and any key can now be a hotkey).
- System keys: `WM_SYSKEYDOWN`/`WM_SYSKEYUP` (Alt and anything with it, F10) now reach the app as `KeyDown`/`KeyUp`, then still go to `DefWindowProc`, so Alt+F4 and Alt+Space keep working.
- For apps: text still comes from `Character`, and a Ctrl shortcut comes only as its `KeyDown`: the control character Windows types after Ctrl+letter (Ctrl+S's 0x13, Ctrl+Backspace's 0x7F, Ctrl+Enter's 0x0A) is dropped by the host (`WindowsUiKeys.IsShortcutCharacter`). Ctrl with Alt is left alone, since that is AltGr on many layouts and types real text. Enter, Tab and Backspace without Ctrl still arrive as characters, as the multi-line `TextEditor` types Enter's. Holding a modifier repeats its `KeyDown`, so chord logic should ignore modifier keys. The Ladybird key mapper still maps only the keys it knew.
- Tests: `ScratchGround.Tests/WindowsUiKeysTests.cs` (round trip for every key, sample virtual keys, unknown keys, kept numbers, which characters are dropped) passes in a standalone build. `ScratchGround.Ui`, Designer, Dock, Emoter, Visualiser, Library and Browser.Ladybird build; Browser.Starling and the full test project weren't built because the `starling` submodule wasn't checked out.
- Awaiting the user on Windows: F-keys, Alt+F4, Alt+Space and typing (including accents) in a ScratchGround app.

## Application icons & Win32 icon wiring — implemented (uncommitted); desktop validation pending

- **Icon assets (`app.ico`) & `.csproj` embedding**:
  - Added multi-resolution PNG-compressed `.ico` files (`16`, `24`, `32`, `48`, `64`, `256` px, 4× supersampled) in a unified vibrant-gradient rounded-tile family and wired `<ApplicationIcon>app.ico</ApplicationIcon>` in all 7 GUI projects:
    - `Apps/ScratchGround.Dock/app.ico` (sky-to-royal blue, dock bar + floating tiles)
    - `Apps/ScratchGround.Emoter/app.ico` (amber-to-orange, smiley + sparkle)
    - `Apps/ScratchGround.Visualiser/app.ico` (mint-to-emerald, 3-node program-flow graph)
    - `Apps/ScratchGround.Browser.Starling/app.ico` (lavender-to-violet, soaring starling)
    - `Apps/ScratchGround.Browser.Ladybird/app.ico` (coral-to-crimson, geometric ladybird)
    - `Apps/Scratch.Library/app.ico` (cyan-to-teal, open book + bookmark)
    - `ScratchGround.Designer/app.ico` (pink-to-purple, vector pen nib + Bezier handles)
- **Runtime Win32 window & tray icon loading**:
  - `ScratchGround.Ui/Windows/WindowsUiHost.cs` + `ScratchGround.Ui/NativeMethods.txt`: Upgraded `CreateWindow()` from `WNDCLASSW`/`RegisterClass` to `WNDCLASSEXW`/`RegisterClassEx` and added `LoadApplicationIcon(module, small)` using `LoadImage(module, IDI_APPLICATION, IMAGE_ICON, SM_CX[SM]ICON, SM_CY[SM]ICON, LR_SHARED)` so any app with `<ApplicationIcon>` automatically displays its crisp large/small icon in the taskbar and Alt+Tab (falling back cleanly to default when no icon resource is embedded).
  - `Apps/ScratchGround.Emoter/Windows/EmoterTrayIcon.cs` + `Apps/ScratchGround.Emoter/NativeMethods.txt`: Added `LoadTrayIcon()` loading the module's small `IDI_APPLICATION` icon via `LoadImage(..., LR_SHARED)` with fallback to system `IDI_APPLICATION`.
- **Validation**:
  - Visually inspected all 7 icons on a rendered dark/light contact sheet at `128`, `48`, `32`, and `16` px.
  - `dotnet build ScratchGround.slnx --verbosity minimal` passed across all 27 projects with 0 warnings and 0 errors.
  - Verified embedded Win32 icon extraction (`System.Drawing.Icon.ExtractAssociatedIcon`) on all 7 built `.exe` binaries.
  - `dotnet test ScratchGround.slnx --no-build --verbosity minimal` passed 1,470 tests (0 failed, 3 existing opt-in skipped).
  - Interactive GUI/taskbar/Alt+Tab/tray appearance and Native AOT `.\publish.ps1` rebuilds await desktop validation by the user.
- **Desktop checklist awaiting the user**:
  - Inspect all 7 `.exe` files in Windows Explorer (small/medium/large/extra-large icon views).
  - Launch GUI apps (`Dock`, `Visualiser`, `Browser.Starling`, `Browser.Ladybird`, `Scratch.Library`, `Designer`) and verify crisp icons in the Windows taskbar and `Alt+Tab` switcher.
  - Launch `ScratchGround.Emoter` and verify its amber smiley icon appears in the Windows system tray (and survives Explorer restart).
  - Optionally rebuild Native AOT binaries via `.\publish.ps1` and verify `Publish\ScratchGround.Dock\ScratchGround.Dock.exe` and `Publish\ScratchGround.Emoter\ScratchGround.Emoter.exe` carry their embedded icons.

## Repository layout refactor (`Apps/`) — complete (uncommitted)

- **Structure**:
  - Root: `ScratchGround.Ui` (library), `ScratchGround.Ui.Analyzers` (library analyzer), `ScratchGround.Designer` (companion tool), and `ScratchGround.Tests` (tests).
  - `Apps/` (matching `<Folder Name="/Apps/">` in `ScratchGround.slnx`): `Scratch.Library`, `ScratchGround.Browser.Starling`, `ScratchGround.Browser.Ladybird`, `ScratchGround.Consumer`, `ScratchGround.Dock`, `ScratchGround.Emoter`, and `ScratchGround.Visualiser`.
  - `archive/` (matching `<Folder Name="/archive/">`): `archive/ScratchGround` (unchanged).
- **Updated paths**:
  - `ScratchGround.slnx`, all 7 moved `.csproj` files (including `Apps/ScratchGround.Emoter/ScratchGround.Emoter.csproj`'s `Clay.static.lib` `<NativeLibrary>` path), `ScratchGround.Tests/ScratchGround.Tests.csproj`, `publish.ps1`, 10 hardcoded test/fixture paths in `ScratchGround.Tests/`, `README.md`, and `ScratchGround.Ui/README.md`.
  - `Directory.Build.targets` continues to apply automatically via `$(MSBuildThisFileDirectory)` and `LadybirdRuntimePaths` continues to walk upward dynamically.
- **Validation**:
  - `dotnet build ScratchGround.slnx --verbosity minimal` passed across all 12 projects with 0 warnings and 0 errors.
  - `dotnet test ScratchGround.slnx --no-build --verbosity minimal` passed 1,469 tests (3 existing opt-in skipped; 1 known 100 ms `DapConnectionTests.FailedResponseAndRequestTimeoutAreReported` parallel-load timeout passed 4/4 on focused rerun).
  - `dotnet run --project Apps\ScratchGround.Consumer --no-build` printed `Library consumer checks passed.`.
  - Native AOT `.\publish.ps1` was not run in this pass. No commit was made.

## Native AOT Emoji Picker (`ScratchGround.Emoter`) — implemented & AOT-published; desktop validation pending

- **Minimal `ScratchGround.Ui` addition**:
  - `ScratchGround.Ui/Windows/WindowsUiHost.cs` + `ScratchGround.Ui/NativeMethods.txt`: Added app-agnostic `WindowsUiHost.Activate()` (`SetForegroundWindow` with `AttachThreadInput` fallback) so a hidden host summoned from a background hook can reliably take foreground keyboard focus.
- **New `ScratchGround.Emoter` project** (registered in `ScratchGround.slnx`, `ScratchGround.Tests.csproj`, and `publish.ps1`):
  - **Catalog, Search & Persistence**: `Data/cldr-emojis.tsv` (137 KB embedded offline table of 1,923 fully-qualified Unicode CLDR emojis with official names, keywords, and categories), `Data/EmojiEntry.cs`, `Data/EmojiCatalog.cs`, `Search/EmojiFuzzyMatcher.cs` (zero-LINQ deterministic scoring with exact/prefix/word-boundary/substring/subsequence + CLDR keyword + recency tie-breaking), and `Storage/RecentEmojiStore.cs` (AOT-safe `System.Text.Json` source-generated `EmoterJsonContext` persisting up to 32 MRU glyphs in `%LOCALAPPDATA%\ScratchGround\Emoter\recents.json`).
  - **Emoter-local Win32 layer** (`NativeMethods.json` with `"allowMarshaling": false` + `NativeMethods.txt`): `Windows/ChordState.cs` (testable `Win+.` / `Win+;` state machine), `Windows/EmojiShortcutHook.cs` (`[UnmanagedCallersOnly]` `WH_KEYBOARD_LL` + `VK_E8` Start-menu mask + UI-thread `WM_APP` trigger), `Windows/EmoterTrayIcon.cs` (`[UnmanagedCallersOnly]` `Shell_NotifyIcon` + `Open`/`Quit` menu + `TaskbarCreated` recovery), `Windows/CursorPlacement.cs` (signed multi-monitor `WorkArea` anchoring/clamping), and `Windows/EmojiInjector.cs` (foreground capture/restore + paired UTF-16 `SendInput` `KEYEVENTF_UNICODE` + `WindowsTextClipboard` fallback on UIPI/invalid target).
  - **Virtualized immediate-mode UI**: `Ui/EmojiGridViewport.cs` (app-local row-windowed virtualization & proportional scrollbar fractions), `Ui/EmoterScene.cs` (`360×340` DIP dark neutral surface, single-line `TextEditor` search input, 8×6 visible `Segoe UI Emoji` cell window, keyboard/mouse/wheel navigation, empty state, and footer status notice), `Ui/EmoterWindow.cs` (`WindowsUiWindow` starting hidden with `FocusLost` auto-dismiss and re-entrant focus-loss suppression), and `Program.cs`.
- **Validation**:
  - `dotnet build ScratchGround.slnx --verbosity minimal` passed across all 12 projects with 0 warnings and 0 errors.
  - `dotnet test ScratchGround.slnx --no-build --verbosity minimal` passed 1,446 tests (0 failed, 3 existing opt-in skipped), including 24 new Emoter tests across `ScratchGround.Tests/Emoter/` (`EmojiCatalogAndSearchTests`, `RecentEmojiStoreTests`, `CursorPlacementAndChordTests`, `EmojiInjectorSequenceTests`, `EmoterSceneAndViewportTests`).
  - `.\publish.ps1 Emoter -Clean` (run with VS 18 `vcvars64.bat` and `IlcUseEnvironmentalTools=true`) succeeded with 0 warnings and 0 errors, producing `Publish\ScratchGround.Emoter\ScratchGround.Emoter.exe` (2.99 MB) + `Clay.dll` (0.18 MB).
  - Interactive GUI behavior was not launched from the non-interactive runner; no commit was made.
- **Desktop checklist awaiting the user**:
  - Launch `Publish\ScratchGround.Emoter\ScratchGround.Emoter.exe` (and `dotnet run --project ScratchGround.Emoter`): verify the system tray icon appears and the window starts hidden.
  - Press `Win+.` and `Win+;` from Notepad, a browser, and Rider/VS Code: verify Windows' native Emoji Panel does NOT open, releasing `Win` does NOT open the Start menu, and Emoter opens at the cursor (including near screen edges and on secondary/mixed-DPI monitors).
  - Type to fuzzy-find, navigate with `Left`/`Right`/`Up`/`Down`/`PageUp`/`PageDown` and mouse wheel, press `Enter` (and click) to insert BMP (`☀`), surrogate-pair (`🔥`), and ZWJ (`👨‍💻`) emojis; confirm Recents appear first on next summon and persist across restarts.
  - Test `Ctrl+Enter` / `Ctrl+C` explicit copy, `Escape` / click-outside dismiss, and inserting into an elevated Admin terminal to verify UIPI clipboard fallback + `"Copied to clipboard (press Ctrl+V)"` notice.
  - Right-click the tray icon -> `Quit` and verify `Win+.` immediately reverts to Windows' native picker cleanly.
- **Decisions & known limits**:
  - Non-UI Win32 primitives (`WH_KEYBOARD_LL`, `Shell_NotifyIcon`, `SendInput`) and row virtualization remain local to `ScratchGround.Emoter` so `ScratchGround.Ui` stays minimal and app-agnostic.
  - Non-elevated `WH_KEYBOARD_LL` does not intercept keystrokes directed at an elevated (Admin) foreground window, and `SendInput` into an elevated window is blocked by Windows UIPI (handled via automatic clipboard fallback + footer notice).
  - Animations, skin-tone picker UI, GIFs/kaomoji/symbol tabs, and auto-start registration are intentionally out of scope for v1.

## Ladybird Browser Engine Interop — Checkpoints 1–3, optimization, cursor/tabs, zero-copy GPU (`1b83e1a`), and resize/polish complete; desktop validation pending

- **Checkpoint 1 — Submodule & Native Windows Baseline (complete, user-verified, `6c6e791`)**: Added `https://github.com/LadybirdBrowser/ladybird.git` as shallow submodule `ladybird` (`b6a9c6ad`), installed `clang-cl` `23.1.7`, `lld-link`, `pkgconf`, `nasm`, `ninja`, and Rust `1.98.0`, and built stripped-down Release `ladybird.exe` + all 11 helper services without modifying tracked submodule files. Cleaned up intermediate `Build\release\cargo` (`4.93 GB`) and `*.obj` (`1.61 GB`) while retaining `bin/`, `lib/`, `vcpkg_installed/`, `share/`, and generated headers.
- **Checkpoint 2 — Minimal Qt-Free C ABI Bridge (`native/ladybird-bridge`, complete & smoke-tested, `6c6e791`)**:
  - `native/ladybird-bridge/ladybird_bridge.h` + `ladybird_bridge.cpp`: Exports `extern "C"` engine/view lifecycle, navigation, viewport/focus, mouse/wheel/key input, event callbacks, and thread-safe frame retrieval over `WebView::Application` + `WebView::HeadlessWebView`.
- **Checkpoint 3 — Separate .NET Host Project (`ScratchGround.Browser.Ladybird`, complete & committed, `db9346f`)**:
  - `Native/LadybirdNative.cs`, `LadybirdRuntimePaths.cs`, `LadybirdInputMapper.cs`, `PixelFrameConverter.cs`, `Engine/LadybirdEngineHost.cs`, `LadybirdView.cs`, `LadybirdBrowserWindow.cs`, `LadybirdBrowserScene.cs`.
- **Frame-pipeline optimization (`e23f9b7`)**: Direct premultiplied BGRA8888 export (`lb_view_copy_frame_bgra`), engine-thread staging swap, coalesced `lb_view_resize`, and reusable `PixelSurface` with in-place `ID2D1Bitmap1::CopyFromMemory` updates.
- **Cursor support (`ScratchGround.Ui`) & multi-tab semi-translucent left tab overlay (`ScratchGround.Browser.Ladybird`, `5c49634`)**:
  - `ScratchGround.Ui`: `UiCursor` enum, `ElementOptions.Cursor`, `ElementFrame.ResolveCursor` / `ResolveCursorPixels`, `WM_SETCURSOR` handling, and `WindowsUiHost.SetCursorOverride(UiCursor?)`.
  - `ScratchGround.Browser.Ladybird`: `Tabs/TabRailState.cs`, `Tabs/LadybirdTab.cs`, `Gfx::StandardCursor` mapping, multi-tab management (`Ctrl+T`/`W`/`Tab`/`B`), and animated semi-translucent hover-expanded / pinned left tab rail overlay.
- **Zero-copy GPU shared-texture presentation (`1b83e1a`, user-verified)**:
  - `native/ladybird-bridge/ladybird_bridge.{h,cpp}`: Added `lb_view_set_gpu_presentation`, `lb_view_get_frame_kind`, and `lb_view_acquire_gpu_frame`, duplicating Ladybird's `Gfx::WindowsD3DHandle` (`DXGI_FORMAT_R8G8B8A8_UNORM`, premultiplied alpha) with stable `texture_id` tracking across front/back buffer swaps and reporting `frame->size` (painted viewport size) separately from Ladybird's +256px over-allocated backing texture size.
  - `ScratchGround.Ui`: Added `Rendering/SharedTextureSurface.cs` (`SharedTextureSurface`, `SharedTextureFrame`, `SharedTextureFormat`), `ElementSharedTexture` / `ElementOptions.SharedTexture` (`Authoring/Elements.cs`), `SharedTextureCommand` (`Drawing.cs`, `ElementAspectRenderer.cs`, `ElementPresentation.cs`, `FrameDirtyRegion.cs`, `RenderCommandBuffer.cs`), `WindowsGraphicsDevice.TryCreateBitmapFromSharedHandle` (`ID3D11Device1::OpenSharedResource1` -> `IDXGISurface` -> `ID2D1DeviceContext::CreateBitmapFromDxgiSurface`), and `WindowsCommandRenderer` LRU caching (`MaxCachedSharedTextures = 16`) with exact `[0, 0, frame.Width, frame.Height]` source-rect cropping and device-loss recovery (`CloseHandle`, `ID3D11Device1`, `ID3D11Texture2D` in `NativeMethods.txt`).
  - `ScratchGround.Browser.Ladybird`: Wired `LadybirdNative` / `LadybirdView.TryUpdateGpuFrame` / `LadybirdTab` to enable GPU presentation by default with automatic fallback to CPU `PixelSurface` if `SharedTextureSurface.HasOpenFailure` is set, and added a `GPU`/`CPU` pipeline indicator to the status bar in `LadybirdBrowserScene.cs`.
- **Window drag fix, 8-direction explicit resize & browser polish (complete, awaiting desktop validation)**:
  - `ScratchGround.Ui`: Added explicit `WindowsUiHost.CapturePointer()` / `ReleasePointerCapture()`, `Bounds` / `Dpi` properties, `WM_MBUTTONDOWN`/`WM_MBUTTONUP` -> `WindowsUiPointerButton.Middle`, and `F5`/`OemPlus`/`OemMinus`/`D0`..`D9` key mappings (`WindowsUiHost.cs`, `WindowsUiInput.cs`, `NativeMethods.txt`).
  - `native/ladybird-bridge/ladybird_bridge.{h,cpp}`: Added `on_hovered_url_changed` (`on_link_hover`/`on_link_unhover`), `on_new_tab_requested` (`BridgeApplication::open_navigation_in_new_tab` for middle-click, `Ctrl+click`, and `target="_blank"`), zoom APIs (`lb_view_zoom_in`/`out`/`reset_zoom`/`get_zoom_level`), and native Windows clipboard sync (`BridgeApplication::clipboard_item` & `insert_clipboard_item` via `CF_UNICODETEXT`).
  - `ScratchGround.Browser.Ladybird`: Fixed window drag (previously ignored because `header-drag-region` had no `Interaction` and no pointer capture) with screen-anchored dragging on `header-drag-region`, empty toolbar space, and `Alt+drag` plus double-click header to maximize; added explicit 8-direction edge/corner resizing (`WindowState.HitTestResizeEdge`, `CursorForResizeEdge`, `ComputeResizedBounds`) with `UiCursor.Resize*` feedback, minimum `480×320` DIP clamping, and mixed-DPI monitor updates; wired new-tab link opening, hovered-URL status bar preview, zoom shortcuts (`Ctrl++`/`-`/`0` and `Ctrl+Wheel`) with status bar zoom %, middle-click tab close, `Ctrl+Shift+T` reopen closed tab, `F5` reload, `Escape` stop loading, and `Ctrl+1..9` tab switching.
- **Validation**:
  - Rebuilt `native\ladybird-bridge\build\ladybird_bridge.dll` and `ladybird_bridge_smoke.exe` (0 warnings, 0 errors).
  - `dotnet build ScratchGround.slnx --no-restore --verbosity minimal` passed across all 11 projects with 0 warnings and 0 errors.
  - `dotnet test ScratchGround.Tests\ScratchGround.Tests.csproj --no-build --filter FullyQualifiedName~ScratchGround.Tests.Ladybird|FullyQualifiedName~CursorResolutionTests|FullyQualifiedName~WindowsUi` passed all 68 tests (including `WindowState_HitTestResizeEdge_IdentifiesAllEdgesAndCursors`, `WindowState_ComputeResizedBounds_AnchorsOppositeEdgesAndClampsMinimum`, `InputMapper_MapsMiddleButtonAndZoomKeys`, and live `ManagedBridge_RendersHtmlAndResizesWhenNativeBinariesPresent`).
- **Desktop checklist awaiting the user**:
  - Launch `dotnet run -c Release --project ScratchGround.Browser.Ladybird -- https://example.com`: verify smooth window dragging (from `Ladybird` label, empty toolbar space, or `Alt+drag`) and double-click maximize, 8-direction edge/corner resize with `Resize*` cursors and minimum-size clamping, hovering links previews the URL in the status bar, middle-clicking or `Ctrl+clicking` links opens new tabs, middle-clicking tabs closes them (`Ctrl+Shift+T` reopens), `Ctrl++`/`-`/`0` and `Ctrl+Wheel` zoom the page, and `Ctrl+C`/`V` works inside web page text/inputs.
- **Limitations & next steps**: Tracking upstream Ladybird fixes for Windows D3D12 `<video>` NV12 chroma striping, plus optional favicons or command palette if desired.

## Native AOT compatibility (`ScratchGround.Ui`, `ScratchGround.Consumer`, `ScratchGround.Dock`) & GitHub Packages — implemented (`347301a`); `Dock` desktop validation pending

- **CsWin32 no-marshaling COM & `[UnmanagedCallersOnly]` `WndProc`** (`347301a`): Added `ScratchGround.Ui/NativeMethods.json` (`"allowMarshaling": false`) and `CoCreateInstance`/`CLSCTX`/`CREATESTRUCTW`/`WM_NCDESTROY` to `ScratchGround.Ui/NativeMethods.txt`. Migrated `WindowsComOwner.cs` (raw `IUnknown*` reverse-order `Release()`), `WindowsImageDecoder.cs` (`CoCreateInstance` for `IWICImagingFactory*`), `WindowsTextService.cs` (raw DirectWrite pointers; `CachedLayout` changed from `record` to `class` so `ILCompiler` does not synthesize `PrintMembers` over a pointer property), `WindowsGraphicsDevice.cs` (raw D3D11/DXGI/D2D1/DComp pointers + `QueryInterface`), `WindowsCommandRenderer.cs` (raw `ID2D1Bitmap1*` LRU cache), and `WindowsUiHost.cs` (static `[UnmanagedCallersOnly]` `MainWindowProcedure`/`PresentationWindowProcedure` with `GCHandle` `WM_NCCREATE` binding and `ConcurrentDictionary` HWND dispatch, raw DirectComposition pointers, and `CoCreateInstance` for `FileOpenDialog`/`FileSaveDialog`). All public APIs remain unchanged.
- **Standalone `hovrawl/Clay.Net` & GitHub Packages NuGet**: Audited `Orcolom.Clay_cs` 0.4.0 (commit `832dde5515fc732a6afd428966b0c63ccea2becd`) and reproduced a Native AOT runtime crash (`InvalidProgramException`) in `Clay.Initialize`'s reverse-delegate stub caused by `bool` struct fields (`Clay_String.isStaticallyAllocated`, etc.). Detached into standalone private repo `https://github.com/hovrawl/Clay.Net.git` (submodule at `clay-cs`, commit `bdedbba`, tag `v0.4.1`), patched the 7 `bool` struct fields in `ClayInterop.cs` to `byte`-backed properties (preserving the transform in `Clay.Builder/Program.cs`), annotated the 4 callback delegates in `Clay.cs` with `[UnmanagedFunctionPointer(CallingConvention.Cdecl)]`, renamed the package to `Hovrawl.Clay.Net` `0.4.1`, and published it via `.github/workflows/publish.yml` to `https://nuget.pkg.github.com/hovrawl/index.json`.
- **NuGet consumption & `ScratchGround.Ui` publish workflow**: Added root `nuget.config` with `github-hovrawl` source and `<packageSourceMapping>` (`Hovrawl.*`, `ScratchGround.*`). Switched `ScratchGround.Ui/ScratchGround.Ui.csproj` to `<PackageReference Include="Hovrawl.Clay.Net" Version="0.4.1" />` (removing the local project reference and manual `Clay.dll` `<Content>` link), added `ScratchGround.Ui` `0.1.0` NuGet metadata, and added `.github/workflows/publish-ui.yml` to build, pack, and publish `ScratchGround.Ui` to GitHub Packages.
- **AOT enforcement, publish script & consumer opt-in**: Enabled `<IsAotCompatible>true</IsAotCompatible>` in `ScratchGround.Ui/ScratchGround.Ui.csproj` and `<PublishAot>true</PublishAot>` locally in `ScratchGround.Consumer/ScratchGround.Consumer.csproj` and `ScratchGround.Dock/ScratchGround.Dock.csproj` (project-local rather than a global CLI `-p:PublishAot=true` flag so NuGet restore does not apply AOT to the `netstandard2.0` `ScratchGround.Ui.Analyzers` project). Updated `ScratchGround.Consumer/Program.cs` to remove the AOT-unsupported `Assembly.GetReferencedAssemblies()` reflection check and added a WIC 1×1 PNG decode verification. Added `publish.ps1` to publish Native AOT outputs to `.\Publish\<Project>` (ignored in `.gitignore`).
- **Validation**:
  - `dotnet build ScratchGround.slnx` (restoring `Hovrawl.Clay.Net` `0.4.1` from GitHub Packages) passed with 0 warnings and 0 errors.
  - `dotnet test ScratchGround.slnx --no-build` passed 1,351 tests (0 failed, 3 existing opt-in skipped).
  - `dotnet pack ScratchGround.Ui\ScratchGround.Ui.csproj -c Release` produced `ScratchGround.Ui.0.1.0.nupkg` with 0 warnings/errors.
  - `.\publish.ps1 -Clean -RunConsumer` succeeded with 0 warnings/0 errors: produced `Publish\ScratchGround.Consumer\ScratchGround.Consumer.exe` (1.71 MB + 1.19 MB `Clay.dll`, which ran and printed `Library consumer checks passed.`) and `Publish\ScratchGround.Dock\ScratchGround.Dock.exe` (1.99 MB + 1.19 MB `Clay.dll`, with embedded `app.manifest`). The GUI was not launched from the non-interactive runner.
- **Desktop checklist awaiting the user**:
  - Launch `Publish\ScratchGround.Dock\ScratchGround.Dock.exe` directly from a Windows desktop session: verify cold-startup latency, Direct2D/DirectWrite/DirectComposition rendering, `Ctrl+Alt+Space` global hotkey summon/dismiss and rapid reversal, cursor-monitor placement/DPI, single-line and multi-line text editing + clipboard copy/paste, DirectComposition surface animations, and clean shutdown.
  - Verify `dotnet run --project ScratchGround.Dock` still launches normally for iterative JIT development.
- **Next steps**: Update the `clay-cs` submodule (`hovrawl/Clay.Net`) in isolation (upstream PRs / latest `clay.h`), and after desktop verification of Native AOT `ScratchGround.Dock`, evaluate consumers in order: `ScratchGround.Visualiser` -> `Scratch.Library` -> `ScratchGround.Designer` (noting `Designer` uses JSON serialization, Roslyn, and collectible `AssemblyLoadContext`).

## Windows rendering, allocation & compositor pacing checkpoint — implemented; desktop validation pending

- **Research saved**: Documented the `fluent-gpu` vs. `ScratchGround.Ui` Windows rendering comparison and adopted/deferred recommendations in [`docs/fluent-gpu-research.md`](docs/fluent-gpu-research.md).
- **COM & managed allocation reduction**:
  - `ScratchGround.Ui/Windows/WindowsGraphicsDevice.cs` now owns a single reusable `ID2D1SolidColorBrush*` (`GetSolidBrush`) and a cached `ID2D1Factory*` queried once at device initialization, eliminating all 11 per-primitive brush allocations across `WindowsGraphicsDevice` and `WindowsTextService` as well as per-draw factory lookups in `DrawPath` and `FillRoundedBorder`.
  - `WindowsGraphicsDevice.DrawIntoSurface<TState>` accepts value-type state with a static delegate, eliminating the per-frame closure in `WindowsUiHost.RenderFrame`.
  - Added `ScratchGround.Ui/Rendering/RenderCommandBuffer.cs` (`readonly struct RenderCommand` + reusable list) wired into `WindowsCommandRenderer`, reused scratch collections in `ClayLayoutAdapter`, and replaced LINQ/string-concat allocations in `ElementPresentation` and `DrawingClipScope.Validate` with indexed loops.
- **Compositor-paced animation ticks**: Added `ScratchGround.Ui/Windows/WindowsCompositorClock.cs` (`DCompositionWaitForCompositorClock` on a dedicated background waiter thread with coalesced `WM_APP` tick delivery via `CompositorTickGate`, zero-CPU idle sleep, and automatic fallback to 16 ms `SetTimer` when unavailable or failing), wired into `WindowsUiHost`.
- **Partial surface updates & device-loss recovery**:
  - Added `ScratchGround.Ui/Rendering/FrameDirtyRegion.cs` diffing previous vs. current draw commands into a clamped physical-pixel dirty rect (with antialias/stroke/arc margins, clip-change and >=75% area fallbacks, and unchanged-frame skip) and wired `IDCompositionSurface::BeginDraw(&updateRect, ...)` + `(offset - rect.topLeft)` transform + axis-aligned clip in `WindowsGraphicsDevice` and `WindowsUiHost`.
  - Added `WindowsGraphicsDevice.IsDeviceLost` (`D2DERR_RECREATE_TARGET`, `DXGI_ERROR_DEVICE_REMOVED`, `DXGI_ERROR_DEVICE_RESET`) and `WindowsUiHost.RecoverGraphicsDevice()` to tear down and recreate the graphics device, bitmap cache, and DirectComposition tree and retry the frame.
- **Validation**: `dotnet build` passed across all 10 projects with 0 warnings and 0 errors. `dotnet test ScratchGround.Tests\ScratchGround.Tests.csproj` passed 1,375 tests (3 existing opt-in skips; 1 unrelated 100 ms `DapConnectionTests` timeout under parallel load passed 20/20 on focused rerun alongside all 16 new tests in `ScratchGround.Tests/RenderingOptimizationTests.cs`). `dotnet run --project ScratchGround.Consumer --no-build` printed `Library consumer checks passed.`. No commit was made.
- **Desktop checklist awaiting the user**:
  - Launch `dotnet run --project ScratchGround.Dock` (and optionally `ScratchGround.Browser` / `ScratchGround.Designer`): verify smooth animations paced to monitor refresh rate, crisp partial redraws on hover/caret blink/small edits without visual artifacts or clipping errors, clean resize/DPI behavior, and clean shutdown.

## Starling Browser UI (`ScratchGround.Browser`) — Checkpoints 1, A & B implemented; desktop validation pending

- **Direct `LaidOutPage` host & text selection (Checkpoint A)**: Replaced `PageSession` usage with our own `Engine/StarlingPageHost.cs` + `Engine/StarlingPageHost.Input.cs` over `BrowserSession` + `LaidOutPage`, adding dirty-tracked relayout/hover repaint fast-paths, improved form-control/label focus resolution, GET/POST `<form>` submission (Enter in `<input>` and submit buttons), and drag-to-select text highlighting via `BoxHitTester.CollectFragments` + `SelectionModel` (`CaretFromPoint`, `RectsFor`, `TextFor`) with `Ctrl+C` clipboard copy via `WindowsTextClipboard`.
- **Direct2D GPU `DisplayList` renderer (Checkpoint B)**: Added `Engine/StarlingDisplayListTranslator.cs` translating `DisplayListBuilder.Build(page.Root, ...)` directly into GPU-composited `ScratchGround` `DrawCommand`s (`RoundedRectangleCommand`, `RoundedBorderCommand`, `LineSegmentCommand`, `TextBoxCommand`, `ImageCommand`, `PushClipCommand`/`PopClipCommand`) with viewport culling, transform/opacity stacks, and `ConditionalWeakTable<DecodedImage, PixelImage>` image caching, bypassing CPU rasterization and RGBA→BGRA full-frame copies. Added a bounded 64-entry LRU `ID2D1Bitmap1` cache to `ScratchGround.Ui/Windows/WindowsCommandRenderer.cs` (disposed in `WindowsUiHost.DisposeResources`).
- **Batched input & navigation feedback**: Updated `Engine/TabWorker.cs` to drain queued input commands before rendering once per batch, prefer `BuildDisplayCommandsAsync` over CPU `RenderAsync`, back off idle active ticks to 250 ms, coalesce pointer moves, and surface `NavigationStatus` spinners/bars on tabs and the bottom status bar in `BrowserScene.cs`.
- **Project, CLI modes, rail, palette & lifecycle (Checkpoint 1)**: `ScratchGround.Browser` defaults to multi-tab browser mode (`--minimal` / `--single` for chromeless single-tab), with 44-DIP hover-overlay / click-to-pin vertical tab rail (`Tabs/TabRailState.cs`), `TextEditor`-backed command palette (`Palette/CommandPaletteState.cs`, `Palette/CommandRegistry.cs`), and 4-state lifecycle (`Active`, `BackgroundLive`, `Paused`, `Hibernated`).
- **Validation**: `dotnet build ScratchGround.slnx --verbosity minimal` passed with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx --no-build --verbosity minimal` passed 1,346 tests (0 failed, 3 existing opt-in skipped), including 41 browser tests across `ScratchGround.Tests/Browser/` (`StarlingDisplayListTranslatorTests`, `TextSelectionAndBatchingTests`, `NavigationIndicatorTests`, `PixelFrameConverterTests`, `TabWorkerTests`, `ViewportCoordinateTests`, `CommandPaletteTests`, `TabRailStateTests`, `TabLifecycleTests`), including a real local-HTML `StarlingPageHost` end-to-end test. The GUI was not launched from the non-interactive runner; no commit was made.
- **Desktop checklist awaiting the user**:
  - Launch `dotnet run -c Release --project ScratchGround.Browser`: verify crisp Direct2D/DirectWrite GPU rendering, fast hover/click/typing responsiveness (including clicking `<input>`/`<textarea>` boxes and pressing Enter to submit forms), dragging across text to highlight and pressing `Ctrl+C` to copy, `Escape` to clear selection, navigation spinners/progress bars on tabs and status bar, hover-overlay / click-to-pin vertical tab rail, `Ctrl+P`/`Ctrl+K`/`Ctrl+L` command palette, `Pause`/`Resume`, and `Hibernate`/`Wake`.
  - Launch `dotnet run -c Release --project ScratchGround.Browser -- --minimal --url=https://example.com/`: verify chromeless GPU rendering, text selection + `Ctrl+C`, link clicking, wheel scrolling, Alt+drag window movement, and `Ctrl+P` palette actions.
- **Decisions, limitations & next small step**: Exotic CSS display items (`DrawBackdropFilter`, `PushMask`, `FillBackgroundTextClip`, multi-stop gradients) use graceful approximations/fallbacks for now and can be upgraded to native Direct2D brushes/layers as needed. Pinned tabs, persistent profiles/cookies, bookmarks, downloads, and DevTools remain deferred. Next step: validate interactive desktop rendering, form typing, and text selection on real sites (including Google) and iterate on any visual/layout edge cases.

## Visual Scene Designer (`ScratchGround.Designer`) — implemented (Stages 1–8 + Project Workspace + Studios + Live Preview/Repeaters/Shape Round-Trip + Recursive Widget Preview & Inline Mock Data); desktop validation pending

- **Recursive AST Widget Preview & Inline Mock-Data Editing**:
  - Added `Preview/PreviewWidgetResolver.cs` (resolves `WidgetInvocationSpec` nodes to cached Roslyn AST `WidgetImportResult` snapshots with file-timestamp invalidation, and constructs scoped nested `PreviewRuntimeState` merging defaults, parent model values, active repeater items, call-site arguments, and per-node mock overrides).
  - Updated `Preview/PreviewComposer.cs` so `EmitNode` recursively expands widget nodes via `PreviewWidgetResolver` whenever `LiveProjectAssemblyHost` cannot invoke them directly, with cycle detection (`activeWidgetStack`), `MaxWidgetRecursionDepth = 8`, unique sibling/repeater `idSuffix` scoping, and `TryAdd` in `RebuildPathMaps` so selection guides wrap the widget root rather than the last leaf descendant. Unresolvable widgets still fall back to `[Widget] ...` placeholders.
  - Added optional `MockValues` (`IReadOnlyDictionary<string, string>?`) to `WidgetInvocationSpec` in `Model/SceneDocument.cs` (persists in `.sgscene.json` without affecting `CSharpSceneGenerator` output), captured call-site arguments for general widget calls in `Project/CSharpSceneImporter.cs`, and handled positional `$arg*` entries cleanly in `CodeGen/CSharpSceneGenerator.cs`.
  - Updated `DesignerScene.cs` so the `Widget` right-rail panel (`DockPanelId.WidgetData`) is available whenever editing a widget, selecting a widget node, or working with a scene-level bound model — providing inline `WIDGET MOCK` text inputs / `bool` toggles / `Reset` for selected widget nodes and full `SCENE MODEL MOCK DATA` editors (plus an `Edit Mocks` shortcut from the Project panel).
  - Updated `OpenProject` in `DesignerScene.cs` so opening a project clears any prior/default scene (`hasOpenScene = false`, empty-state viewport message `"No scene open"`) and automatically opens the scene when the project has exactly one scene.
  - **Validation**: `dotnet build ScratchGround.slnx --no-restore` passed with 0 warnings/0 errors; `dotnet test ScratchGround.slnx --no-build` passed 1,360 tests (0 failed, 3 existing opt-in skipped), including 5 new tests in `ScratchGround.Tests/DesignerRecursiveWidgetPreviewTests.cs` and `OpenProject_StartsWithNoSceneWhenZeroOrMultipleScenes_AndAutoOpensSingleScene` in `DesignerProjectWorkspaceTests.cs`.
  - **Desktop checklist awaiting the user**: Launch `dotnet run --project ScratchGround.Designer`, open `Scratch.Library.csproj` -> `LibraryWindow`, confirm nested book cards render all the way through without `[Widget]` boxes, select a widget node, open the right-rail `Widget` tab, edit mock text/bool values live, test `Reset`, and verify `Edit Mocks` from the Project panel edits scene model properties live.

- **Live Compiled `[UiWidget]` & `IElementPaintAspect` Preview + Debounced File Watcher** (`c04e708`):
  - Added `Project/ProjectFileWatcher.cs` (debounced `FileSystemWatcher` tracking `.cs`, `.csproj`, `.sgscene.json`, and built output DLL while ignoring `obj/`/`.git`/`.vs`) and `Project/LiveProjectAssemblyHost.cs` (shadow-copied collectible `AssemblyLoadContext` that shares `ScratchGround.Ui` type identity without locking build outputs on disk).
  - Wired live `[UiWidget]` invocation and discovered `ElementAspectRenderer` painting into `Preview/PreviewComposer.cs` and `Watch: On/Off` + `Live DLL` toggles into `DesignerScene.cs`, with graceful fallback to static placeholders when unbuilt or unloaded.
- **Collection Repeaters & Dotted String Interpolation Templates** (`31193e5`):
  - Added `RepeaterBindingSpec` (`SceneDocument.cs`), dotted item/model token resolution (`{item.Name}`, `{index}`, `{Title} ({Count})`) in `PreviewRuntimeState.cs`, child repetition with unique suffixed IDs in `PreviewComposer.cs`, `foreach` + interpolated template codegen in `CSharpSceneGenerator.cs`, and `Repeat Col` / `Repeat #` inspector fields + one-click `Repeat` buttons for collection model properties in `DesignerScene.cs`.
- **Project Shape Attachment & Generated Shape Round-Tripping** (current checkpoint):
  - Added `Project/CSharpShapeImporter.cs` (Roslyn AST parser recovering `CustomShapeSpec` path/line/quad/cubic/arc/ellipse layers and `PreserveAspectRatio` from `CSharpShapeAspectGenerator` output), `ProjectShapeAttachmentSpec` on `SceneNode`, live project shape preview in `PreviewComposer.cs`, `PaintAspects` + `using` emission in `CSharpSceneGenerator.cs`, and `PROJECT SHAPES` `Attach`/`Edit` controls in `DesignerScene.cs`.
- **Interactive Animation Designer Studio & Roslyn Compile-and-Execute Verification Harness** (`998efe1`, `caafef4`):
  - Added draggable keyframe handles, multi-track timeline, custom `[UiAnimation]` attachment, `RoslynCompileHarness.cs`, and `DesignerCompileAndExecuteTests.cs`.
- **Live `.csproj` Project Workspace, Vector Shape Studio, Widget Toolbox & Stages 1–8** (`e316177`, `ccd217e`, `fa153d3`, `09a2734`, `30972c9`, `b90138b`, `f94c4de`, `9929d40`, `507b370`, `48b8a4a`, `a166c55`):
  - Core designer, templates, partial split & Direct AST Rewrite codegen, `ScratchGround.Ui` vector primitives + optional designer attributes, Shape Studio, `[UiWidget]` Toolbox, undo/redo, pan/zoom, scrollable/collapsible hierarchy, and keyboard shortcuts.
- Validation: `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx --no-build` passed 1,282 tests, failed 0, and skipped 3 existing opt-in checks (including `DesignerLivePreviewAndWatcherTests`, `DesignerRepeaterAndTemplateTests`, `DesignerProjectShapeRoundTripTests`, `DesignerAnimationStudioTests`, and `DesignerCompileAndExecuteTests`). The GUI was not launched from the non-interactive runner.
- Desktop checklist awaiting the user: launch `dotnet run --project ScratchGround.Designer`; click `Proj` -> `Open .csproj` and open a built `ScratchGround.Ui` project; verify `Watch: On` auto-refreshes after editing a `.cs` file externally and `Live DLL: Active` renders `[UiWidget]` and `[UiShape]` elements live; bind a collection property with `Repeat` and test dotted string templates (`{Title} ({Count})`, `#{index}: {item.Name}`); open `Shape` Studio to `Attach` or `Edit` a project shape and save back; open `Anim` to drag keyframes and attach a `[UiAnimation]`; test both `Partial` and `Direct AST` write-back.
- Next phase: UX polish and workflow refinements based on interactive desktop feedback.

## LCPL-backed library checkpoint — implemented; desktop validation pending

- `Scratch.Library/Models/Book.cs`, `Services/BookWorkflow.cs`, and `Services/BookLibraryStore.cs` own app-local copies of imported LCPL files, identity deduplication, separate versioned atomic catalog persistence, streamed HTTP(S) downloads, EPUB metadata/cover extraction, and existing-helper decryption/export. The old EPUB-oriented `StoredBook` data is not reinterpreted or migrated. `LibraryWindow.cs` owns paged navigation, selection, masked passphrase entry, download byte/known-total progress, animated unknown-total feedback, Cancel, and error/retry policy.
- All native dialogs, frame consumption, input, and invalidation remain on the owning UI thread. A single cancellable worker operation publishes a completion and coalesced download progress; existing active-only frame scheduling runs only while pending. Failed/cancelled downloads remove partial files and preserve the imported license for retry. Passphrases are transient and are never serialized or included in displayed errors. Temporary plaintext is disposed after export, Save As cancellation/failure, and orderly shutdown; abrupt termination is not a secure-erasure guarantee.
- Reusable image commands and owner-bound native Save As belong to `ScratchGround.Ui`; application catalog, layout, passphrase policy, and download state remain in `Scratch.Library`. Metadata is read from the downloaded EPUB, not invented from LCPL fields. Missing/encrypted metadata and unsupported covers use honest placeholders. No reader, alternate renderer/framework, license-server login, or new LCP algorithm was introduced. The existing helper buffers EPUBs in memory; cancellation is checked around, not inside, its synchronous cryptographic work.
- Validation: final `dotnet build ScratchGround.slnx --no-restore --verbosity minimal` passed with zero warnings/errors. The final full suite passed 1,182 tests with three opt-in tests skipped (two debugger compatibility cases and the LCPL sample case); the sample case was run separately with `SCRATCH_LIBRARY_SAMPLE` set and passed a real import/download plus original-file hash preservation and no plaintext output. After the reported startup failure, `LibraryWindowLayoutTests` reproduced the wrapped Fit/Grow-under-row exception in all three views before the fix. LibraryWindow now supplies explicit wrapped-text widths for its fixed-size detail pane rather than expanding the adapter's contract. All 32 focused workflow/image/layout cases passed, including known/unknown progress and Cancel-button token activation. The sample remains outside the repository; no license, signed URL, identifier, or passphrase is added to source control. No commit was made.
- Desktop checklist awaiting the user: launch `dotnet run --project Scratch.Library`; add the LCPL sample, re-add it to check deduplication, restart, and select books/pages. Download and observe percentage/byte progress, cancel mid-download, retry, and check cover/title/publisher. Try invalid/offline links, a wrong passphrase, the correct passphrase, Save As cancellation, an unwritable destination, and overwrite confirmation. Close during download/decryption/export and inspect the app-local cache for partial/plaintext leftovers. Native rendering, picker ownership, keyboard/pointer behavior, and real-sample decryption remain unverified. Next small step: review these desktop results before expanding the app.

## Library grouping, cards, and lightweight metadata — implemented; desktop review pending

- `Scratch.Library/Services/BookGrouping.cs` derives deterministic `All`, manual, author, and publisher groups; `Book.ManualGroup` is optional and backward-compatible in the separate LCPL catalog. `LibraryWindow.cs` pages group navigation and two detail cards at a time, exposes card-specific Download/Decrypt actions, manual group assignment/removal, and a cancellable animated metadata-loading state. Import first persists/displays the LCPL title or filename fallback, then starts metadata lookup as a second worker operation.
- `BookWorkflow.LookupMetadataAsync` follows only explicit, non-templated HTTP(S) links advertising allowlisted OPDS/Readium JSON media types; response media type is checked, reads are limited to 256 KiB and eight seconds, and cancellation stops the stream read. It never falls back to or downloads the publication URL. A missing endpoint or failed lookup leaves the imported LCPL and Download action available with a fallback/warning; publication download and decryption/export remain user-triggered.
- `ScratchGround.Tests/BookGroupingTests.cs`, `BookMetadataLookupTests.cs`, and `LibraryWindowLayoutTests.cs` cover automatic/manual grouping and catalog reload, publication-title fallback, metadata success/no-link/unsupported-type/oversize/template/cancellation cases, and card/action/loader/progress bounds. Existing download progress/cancel and image/workflow tests remain in the suite.
- Validation: `dotnet build ScratchGround.slnx --no-restore --verbosity minimal` passed with 0 warnings/errors. `dotnet test ScratchGround.slnx --no-build --verbosity minimal` passed 1,195 tests, failed 0, and skipped 3 opt-in checks (two debugger compatibility cases and the supplied-LCPL case). The GUI was not launched by the command runner.
- Desktop checklist awaiting the user: launch `dotnet run --project Scratch.Library`; inspect All/manual/author/publisher groups and paging, set/change/remove a manual group and restart, verify two-card presentation and selected card actions, add an LCPL and watch its title/loading state, cancel lookup and confirm retryable availability, and test advertised metadata versus no-link fallback. Then verify download progress/cancel/retry, cover/metadata, wrong/correct passphrase, native Save As, and shutdown cleanup as in the LCPL checklist above. Native appearance/input and sample decryption remain unverified; review before adding reader UI or broader LCP support.

## Application-window hooks and host timing — implemented; desktop validation pending

- `ScratchGround.Ui/Windows/WindowsUiWindow.cs` owns a sealed host and forwards one callback bundle to virtual lifetime hooks. `Describe` is required; input, activation, focus, animation, and presentation hooks have defaults. Construction invokes no overrides, `Run` is single-use, and derived application cleanup precedes host disposal with failure aggregation. Dock and Visualiser entry points now just construct/run/dispose their windows; `DockWindow.cs` retains visibility/placement/action policy and `VisualiserWindow.cs` retains session/scene ownership, dialogs, move/maximize policy, reverse-order cleanup, and constructor-failure cleanup.
- `WindowsUiAnimationTiming.cs` samples elapsed and delta seconds from the host's monotonic clock. `WindowsUiHost.cs` resets the delta baseline when the active-only content timer starts and ignores queued ticks while stopped. Existing absolute-time scene transitions remain unchanged; delta is available for incremental animation. The legacy elapsed-only callback remains supported; competing advancement callbacks are rejected. DirectComposition playback/completion remains separate, with no busy update loop or cadence change.
- Follow-up requested during implementation: explicit runtime `RegisterGlobalHotKey`/`UnregisterGlobalHotKey` on the owning UI thread, after native creation. `OnStarted` provides that initial opportunity; Dock no longer passes its chord in constructor options. One active binding is enforced (remove before replacing), native conflicts throw, shutdown cleans up, and fresh bounded registration IDs prevent a queued removed-binding press from activating its replacement. The old constructor option remains compatible; there is no subscription collection. A failed replacement leaves no binding; recovery remains app policy.
- `WindowsUiWindowTests` and `WindowsUiAnimationTimingTests` cover safe defaults, forwarding startup/elapsed/delta/hotkey hooks, idempotent cleanup, disposed/live-window guards, first delta, and idle restart. The callback-flow test initially failed because the analyzer could not see a factory-returned bundle. `RoslynAnalysisBackend.cs` now follows the bounded expression-bodied callback-factory shape; tests retain registration/dispatch linkage to the base virtual candidate and separately verify Dock override-to-scene calls and branches. This does not claim resolved runtime override dispatch. Rider's semantic test-method rename timed out without applying; the rename was completed with a focused edit.
- Validation: `dotnet build ScratchGround.Tests\ScratchGround.Tests.csproj` passed with 0 warnings/errors, compiling the library, Dock, Visualiser, archived dependency, and tests. `dotnet test ScratchGround.Tests\ScratchGround.Tests.csproj` passed 1,150 tests, skipped the 2 existing opt-in real-adapter tests, and failed none. Rider found no errors in changed C# files; scoped `git diff --check` passed. The repository-wide whitespace check reports only unrelated `Scratch.Library/LibraryWindow.cs` trailing whitespace. The requested solution build was attempted but is blocked by separate concurrently edited `Scratch.Library/Services/BookExportService.cs` references to missing Avalonia/export-service types. `Scratch.Library`, the solution edits, archive sources, and original `scratch.md` were not changed by this slice. No commit was made.
- Desktop checklist awaiting the user: launch Dock interactively and verify Ctrl+Alt+Space summon/dismiss, rapid reversal, hidden idle, cursor-monitor placement/DPI, editing, and Close. From an application UI-thread handler, remove/re-register the binding, verify the old chord stops and the new chord works, verify duplicate registration is rejected, and try a chord already owned by another app; verify release after shutdown. Launch Visualiser and check dragging, minimize/maximize/restore, source/runtime dialogs, loading/cancel, popup/graph animation, and shutdown. Native registration conflicts/queued-message behavior and visual pacing are not established by the headless tests; whole-app Native AOT publishing is unverified. Next small step: review these desktop results before expanding the window contract or runtime tooling.

## Source-loading feedback follow-up — loading user-confirmed

- The user reports remaining at the loading message after selecting projects, solutions, or folders. A fresh-process `AnalysisSession` probe successfully returned 7,616 Dock/source-reference nodes, and a bounded STA `WindowsUiHost`/`VisualiserScene` probe displayed Dock's entry-point graph in 23.8 seconds before the progress changes. This did not reproduce a permanent stall; no speculative deadlock fix or load-time performance claim is made.
- `AnalysisContracts.cs` adds plain progress data and an optional progress-aware backend overload. `RoslynAnalysisBackend.cs` forwards `ProjectLoadProgress` operations (Evaluate/Build/Resolve) and reports compilation, method/call/branch indexing, callbacks, continuations, metadata, and snapshot stages. These are operations and stage-local counts, not a whole-load percentage. `AnalysisSession.cs` retains only the latest progress value under its existing generation/lifetime lock; stale, canceled, and disposed workers cannot overwrite current progress or touch the UI.
- `VisualiserScene.cs` owns a moving indeterminate marker, current stage/project and elapsed text, a pending-graph explanation, and Cancel loading. The existing UI-thread animation callback drives the indicator and consumes progress; no host API, cross-thread invalidation, new timer, package, restore/build/target launch, or runtime integration was added. Cancellation discards the result immediately but does not promise to forcibly stop project-supplied tooling.
- Repro: from the root, `dotnet run --file ScratchGround.Tests\AnalysisFixtures\SourceLoadProbe.cs -- --window` runs the real host/scene/backend with the trusted Dock input and automatically closes on completion or after 90 seconds of responsive UI time. Omit `-- --window` for a terminating headless session check. It bypasses the native picker and is excluded from normal test compilation. The updated window probe showed changing stages and the completed `Main` graph after 20.4 seconds; this is programmatic native-host evidence, not visual/picker acceptance.
- Validation: the new pending-load indicator test failed before implementation, then passed. Focused loading/session/backend tests passed 21/21; solution build passed with 0 warnings/errors; all 1,122 solution tests passed; the terminating consumer passed. The first full suite caught a thread-affinity error in a new test's layout-adapter lifetime; that test now constructs/uses/disposes its adapter after the async wait, on one thread. Existing opt-in debugger compatibility behavior is unchanged; this follow-up did not rerun an explicitly enabled real-adapter spike.
- Desktop feedback (2026-12-04): the user confirms that progress makes the compilation delay understandable and loading completes successfully; no permanent loading stall is established. Cancellation/reload, error paths, and the broader Simulate checklist below remain unverified. The source-analysis/Simulate checkpoint is committed as `7607596` (`Complete source analysis and Simulate checkpoint`), including this feedback. Pre-commit validation passed: solution build (0 warnings/errors), all 1,122 tests, consumer checks, and staged whitespace checks. Real integration has not started.

## Program visualiser checkpoint — canvas and Simulate implemented; loading user-confirmed

- `ScratchGround.Visualiser` is a Windows executable using the existing host and Clay layout. `VisualiserScene` owns the rounded shell, Load/File/Folder flow, workspace/project/configuration/target-framework controls, graph-selected source details, viewport, and interaction; `WindowState` owns work-area fill/restore bounds. The dock and archived experiment remain separate consumers.
- The application owns the fixture and source graph data, deterministic cubic routing, arrowheads, pulse timing, camera, culling, picking, and graph projection. Curves are sampled into `LineSegmentCommand`s and connector/card drawing is scoped by the approved viewport clip. No graph/canvas engine was added to `ScratchGround.Ui`.
- Canvas controls remain: Ctrl+wheel zooms at the pointer; vertical wheel pans vertically; horizontal wheel and Shift+vertical wheel pan horizontally, with native horizontal direction corrected so rightward input moves graph content left. The app still has rounded chrome, taskbar-aware minimise, work-area maximise/restore, fit/reset, selection, and eased connectors with arrows and a traveling pulse.
- Backend decision: the bounded Roslyn-vs-metadata spike supports Roslyn for source-first analysis. `MSBuildWorkspace` `5.9.0` and `Microsoft.Build.Locator` `1.11.2` loaded sample `.csproj`, `.sln`, and `.slnx` inputs plus this repository's `.slnx` on SDK `11.0.100`; the same sample's emitted PE metadata resolved its overload token/signature, but needs PDB handling to recover source locations. The visualiser uses a compile-time-only `Microsoft.Build`/`Microsoft.Build.Framework` `17.11.48` reference to read evaluated project configurations; runtime assets are excluded so `MSBuildLocator` uses the installed SDK assemblies.
- `AnalysisContracts` contains plain method, entrypoint, call-site, boundary, and diagnostic data. `RoslynAnalysisBackend` indexes C# project/solution source and referenced source projects, compiler-discovered executable/top-level entry points, direct call sites, source locations, and explicit external/unresolved boundaries. `AnalysisSession` runs cancellable generation-scoped loads on a worker; immutable results are applied on the UI thread. The worker does not call `WindowsUiHost.Invalidate` because it is owner-thread-only; the existing connector animation schedules the next frame, where the completion queue is drained.
- The loader uses the host-owned native file/folder dialogs. File mode filters `.csproj`, `.sln`, and `.slnx`; folder mode scans only the selected directory's top level, chooses a sole solution before projects, and asks when multiple candidates remain. It shows the workspace name, a project dropdown covering source projects loaded from references, evaluated configuration choices, and target-framework options. Before analysis it warns that trusted MSBuild evaluation/generators may execute and that it never launches the target app. The former method-root search is hidden pending a command palette; graph selection chooses the source root, callers/callees expand with bounded deterministic placement, collapse/reset preserve static relationships, and source details show bounded original excerpts, source locations, and call sites.
- Simulate labels possible calls and branch choices as assumptions, maintains a bounded hypothetical stack with step into/over/out/back/reset, and presents registration and later callback dispatch as separate FlowLinks. Callback selection starts a separate event scenario with a navigation link to registration; recursion keeps repeated frames; external, unresolved, candidate-dispatch, and async-continuation boundaries remain explicit. It does not evaluate conditions, execute code, or predict pixels. Real/debugger support is not started.
- Validation: `dotnet build ScratchGround.slnx` succeeded with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx` passed all 1,118 tests, including the opt-in adapter compatibility check; `dotnet run --project ScratchGround.Consumer --no-build` printed `Library consumer checks passed.`; Rider reported no errors in changed C# files; and `git diff --check` passed with only expected LF-to-CRLF notices. The GUI was not launched.
- Desktop checklist awaiting the user: verify the existing canvas list above, then use Load/File and Load/Folder, confirm sole-solution preference and ambiguous candidate choices, inspect workspace/project/configuration/TFM selections, and try a trusted library project and app solution. Check top-level and multiple entrypoint discovery, graph-selected roots, caller/callee expansion and collapse/reset, source excerpts and call-site locations, separate registration/callback scenarios, assumed branch choices, recursion/back/step controls, external/unresolved/async boundaries, and UI responsiveness. Confirm loading never starts the target. Automated tests do not establish native dialog, taskbar, wheel/trackpad, DPI, or visual behavior.
- Real feasibility result: both `netcoredbg 3.1.3-1` and the updated Scoop `3.2.0-1092` passed the opt-in DAP launch against the prebuilt `.NET 11` Consumer and portable PDB: source stop, thread/stack retrieval, step-in/over/out, continue, and orderly disconnect. The `3.2.0-1092` Scoop manifest verified its download hash; its runtime identifies as `3.2.0-1`. The user approved `3.2.0-1092` as an explicitly configured external adapter, but it is not integrated into the application. Deployment packaging remains unverified.
- Canvas commit: `3d6bf8e` (`Complete visualiser canvas checkpoint`). Source loading is user-confirmed; broader Simulate desktop checks remain pending. The next planned functionality is bounded debugger launch/stop capture, followed by Real controls and identity-verified observed-stack mapping. Validate the current UX refinement before continuing; no runtime integration is included in this handoff.

## CodeVis UX refinement — implementation complete; desktop validation pending

- `ScratchGround.Visualiser/VisualiserScene.cs` uses a compact `CodeVis` title/header, with the title-bearing drag region ending before the top-right window buttons. The window controls have fixed heights and application-owned press feedback; `Program.cs` connects header movement to `WindowState.MoveByPixels`/`WindowsUiHost.SetBounds`. After a successful move, the drag reference is compensated for the changed client origin; rejected moves retain the latest pointer reference. Application-controlled placement and the no-native-maximize/snap policy remain unchanged.
- Camera Fit/Reset are graph-local overlay commands. The `No Workspace` control opens a File/Folder choice; project, configuration, target-framework, and ambiguous workspace choices share the same application-composited popup. Its bounds, width, and surface color bud from the originating button, then reverse to be absorbed by that button on outside press, Escape, or focus loss. Capture loss cancels gestures without resetting the popup transition. No separate native composition surface was needed: the existing presented-frame composition supports the animated geometry and scoped clip.
- Loading stage/status, indeterminate bar, and Cancel share one aligned row. Selection details use a viewport sized by remaining panel space and clipped to the visible window bounds; scroll extent is derived from descendant geometry so long contents do not determine the viewport size. Source excerpts can be collapsed/expanded and have an independent, clipped two-axis scroll area; vertical wheel delta is handed to the outer details pane when the inner excerpt reaches an end. Method-root text search is no longer visible; graph selection is the root workflow until a command palette is designed.
- No library API or renderer changes were needed; graph, overlay, scroll, and feedback behavior remain in the visualiser. `VisualiserShellTests` and `VisualiserSourceLoadingTests` cover compact header/control bounds, drag reference compensation after accepted and rejected moves, popup reveal/retraction/reopen and menu switching, no viewport reflow for anchored menus, button feedback, loading-row alignment, clipped details hit targets, adaptive viewport bounds, excerpt overflow/vertical/horizontal scrolling and outer-scroll handoff, and excerpt collapse/expand.
- Validation: focused shell/source-loading tests passed 19/19; `dotnet build ScratchGround.slnx` passed with 0 warnings/errors; all 1,130 solution tests passed; `dotnet run --project ScratchGround.Consumer --no-build` printed `Library consumer checks passed.`; Rider error-only inspection found no issues in changed C# files; and `git diff --check` passed with only expected LF-to-CRLF notices. The GUI was not launched.
- Desktop validation awaiting the user: verify title/button sizing, smooth header movement on multiple successive pointer updates (including rejected bounds changes), button press animations, graph-local Fit/Reset, File/Folder menu animation and outside/Escape/focus-loss closure/reopen, project/configuration/TFM menu animation, loading-row alignment, long details scrolling, nested source excerpt vertical/horizontal scrolling and handoff at both inner limits, graph pan/zoom, and rounded-bottom clipping. Popup cadence, native capture, and physical wheel direction are not established by automated tests.

### Dropdown-width and shell-overflow correction

- `VisualiserScene` captures the originating button bounds per opening and measures all option labels using the host text measurer. Popups retain the button width unless option text/pagination requires more, remain capped to the window, and remeasure on reopening after workspace/button changes. No fixed 220-DIP minimum remains.
- Selection descriptions are detached from the shell and arranged in an application-owned `ClayLayoutAdapter`, then translated/composed into the details viewport with drawing and hit-target clips. Their minimum content height can no longer enlarge the root or graph. The scene disposes its adapter on shutdown; `Program.cs`, the bounded source-load probe, and tests own that lifetime explicitly. Outer scroll bounds exclude independently scrolled excerpt descendants so scrolling to the end reveals the final control instead of blank overflow.
- Regression evidence: temporarily restoring the old nested layout made the new test fail with a 788-DIP root in a 720-DIP viewport. An additional end-of-scroll assertion caught hidden excerpt lines inflating the outer range; both pass with the fixes. Tests cover button-width capture/reopening, content-driven growth, unchanged viewport geometry, shell/panel bounds at 480/720/1040 DIPs, reachable final controls, nested scrolling, balanced clips, and command provenance.
- Validation: all 37 focused visualiser tests passed; `dotnet build ScratchGround.slnx` passed with 0 warnings/errors; all 1,131 solution tests passed; the terminating Consumer check passed. No commit was made. Desktop checks remain pending: compare empty/loaded workspace menus against their buttons, verify longer project options grow only as needed, and confirm long selections/Simulate stacks keep the rounded window bottom and graph visible while both scroll areas remain usable. Runtime integration remains deferred.

## CodeVis Real runtime slice — implemented; desktop validation pending

- `ScratchGround.Visualiser/Runtime/RuntimeContracts.cs` contains plain launch, breakpoint, thread, frame, stop, output, and session-state snapshots. `DapConnection.cs` handles bounded Content-Length framing, correlated requests, interleaved events, request timeouts, cancellation, EOF, and protocol failures. `DebugAdapterClient.cs` starts only the explicitly selected external adapter with the DAP interpreter argument and drains its stderr; the application neither installs nor bundles it.
- `RuntimeSession.cs` requires explicit consent, validates an existing adapter, prebuilt target, adjacent PDB, source file, working directory, and one-based breakpoint line, and never invokes MSBuild or builds the target. It performs DAP initialize/launch/initialized/setBreakpoints/configurationDone, reports pending/verified/rejected breakpoint changes, bounds output and captured physical frames, retrieves threads/stacks, supports stop-scoped thread selection and step-in/over/out/continue, and disconnects with `terminateDebuggee` before closing the adapter request stream. It waits for the owned adapter and only kills that adapter process tree if graceful shutdown fails.
- `RuntimePanel.cs` adds a collapsed Real section with adapter/target file selection, exact launch review, an explicit consent action, breakpoint status, thread selection, step/continue/end controls, output, and an observed physical stack. A source/workspace reload ends the active session. Simulate's assumed stack remains separate. `RuntimeSymbolMapper.cs` only offers a static source candidate for an exact loaded-workspace identity plus source-path/line match; every frame remains visibly unverified because target module/build/PDB identity is not yet established. External, generated, unmatched, and ambiguous frames remain visible; no method-name-only mapping or evaluation is used.
- The preflighted Scoop `netcoredbg 3.2.0-1092` is the external adapter target. The opt-in `NetCoreDbgCompatibilityTests` now also exercises the production session against the prebuilt `.NET 11` Consumer and portable PDB, including verified breakpoint, paused frames, step-in/over/out, continue, and shutdown. Fake-adapter tests cover consent, missing PDB, duplicate launches, restart generations, thread selection, stale stops, bounded output, malformed/oversize transport, request failure, timeout, cancellation, and cleanup. Mapper and scene tests cover tentative matching, explicit launch consent, observed/hypothetical separation, and source-reload shutdown.
- Validation: `dotnet build ScratchGround.slnx` succeeded with 0 warnings/errors; with `SCRATCHGROUND_NETCOREDBG` set to the approved Scoop shim, `dotnet test ScratchGround.slnx` passed all 1,146 tests, including both opt-in adapter checks; `dotnet run --no-build --project ScratchGround.Consumer` printed `Library consumer checks passed.`; Rider error-only inspection found no issues in changed C# files; and `git diff --check` passed (Git emitted only LF-to-CRLF notices). Committed as `1ece841` (`Add bounded Real debugging checkpoint`); user review and desktop testing are deferred until the user returns.
- Desktop checklist awaiting the user: launch `dotnet run --project ScratchGround.Visualiser`; load a trusted workspace and select a source-backed method; open Real and select the adapter and an already-built `.dll`/`.exe` with its adjacent PDB; review target path, working directory, source breakpoint, and explicit consent. Verify the breakpoint's reported status, running/paused labels, process/thread/stop/source locations, thread selection, step-in/over/out, continue (the target UI is paused until then), and End session. Confirm cancel/relaunch and workspace reload stop only the owned target. Also recheck canvas, loading, Simulate separation, and detail-panel scrolling. The GUI/native dialogs have not been launched for this pass; all desktop behavior remains unverified.
- Limits and next decision: the PDB's presence is checked, not matched to the target binary or loaded source; path/line source matches are candidates only. Runtime attach, arbitrary expression evaluation, automatic launch/build, detailed call recording, and sampled flow history are not included. Complete module/build/PDB identity matching is a later scope decision; stop here for the desktop handoff.

## Library organization, guidance, and archive checkpoint — complete; changes uncommitted for review

- The accepted text-editing checkpoint is already committed as `8d34ffa` (`Extract reusable text editing`); no duplicate commit is needed. This checkpoint organizes existing library sources by responsibility, documents the public usage path and key ownership/lifetime expectations, retains the original app under `archive/ScratchGround`, and aligns solution/project references and repository guidance.
- `ScratchGround.Ui` source is grouped into `Authoring`, `Layout`, `Rendering`, `Presentation`, `Animation`, `Text`, and `Windows` directories without changing the public `ScratchGround` namespace. The archived project stays in the solution under its own solution folder and remains the target of legacy regression tests; `ScratchGround.Dock` remains the current GUI consumer.
- Added `ScratchGround.Ui/README.md` with authoring/layout, aspect override, editor, animation, and host examples and current limits. The root `README.md` now points to maintained entry points, the former root README is preserved as `archive/EXPERIMENT_HISTORY.md`, `archive/README.md` explains the archive, and `AGENTS.md` reflects the actual library/backend ownership. Added focused `TextEditor` and `WindowsUiHost` comments clarifying state, presented bounds, callback/thread, and native resource lifetime expectations.
- `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx --no-build` passed all 1,067 tests; `dotnet run --project ScratchGround.Consumer --no-build` printed `Library consumer checks passed.`; staged and unstaged `git diff --check` passed with only expected LF-to-CRLF notices.
- The GUI was not launched. The user accepts the text-editing implementation, but the detailed editor appearance/input checklist in the preceding checkpoint remains pending. No new commit was made; the organization/archive/docs changes remain staged and unstaged for review.

## Committed dock interaction and animation checkpoint — `da5225f`

- The initial static six-slot multilingual scene and bounded Add/Remove/Reset policy were committed as `bbdb543` (`Port static dock scene`). The accepted current slice extends it in `ScratchGround.Dock/DockScene.cs`: Add/Remove/Reset/Close buttons have measured Fit widths, 8-DIP padding, text and borders; tiles have 16-DIP default content padding and spacious 16-DIP row/column gaps; inactive slots emit no tile fill or child text. All buttons have a faint neutral resting border; Add's teal border is the focus/hover accent, not its resting style.
- The dock owns its pointer/keyboard policy and timed motion in `DockScene`/`DockMotion`: tile presses hold at the squeezed scale and release/move-off animates the rebound; keyboard selection pulses; Add/remove/reset bud or reverse items; spacing and order shortcuts reflow presented bounds. The four buttons and the tile group are Tab stops; arrows enter/navigate the tile group, and Space/Enter activate. Application state, focus rules, animation choices, and composition remain bespoke; no widget or global hotkey service was added.
- `ScratchGround.Ui/Windows/WindowsUiHost.cs` now offers optional host callbacks for input, presented-frame transformation, active-animation queries, and advancement. It delivers pointer/keyboard/focus events on the owning UI thread; drawing and hit-testing use the same presented frame; its 16-ms timer runs only while the scene reports active animation. `ScratchGround.Dock/Program.cs` centers a 1120×620 window within the work area of the monitor under the cursor, using its effective DPI and signed virtual-desktop geometry.
- `DockLayoutTests` verifies empty/partial/full stable slots, interactive action targets, gaps, tile/button padding, labels/borders, and state limits. `DockInteractionTests` covers rapid remove/add/reset sequences, empty-to-add recovery, partial reorder, mid-reflow reversal without a geometry jump, reflow with press scaling, neutral-versus-hover button styling, budding, hit-testing, focus/navigation/selection, and press hold/release/move-off. Removal decrements `itemCount` only after `DockMotion.Remove` accepts the transition, preventing logical/visual state desynchronization. New P/R/L sequence checks confirm P creates reflow when its presented frame is generated, rapid P reversal keeps bounds continuous and returns to rest, and O/Add/Remove motion still runs after P, R, and L. R toggles text wrapping and L toggles detail visibility; neither changes tile bounds alone, so they do not independently start tile reflow. Focused dock tests passed 17/17; `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; all 1,040 solution tests passed; and `dotnet run --project ScratchGround.Consumer` printed `Library consumer checks passed.`
- The host checked `HasActiveAnimations` after input and timer advancement, but not after `PresentFrame`; layout-driven transitions can be created during frame presentation. `WindowsUiHost.RenderFrame` now calls `SynchronizeAnimationTimer` after drawing and `Composition.Commit`, so a newly-created transition starts the active-only timer, while settled frames still stop it. No busy loop or timer interval change was introduced.
- The user reports that the animations and interactions are working pretty well and clarifies that the apparent stoppage occurred because animations had been toggled off. The last GUI pacing concern is therefore resolved by the user's observation; no claim is made about an exhaustive native frame-rate measurement.
- The user reports that the dock interactions and animations are working pretty well. Detailed checks across all DPI configurations and every input/cancellation edge are not claimed. No changes were made to the original experiment.
- No changes were made to the original `ScratchGround` experiment or `FloatingPanel`. Current host limits remain fixed-size single-surface hosting, no display/DPI change handling after creation, no device-loss recovery, no external-HWND integration, and no UI Automation contract. The accepted interaction/animation slice is committed as `da5225f` (`Port dock interaction and animation`).

## Monitor-aware summon/dismiss checkpoint — user-accepted; committed as `Add monitor-aware dock summon and dismissal`

- `ScratchGround.Ui/Windows/WindowsUiPresentation.cs` defines native-free `WindowsUiHotKey` and `WindowsUiSurfacePresentation` contracts. `WindowsUiHostOptions` can request one chord; callbacks supply surface visibility/presentation and receive the registered hotkey on the owning UI thread, including when the window is hidden.
- `WindowsUiHost` owns the native hotkey registration, `IDCompositionScaleTransform`, and opacity effect group. It applies DIPs-to-pixels translation and center scaling to the retained surface, hides the HWND only after the presentation reaches its hidden endpoint, gates pointer and ordinary keyboard input during transitions, and unregisters the chord on teardown. Registration conflicts use the normal controlled host failure path; no generated Win32 type crosses the public API.
- `ScratchGround.Dock/DockVisibility.cs` owns the current app-specific summon/dismiss/recovery choreography; the earlier 0.3-second uniform fade/scale/slide was replaced by the DirectComposition track checkpoint below. The dock retains its window, scene, and selection while hidden. `Ctrl+Alt+Space` toggles visibility, Escape dismisses, and the Close action still exits. Input returns only after summon completes; the host sends focus loss to cancel held pointer state when a transition begins.
- `ScratchGround.Dock/Program.cs` rechecks `WindowsUiHost.CursorMonitor` on every summon (including reversal out of dismissal), converts the dock's logical size using that monitor's effective DPI, and centers it within the monitor work area. `WindowsUiHost.SetBounds` performs the move/resize on the owning thread, replaces the DirectComposition surface when pixel dimensions change, updates the scale center and rendering DPI, and redraws/commits before the host makes the retained window visible. Dismissal does not reposition it; unrelated display/DPI changes while open and device-loss recovery remain deferred.
- `WindowsUiPresentationTests`, `DockSurfaceVisibilityTests`, `DockInteractionTests`, and `LibraryBoundaryTests` cover presentation/hotkey validation, transition endpoints and reversals, summon-only monitor queries, signed geometry and DPI-scaled size, hidden idle, independent visibility/element animation, Escape/focus-loss cancellation, and managed/native ownership boundaries. Current validation: the focused visibility suite passed 5/5; `dotnet build ScratchGround.slnx` passed with 0 warnings and errors; `dotnet test ScratchGround.slnx` passed all 1,048 tests; `dotnet run --project ScratchGround.Consumer` printed `Library consumer checks passed.`; staged and unstaged `git diff --check` reported no whitespace errors.
- The user reports monitor-aware summon works well enough. The earlier visibility-motion pacing concern led to a surface-only compositor-animation implementation described below. The user now reports that the new animation works super well; this accepts the observed behavior, not exhaustive DPI/input coverage or a measured compositor cadence. The user also observed that the tight content-sized window clips squash/stretch; optional click-through presentation padding is implemented in the separate checkpoint below. The GUI was launched by the user, not the agent.

## DirectComposition surface-animation checkpoint — implemented and user-accepted

- `ScratchGround.Ui/Windows/WindowsUiSurfaceAnimation.cs` defines immutable, validated scalar tracks and a surface-animation contract with independent X/Y offset, X/Y scale, and opacity tracks. Keyframes are copied; times and values must be finite and strictly ordered from zero, evaluation clamps to track endpoints, and each animated property must match the declared presentation endpoints and duration.
- `WindowsUiSurfacePresentation` now supports independent horizontal/vertical scale while preserving the original uniform-scale constructor/property. `WindowsUiHostCallbacks` can request a surface animation and receive its completion. `WindowsUiHost` converts track samples into piecewise-linear `IDCompositionAnimation` segments, uses one absolute QPC start time across properties, sets the initial surface values, and commits the tracks. Surface motion does not call `RenderFrame`, rebuild descriptions, arrange Clay, or redraw the retained surface on each compositor frame.
- The host keeps surface input disabled through the animation and shows/hides the retained HWND at the correct transition endpoints. It sets one UI-thread timer only as a completion wakeup; completion checks the requested end time, retries if the timer woke early, applies the exact managed endpoint, releases the native track RCWs, and synchronizes the separate element/content animation timer. Replacing an animation cancels its stale completion timer and installs a new track set; a stale queued timer ID is ignored. Track COM objects are released on the owning UI thread during replacement and teardown.
- `ScratchGround.Dock/DockVisibility.cs` now samples the original experiment's surface choreography: 0.8-second summon with -60-DIP travel, bounce, independent X/Y squash and stretch, and early fade; 0.28-second lift/flatten/fade dismissal; and 0.2-second continuous recovery when toggled mid-flight. Curves are sampled at 240 Hz and submitted as linear segments, with exact authored endpoint times and values. The dock still owns timing/curve policy and monitor selection; the host owns native animation execution. The original experiment and `FloatingPanel` remain unchanged.
- On summon/reversal, `ScratchGround.Dock/Program.cs` rechecks the cursor monitor and `WindowsUiHost.SetBounds` resizes/re-DPI-scales/redraws the retained surface once before starting the new animation. Offset tracks are converted from DIPs using the destination DPI. This placement redraw is not a per-frame animation redraw. Runtime display changes while the dock stays open and device-loss recovery remain deferred.
- `WindowsUiSurfaceAnimationTests`, `DockSurfaceVisibilityTests`, `WindowsUiPresentationTests`, and `LibraryBoundaryTests` cover copied/validated tracks, interpolation and exact endpoints, original choreography, input gating, interruption continuity, summon-time monitor/DPI policy, callback boundaries, and managed/native assembly ownership. Focused surface/visibility/presentation/boundary tests passed 15/15; `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx` passed all 1,053 tests; `dotnet run --project ScratchGround.Consumer` printed `Library consumer checks passed.`
- The user reports the new animation works super well, accepting the observed summon behavior. Automated tests do not measure compositor refresh cadence or exhaustively establish DPI/input behavior. Remaining useful desktop checks include rapid mid-flight reversals, input gating, retained state, Close, and hidden idle; the GUI was launched by the user, not the agent.
- Limits: curve samples are piecewise-linear DirectComposition tracks, not arbitrary managed callbacks executing inside the compositor. The timer only finalizes transition state and is not synchronized to refresh; no frame-cadence claim is made. The content-sized input HWND remains fixed to the content bounds. Device-loss recovery, dynamic display changes, and generalized animation authoring remain out of scope.
- The animation implementation is committed as `75fe445` (`Add native composition surface animations`). The separate click-through presentation-padding checkpoint below is committed as `fd87d99` (`Add click-through presentation padding`).

## Optional click-through presentation-padding checkpoint — implemented and user-accepted

- `WindowsUiHostOptions.PresentationPaddingDips` configures symmetric, non-negative headroom in logical units. `WindowsUiGeometry.InflateForPresentation` converts it to physical pixels with ceiling rounding, preserves signed virtual-desktop placement, and checks edge/size overflow. Zero padding preserves the existing single-window host path.
- With padding enabled, `WindowsUiHost` creates a second nonactivating, topmost-compatible composition HWND at the inflated viewport bounds. The content-sized HWND remains the message-loop/input/focus/hotkey target. The visual HWND is made layered and transparent to mouse input after being shown, following the original experiment's tested sequence; the input HWND is ordered above it over content. The composition target uses the padded HWND, while its root visual is statically inset by the padding in pixels and retains content-sized surface dimensions and transform center. Monitor/DPI relocation recomputes the outer bounds and inset without changing description geometry or client hit coordinates.
- The padding checkpoint was committed as `fd87d99` (`Add click-through presentation padding`) with the user-accepted 180-DIP sample. The editor example increases the dock viewport to 1120×720, so `ScratchGround.Dock/Program.cs` now explicitly requests 192 DIPs per side. `DockPresentationEnvelopeTests` checks the sampled summon, dismissal, and interrupted-recovery tracks against that updated size; this remains sample-specific headroom, not automatic sizing for arbitrary transforms. The 192-DIP viewport has not yet been manually rechecked.
- `WindowsUiGeometryTests` covers non-negative padding, DPI rounding at 96/120/144 DPI, signed placement, zero-padding compatibility, invalid values, and overflow. Native window layering/z-order/input pass-through is not covered by automated tests. The user confirms the dock's padding behaves precisely as intended; additional DPI and unusual-input edge combinations are not claimed as exhaustively checked.
- Validation at the padding commit: focused geometry/envelope tests passed 14/14; `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx` passed all 1,059 tests; `dotnet run --project ScratchGround.Consumer` printed `Library consumer checks passed.`; staged and unstaged `git diff --check` passed. The animation checkpoint remains committed as `75fe445`; padding is committed as `fd87d99`.
- Known limits: no automatic animation-envelope calculation, resize gesture, shadow/backdrop extension, external-HWND integration, or dynamic display-change handling. Padding only expands the DirectComposition viewport; it does not reserve layout space or make margin pixels interactive.

## Library-owned text-editing checkpoint — implemented; desktop validation pending

- Reused the proven editor logic without replacing the original experiment. `ScratchGround.Ui` now owns `TextEditor`, immutable editor snapshots, `TextBuffer`, text row navigation, UTF-16 input assembly, scroll models, word selection, caret/selection/click helpers, and the Windows clipboard service. `ScratchGround/TextEditing.cs` retains the experiment's `DockFocusModel`; the original fields and native text service remain available as a compatibility comparison.
- The renderer-neutral `TextEditorCommand` carries a frame snapshot. The library's Windows DirectWrite service shares cached, untrimmed layouts between measurement, pointer hit-testing, row/caret/range queries, selection drawing, caret drawing, and clipped editor text; it also draws a multi-line scrollbar. `WindowsUiHost` delivers `WM_CHAR`, edit keys, wheel input, and I-beam cursor feedback and wakes caret blinking only while an editor is focused and the visible host accepts input. No editor owns an HWND or message pump.
- `ScratchGround.Dock/DockScene.cs` provides a single-line field above the tile strip and a multi-line editor for each active item's detail text. The dock owns editor instances, focus, which elements are editable, and shortcut policy: Escape leaves editing before dock dismissal, Tab returns to dock focus traversal, and editor key events are consumed before layout/animation shortcuts. `DockEditing` remains application-side orchestration rather than a library focus manager.
- Regression coverage includes existing text-buffer/navigation/UTF-16/scroll tests, direct single/multi-line editor editing and history/clipboard tests, dock focus and shortcut routing, focus-loss cleanup, the Enter/`WM_CHAR` one-newline sequence, and a presented-frame assertion that editor drawing bounds match the element hit target. The focused `TextEditorTests`, `DockLayoutTests`, and `DockInteractionTests` passed 26/26; the updated 1120×720/192-DIP dock animation-envelope check passed 1/1. Final `dotnet build ScratchGround.slnx` passed with 0 warnings/errors, all 1,067 solution tests passed, and `dotnet run --project ScratchGround.Consumer` printed `Library consumer checks passed.`
- The GUI was not launched. Please run `dotnet run --project ScratchGround.Dock` and check the top field and tile bodies, typing/paste and Unicode, click/drag/double/triple-click selection, undo/redo, Enter/newline behavior, multi-line wheel scrolling, caret/blink and I-beam, Escape/Tab routing, focus/capture loss, editing during reflow, close/summon, and animation/click-through margins. The taller layout and 192-DIP padding are automated-envelope checked but not visually accepted yet.
- Limits: this is a custom editor, not a native edit control; native IME composition, UI Automation/accessibility, and a comprehensive bidirectional text-navigation contract remain deferred. The DirectWrite path is Windows-only; pure logic tests use deterministic managed text-layout metrics.

## Next small checkpoint

- `ScratchGround.Visualiser` source analysis and Simulate are implemented, and source loading is user-confirmed. Validate the CodeVis UX refinement and remaining desktop results before continuing. Next planned functionality: bounded consented debugger launch and paused-stack capture, then Real controls and verified source/build mapping. The external adapter compatibility/approval gate has passed; runtime integration has not started. Preserve library/dock limitations and do not broaden reusable APIs speculatively.

## First library-managed Windows host checkpoint — committed; first launch and rendering user-confirmed

- `ScratchGround.Ui` now owns a library-local CsWin32 generator configuration and a first `WindowsUiHost`. It creates one borderless popup HWND, owns its blocking message pump and retained window procedure, coalesces redraw requests through a window message, and handles pointer capture/activation without embedding application navigation or state policy.
- The host creates and disposes its own Direct3D 11, DXGI, Direct2D, DirectWrite, and DirectComposition objects. A single composition visual owns one fixed-size surface; the D2D draw session establishes DPI and the surface texture-offset transform, clears and replays the full command list, balances D2D/DirectComposition begin/end calls, and releases borrowed/owned COM references in the appropriate layer. Text measurement and drawing share the same DirectWrite layout cache. `ScratchGround/FloatingPanel.cs`, `FloatingWindows.cs`, and the old graphics/text services were not changed.
- `ScratchGround.Dock` references only `ScratchGround.Ui`, has an application manifest requesting per-monitor-v2 awareness, chooses a primary-monitor-centered physical-pixel rectangle, and describes a small counter dock through the DSL. The counter and Close action are application-owned. This is one window and one surface, not a component catalog or generalized composition tree; no external-HWND host mode was added.
- `WindowsUiGeometryTests` covers signed monitor placement, signed pointer pixels to DIPs, DIP-to-pixel rounding, and invalid geometry; `LibraryBoundaryTests` checks library ownership and ensures the public host API does not expose generated Win32 types. The dock's first run exposed the adapter's documented wrapped Fit/Grow restriction under row ancestors: its wrapped description was Grow-sized below a row. `ScratchGround.Dock/Program.cs` now gives that paragraph a Fixed width derived from window width, shared padding/gap values, and the measured counter width. `ScratchGround.Tests/DockLayoutTests.cs` arranges the actual dock description at minimum and larger counter widths, verifies wrapped measurement and separate counter/Close actions; both cases reproduced the exception before the fix and pass after it. Validation: `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; all 1,025 solution tests passed; the terminating `ScratchGround.Consumer` passed; `git diff --check` passed. The GUI was not launched by the agent.
- The user confirms `ScratchGround.Dock` launches and shows its first rendering. The user is unsure whether text layout inside the counter surface is correct, so text placement/alignment is not treated as accepted. Counter activation, Close, idle behavior, primary-monitor placement, and scaling were not reported as checked and remain unverified; use the explicit run command `dotnet run --project ScratchGround.Dock` for any follow-up checks.
- Limitations: fixed bounds and one surface; no `WM_DPICHANGED`/display-change or resize handling, no device-loss recovery, no external window/message-pump integration, no native compositor animations, and no UI Automation/accessibility contract. Device or callback failures tear down the host; automatic recreation is deferred. Commit: `Add library-managed Windows dock host`.
- Next small step: port one cohesive piece of the original window's application behavior into `ScratchGround.Dock`, keeping domain state and interaction policy in the dock and extending `ScratchGround.Ui` only when that concrete consumer requires a reusable capability. Do not migrate all remaining behavior in one pass.

## Current library-extraction checkpoint — implemented; appearance user-confirmed

- `ScratchGround.Ui/ScratchGround.Ui.csproj` is the reusable Windows-targeted library. It owns `Elements.cs` (scoped authoring and aspects), `ClayLayoutAdapter.cs` (Clay geometry and final-pass command resolution), `ElementAspectRenderer.cs`, `ElementFrame.cs` (managed frame and hit-testing), `ElementPresentation.cs`, renderer-neutral command types in `Drawing.cs`, text measurement contracts in `TextContracts.cs`, `ScalarTransition.cs`, `Easing.cs`, and now the separate `Windows/` managed host/rendering implementation.
- The original `ScratchGround` experiment retains its own `CsWin32`, `NativeMethods.txt`, Direct2D/DirectWrite services, native hosting, application state/input policy, `LayoutExperiment`, bespoke surface `Presentation`/`Transitions`, and app-only helpers such as `TileDrawing`, `LruCache`, and `PixelSnap`. `ScratchGround.Ui` now has its own CsWin32 requests and exposes no generated native types through the managed host API. The old application source and behavior remain unchanged; no widget catalog, generalized focus/event system, custom command registry, or NuGet packaging was added.
- `ScratchGround.Consumer/` references only `ScratchGround.Ui`; it executes real Clay layout and asserts assembly ownership/no reverse app dependency, custom border replacement, command provenance, presented hit-testing, and caller-supplied easing. The consumer ran successfully, confirming the Clay native runtime asset flows transitively without an application reference.
- `ScratchGround.Tests/LibraryBoundaryTests.cs` locks in library/app assembly ownership and confirms app helpers remain app-owned. At the extraction checkpoint, `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; `dotnet test ScratchGround.Tests/ScratchGround.Tests.csproj` passed all 981 tests (0 failed, 0 skipped); and `dotnet run --project ScratchGround.Consumer` printed `Library consumer checks passed.` The extraction was committed as `b19753d` (`Extract reusable UI core`).
- The user reports that the consumer checks pass and no visible layout regressions were observed after extraction. This confirms the observed layout, but animation and pointer/keyboard behavior after the assembly move have not been separately confirmed; keep those broader checks pending rather than claiming the GUI was run in this session.
- Limits: this is a reusable managed UI/layout library, not a standalone native rendering/hosting package. It remains Windows x64 for Clay; DirectWrite measurement is supplied by the consumer, while Direct2D, host lifecycle/device loss, packaging, text shaping, hierarchy clipping, and accessibility remain outside the library contract or future work. Post-extraction animation and pointer/keyboard behavior remain separate desktop checks; see the consolidated checklist below.

## Committed element-targeting checkpoint (`f27b2d0`) — automated checks passed and observed layout accepted; broader desktop checks pending

- `ScratchGround.Ui/ElementAddress.cs` adds immutable `ElementAddress.Root(id).Child(id)` routes using named IDs at every ancestor. It shares the adapter's existing length-prefixed path encoding internally; the string `Path` contract and command provenance remain unchanged. `ElementFrame.FindElement(address)` resolves within that frame, returns null for a missing address, and throws rather than choosing an element if a manually constructed frame has duplicate matching paths.
- Anonymous layout nodes remain valid and continue to have positional paths; an address cannot cross an anonymous ancestor, so callers can use the `Path` already returned by the frame. Addresses intentionally follow the hierarchy: reparenting a node changes its address and does not provide stable application/item identity across moves.
- `ScratchGround.Tests/ElementAddressTests.cs` covers value equality and ID validation, repeated local IDs, reorder stability, special characters/Unicode, presentation-frame lookup and hit-testing, anonymous ancestors, reparenting/missing targets, and ambiguous manual frames. `ScratchGround.Consumer/Program.cs` now resolves two `item` IDs by parent route and confirms translating one selected subtree leaves the sibling in place.
- Validation before commit: `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx` passed all 988 tests; `dotnet run --project ScratchGround.Consumer` printed `Library consumer checks passed.` The user reports the consumer checks pass and no visible layout regressions were observed. Commit: `f27b2d0` (`Add hierarchical element targeting`); the extraction itself is committed as `b19753d` (`Extract reusable UI core`).
- The user reports that the consumer checks pass and no visible layout regressions were observed in the layout experiment after extraction. This is acceptance of the observed result, not a separate verification of all animation or pointer/keyboard behavior after extraction; those checks remain pending. No focus/widget/event framework or stable identity across reparenting was added.
- Post-extraction animation and pointer/keyboard behavior remain separate desktop checks; avoid adding input, host, or identity abstractions without a concrete consumer need.

## Current application-defined paint-aspect checkpoint — implemented, validated, and user-accepted

- `ScratchGround.Ui/Elements.cs` defines the marker interface `IElementPaintAspect` and `ElementOptions.PaintAspects`. The property takes an opt-in collection, rejects null lists/items, copies on assignment, and exposes a read-only snapshot; aspect payload implementations are expected to be immutable. The library does not interpret unknown application aspect values.
- `ScratchGround.Ui/ElementAspectRenderer.cs` adds default-empty `CreateUnderlayCommands` and `CreateOverlayCommands` hooks. `ClayLayoutAdapter.ResolveAspects` invokes the underlay after the built-in background and before text/children, then the overlay after children and the built-in border. Both use the existing `DrawCommand` vocabulary; every emitted command receives element-path provenance and follows existing presentation transforms.
- Hooks run through the existing managed resolution path after Clay has returned final copied geometry. Wrapped layout still resolves only after its final pass; a throwing custom handler does not prevent a later arrange on the same adapter.
- `ScratchGround.Consumer/Program.cs` defines an immutable application-owned accent aspect and emits underlay/overlay commands while keeping the library's Add-style border override. `ScratchGround.Tests/CustomElementAspectTests.cs` covers defensive copying/read-only exposure and invalid values, default no-op behavior, paint ordering/provenance, presentation/hit-testing, wrapped final-pass geometry, and failure recovery.
- Validation before commit: focused custom-aspect tests passed 6/6; `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx` passed 994/994; `dotnet run --project ScratchGround.Consumer` printed `Library consumer checks passed.` `git diff --check` passed after the documentation edits. The user reports everything remains good. The GUI was not launched for this checkpoint. Commit: `04826a5` (`Add custom element paint aspects`).
- Limits: this does not add custom command types, a renderer registry/backend plug-in system, layout-affecting aspect semantics, widgets, interaction policy, or deep immutability enforcement for application payloads. Future changes should remain tied to an actual consumer need; post-extraction animation and pointer/keyboard checks remain pending.

## Committed reusable bounds-transition checkpoint (`765c98f`) — user-accepted; detailed checks pending

- `ScratchGround.Ui/BoundsTransition.cs` composes four independent `ScalarTransition`s for X, Y, width, and height. Callers select duration and easing and supply sample times through `Retarget`, `Advance`, and `Snap`; `Value`, `Target`, and `IsRunning` expose current presentation state without owning a frame scheduler.
- Retargeting keeps each axis's continuity and deadline when its target is unchanged. Signed positions and zero sizes are allowed; all rectangle fields must be finite and dimensions non-negative. Validation happens before mutation, and sampled negative sizes from easing overshoot are clamped to zero while position and positive overshoot remain intact. Bounds motion preserves position continuity, not velocity continuity; easing callbacks should be pure and deterministic.
- `ScratchGround/ItemReflow.cs` now owns only ID matching, per-item lifetime, and the sample's 0.3-second `OutCubic` choice; it delegates bounds mechanics to the library. Results continue through `ElementPresentation.MapSubtreeToBounds`, with no new animation-to-frame orchestration.
- `ScratchGround.Tests/BoundsTransitionTests.cs` covers configurable timing/easing, endpoints, retarget continuity, unchanged-axis deadlines, independent instances, snap/idempotence, invalid rectangles/time/configuration/easing, backwards samples, zero sizes, and overshoot. `LibraryBoundaryTests.cs` asserts library ownership and application ownership of `ItemReflow`. `ScratchGround.Consumer/Program.cs` exercises a custom-timed transition through bounds mapping and checks presented targeting/hit-testing and unchanged sibling geometry.
- Validation before commit: focused bounds/scalar/reflow tests passed 26/26; `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx` passed 1003/1003; `dotnet run --project ScratchGround.Consumer` printed `Library consumer checks passed.` The user reports that things are still working as intended. Commit: `765c98f` (`Extract reusable bounds transitions`). The GUI was not launched by the agent, and detailed rapid O/P reversals, combinations with budding/selection/focus, and idle behavior are not individually confirmed.
- Limits: no generalized animation framework, stable application-item matching, collection lifecycle, input policy, scheduler, hosting/backend, or package extraction was added. Existing post-extraction animation and pointer/keyboard checks remain pending as recorded in the consolidated desktop checklist.

## User-accepted scalar-keyframe-curve checkpoint

- `ScratchGround.Ui/ScalarKeyframeCurve.cs` adds `ScalarKeyframe` and an immutable `ScalarKeyframeCurve`. Construction copies and validates the endpoint collection: progress values are strictly increasing in `(0, 1]`, the final endpoint is exactly `1`, values are finite, and every endpoint has an easing callback. The initial value is explicit and finite.
- `Evaluate(progress)` has no time or mutable sample state. It clamps finite progress outside `[0, 1]` to the initial/final value, returns exact keyframe values directly, and evaluates only the incoming endpoint's easing within each normalized segment. Non-finite progress, easing output, or interpolated results are rejected; easing callbacks should be pure and deterministic. This is curve evaluation, not a timeline, loop, scheduler, or compositor animation.
- `ScratchGround/TileSelection.cs` uses one curve per application-owned pulse, preserving the existing three `OutCubic` segments, squeeze/rebound/settle values, 0.3-second duration, selection ownership, restart-from-current-scale behavior, and active-frame scheduling. The obsolete private `ScaleAt` interpolation was removed through Rider; the app retains the animation's meaning and timing.
- `ScratchGround.Tests/ScalarKeyframeCurveTests.cs` covers multi-segment local easing, exact endpoints, nonmonotonic/repeated sampling, finite progress clamping, copied ownership, invalid endpoints/order/values/callbacks, non-finite evaluation, and independent curves. `LibraryBoundaryTests.cs` asserts that `ScalarKeyframeCurve` is library-owned and `TileSelection` stays application-owned. The console consumer evaluates an application-defined multi-stage curve and maps it through `ElementPresentation`, checking the selected target, hit-testing, and unchanged sibling.
- Validation: focused curve/selection tests passed 18/18; `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx` passed 1011/1011; `dotnet run --project ScratchGround.Consumer` printed `Library consumer checks passed.` The user reports the curve-driven animation works very well. The keyframe change is not committed; the GUI was not launched by the agent.
- Limits: selection policy, application values, duration, restart behavior, and frame scheduling remain app-owned. No general animation framework or timeline was introduced. The preceding bounds checkpoint is committed as `765c98f`.

## User-accepted pointer press/release checkpoint — automated validation passed; detailed desktop checks pending

- The user asked to split the pointer tile pulse into a press half and a release/move-off half. `ScratchGround/TileSelection.cs` keeps pointer press as application state: down selects and starts a 0.15-second `OutCubic` squeeze to 0.95; completion holds at that scale with no active animation; up, move outside the originally pressed presented tile, pointer leave/capture loss, or keyboard focus/navigation handoff starts a 0.15-second release curve through 1.02 and back to 1. The release starts from the scale sampled at that event, so an early release remains continuous. Moving back onto the tile while still down does not rearm the press. Keyboard selection takes over from the current scale and plays its full 0.3-second curve.
- `ScratchGround/LayoutExperiment.cs` requests native capture while an active tile is held and routes pointer movement/leave/up/capture loss to the app-owned feedback state. Focus/activation loss, input teardown, panel recreation, and keyboard navigation/activation handoff also release the held visual. The existing `FloatingWindows` host calls `SetCapture` when the callback requests it, delivers button-up before capture-lost on release, and reports mouse leave; captured pointer movement reaches presented-frame hit-testing. No library animation API or native-host code changed.
- The active-only animation loop wakes during the press and release transitions, but stops while the pointer holds the completed squeeze; the held `Pulse` remains retained so release can resume from its endpoint. Item removal/retention and `Settle` continue to clear or snap pulse state through existing paths.
- `ScratchGround.Tests/TileSelectionTests.cs` covers press progression and held scale, idle while held, normal release/rebound/settle, early release without a jump, move-off and return without rearming, idempotent up/capture-loss/leave, and keyboard selection handoff. Existing tests also cover pulse independence, stable IDs through O/P reflow, selection/removal/reset, and settling. Focused `TileSelectionTests`, `LayoutPointerStateTests`, and `LayoutKeyboardStateTests` passed 52/52; `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx` passed 1014/1014; `dotnet run --project ScratchGround.Consumer` printed `Library consumer checks passed.`; Rider error analysis reported no errors; and `git diff --check` passed.
- The user reports the keyframe-driven animation works very well and says the press/release behavior is awesome. The agent did not launch the GUI; detailed desktop checks were not itemized by the user and remain unverified: run `dotnet run --project ScratchGround -- layout`; check held press, a click shorter than 0.15 seconds, release at the press endpoint, drag off while captured, return without rearming, release outside, focus loss/keyboard handoff, reflow while pressed/releasing, and return to idle. Automated tests and consumer/build validation passed as listed above. This checkpoint is not committed yet.
- Limits: this is app-specific pointer feedback, not a library gesture/press-state API; timing and input policy stay in `TileSelection`/`LayoutExperiment`. Do not change the generic keyframe curve or introduce pointer abstractions absent a concrete need.
- Next checkpoint candidate: create an explicit drawing context/replay seam around `D2DDrawingRenderer`, which currently translates the closed command set by borrowing `GraphicsDevices` and `TextService`; the surface target and DPI are currently implicit in the host's draw callback. Keep the Direct2D backend as the default and do not generalize/extract `FloatingPanel` hosting or application input. Before implementation, decide the context's text and surface/device-lifetime contract, then prove unchanged command replay through the existing consumer/sample. This is a proposal, not part of this committed checkpoint.

## Previous aspect-rendering checkpoint — implemented and automated tests passed; visual override user-confirmed

- `ElementAspectRenderer.cs` owns the default conversions from background, text, and border aspects to renderer-neutral commands. Each aspect has its own virtual hook, so an application can replace or delegate one aspect without replacing the others; paint ordering remains background/text before children and border after children.
- `ClayLayoutAdapter.cs` accepts an optional renderer. It collects and copies arranged element geometry while the Clay context is active, restores the prior context and releases the native lock, then resolves commands from the final frame. Wrapped Fit/Grow layout invokes the renderer only after its second/final arrangement; provisional geometry is not painted. Every emitted command receives the originating element path, including multiple commands from an override.
- `LayoutExperiment.cs` owns `LayoutExperimentAspectRenderer`, which changes the Add border color and delegates every other border to the default implementation. This demonstrates application policy without moving the experiment, hosting, input, or state into the library. Existing drawing commands remain the extension limit; custom command types and backend replacement are deferred.
- `ScratchGround.Tests/ElementAspectRendererTests.cs` covers implicit/explicit default equivalence, border replacement/delegation/suppression, parent/child paint order, provenance for every emitted command, final-pass-only wrapped rendering, presentation plus hit-testing of overridden commands, and adapter recovery after an override throws.
- Validation at that checkpoint: focused aspect-renderer tests passed 9/9; `dotnet build` succeeded with 0 warnings and 0 errors; the full suite passed 979/979. The user subsequently confirmed Add's border was teal before extraction and later confirmed the extracted layout looks unchanged; animation and pointer/keyboard checks after extraction remain pending above.
- Limits/next at that checkpoint: it was a seam in the application, not yet a standalone library. The current checkpoint above completes that planned extraction and consumer proof. `LayoutExperiment`, bespoke hosting, app state, and input policy remain app-owned; no widget catalog or generalized input/focus framework was added. No commit was made.

## Previous input-policy checkpoint — main behavior user-verified; edge checks pending

- The keyboard tile-focus base is committed as `c326fe6` (`Add keyboard tile navigation`). The user confirmed its main Tab traversal, activation, and distinction between keyboard focus and selection, and now reports that dock-level arrow entry and list navigation work well.
- Focus terminology: Add/Remove/Reset and the tile collection are the dock's Tab stops (focus targets); individual tiles are data items within the collection control. `TileKeyboardState.cs` owns focus and arrow navigation within the collection. `LayoutExperiment.cs` adds this dock's explicit policy of forwarding an unmodified arrow into that control; it is not a default behavior for every window or button.
- With active tiles, Left/Right/Up/Down from any dock button or no current target enters the tile group at its remembered tile, or its first active tile if none is remembered. The entry arrow only transfers focus: it neither advances to a neighbor nor changes selection. Later arrows use the existing arranged-geometry navigation and do not wrap. Modified arrows are ignored.
- `LayoutKeyboardState.FocusTileGroup()` is the explicit handoff: it clears button focus and cancels an owned button Space press. The old Space release cannot activate after handoff. Tab and Shift+Tab still leave the collection to the non-list controls in either direction; the collection remains one Tab stop. Empty/wrapped lists are not eligible for entry.
- `LayoutKeyboardStateTests.cs` covers handoff from every button and from no button target, unavailable groups, both Tab exits after handoff, and held-Space cancellation/stale release. `TileKeyboardStateTests.cs` covers remembered tile focus and selection remaining independent across handoff and arrow movement. Focused keyboard tests passed 42/42; `dotnet build ScratchGround.slnx` succeeded with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx` passed 970/970; `git diff --check` passed. The GUI was not launched by the agent.
- The user has verified the main arrow-entry/navigation flow. Remaining desktop edge checks: arrow entry from each button and no focus; remembered focus and no selection change on entry; both Tab exits; empty/wrapped lists; modified arrows; and cancellation of a held button Space press before its stale release. Existing pointer handoff, focus cue, O/P/pulse tracking, surface, DPI, and animation checks remain pending where not already user-confirmed.
- Home/End remains an unselected input candidate, not part of the current renderer/library extraction. The existing dock and tile-group policies remain application-owned; this library checkpoint does not add a focus or event-routing framework.
- Limits: this is an explicit dock policy and a bespoke tile focus group, not a general routed-event system, widget/accessibility framework, or UI Automation provider.

## Previous keyboard tile-focus checkpoint — committed as `c326fe6`; main behaviors user-confirmed

- `TileKeyboardState.cs` owns a focused stable tile ID independently from `TileSelection.SelectedId`. The tile group is one Tab stop after Add, Remove, and Reset when at least one tile is active; Shift+Tab traverses in reverse. First entry focuses the first active tile, while leaving and re-entering retains the prior ID.
- Arrow keys move to the nearest tile in the requested direction using resting arranged slot centers and do not wrap at edges. This keeps keyboard navigation deterministic while tiles cross during O/P reflow; the stable focused ID and separate cyan inset cue follow presented geometry through reflow and the selection pulse without mutating layout or hit regions.
- Space activates only on its matching key-up; Enter activates on its first key-down. Auto-repeat and modified chords do not activate. Navigation, pointer handoff, item removal, wrapping, focus loss, input removal/surface transitions, and panel recreation cancel held Space or clear focus as appropriate. Pointer interaction clears keyboard tile focus but does not clear the selected tile.
- `LayoutKeyboardState.cs` treats the tile collection as one optional Tab target alongside the existing button targets. `LayoutExperiment.cs` maps arrow keys and activation keys, composes the focus cue after tile presentation, and refreshes the presented drawing without rerunning layout for keyboard-only focus changes. No native per-tile controls, general widget tree, or accessibility framework was added.
- `ScratchGround.Tests/TileKeyboardStateTests.cs` covers empty/partial groups, all four directions and edges, stable focus through O/P geometry changes, Enter/Space ownership and cancellation, repeat/chord suppression, the focus cue following pulsed presented bounds without changing geometry/commands, and selection remaining separate. `LayoutKeyboardStateTests.cs` covers the tile group as one forward/reverse Tab stop after Add/Remove/Reset and removal of the group while focused.
- Validation: focused `TileKeyboardStateTests` and `LayoutKeyboardStateTests` passed 34/34; `dotnet build ScratchGround.slnx` succeeded with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx` passed all 962 tests; staged and unstaged `git diff --check` passed. Rider reported no errors in edited C# files; remaining suggestions are style/performance inspections. The GUI was not launched by the agent.
- Desktop checks awaiting the user: run `dotnet run --project ScratchGround -- layout`; check Tab/Shift+Tab order through Add, Remove, Reset, and the active tile group; verify arrow direction/edges, the cyan focus cue versus the selected tile's outside border, and Space-on-release/Enter-on-press. Check focus following O/P reflow and the push pulse, pointer handoff without clearing selection, emptying the group with Remove/Reset, wrapping, focus loss, summon/dismiss, and panel recreation.
- Limits: this is a bespoke focus group, not a general widget/accessibility system or UI Automation provider. Geometry and state tests do not establish native key delivery, focus contrast, or real desktop behavior.

## Previous pointer tile-selection checkpoint — 2-DIP outside border user-verified; detailed desktop checks pending

- `TileSelection.cs` owns selection by stable tile ID and separate, replayable per-tile scale pulses. Each click starts with a centered uniform squeeze to 0.95, rebounds to 1.02, and settles exactly at 1 over 0.3 seconds. Repeated clicks sample the current scale before restarting; different tiles animate independently. The selected tile gets a 2-DIP rounded border drawn outside its presented fill; the border's inner edge and corner radius match the fill.
- `LayoutExperiment.cs` composes selection after reflow, budding, and Add-button presentation. Only active tiles with nonzero presented bounds get rounded hit regions; `ElementFrame.HitTestPixels` resolves presented geometry, paint order, corners, viewport bounds, and DPI. Tile selection happens on pointer down; background clicks clear it, existing buttons preserve it and keep their original interaction behavior.
- Selection and pulse follow stable IDs across `O`/`P` reflow and panel recreation. Completion of item removal and Reset clear obsolete selection; wrapping clears selection and pulses; completed surface dismissal settles pulses while retaining selection. Pulses participate in both active-frame checks and redraw the exact completion frame before the loop sleeps.
- The outline is a paint-only decoration appended after the tile presentation. It does not change Clay measurements, arranged/presented tile bounds, or hit geometry. Its outside portion can be clipped by the actual window or an explicit drawing clip, but tile slots themselves do not clip it; 2 DIP is logical size, not guaranteed to equal two physical pixels at every DPI.
- `ScratchGround.Tests/TileSelectionTests.cs` covers squeeze/rebound/endpoints, repeated-click continuity, independent pulses, presented hit testing at multiple DPI scales, rounded/inactive/zero-size regions, topmost overlap, O/P identity, background/button policy, removal/reset retention, settling, and invalid/backwards time.
- Validation for the 2-DIP adjustment: focused selection tests passed 10/10; `dotnet build ScratchGround.slnx` succeeded with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx` passed all 951 tests; staged and unstaged `git diff --check` passed. The GUI was not launched by the agent. Checkpoint commit: `Add animated tile selection`.
- User feedback: the push animation looks fine, selection follows moving items, and the 2-DIP outside-edge border looks fine. The user confirmed the outline follows the tile without causing layout reflow; the initial 1-DIP stroke looked too small, so this checkpoint restores the previous 2-DIP thickness.
- Desktop checks still awaiting the user: run `dotnet run --project ScratchGround -- layout`; check held squeeze and release/rebound, short clicks, move-off/return, release outside, focus loss, keyboard handoff, repeated clicks and independent pulses, rounded corners and actual surface-edge clipping, and another DPI if available. Also check moving/reflowing/budding hit regions, background clearing, button selection retention, Remove/Reset, wrapping, panel summon/dismiss, and idle at rest. The broader pending checks from prior checkpoints remain below.

The keyboard navigation and selection slice is now implemented above; its visual and native-input checks remain pending.

- Limits: position/scale continuity is supported, not velocity continuity; text font metrics are unchanged. Rapid interactions, DPI rendering, clipping, and actual desktop hit delivery remain unverified until the user runs the checklist.

## Previous animated tile-bounds checkpoint — main O/P appearance user-verified; detailed checks pending

- `ItemReflow.cs` now owns independent X/Y/width/height `ScalarTransition`s keyed by stable sample ID. Retargeting samples all four current bounds before setting a new target, preserving the visible rectangle when `P` or `O` interrupts motion. `ElementPresentation.MapSubtreeToBounds()` maps drawing commands and descendant element bounds into the intermediate rectangle; border widths/radii and interaction radii use the minimum axis scale, while text font/style stays unchanged.
- `LayoutExperiment.cs` routes both `O` reorder and `P` spacing changes through the same ID-keyed reflow. Reflow is applied to the tile subtree before independent budding; Add motion and whole-surface presentation remain separate. Button drawing/input uses the newly arranged resting frame, and the existing relayout cancellation still prevents a stale button press from activating. The active-only UI-thread frame predicate and final-frame redraw include reflow.
- `ScratchGround.Tests/ItemReflowTests.cs` covers stable identity across row/path changes, compact/spacious target geometry, intermediate/final bounds, retargeting through mixed `O`/`P` changes, same-target behavior, zero/partial active subsets, concurrent budding, and Add/Remove during movement. `ScratchGround.Tests/ElementPresentationTests.cs` covers mapped descendant/drawing geometry, unchanged siblings/source frames, and invalid input.
- User desktop report (2026-12-03): both O reordering and P tile-bound animation worked well and felt natural. This verifies the main visual behavior of position reflow and position/size reflow; rapid reversals, mixed interactions, clipping, DPI, and detailed pacing checks are not individually confirmed. The agent did not launch the GUI.
- Validation: `dotnet build ScratchGround.slnx` succeeded with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx` passed all 941 tests; `git diff --check` passed. No GUI was launched by the agent.
- Desktop checks still awaiting the user: rapidly reverse `P` and combine it with `O`; inspect intermediate text boxes, labels, borders and rounded corners while budding, adding/removing items, and animating Add with `A`. Confirm focus/hit behavior and cancellation around moving tiles, row crossings, clipping, idle, another DPI if available, and whether the earlier frame-pacing lag is perceptible. The full consolidated checklist below remains pending for other behaviors too.
- Limits: font metrics and styles do not animate; text may reflow or clip at intermediate bounds. Bounds continuity is preserved, not velocity. This remains a fixed six-slot experiment.
- Checkpoint commit: `Animate tile bounds as spacing changes`.

## Previous animated layout-reflow checkpoint — committed; main reorder animation user-verified

- `ItemReflow.cs` initially owned independent X/Y `ScalarTransition`s keyed by the six stable sample IDs, translating arranged tile subtrees between original and reversed slots. `LayoutExperiment.cs` matched tiles by stable ID across parent-local Clay path changes, applied reflow before budding, and scheduled its final frame on the active-only UI-thread loop. The active item sequence stayed canonical regardless of rendered order; buttons kept their own geometry.
- `ScratchGround.Tests/ItemReflowTests.cs` covered row/path identity, initial/intermediate/final positions, translated text/subtrees, unchanged button hit geometry, rapid reversal, same-target requests, partial/empty subsets, concurrent budding, Add/Remove, reset, and validation.
- Validation: focused reflow tests passed 8/8; `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; the full suite passed 937/937. On 2026-12-03, the user confirmed that reordering reflows well and described the animation as very nice. This confirms the main reorder behavior; rapid interruption, mixed interactions, draw-order crossing, clipping, DPI, and detailed pacing checks remain pending. The GUI was not launched by the agent.
- Commit: `17f460e` — `Animate item layout reflow`. Reorder-specific manual checks remain in the consolidated desktop checklist below.

## Previous budding item-strip checkpoint — user-confirmed improvement; detailed desktop checks pending

- `BuddingItems.cs` owns a bounded six-item list, starting empty. Add appends the next item and Remove reverses the trailing item; a new Add during a trailing removal reverses that same item from its currently visible progress. Reset immediately clears all items and animations. Reaching zero items or full capacity makes the corresponding Add/Remove request a no-op.
- Each item uses an independent, elapsed-time `ScalarTransition` over the existing `DotStrip.DurationSeconds` (0.4 seconds). The first item uses the existing `DotStrip.PopIn` shape; subsequent items reuse `DotStrip.Cloned` to bud from the prior item's current presented shape. A wrapped row uses a centered two-dimensional pinch to avoid crossing horizontal edges. Presentation transforms each tile's arranged subtree, including text and borders; it does not rerun layout or change the shared hit frame. Six slots remain arranged while empty, with no tile drawing commands for inactive items.
- `LayoutExperiment.cs` owns the Add/Remove/Reset controls and advances item progress on the active-only UI-thread frame loop. Its `RunLoop` active predicate must include `BuddingItems.IsAnimating` as well as surface and Add-button motion; omitting item motion left the application asleep after the initial zero-progress draw. Keyboard focus order is Add, Remove, Reset; pointer and keyboard activation share the same actions. If the surface is hidden mid-animation, `BuddingItems.Settle()` snaps additions to visible and completes removals so hidden state is idle. In this earlier checkpoint, tile items were illustrative and noninteractive; current tile selection is documented above.
- `ScratchGround.Tests/BuddingItemsTests.cs` covers empty/capacity bounds, overlapping additions, remove/add reversal continuity, completed and immediate removals, reset and surface settling, hidden-command behavior, exact resting geometry, pop overshoot, row-wrap geometry, optional-button compatibility, and a first-add/removal sequence through intermediate drawing and idle. `LayoutInteractionTests.cs` covers the action integration and updated item-count feedback.
- User desktop report: first Add appeared to do nothing and later items did not animate; a sufficiently fast click could leave a tile detached/overlapping. The separate `A` Add-button animation remains smooth. Source inspection found item advancement already in `OnAnimationFrame`, but `RunLoop` did not consider item animation active; the predicate now includes it. On 2026-12-03 the user confirmed that this works much better. This accepts the reported scheduling improvement, not every detailed desktop check below.
- Validation: focused budding/layout-interaction tests passed 29/29; `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx` passed all 929 tests. The agent did not launch the GUI; the user's confirmation establishes improved item animation, while detailed pointer delivery, clipping, DPI behavior, and pacing checks remain pending.
- Desktop recheck awaiting the user: run `dotnet run --project ScratchGround -- layout` and click Add once, then wait without further input; confirm the first tile buds to its slot. Repeat for later tiles and confirm they animate without additional clicks; try rapid adds, Remove and Add-during-Remove, Reset mid-motion, then compare with `A` motion. Also check row crossing, intermediate text/borders, keyboard/pointer interactions, surface motion, idle, narrow width, clipping, and another DPI if available. Record whether the earlier frame-pacing lag remains perceptible.
- Limits: this is a six-slot bespoke demo, not a dynamic data-source or item-interaction framework. Reflow is separately owned by the current checkpoint above; arbitrary deletion, drag/reorder input, and a general collection framework remain out of scope. Detailed budding checks below remain pending unless individually confirmed.
- Commit: this checkpoint is the commit titled `Add reversible budding item strip`; use Git history to resolve its hash.

## Previous keyboard visual and pointer-cancellation redraw checkpoint — implementation complete; desktop validation pending

- `LayoutKeyboardState.cs` owns a small explicit Add-then-Reset focus order, initially unfocused. Tab selects Add first and cycles forward; Shift+Tab selects Reset first and cycles backward. Space presses visually on key-down and activates only on its matching key-up; Enter activates on its first key-down. Auto-repeat and modified activation chords do not repeat or trigger actions. `VisualFor()` gives an owned keyboard press precedence over the shared button model's pointer-hover visual; `CancelPress()` reports changes to that effective visual.
- `FloatingWindows.cs` offers optional repeat-aware key-down and key-up callbacks alongside the existing key-down callback, so dock behavior remains unchanged. `LayoutExperiment.cs` maps key events on its owning UI thread and uses `LayoutPointerState.CaptureLost()` for keyboard handoff. This cancels only a pointer-owned press; it does not reset shared button models or erase a keyboard-owned Space press during repeats or mixed-key input. After accepted keyboard events, the experiment samples the actual cursor hover before rebuilding the description, so keyboard ButtonDown/ButtonUp's synthetic inside sample cannot leave a stale hover behind.
- Pointer-down selects the hit button and hides the keyboard cue. `LayoutExperiment.cs` combines keyboard-selection/cancellation changes with pointer-down changes before `Apply`, so effective button visuals and focus-cue changes rebuild drawing commands even when pointer visuals alone are unchanged. A high-contrast inset border is appended from the presented `ElementFrame` bounds, so it tracks Add's local translation without changing layout or hit geometry. Pending presses are cancelled on relayout/local motion; focus and presses are cleared on input removal, surface transitions, panel recreation, and native focus loss. No per-control HWND, general widget framework, or UI Automation provider was introduced.
- `ScratchGround.Tests/LayoutKeyboardStateTests.cs` covers focus order/wrapping, no-focus behavior, repeat suppression, Space release ownership, Enter activation, modifier handling, mixed-key/cancellation cases, pointer-to-keyboard handoff using shared button models, held-Space visuals across pointer hover, restoration of actual hover, pointer-owned drag-away, and focus-outline geometry. New pointer-down cases cover background cancellation with no pointer visual change, transfer to Add or Reset, rebuilt pressed styling, and ignored stale Space release.
- Validation: `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; focused keyboard/pointer tests passed 30/30; `dotnet test ScratchGround.slnx` passed all 916 tests. The GUI was not launched; visual appearance, native key delivery, actual desktop capture behavior, and frame pacing remain unverified.
- Keyboard feature commit: `ed39754` — `Add keyboard interaction to layout experiment`. Pointer-handoff hardening was committed as `66a35ff` — `Preserve keyboard press during pointer handoff`; held-key visual precedence was committed as `2acaec0` — `Keep keyboard press visuals over pointer hover`; pointer-cancellation redraw was committed as `435ba81` — `Rebuild button visuals after pointer cancellation`.
- Consolidated desktop checklist awaiting the user: run `dotnet run --project ScratchGround -- layout`. For the item strip, confirm it starts empty, Add reveals items in order with overlapping budding on rapid clicks, Remove reverses the last item, Add during removal reverses from the current shape, and Reset clears immediately; check no-op bounds, row wrapping, intermediate text/border sizing, and idle after animations. For reflow, check O with 1/3/6 items, rapid reversals, concurrent budding/Add/Remove/A, Reset, row crossings, stable identity, final slots, and unchanged button interaction. Verify Tab/Shift+Tab order and wrapping across Add, Remove, and Reset; focus-border contrast, Enter on key-down, Space on matching key-up, and held/repeated Space behavior. Check held-key visuals while pointer hover moves; background clicks and pointer presses should cancel/transfer ownership without stale key-up activation. Confirm Escape, deactivation, surface dismissal/summon, and `W` panel recreation clear stale focus/presses. Rapidly toggle Ctrl+Alt+Space both ways, run `A` during surface motion, verify input only at visible rest, hidden idle/tray close, and shadow clipping. Check Add's rapid `A` reversals, `T` snap, moving Add/Remove/Reset hit and release behavior, stationary-pointer hover, relayout cancellation (`L/O/P/B/R/G`), wrapping with reflow, and idle behavior. Repeat at another DPI if available; note whether the earlier frame-pacing lag is still perceptible.
- Limits/next: this bespoke pair is not a general focus/widget system, and keyboard accessibility/UI Automation remains out of scope. Keep the desktop checklist pending until the user can run it; collect those results before choosing another animation or interaction slice.

## Previous surface-animation checkpoint — implementation complete; desktop validation pending

- `ScalarTransition.cs` remains the shared elapsed-time scalar primitive. `ElementTranslation.cs` uses it for the Add element with its 0.3-second `Easing.OutCubic` motion; `SurfaceTransition.cs` independently interpolates visibility between `Presentation.Rest` and a hidden presentation translated down 24 DIPs, scaled to 0.94, and transparent. Both transitions retarget from their current sample and share no queue or state.
- `LayoutExperiment.cs` toggles the surface with the registered Ctrl+Alt+Space global hotkey. It advances surface and Add transitions through `FloatingWindows.RunLoop`, which uses the existing `DwmFlush`-paced UI-thread path while either is active and blocks at rest. Composition transforms move/scale/fade the retained panel and shadow together; surface-only frames do not redraw content. Add can continue independently during summon; if dismissal completes first, Add snaps to its target while hidden.
- `FloatingPanel.cs` now has an explicit `Hide` operation that retains the composition tree and visual window. The layout experiment removes its input window and resets pointer/capture state when a surface transition starts, keeps it absent through reversals and dismissal, then recreates it and refreshes the stationary-pointer hit only after the visible endpoint. Hidden application state is retained. The hotkey registration uses the existing `GlobalHotKey` mechanism and reports registration failure at startup; no hook or keyboard interception was added.
- `ScratchGround.Tests/SurfaceTransitionTests.cs` covers visible/hidden endpoints, interaction policy during both directions, retargeting and same-target requests, rapid reversal without a positional jump, delayed and backwards samples, invalid times, and independence from Add motion. Existing element-translation and pointer tests continue to cover local presentation and capture behavior.
- Validation: `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; focused surface/translation/pointer tests passed 24/24; `dotnet test ScratchGround.slnx` passed all 893 tests. The GUI was not launched; the earlier reported pacing lag is not confirmed resolved. The Rider formatter did not respond, so formatting was reviewed manually and the project build succeeded.
- The surface/Add manual checks are consolidated in the current keyboard-interaction checklist above so the user has one pending desktop acceptance list.
- Limits/next: no transformed hit-testing, velocity continuity, scheduler, dirty-region optimization, or compositor-run animation was added. This uses `DwmFlush` pacing and remains a desktop experiment, not evidence that the earlier lag is fixed. Collect the user's visual/input/pacing results before choosing another animation slice.

## Repository solution layout checkpoint — complete

- The root `ScratchGround.slnx` includes `ScratchGround/ScratchGround.csproj` and `ScratchGround.Tests/ScratchGround.Tests.csproj`. Application sources and `NativeMethods.txt` live together under `ScratchGround/`; the test project reference points to that application project. The redundant test-source exclusion was removed from the application project.
- Updated `AGENTS.md` and `README.md` for the new CsWin32 request-file location, solution build/test commands, and explicit `dotnet run --project ScratchGround -- <mode>` usage. Existing ignored root `bin/` and `obj/` outputs were left in place.
- Validation: `dotnet sln ScratchGround.slnx list` shows both projects; `dotnet build ScratchGround.slnx` succeeded with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx` passed all 857 tests (0 failed, 0 skipped).
- The user tested the Add/Reset desktop interaction and reports it works well. Individual checklist results and other DPI configurations were not itemized; the agent did not launch the GUI.
- Checkpoint commit: `170709f` — `Add solution and two-target layout interaction`. The application structure and interaction implementation are in this commit; no package versions changed.
- The static and timed Add implementation at this repository-layout checkpoint is superseded by the current animation checkpoint above; earlier commits remain recorded in the stage 6 handoffs below.

## Deferred future feature: agent interaction with custom elements

The user wants to develop a custom MCP integration later so an agent can inspect this application's custom-rendered UI, capture its appearance, and interact with its elements. This is a future feature, not the current checkpoint: finish the consolidated user-run desktop checklist in the current keyboard-interaction checkpoint above first. No MCP server, app bridge, or desktop-automation dependency is currently implemented or selected.

Proposed separation:

```text
Agent → external MCP server → opt-in app bridge over a local named pipe
                           → Windows capture and real-input integration
```

- Keep MCP protocol dependencies outside the application. The app-side bridge can be evaluated using built-in `System.IO.Pipes` and `System.Text.Json`; this is a candidate, not an implementation commitment.
- The app bridge owns semantic inspection and commands. It should expose element identity and hierarchy, labels and supported actions, resting and presented bounds, plus relevant state such as hover, capture, focus, counters, and frame revision. `ElementFrame` is a possible source for identity and geometry, but is not itself a complete semantic tree or input contract.
- Capture should provide an actual window image with bounds and coordinate metadata; drawing-command replay alone does not verify what appeared on screen. Keep capture separate from application semantics and document occlusion/coverage limits of the chosen Windows capture method.
- Distinguish semantic action invocation (checking application behavior), pointer/keyboard events routed through the app (checking its hit-testing and capture), and real Windows input (also checking OS routing and focus). Do not report semantic invocation as an end-to-end input test.
- A later first checkpoint should be limited to `layout` mode: connect, inspect Add and Reset, and capture the window. Only after transport, identity, coordinate mapping, and capture are proven should a follow-up add a normal routed click on Add, verify the counter, and capture the result.

Required design constraints before implementation:

- Report coordinate spaces explicitly (logical units, client pixels, and signed screen pixels) together with DPI and capture bounds. Use presented geometry for visible/hittable points and include a frame revision; reject stale targets clearly or resolve them again.
- Marshal app reads and commands to the owning UI thread. The pipe worker must not call window, layout, or rendering code directly; use bounded requests and timeouts without blocking the message loop.
- Make the bridge opt-in, local, current-user-only, and explicitly select the app instance. Expose bounded inspection and actions only; never provide arbitrary code execution.
- Preserve native window/message-pump/rendering thread affinity and existing resource ownership. Rider remains the debugger; the MCP bridge is not a replacement for debugging.

At the time this deferred direction was recorded, only `PLAN.md` and `README.md` documented it; application source, dependencies, and `scratch.md` were unchanged. The active keyboard checkpoint and previous animation checkpoint are now summarized above. When agent tooling is eventually scheduled, begin with the layout-only inspect-and-capture checkpoint above.

Treat each stage as several small changes if needed. Stages 6–8 can be reordered after discussing what the earlier experiments reveal. Each stage should end with a runnable example, a short review, and an optional user-authorized commit.

## 1. Native-window bootstrap — COMPLETE

Implemented:

- [x] Generate Win32 bindings using `Microsoft.Windows.CsWin32` (`0.3.371` at this checkpoint).
- [x] Register a native window class and retain the managed window-procedure delegate.
- [x] Create a borderless top-level window with `WS_POPUP | WS_SYSMENU`.
- [x] Run a blocking message loop with separate message, quit, and error paths.
- [x] Use `DefWindowProc` for unhandled messages.
- [x] Enable per-monitor-v2 DPI awareness before window creation.
- [x] Allow native dragging by returning `HTCAPTION` for the whole surface.
- [x] Handle close/destroy and exit via `PostQuitMessage`.
- [x] Initialize local Git and ignore build output.

Checkpoint: `b1ac0a1` — `Add borderless Win32 window using CsWin32`.

Files: `Program.cs`, `NativeMethods.txt`, `ScratchGround.csproj`, `.gitignore`.

Validation: `dotnet build` passed without warnings after the intentional project-wide `CA1416` suppression. The user accepted this as the working initial checkpoint; no agent-run desktop interaction test was recorded.

Important details for resuming:

- The DPI constant is on `Windows.Win32.UI.HiDpi.DPI_AWARENESS_CONTEXT`, not `PInvoke`.
- `HTCAPTION` requires an explicit `nint` conversion when constructing `LRESULT` with the installed bindings.
- A class background brush supplies the current background; no custom renderer exists.
- Initial position/size are hardcoded physical pixels. DPI awareness is enabled, but DPI-aware sizing/layout and `WM_DPICHANGED` are not implemented.
- Every point is a drag region. There is no normal interactive client region or edge resizing yet.
- The application still uses `OutputType=Exe` for visible startup errors.

## 2. Window roles and placement — NEXT

Question: What does it take for the application to own where its windows go and how they behave, without Windows' resize/maximize/snap behavior?

Direction (agreed with the user): the target windows are a status bar and a dock. They are sized from presets relative to a monitor, not by the user, and must not snap or maximize. We do not use `WS_THICKFRAME`, `WM_NCCALCSIZE` frame tricks, or DWM frame extension. Placement is computed by us; any drag or resize is implemented explicitly (pointer capture, our own hit regions, clamping/preset snapping) and only on windows that need it. Later floating widgets will implement their own docking behavior.

The prototype has three window roles:

| Role | Placement | Notes |
| --- | --- | --- |
| Test window | Centered on the target monitor; a basic rectangle | General-purpose window for trying features. Drag region is introduced later when needed. |
| Status bar | Top edge, full monitor width minus left/right padding, small top margin (floating look) | Not draggable. The window itself is not activated by clicks; elements inside may later be clickable. A tray icon provides a Close command for now. |
| Dock | Bottom edge, margin off the bottom; `Large` preset is 2/3 of monitor width and about half of monitor height | Not draggable. Optional resizing is a later experiment. A tray icon provides a Close command for now. |

Agreed behavior:

- Target monitor defaults to the monitor containing the cursor.
- Status bar and dock are hidden from the taskbar and Alt+Tab by default. A setting enables them. Startup reads the setting; changing it at runtime sends a message to the windows.
- Status bar and dock are topmost.
- Because the status bar and dock do not accept activation or clicks, each gets a tray icon (`Shell_NotifyIcon`) whose menu has only a Close command for now. This also replaces Alt+F4 as the way to close them.
- Not an AppBar: no screen space is reserved. AppBar registration is a possible later app-level setting.
- Sizes and margins are logical units resolved to physical pixels with the target monitor's DPI.

Work in small slices:

0. **Visual rect vs window rect.** Because shadows extend past an element, the window must be larger than the visible shape. Keep the visual rect (what the presets describe) separate from the window rect (visual rect plus a transparent shadow margin), and let the margin pass clicks through. Settle this once the stage 3 spike shows how much margin is needed.
1. **Placement math and the test window.** Resolve a placement for the cursor's monitor: bounds, work area, DPI, logical-to-physical conversion. Create the test window centered via that math. Unit-test the pure rect calculation.
2. **Status bar window.** Add role styles (tool-window, no-activate, topmost) and the top-edge preset. Introduce a small native-window owner when a second window makes it necessary.
3. **Dock window.** Add the bottom-edge `Large` preset using the same placement code.
3b. **Tray icons.** A tray icon per window with a Close-only context menu. Needs a hidden message target or the window itself for the callback message, `TaskbarCreated` handling after Explorer restarts, and removal of the icon on shutdown.
4. **Settings and runtime messages.** Taskbar/Alt+Tab presence, read at startup and changed at runtime via a custom message.
5. **Re-placement triggers.** Handle `WM_DPICHANGED` (ignoring the suggested rect), `WM_DISPLAYCHANGE`, and work-area changes.
6. **Optional interaction.** Own drag region for the test window; optional manual resize with capture and cursor handling for the dock.

Acceptance checks:

- [ ] Each window is placed on the cursor's monitor at its preset position/size, and looks correct at the monitor's DPI.
- [ ] The windows cannot be maximized, snapped, or resized by Windows. Resizing is only possible where we implement it.
- [ ] The status bar and dock are absent from the taskbar/Alt+Tab by default; the setting enables presence, at startup and at runtime.
- [ ] Clicking the status bar does not steal focus from the active application.
- [ ] Each of the status bar and dock has a tray icon with a working Close command, and the icon is removed on exit and restored if Explorer restarts.
- [ ] Placement works on monitors left of/above the primary monitor (signed coordinates).
- [ ] DPI/display changes re-place windows without wrong sizes.
- [ ] Pure placement math has tests. Build passes; manual checks and unavailable monitor configurations are recorded.

Do not add a renderer, layout library, or AppBar registration in this stage unless separately agreed. Windows may be painted with solid colors to make placement visible. The test window closes with Alt+F4; the no-activate windows close from their tray icons.

## 3. Composition presentation and first drawing — SPIKE COMPLETE

Question: What is the smallest reliable path to anti-aliased, transparent, multi-surface windows, drawn with Direct2D and presented through DirectComposition?

Why this moved ahead of an HWND render target: an HWND render target presents an opaque window, so anti-aliased rounded floating windows with shadows need an alpha-capable presentation path. The retained node tree (state, z-order, hit-testing, events) is independent of this choice. Presentation affects surface granularity, damage tracking, animation ownership, and hit-testing.

Decisions (agreed with the user):

- Use DirectComposition (plain COM) through CsWin32, not `Windows.UI.Composition`: the WinRT route needs a projection of the Windows SDK, a `DispatcherQueue`, and extra interop. Revisit in stage 8.
- Vortice is not the first reach. It is a possible later convenience wrapper if raw COM becomes too painful. Check packages with the user before installing.
- Do not build throwaway rounding with DWM corner preference or `SetWindowRgn`. Rounding is drawn into an alpha surface or applied as a visual clip; the spike decides.
- Content visuals each hold one swap chain or composition surface. Several visuals per window are the intended design (for example a base and two overlays, plus separate shadow visuals).
- Visuals change only from input (hover, click, summon, dismiss), not continuously. Frames are scheduled only while animating.

Spike (code in `CompositionSpike.cs`, separate from the test window, started with `dotnet run -- composition`). Slices:

- 3a. Bring-up: BGRA Direct3D 11 device, DXGI device, Direct2D device and context, DirectComposition device and window target, `WS_EX_NOREDIRECTIONBITMAP` window, one visual with a composition surface. Draw an anti-aliased rounded rectangle with transparent surroundings. Check alpha, DPI scaling, shutdown.
- 3b. Multiple visuals: a base and two overlays with their own offset, z-order, and opacity.
- 3c. Partial update: `BeginDraw` with an update rectangle; confirm the rest of the surface keeps its contents. Note resize and device-loss behavior.
- 3d. Rounding: drawn rounding vs rounded visual clip; anti-aliasing quality, and whether the clip applies before or after the transform.
- 3e. Animation driven from our own elapsed-time math: bounce (translation with overshoot), non-uniform scale squish, and translate plus scale plus fade combined. Check corner and bitmap quality under scaling, and that frames stop when the animation ends.
- 3f. Shadow as a separate visual: Direct2D `Shadow` effect vs a pre-rendered nine-slice bitmap; compare quality and cost.
- 3g. Input over transparent margins and visuals outside the window. Agreed design principle: at rest the window and visuals are rigid and aligned; animation is the exception. Elements can be flagged as hit-testable-while-animating. For large movement (fly in/out) the hit region is not chased during the animation; for in-place effects (enlarge, shake) the hit region stays on the resting bounds, so input and visual align by design. A visual tree is clipped to its HWND's rectangle, so overshoot needs a larger window, and the larger window must not block clicks on apps beneath. Test, in order: `HTTRANSPARENT` (documented to pass through only to windows on the same thread, so expected to fail for other apps), `SetWindowRgn` over the interactive area (also clips drawing; not synchronized with `Commit`), toggling `WS_EX_LAYERED | WS_EX_TRANSPARENT` while tracking the cursor ourselves, and a tight-at-rest window that grows to the animation envelope only while animating (measure whether resizing the window and committing visual offsets causes a one-frame jump).
- 3h. Findings: record the surface type (swap chain vs composition surface), rounding method, shadow method, margin sizes, and limits, in this file. Done: see "Spike findings" below.

Then the first drawing path for the window roles:

- Draw a background, rectangle, rounded rectangle, and line using Direct2D into the chosen surface type.
- Resize surfaces on size changes, keep logical drawing size and DPI synchronized, and handle zero-sized windows.
- Define device-loss recreation and native resource disposal; shutdown releases owned resources.

Acceptance: the spike windows are transparent with anti-aliased shapes, multiple visuals composite correctly, animations run smoothly and go idle, and each slice's finding is recorded. Mark checks unverified where the agent could not observe them (the desktop is user-verified). Record how device loss was exercised, or mark it unverified.

Spike result: the first four acceptance points are met and user-verified at 150% DPI (see the slice records and the findings below). Device loss was not exercised: unverified. The drawing path for the window roles (surface resize, device-loss recreation, native resource disposal for several windows) is not built yet.

### Spike findings (slice 3h)

**Decisions the spike supports**

- Presentation: DirectComposition through CsWin32 (no Vortice, no `Windows.UI.Composition`) on a `WS_EX_NOREDIRECTIONBITMAP` window. Content is premultiplied-alpha composition surfaces (`IDCompositionSurface`) drawn by Direct2D, one per visual. Several visuals per window each have their own offset, z-order, opacity, and scale. Everything CsWin32 generated works as marshalled COM (failures throw; release with `Marshal.FinalReleaseComObject`).
- Surface type: composition surface, not swap chain. It supports updating a rectangle while the rest keeps its pixels, which suits a retained node tree. The first update must cover the whole surface; the update rectangle's previous contents are undefined, so every pixel in it must be written; the returned offset need not equal the rectangle's origin, so drawing is translated by it. The surface has a fixed size, so resizing means a new surface.
- Rounding: drawn into the surface (anti-aliased, stretches with the content under squish). A rounded visual clip also works and keeps a constant radius, but its edge looked stair-stepped in the screenshots (agent reading, not confirmed by the user), so it is an option, not the default.
- Shadows: a separate visual behind the element, sharing its offset, opacity, and scale. The nine-slice method (blur a small tile once, stretch nine regions) is the default for rounded rectangles: about 0.02-0.08 ms to re-render versus about 0.2-0.5 ms for the Direct2D Shadow effect (CPU submit time, not GPU). The effect remains for arbitrary silhouettes. The shadow surface is the element plus a margin of three standard deviations (30 logical units at sigma 10), shifted down 8 units.
- Animation: values computed on the CPU from elapsed time and pushed to visual properties (not compositor-run animation). The resting layout is separate from the presentation (offset, scale, opacity) applied on top. Frames are produced only while animating: the loop uses `PeekMessage`, a `Tick`, and `DwmFlush`, and returns to blocking `GetMessage` when the transition ends. Observed about 16 ms per frame with no spikes, and idle between transitions. Compositor-run animation is a stage 8 comparison.
- Input: hit-test against the current on-screen bounds (resting plus presentation), topmost first, so input follows what is visible. Over a transparent margin: `HTTRANSPARENT` does not reach other apps; `SetWindowRgn` works but also clips drawing; `WS_EX_LAYERED | WS_EX_TRANSPARENT` toggling works with a DirectComposition window and is precise; a window that is tight at rest and grows to the animation envelope works without a visible jump. A two-window design also works with no polling: a fully click-through visual window plus an invisible, non-activating input window shaped to the interactive area (clicks pass through the margin, are blocked over the shape, and hover is reported).

**Decision (user): clicks pass through the shadow margin at rest.** A window that shows a shadow must therefore be click-through over it. The 30 ms click-through poll costs idle wakeups, so it is only acceptable where input is actually needed. Correction (user): the bar itself must block clicks (a click on the bar must not reach the app underneath, even if the bar does nothing); only the shadow margin passes through. So the bar cannot be fully click-through. Options: the polled toggle (tested, costs idle wakeups) or a separate empty input window shaped with `SetWindowRgn` to the bar's rounded rectangle, with the visual window fully click-through. The second is untested: it should need no polling, work across processes, and also give hover messages, at the cost of a second window per bar; z-order between the two should not matter for input because hit-testing skips a click-through window. Test the input-window approach in the spike before building the status bar on it. The user confirmed that the hover question is about summoning a hidden bar by moving to the screen edge: while the bar is hidden there is nothing to hover, so a thin invisible strip window along the edge is needed in that state (to be built and tested later); while the bar is visible, its own input window handles hover. The user also confirmed that shared graphics devices are fine for these test windows because the real applications will be separate projects. The window that grows during an animation (mode 5) still applies for overshoot.

**Pitfalls found**

- Direct2D context DPI: `SetTarget` does not change it and the bitmap DPI is not used for drawing. Call `SetDpi(dpi, dpi)` every time a target is set, or logical-unit drawing lands as raw pixels. This silently broke partial updates, which draw outside the update rectangle and are then ignored.
- Visual diagnosis: a hands-off timed sequence is more reliable than pressing keys; pressing a key between steps can overwrite what you are trying to see.
- Scale about the center is a pixel-space property of the transform, and a clip that should follow a scaled visual must be updated by us. Clip and scale are on separate visuals (container and child) to avoid depending on their order on one visual, which was not tested.
- CsWin32 details: `POINT` is `System.Drawing.Point`; `D2D1CreateDevice` takes `D2D1_CREATION_PROPERTIES?` (pass `default`); `DCompositionCreateDevice2` returns `object` to cast; `GetWindowLongPtr`/`SetWindowLongPtr` are not generated for this target (the extended style fits in 32 bits, so `GetWindowLong`/`SetWindowLong` are used); the generated interfaces are `ComImport` marshalled interfaces.
- Workflow: a running GUI locks `ScratchGround.exe`; close it before `dotnet run` or `dotnet build`.
- **Partial updates can come back one pixel apart, and text rendering can notice (found in stage 5).** `IDCompositionSurface::BeginDraw` with an update rectangle returns an offset into the texture. We always translated drawing by `offset - rectangle origin`, which is correct, but in the dock's text field the offset alternated between updates of the same rectangle: (0, 0) then (1, 1) (DirectComposition double-buffers updates one pixel apart; its contract allows it, and the first update is not the only one that matters). A translation of 1 pixel is `1 * 96/dpi` logical units (0.6666667 at 144 DPI), which Direct2D scales by 1.5 to 1.0000001, not exactly 1, while the other parity is exactly 0. Direct2D snaps text vertically by default, and the text then sat one pixel higher or lower depending on the parity of the last update that painted it. It looked like the text jumping when the caret blinked, when the focus changed, or after "a few clicks" (a click usually redraws twice and ends on the same parity; an odd count shows the other one). It was diagnosed by measuring the user's screen recording frame by frame (text rows differed by exactly 1 pixel with the border and the left edge unchanged) and then with a trace that reports when the offset delta changes (`GraphicsDevices.Trace`).
- What fixed it, and why each part is there: (1) text origins are aligned to whole device pixels and the first line's baseline is aligned too (`PixelSnap.Align`, `PixelSnap.AlignBaseline`, in `TextService.Draw`), because Direct2D snaps the baseline, and an odd whole-DIP baseline at 150% is exactly half a pixel, a tie that float noise breaks either way; (2) `D2D1_DRAW_TEXT_OPTIONS_NO_SNAP` so Direct2D does not snap the text itself (the baseline is already on a pixel, so nothing is lost); (3) the caret is a separate visual (`PanelOverlay`) so a blink redraws nothing. Origin-only snapping was not enough on its own. The user reported no movement after (1) to (3), but that session's log contained no offset change at all (the offset stayed (0, 0)), so it did not exercise the alternating case; the condition seems to depend on timing (rapid successive updates). Keep the trace, and re-test by clicking quickly until `CHANGED` lines appear.
- General rule for the real application: anything that depends on sub-pixel position (text snapping, thin lines, hairline borders) can differ between two updates of a composition surface that are numerically the same, because the surface may hand back a different offset each time and the translation is not exactly integral in logical units. Align such content to whole device pixels in device space before drawing, and treat partial-update output as something to compare across consecutive updates, not just to look at once. Prefer a separate visual for anything that changes often and sits on top of text (a caret, a hover highlight).

**Not tested (limits)**

- Device loss and recreation; surface resize; window resize; `WM_DPICHANGED` and mixed-DPI monitors; monitors left of or above the primary (negative coordinates); more than one window and shared devices; text (DirectWrite); compositor-run animation; interrupting or reversing an animation; hit-testing for rounded shapes or rotated transforms; GPU timings and memory per surface; whether nine-slice seams exist (not specifically confirmed); a clip and a transform on the same visual; accessibility.
- Platform: DirectComposition needs Windows 8 or later and the per-monitor DPI API needs Windows 10 1703 or later. The Windows version tested was not recorded.

**Conclusion:** keep this path. Defer `Windows.UI.Composition` and Vortice. Next: resume stage 2 with the status bar and dock on this foundation (a small native-window owner that creates the device chain and visual tree, with the shared-device question decided as the second window appears), add the tray icons, and build the proper drawing path (resize, device loss, disposal).

## 4. First interactive element

Question: What is required for one drawn element to behave like a control?

- Reserve client space outside the drag region and draw one button-like element.
- Handle pointer move/leave, button down/up, and pointer capture.
- Implement bounds-based hit-testing and hover/pressed/activation states.
- Define activation semantics: dragging out and releasing should not activate; loss of capture should cancel the press.
- Request redraw only when visible state changes.

Acceptance: the element changes appearance, activates predictably, and never moves the window accidentally. Releasing outside the window cannot leave it stuck pressed. Add focused tests for pure hit-test/state logic where useful.

## 5. Text and a minimal drawing vocabulary

Question: What data should layout/application code provide without knowing Direct2D?

- Add DirectWrite text drawing and measurement, including DPI changes and text-format/layout ownership.
- Label the interactive element; demonstrate clipping and at least one long/non-ASCII string.
- Introduce only the drawing commands currently needed: fills, strokes, rounded rectangles, text, and clipping/transforms as required.
- Keep native handles and Direct2D resources inside the backend. Avoid designing for several unimplemented renderers.
- Clarify that portable command data does not automatically imply identical text metrics across future backends.

Acceptance: the demo produces commands consumed by the renderer; text measurement and drawing agree sufficiently for the demo; resource reuse and cleanup are explicit. Editable text was originally excluded, but the user approved incremental editing experiments (see handoffs). IME, shaping-engine replacement, and rich text remain outside this slice.

## 6. Layout experiment

Question: Does Clay or a compatible implementation fit this element model?

Agreed direction:

- Own a scoped C# authoring API: `using (ui.OpenElement("id", new() { ... })) { ... }`. Configuration is supplied before children; scope disposal restores the previous parent, including exception unwinding.
- Compose generic elements from independent aspects/capabilities, not a reusable widget class catalogue. Application functions can compose bespoke buttons, labels, and editors.
- Keep our builder, managed descriptions, state, aspects, and drawing commands independent of a layout binding. The pipeline is our description -> layout-only adapter -> resting geometry -> resolved aspects/presentation -> our drawing commands.
- Clay, if selected, gets hierarchy, sizing, padding, gap, alignment, and text measurement. Arbitrary paint/input aspects stay in managed data; do not force them through Clay userData. Layout-affecting aspects must expose measurement consequences.
- User approved a narrow `clay-cs` (https://github.com/Orcolom/clay-cs/) trial. Installed NuGet `Orcolom.Clay_cs` 0.4.0, matching source version metadata; dependency CommunityToolkit.HighPerformance 8.1.0, supplied win-x64 native runtime asset, zlib-style source license. Published NuGet versions were verified as 0.3.0, 0.3.1, 0.4.0. Native geometry integration tests pass against the packaged DLL, not just source signatures; this is not independent verification of every exported ABI or the DLL's embedded Clay revision. Its explicit open/configure/close functions and `GetElementData` allow our own API and geometry-only use. Final adoption remains contingent on visual checks and eventual text-wrapping/lifecycle evaluation. Owning a native binding and porting Clay into managed code are different scopes.
- First slice: a pure, tested scoped description builder. Then make the backend decision and introduce a separate dock-shaped experimental window, reusing existing windowing, graphics, text, and animation. Keep the dock and status bar as references.
- First visual target: nested containers, padding/gaps, background and text, then border; vary available width, label lengths, and child order rather than reproducing fixed coordinates. Width changes are application-controlled, not native resize edges. Add stable input/state, editors, animation, and the status-bar role in later small slices.
- Before editor reflow, split geometry updates from `TextField.Layout`'s current selection/focus/scroll reset. Never call that reset on every description rebuild.
- Stable identities are independent of display labels/indices; anonymous layout-only nodes need not retain identity. Do not build a retained widget framework or generic multi-backend infrastructure in advance.

Scheduling stays event-driven. `FloatingWindows.RunLoop` blocks in `GetMessage` when settled; while animating it drains messages, ticks elapsed-time animation, then waits in `DwmFlush` (Sleep(8) fallback). Retained panel transforms/opacity and caret visuals can update without repainting text; dots repaint their region. Some input handlers redraw synchronously under a dirty clip, not through a coalesced render queue or full element-level culling. Immediate-mode authoring can rebuild on invalidation rather than every refresh. Future refinements may separate layout/paint/presentation dirtiness and coalesce updates; precise multi-monitor pacing/message-aware frame waiting is not implemented.

- Evaluate a concrete .NET binding/implementation for maintenance, licensing, native deployment, and text-measurement integration. Record the choice before adding it.
- Lay out a small panel with nested elements, padding, spacing, and text.
- Translate layout output into the existing drawing vocabulary.
- Use stable element identities and maintain resting geometry independently of animated transforms.
- Recalculate layout on relevant size, DPI, content, or state changes.

Acceptance: resizing rearranges elements without hand-positioning each one; interaction uses the resulting geometry; layout code does not need Direct2D types. Add tests for command/geometry translation where practical.

## 7. Animation and frame scheduling

Question: How do presentation transforms change without destabilizing layout or input?

- Define small per-element presentation state: translation, scale, opacity, and transform origin as needed.
- Implement elapsed-time-based summon/dismiss animation with easing, including stretch/squish.
- Keep resting layout unchanged while presentation animates; define interruption/reversal and dismissal lifetime.
- Schedule frames only while necessary, using an appropriate timing mechanism rather than an unrestricted spin loop.
- Map hit-tests through presentation transforms and clipping, including safe behavior for non-invertible transforms.

Acceptance: the demo animates independently of layout, input follows visible geometry, interrupted animation is well-defined, and the application returns to an idle state when animations stop. Test animation/transform math separately from native rendering.

## 8. Compositor-driven animation and alternatives

Question: Does compositor-run animation, or another API, offer useful benefits over the CPU-driven approach from stages 3 and 7?

- Compare DirectComposition animation curves (piecewise cubic segments sampled from our easing) with CPU-driven per-frame updates for smoothness, complexity, and thread-stall behavior.
- Decide how input geometry stays synchronized with compositor-run animation. DirectComposition cannot report an animation's current value, so keep animation definitions as data we can also evaluate for hit-testing.
- Evaluate `Windows.UI.Composition` (spring and expression animations, implicit animation, shadows). Check a scoped C#/WinRT projection (`CsWinRTIncludes`) and the `DispatcherQueue` and desktop interop requirements before adding it.
- Evaluate backdrop blur (blur of what is behind the window) separately from blur of our own content. Check the Windows 11 system backdrop and its limits.
- Evaluate a Vortice migration if the raw COM code has become costly.
- Record differences in complexity, quality, and observed behavior. Keep conclusions proportional to what was measured.

Acceptance: there is a reasoned decision to keep, defer, or reject each alternative, with ownership and device-recovery responsibilities documented. Skia remains an optional later comparison, not an automatic extra backend.

## 9. Integration and findings

- Combine the chosen paths into a small panel with text, interactive elements, layout, and summon/dismiss animation.
- Recheck resize, DPI, monitor transitions, shutdown, and transformed hit-testing together.
- Add basic keyboard focus/activation if needed for a useful demo; identify remaining text input, IME, accessibility/UI Automation, and navigation work explicitly.
- Record observed performance and idle behavior without treating anecdotal results as benchmarks.
- Update the README with architecture, requirements, controls, limitations, and lessons learned.
- Decide with the user whether to continue toward toolkit features or finish the experiment.

Acceptance: the end-to-end demonstration meets the original visual goals to the agreed experimental depth, with clear boundaries between what works and what is not production-ready.

## Decisions and non-goals

Established:

- Own Win32 windowing; use CsWin32 for generated bindings, not manual extern declarations.
- Presentation is DirectComposition via CsWin32 with an alpha-capable, multi-visual design. Vortice is a possible later wrapper. `Windows.UI.Composition` is deferred to stage 8.
- Do not use Windows resize/maximize/snap behavior. The first window roles are a test window, a status bar, and a dock, with preset, monitor-relative placement (see stage 2).
- No AppBar registration for now.
- Avoid Silk.NET and conventional UI frameworks for this experiment.
- Prefer custom appearance without needlessly discarding native window behavior.
- Suppress `CA1416` as requested; still document actual OS requirements.
- Keep each checkpoint small enough to explain, manually exercise, and commit separately when authorized.

Renderer decision (user agreed after discussion): keep Direct2D with DirectWrite behind an imgui-style command-list boundary, for a Windows-only, single-executable, performant app. Reasons: no extra native dependency, native DirectComposition surface interop (which Skia lacks on Windows, as far as is known; SkiaSharp's current D3D support was not verified), and the Windows text stack. Skia remains the choice only if custom shaders, heavy vector scenes, SVG/Lottie, or cross-platform are wanted later. Consequences to plan for: text measurement must come from the same DirectWrite layout that draws (a measurement service behind the command list, with layouts cached by text, font, size, and width); production code must cache brushes, geometries, and layouts (the spike creates a brush per fill); for production interop prefer CsWin32 without marshalling or Vortice over `ComImport` marshalling (per-call overhead, not Native AOT compatible), to be re-evaluated in the real application; Direct2D draws greyscale (not ClearType) text on premultiplied-alpha surfaces, and text is a stretched bitmap while a visual is scaled during an animation.

Editable text (stage 5 and later): DirectWrite supplies shaping, layout, and hit-testing, but not an editor. To build: the buffer, caret, selection, grapheme-aware navigation, undo/redo, clipboard, scrolling, a caret blink timer that runs only while focused, optional spell check. A separate layer is needed: keyboard focus (the bar and dock are non-activating, so the editing window must take focus, owned by the input window), IME (basic IME messages first, Text Services Framework later), and accessibility (UI Automation). Planned order: read-only text and measurement, single-line editing, multi-line with selection/undo/clipboard, then IME and accessibility.

Not yet decided:

- Whether the Direct2D/DirectWrite bindings come from CsWin32 alone or Vortice (CsWin32 is tried first).
- Layout library/binding.
- Surface type per visual (swap chain or composition surface), rounding method, shadow method, and visual granularity (stage 3 spike).
- Whether a second renderer is useful enough to build.

Not required up front: cross-platform support, a general-purpose widget library, editable text, complete accessibility, docking, multiple windows, installers, or a packaged release. These are real responsibilities for production GUI software, not prerequisites for the first experiments.

## New-thread handoff

Suggested starting prompt:

> Read AGENTS.md, README.md, PLAN.md, and scratch.md, then inspect the current source and Git status. We are learning to build a Windows .NET GUI from scratch together. Start with the next incomplete checkpoint, propose the smallest useful slice and its acceptance checks, and explain it before implementation. Do not implement later stages or commit without asking.

At each handoff, append/update a short checkpoint entry below. Only mark a stage complete after recording its acceptance results; distinguish build success from manual verification.

### Handoff record: floating elements (for Passenger Scratch overlays; desktop validation pending)

- `ElementOptions.Floating` (`ElementFloating` in `Authoring/Elements.cs`: attach to the parent or the root, element and parent anchor points, offset, z-index, whether it captures the pointer) maps to Clay's `Clay_FloatingElementConfig` in `ClayLayoutAdapter.Prepare`. A floating subtree takes no flow space and is placed by Clay.
- Paint order: `ClayLayoutAdapter.InPaintOrder` lifts floating subtrees out of tree order and visits them after everything in flow, in ascending z-index (ties keep tree order; one floating inside another comes in the next round). Both the frame's commands and its `Elements` follow that order, so `ElementFrame.HitTest` and `ResolveCursor` (last first) find floating elements on top.
- `ElementFrame.HitTest`/`ResolveCursor`: a floating element with `CapturesPointer` covering the point stops the search, so what lies beneath is not targeted even where the floating element itself has no interaction.
- Tests: `FloatingLayoutTests.cs` (anchored placement, no flow space, paint/element order, capture vs passthrough hit-testing). Not run: the test project needs the Starling submodule and Windows; `ScratchGround.Ui` builds (with `EnableWindowsTargeting`, from Linux).
- Limits: no clip to the attached parent, no attach-to-element-by-id, no animated presentation for floating elements beyond what the frame already supports.

### Handoff record: stage 7 slice 2, layout surface summon/dismiss (desktop validation pending)

- `SurfaceTransition.cs` maps one elapsed-time scalar to the surface's full `Presentation`, transitioning over 0.3 seconds with `OutCubic` easing between rest and a hidden pose 24 DIPs down, scaled to 0.94, and transparent. Same-target requests do not restart; reversals begin at the currently sampled presentation. The surface state is independent of Add's `ElementTranslation`.
- `LayoutExperiment.cs` registers Ctrl+Alt+Space with the existing `GlobalHotKey`, shares the active-only `FloatingWindows.RunLoop` with Add motion, and commits composition presentation changes without re-rendering content for surface-only frames. Dismissal retains application and composition state, hides the visual HWND only at the hidden endpoint, and snaps any still-running Add motion to its target. Summoning shows that same retained panel.
- Input is destroyed and pointer/capture state reset at each surface-transition start, including reversals. It remains disabled during both directions and is recreated with a stationary-pointer refresh only after visible rest. This intentionally avoids transformed hit-testing; ordinary Add motion remains local and interactive once the surface is visible.
- `FloatingPanel.cs` adds `Hide()` without releasing its composition tree. `SurfaceTransitionTests.cs` covers endpoint/policy, reversal continuity, repeated target requests, delayed/backwards time, invalid time, and independence from Add.
- Validation: `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; focused surface/translation/pointer tests passed 24/24; the full solution suite passed 893/893. No GUI was launched, so appearance, input timing/focus, shadow clipping, and actual frame pacing remain unverified. The Rider reformatter did not respond; source was manually reviewed.
- Manual checklist awaiting the user: start `dotnet run --project ScratchGround -- layout`; rapidly toggle Ctrl+Alt+Space both ways, check for positional jumps and no input during motion, verify an in-flight press is cancelled, then confirm hover/input returns only at visible rest and check whether keyboard focus is restored there (click the panel if needed). Try Add's `A` during summon/dismiss, hidden idle and tray close, shadow clipping, another DPI, and the previous Add `T`/moving Add-Reset/cancellation checks. Global-hotkey registration failure is reported rather than falling back to a keyboard hook.
- Limits/next: whole-surface motion uses existing CPU-updated composition properties and `DwmFlush` pacing; it is not compositor-run animation or evidence the earlier lag is solved. No transformed hit-testing or velocity continuity was added. Await desktop results before selecting another slice; no commit was made.

### Handoff record: stage 7 slice 1, reusable scalar motion and active-only Add frames (desktop validation pending)

- `ScalarTransition.cs` provides configurable elapsed-time interpolation/easing, retargeting from the current sample, exact completion, same-target no-restart behavior, snap, finite-input validation, and backwards-time rejection while active. `ElementTranslation.cs` delegates to it while preserving its existing API and 0.3-second `Easing.OutCubic` behavior.
- `LayoutExperiment.cs` now uses `FloatingWindows.RunLoop` with `addTranslation.IsRunning` as its active-frame predicate. It no longer creates a 16 ms input timer; drawing, hit-testing, and stationary-pointer refresh remain aligned to the same presented frame. Full-panel redraw is retained.
- `ScalarTransitionTests.cs` covers configuration/easing, independent overlap, rapid retargets, exact endpoints, repeated/delayed samples, same-target requests, snap, invalid inputs, and backwards active time. The existing `ElementTranslationTests.cs` continues to cover presented geometry and pointer behavior.
- Validation: focused scalar/translation tests passed 17/17; `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx` passed all 886 tests; `git diff --check` passed. No GUI was launched.
- Still awaiting user-run checks: `dotnet run --project ScratchGround -- layout`; rapidly reverse `A`, snap with `T` mid-flight, check stationary-pointer hover, Add/Reset release ownership while moving, lifecycle cancellation, idle behavior, and another DPI if available.
- Limits/next: this uses the existing `DwmFlush`-paced path, not a precise per-monitor scheduler; full-panel redraw remains, and retargeting preserves position but not velocity. After desktop feedback, decide whether to build a separate whole-surface summon/dismiss slice; do not infer that the lag is resolved.

### Handoff record: stage 6 slice 11, retargetable Add translation animation (implemented; basic behavior user-reported working, motion looks laggy, detailed checks pending)

- `ElementTranslation.cs` is a pure scalar state object with a 0.3-second `Easing.OutCubic` transition, elapsed-time sampling, smooth retargeting from the current value, exact endpoint completion, and immediate snap/cancellation. It validates finite values and non-negative finite times. State stays application-owned; this is not an animation widget or shared engine.
- `LayoutExperiment.cs` adds `A` to animate Add between 0 and 48 DIPs and keeps `T` as an instant snap to the opposite endpoint. It derives every presented frame from the unmodified Clay resting frame, uses the same translated bounds for drawing and hit-testing, and refreshes the current pointer hit during motion. The existing input-window timer runs at 16 ms only while the transition is active; completion, `T`, relayout, recreation, deactivation, and shutdown stop it. Retargeting mid-flight starts from the sampled current position. Layout is rebuilt only when a pointer-state visual change requires it; otherwise ticks redraw the current presented frame directly.
- `ElementTranslationTests.cs` covers midpoint/exact completion, delayed and repeated sampling without drift, reversal without a positional jump, same-endpoint behavior, snap/idempotence, invalid values/times, moving hit geometry with immutable resting geometry, stationary-pointer hover, stable press ownership across moving frames, cross-target release cancellation, and cancellation on snap.
- Validation: `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; focused translation tests passed 10/10; the full solution suite passed 879/879 tests. The user reports the animation works functionally but looks laggy; detailed reversal, snap, moving hit-test/capture, lifecycle-cancellation, and DPI checks were not itemized. The agent did not launch the GUI.
- Commit: `17da7ee` — `Add CPU-driven element translation animation`.
- Remaining manual checks: run `dotnet run --project ScratchGround -- layout`; reverse `A` mid-flight without a jump, use `T` to snap, and leave the pointer stationary to check hover alignment. Press Add while it moves and release over its moved bounds (only Add may activate); release over Reset must activate neither. Confirm relayout keys, `W` recreation, deactivation, and shutdown stop motion and cancel any unfinished press; repeat at another DPI if available. The static translation's `T` check from slice 10 also remains pending.
- Limits/next: this intentionally uses a 16 ms Win32 input timer and full-panel CPU redraw, not vsync, a general frame scheduler, a compositor animation, or device-loss handling. Since the user reports laggy motion, first measure frame intervals and redraw cost; then consider display-paced CPU updates without changing the shared drawing/hit-testing frame. This does not complete stage 7 or stage 6.

### Handoff record: stage 6 slice 10, static Add presentation translation (implemented; desktop verification pending)

- `Drawing.cs` defines stable `DrawCommandSource` provenance; `ClayLayoutAdapter.cs` records the owner path for each emitted fill, text, and border command. `ElementFrame` carries this aligned metadata without changing existing command constructors.
- `ElementPresentation.TranslateSubtree` returns a new frame that translates a selected path and slash-delimited descendants while preserving the original resting frame, command paint order, stable identities, and viewport clip. It rejects missing paths, non-finite offsets/bounds, and frames without aligned command provenance. Existing `ElementFrame` hit-testing therefore uses the presented bounds when given the derived frame.
- `LayoutExperiment.cs` toggles a 48-DIP downward translation of Add with `T`. Rendering and pointer routing use the same presented frame; fit/layout validation stays on the unmodified Clay commands. The shared geometry-change path cancels an unfinished press and refreshes pointer state. This is static presentation only: it reserves no layout space and adds no animation or frame scheduler.
- `ElementPresentationTests.cs` covers fill/text/border movement, immutable resting geometry and siblings, parent/subtree selection, slash-boundary matching, fractional/signed offsets, finite-value rejection, viewport clipping and paint-order hit-testing, pixel conversion at 96/120/144/192 DPI, and pointer capture/cancellation across presentation frames.
- Validation: `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; focused presentation tests passed 12/12; `dotnet test ScratchGround.slnx` passed all 869 tests. The GUI was not launched by the agent.
- Commit: `68dff66` — `Add static element presentation translation`.
- Manual check awaiting the user: run `dotnet run --project ScratchGround -- layout`; press `T` and verify Add's fill, label, border, and hit target move down together, the old location no longer activates Add, independent Add/Reset behavior remains intact, cross-button release does not activate either button, and pressing `T` during a press cancels it. Repeat at another DPI if available.
- Next: obtain the desktop check before further animation/scheduling work. Translation does not reserve layout space or alter paint order/z-order; only the existing viewport clip applies. This checkpoint does not complete stage 6.

### Handoff record: stage 6 slice 9, independent Add/Reset interaction (user-accepted; committed)

- `LayoutExperiment.cs` composes Add and Reset directly in the header, with separate application-owned `ButtonModel`s, visuals, and action dispatch. Add increments the counter; Reset clears it. These are bespoke compositions, not widget classes.
- `LayoutPointerState.cs` maps stable `ElementFrame` paths to the models. The native input window owns Win32 capture; managed state remembers the original pressed path. Hover follows the current target independently, while release activates only the original owner when released over that same path. Capture loss, panel recreation, and key-driven relayout reset unfinished presses.
- Focused coverage exercises independent hover/press, Add-to-Reset and Reset-to-Add cancellation, drag-away-and-back across rebuilt frames, the Reset action's stable path, background/duplicate down, capture loss, and relayout reset. `LayoutInteractionTests` and `BorderAspectTests` also verify separate composition paint/border behavior and stable layout.
- Validation: `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; focused layout/interaction/border tests passed 74/74; `dotnet test ScratchGround.slnx` passed all 857 tests. The user tested the desktop slice and reports it works well. Individual checklist results and other DPI configurations were not itemized; no GUI was launched by the agent.
- Commit: `170709f` — `Add solution and two-target layout interaction`.
- Next small step proposal: add one static presentation translation to a composed element without changing its Clay resting bounds. Ensure drawing and hit-testing use the same translated geometry, and cover the pure mapping with focused tests; leave animation, frame scheduling, and broader layout changes for later. Broader widget abstractions, keyboard button activation, hierarchy clipping/scrolling, and editor reflow remain out of scope.

### Handoff record: stage 6 slice 8, constrained Fit-width wrapping (user-accepted)

- Acceptance: the user reports the result feels fantastic and authorized committing this checkpoint as `Add constrained Fit-width text wrapping`. This records general visual acceptance, not individual verification of every input/DPI edge case below. Precommit `dotnet build`, all 849 tests, and whitespace checks passed again.

- Committed accepted Grow wrapping as `b57e720` — `Add column Grow-width text wrapping`, after another passing build, all 783 tests, and whitespace checks. User reports it works well and authorized committing and continuing. No commits made for the new Fit slice; packages/backend/original dock/status bar unchanged.
- Defined narrow Fit semantics: prefer whole-text natural unwrapped width plus padding, shrink/wrap under the parent's available width. Existing Fixed/Grow-width column ancestry restriction applies to both Fit/Grow wrapped leaves; wrapped Fixed behavior is unchanged. No new max-width API or container sizing vocabulary: the parent supplies the constraint. Row/Fit-width ancestry remains unsupported, not implicitly guessed.
- `ClayLayoutAdapter.cs` reuses the existing Fit intrinsic-width helper (fixed measured-width child inside horizontally clipped Fit wrapper) and Grow's bounded two-pass machinery. Whole-label natural measurement seeds preferred width, native layout resolves Fit width, whole-paragraph shaped measurement runs outside native layout/NativeGate, and the final native pass applies measured natural height. Explicit height modes are unchanged. The final width check now covers both Fit/Grow deferred labels; no native text callbacks/fragment splitting/extra solver. Renamed preparation's deferred list to reflect both width modes. Single-line/Fixed-only trees stay one pass; trees with wrapped Fit/Grow use two.
- Fit-wrapped labels consume the shared 100 Fit-text clip budget alongside single-line Fit; Grow/Fixed consume none. Context resets reuse the same arena on each pass; existing element/depth limits remain. Preserve strictly positive wrapped content width: a natural zero-width Fit paragraph (including empty text) rejects explicitly; no fabricated minimum is silently introduced. Use explicit Fixed/Grow width for empty text until a zero-width policy is deliberately evaluated.
- `LayoutExperiment.cs`: G now cycles Grow → Fit → Fixed; R shows/hides paragraph as before, W/P change available width/spacing and L text length. Short Fit content should hug text instead of filling the panel; long content can reach the parent's width and rewrap. Header/button/footer and existing relayout press cancellation remain. `BuildDescription` adds the app-local fitWrapped option; generic authored ElementLayout/ElementText syntax is unchanged.
- Validation: `dotnet build` passed; focused `FitWrappedLayoutTests` passed all 66 cases; full suite passed all 849 tests; `git diff --check` passed. New tests cover natural/preferred and constrained widths, nested columns/padding/gaps, multiple paragraphs/sibling flow, all height modes, Unicode/newlines, fractional metrics, measurement errors/invalid metrics/recovery, unsupported ancestry, mixed Fit/Grow/Fixed and 100/101 clip bounds, snapshots/context isolation, and demo sizing cycles at minimum/normal viewports. Updated old rejection tests to keep Fit-parent rejection and verify row-oriented Fit leaf support (leaf direction is not ancestor direction). Read-only review found no concrete correctness/lifetime/context/capacity issues and reran the then-current 835-test suite; final suite after demo additions is 849 passing. Metrics are deterministic fakes, not real-font rendering.
- Manual checklist (general visual behavior accepted; edge cases not individually verified): `dotnet run -- layout`; R, G to Fit; short paragraph border hugs content; L long text and W/P change constraints/reflow, complete text remains inside border and following label remains below; repeated G cycles through Fixed and Grow; Add/B/count survive, press then G/R/L cancels without activation; another DPI if available; Escape/tray Close. No GUI launched by agent.
- Next recommendation (not implemented): two independent composed buttons (Add and Reset) to exercise multiple-target hover/press/capture routing by stable element path. Keep state application-owned; pressing one then releasing over the other must not activate the second, and relayout must still cancel. This advances the authoring/interaction experiment without automatically expanding row/Fit-parent negotiation, hierarchy clipping, editing, or a widget/state framework. Await user agreement before implementing.

### Handoff record: stage 6 slice 7, column Grow-width wrapping (user-accepted; committed as b57e720)

- Acceptance: the user reports this works well and authorized committing as `Add column Grow-width text wrapping`, then continuing. This is general acceptance, not separate evidence for every input/DPI checklist item below.

- User authorized the proposed Grow-first slice, with constrained wrapped Fit width deferred. Previous fixed-width checkpoint was committed as `d8ffbd4` — `Add fixed-width wrapped text layout`; working tree was clean before starting. No package/backend changes or commits made for this slice.
- `ClayLayoutAdapter.cs` supports wrapped Grow text only when every ancestor is a column with Fixed/Grow width (the implicit viewport qualifies). This conservative restriction avoids width/content cycles and row allocation decisions; it rejects unsupported ancestry and wrapped Fit width explicitly during preparation. Arbitrary sibling rows remain allowed when they are not ancestors of the wrapped leaf. Text remains leaf-only. Positive resolved content width after padding is required.
- Width-first integration: prepare existing single-line/Fixed text once, defer Grow-paragraph measurement, and run Clay with provisional zero text height plus padding. Copy managed geometry and restore native context/release NativeGate before shaped whole-string measurement. A second bounded pass replaces Fit text heights with measured height plus padding; explicit Fixed/Grow heights retain prior semantics. Verify every final Grow-paragraph width exactly equals its measured width; throw rather than silently use mismatched shaping. No native callbacks/strings, word splitting, speculative width guesses, iterative solver, or retained native pointers. Shaping/metric failures and disposal during measurement cannot lead to another native pass on a disposed arena.
- Only trees with Grow-wrapped leaves use two native passes; existing trees remain one pass. Both reuse/reset the existing owned arena. Extra layout and transient managed frame/command construction are accepted experiment costs, not a performance improvement; no continuous redraw/frame loop was introduced. Grow-wrapped leaves do not consume the 100 Fit-text clip budget; existing 511-authored-element limit remains.
- `LayoutExperiment.cs` retains R for tiles/paragraph, now defaulting the paragraph to Grow width. New G compares Grow/Fixed widths, W changes panel width (Fixed fallback still uses explicit 320/180 DIPs), L changes content, P changes surrounding spacing. Long text is extended to exercise reflow at available widths. G uses the existing press-cancel/rebuild path. Original dock/status bar remain untouched.
- Validation: `dotnet build` passed; 68 focused `GrowWrappedLayoutTests` passed; full suite passed all 783 tests; `git diff --check` passed. New tests cover changing viewport/Fixed-parent widths, nested columns/padding/gaps, multiple paragraphs, fractional metrics/widths, all height modes, whole Unicode/newline/empty strings, validation/measurement exceptions and recovery, unsupported ancestors/Fit, snapshots/context isolation, nested/cross-thread adapters during measurement (proving no NativeGate held), clip-budget isolation/mixed sizing, and demo variants including 240×300 compact layout. Updated one prior Fixed-only theory to retain Fit rejection while removing the now-supported Grow rejection. Read-only review found no actionable geometry/context/lifetime regressions and reran the then-current 760-test suite. Final full suite after demo coverage is 783, all passing. Tests use deterministic fake metrics, not real-font rendering.
- Manual checklist (general behavior user-accepted; specific edge cases not individually verified): `dotnet run -- layout`; R, L, W/P; paragraph fills parent inner width and rewraps, natural border height and following label track all lines without overlap; G compares prior Fixed-width mode and back; repeated R/G/W/L/P toggles; Add/B/count retention; press then G/R/L cancels with no accidental activation; alternate DPI if available; Escape/tray Close. No GUI launched by agent.
- Next: investigate constrained wrapped Fit width as a separate preferred-width/minimum-width decision. Do not infer row-based wrapping, Fit-width containers, hierarchy clipping, editor reflow, or full toolkit support from this slice.

### Handoff record: stage 6 slice 6, fixed-width wrapped text (visual appearance user-accepted; committed as d8ffbd4)

- Acceptance: the user supplied a screenshot and accepted the wrapped paragraph's appearance. It shows multiline Latin/Japanese/accented/emoji content within the border and the following label below. This is not individual verification of every toggle, input-cancellation, or DPI case below. User authorized committing this checkpoint as `Add fixed-width wrapped text layout`.
- Precommit validation repeated: `dotnet build`, all 716 tests, and `git diff --check` passed.

- Committed the user-accepted intrinsic Fit-sizing fix as `6b89f24` — `Fix intrinsic text sizing in Clay layouts`, after another successful build, all 664 tests, and whitespace checks. The user verified label/width changes and accepted documenting the 100-Fit-text constraint, not every earlier manual checklist item.
- Chose a narrow width-first checkpoint: wrapped text requires explicit Fixed outer width with positive content width after padding. DirectWrite measures the whole paragraph at that content width before native layout; Clay positions the measured box and siblings. Wrapped Fit/Grow width is explicitly rejected until a deliberate width-resolution/reflow evaluation. No new binding/native text callbacks, per-word string splitting, layout solver, or package changes.
- `Text.cs` adds `ITextLayoutMeasurer : ITextMeasurer` exposing the existing shaped Measure overload; `TextService.cs` implements it without changing DirectWrite behavior. Existing single-line measurers remain usable for single-line text; wrapped requests require the shaped interface. `ClayLayoutAdapter.cs` supports wrapped leaves, validates shape width and returned metrics before native layout, retains Fixed/Grow height semantics, and forwards Wrap to our existing TextBoxCommand. Fit height is measured paragraph height plus padding. Explicitly constrained heights clip vertical overflow through the existing backend. Wrapped Fixed leaves do not use the 100 Fit-text measurement clips; the 511-authored-element guard is unchanged. Text+children remains unsupported.
- `LayoutExperiment.cs`: R switches between original tiles and a bordered paragraph plus a following label, W changes the application's explicit requested paragraph width (320/180 DIPs, clamped to available panel inner width), L changes paragraph content, P changes surrounding spacing. The paragraph includes a newline and multilingual text. This is application-authored responsive width, not a claim of wrapped Grow support. The label immediately below tracks measured paragraph height; header/button/footer are retained. R cancels an unfinished press through the existing relayout path; event-driven scheduling and original dock/status bar are untouched.
- Validation: `dotnet build` passed; focused wrapped-layout suite passed all 52 cases; full suite passed all 716 tests; `git diff --check` passed. `ScratchGround.Tests/WrappedLayoutTests.cs` covers padding/fractional width, whole Unicode/newline/empty strings, changed widths moving siblings, natural parent height, explicit height modes, owned snapshots, invalid requests/metrics and measurement exceptions with recovery, unchanged single-line path, Fit-clip budget isolation, and 20 demo variants including minimum 240×300 compact geometry. Metrics are deterministic fakes, not proof of real-font line breaking/rendering. No GUI launched by agent.
- Manual checklist: `dotnet run -- layout`; R, then L/W/P; inspect complete lines, newline/multilingual rendering, border clearance, and following label below the paragraph; R back to unchanged tiles; Add/B/count still work; press then R cancels activation; Escape/tray Close; alternate DPI if available. Paragraph appearance and following-label placement are user-accepted; the remaining specific input/toggle/DPI checks are not individually verified.
- Next recommendation: evaluate wrapped Grow-width/natural-height reflow as a separate small slice, first proving that width resolution remains stable when measured heights change. General wrapping needs final content width before measuring height; do not silently substitute a guessed width or split text into native Clay words. Hierarchy clipping/scrolling, editor reflow, animation, and a state/widget framework remain out of scope.

### Handoff record: stage 6 slice 5, intrinsic Fit sizing (label/width changes user-verified; committed as 6b89f24)

- Acceptance: the user confirms the label and width change as expected, accepts the documented 100-Fit-text limit, and authorized committing this slice and continuing to wrapping. Other DPI/input checks below remain unverified.
- User authorized committing border and fixing intrinsic Fit propagation. Committed border slice as `6f9338c` — `Add independent inside-border aspect`, after `dotnet build`, all 644 tests, and whitespace checks passed. The Fit fix was subsequently committed as `6b89f24` after user acceptance. Windows x64 / package 0.4.0 unchanged.
- Reproduced the actual failure first with three failing cases in `ScratchGround.Tests/FitSizingTests.cs`: a 58-DIP natural parent collapsed to its 8-DIP padding (including when constrained), and nested padding produced width 20 instead of 74. This was not a Clay layout algorithm bug: the adapter represented intrinsic text width only as a maximum on an otherwise empty Grow box, so native Fit ancestors received no preferred width.
- Source investigation at the package repository commit `832dde5515fc732a6afd428966b0c63ccea2becd` / Clay submodule `c13feb2428f26d0e88d3d7d31ac0d5d2faa5fb4d` established that FIT(min,max) cannot separately seed preferred width and shrinkable minimum on an empty box. Native text always measures word fragments even with wrap NONE; using that for real labels would not preserve whole-label DirectWrite shaping. Did not adopt fabricated space-text metrics, native text callbacks, private context mutation, a custom native binary, or our own container layout.
- `ClayLayoutAdapter.cs` now emits a hidden fixed measured-width/zero-height child inside a horizontally clipped native Fit text wrapper. Native clipping excludes child minimum width while retaining its preferred width, so Clay computes Fit ancestors naturally and can still shrink the label for existing ellipsis drawing. Height measurement and authored Grow/Fixed behavior remain unchanged. Whole strings are measured once before native work and drawn by the existing backend. Internal IDs participate in collision checks but never appear in managed ElementFrame identity, commands, or hits.
- Explicit binding constraint: Clay 0.4.0 allocates 100 clip/scroll records and normal BeginLayout does not remove old records. Each pass preflights at most 100 Fit-text measurement clips; Grow/Fixed text consumes none. Existing 511-authored-element guard is counted separately from internal measurement boxes (at most 613 native nodes including viewport/native implicit root, below default native capacity 8192). This is a real new trial limit, not a claim of general unrestricted measured-leaf support.
- To avoid stale clip IDs on label removal/replacement, reinitialize the geometry-only context with `Clay.Initialize` in the same owned arena each Arrange, under NativeGate with its own context current; then restore the previous context in finally. The pinned native initializer reconstructs persistent/ephemeral arrays from the arena descriptor, and the binding replaces its same-address managed registry entry. No per-pass unmanaged arena allocation, native text callback/string cache, scroll-cleanup loop, or topology-history registry. Resetting native caches/state adds work and must be reconsidered if native stateful features or another Clay version are introduced; no performance improvement claimed. All interaction/count state remains managed.
- `LayoutExperiment.AddButton` removes explicit 80-DIP width and makes its label Fit too. L now changes Add/Add item as well as tiles; the button should fit the whole label plus padding and retain its right alignment. Existing press cancellation/reflow/capture behavior and B outline remain unchanged. The old nested-border ordering test removes its explicit 58-width workaround and now also validates natural Fit sizing.
- Validation: `dotnet build` passed; focused Fit/interaction/border subset passed all 67 cases; full suite passed all 664 tests; `git diff --check` passed. Added 3 minimal regression cases in `FitSizingTests.cs` and 17 edge cases in `FitSizingEdgeTests.cs`: rows/columns/padding/gaps, constrained shrink, fractional/zero metrics, remeasurement, whole Unicode strings, hidden-helper exclusion, context isolation/snapshots after disposal, repeated disjoint sets of 100 labels including empty/reversed passes, exact 100/101 limit and recovery, mixed Grow/Fixed text, and 511 authored elements plus hidden children. Updated existing button geometry assertions to content-based widths without weakening identity/input checks. One intermediate test-helper failure (paint-only frame has no interaction marker) was fixed by locating the named parent independently of interaction. Read-only review found no concrete lifetime/capacity issues and reran 39 sizing/native-layout cases successfully. No GUI launched.
- Manual checklist: `dotnet run -- layout`; Add should be narrower than the former fixed-width button, L changes it to Add item and back, padding remains stable and right edge aligned; B border-only/fill and hover/press borders track new bounds; click label/newly expanded region; press then L/P/W/B (cancel, no extra count); repeat toggles and alternate DPI if available; other labels still ellipsize within their bounds on narrow layouts; Escape/tray Close. Label/width changes are user-verified; the remaining specific input/DPI checks are not individually verified.
- Next: investigate text wrapping as its own measurement/layout decision. Preserve the public authoring/drawing boundary; do not infer that native Clip support in this private measurement bridge implements hierarchy clipping, scrolling, or a complete text engine.

### Handoff record: stage 6 slice 4, independent inside-border aspect (appearance/toggle user-verified; committed as 6f9338c)

- Acceptance update: the user supplied filled and outline-only screenshots and confirms the border is present and B fills/empties the interior. Record these visual/toggle checks as passed; do not infer exhaustive hover/press, alpha, capture/input-regression, or DPI verification. Documentation-only update; no code changes, new build/test run, or commit requested.

- User authorized committing interaction and implementing the proposed border aspect. Committed accepted interaction as `c2278d1` — `Add composed element pointer interaction`, after another successful build, all 574 tests, and whitespace checks. No commit made for this border slice. Target remains Windows x64; no package changes.
- `Elements.cs` adds independent `ElementBorder(Color, Width = 1, Radius = 0)` and nullable options.Border. `ClayLayoutAdapter.cs` validates finite non-negative border width/radius before measurement/native layout. Zero width emits no command; otherwise `Drawing.cs`'s new renderer-neutral `RoundedBorderCommand` is emitted after this element's text/children so its decoration is not overpainted. No border configuration goes to Clay. Uniform paint-only inside border: no effect on layout, padding, identity, or hit geometry. Padding must explicitly reserve clearance from contents; per-edge/dashed/outside borders are out of scope.
- `BorderGeometry.cs` computes the outer rounded shape and optional inset inner shape in fractional DIPs; clamps radii; width consuming half the smaller dimension removes the hole (solid outer shape); empty bounds/zero width skip; invalid non-finite dimensions/edges/radius/width reject. `D2DDrawingRenderer.cs` resolves this geometry then calls the new `GraphicsDevices.FillRoundedBorder`. The backend uses a single alternate-fill Direct2D geometry group, not a centered stroke or opaque inner overpaint, so the centre is untouched and alpha is applied once to the ring. Rounded geometry handles widths greater than radius and zero-radius corners. Owned brush/geometries/group are released on all paths; the acquired factory RCW reference is released once, not final-released. NativeMethods requests ID2D1GeometryGroup and ID2D1RoundedRectangleGeometry; actual generated COM signatures compiled successfully. No resource cache introduced for this event-driven trial.
- `LayoutExperiment.cs` adds B to toggle Add's background on/off while retaining border, label, and interaction. Normal/hover/pressed borders are 1/2/3 DIPs, outer radius 8 matching the existing hit radius. Body bounds/label/interaction geometry remain unchanged. B cancels an in-flight press like the other authoring toggles. Whole-panel redraw/rebuild remains the existing simplification. Original dock/status bar reference code unchanged.
- Validation: `dotnet build` passed; focused border/layout/interaction subset passed all 104 cases; full suite passed all 644 tests; `git diff --check` passed. New `ScratchGround.Tests/BorderGeometryTests.cs` contributes 38 pure cases and `ScratchGround.Tests/BorderAspectTests.cs` 32 native aspect cases (14 methods expanded by theory data). Existing demo command-count/type checks and interaction paint assertions now include border commands; previous coverage is retained. No GUI launched by agent; COM signatures/build success and pure contour math are not visual alpha/antialiasing verification.
- Test discovery: an initial nested-border ordering test assumed a natural-width Fit parent around a measured text child. Actual existing adapter behavior yielded padding-only parent width (8 instead of 58), because our native capped-Grow text width does not propagate intrinsic width into a Fit parent. This predates borders. Kept this slice focused: the paint-order test now sets parent width explicitly to 58 and still asserts all geometry/command ordering. Logged the limitation in README; do not claim this is fixed or that general nested Fit is proven. Existing fixed-width Add button/grow-based demo unaffected. A focused intrinsic-sizing evaluation should precede richer wrapping/layout work.
- Manual checklist: `dotnet run -- layout`; inspect filled Add outline and rounded corners; B to outline-only (transparent centre should show panel, not an opaque replacement); hover/hold/release to compare border widths without layout shifts; click label and transparent interior (still interactive); check no border outside the element, counter preservation, drag-off cancellation, W/L/O/P/B while pressed, shutdown; repeat at another DPI if available. Border alpha/AA and input regression remain awaiting user verification.
- Next: agree a focused intrinsic Fit-sizing fix/evaluation before expanding text wrapping; border appearance and B-toggle behavior are now user-verified. Do not add a widget catalogue, full style system, multi-edge borders, or editor reflow in this slice.

### Handoff record: stage 6 slice 3, one composed interactive element (user-accepted; committed as c2278d1)

- Acceptance update: the user confirms Add-button activation and counter increments, and reports relayout changes do not cause a misclick. This supersedes the pending-acceptance status below for the reported behavior, not every capture-loss/rounded-corner/DPI case in the original checklist. Documentation-only update; no code changes, build/test rerun, or commit requested.

- User authorized committing the accepted checkpoint and starting the proposed pointer-interaction slice. Committed builder + Clay trial + drawing-command pilot as `d6a80a4` — `Add scoped authoring and Clay layout trial`, after `dotnet build`, all 501 tests, and whitespace checks passed. The old dock tile-pilot manual comparison remains unconfirmed; do not infer its separate acceptance from the static layout acceptance. No new commit made for this interaction slice.
- `Elements.cs` adds opt-in `ElementInteraction(Action, Radius)` data. The adapter requires a named local ID, a non-empty action, and finite non-negative hit radius. Actions remain managed and do not enter drawing commands or native callbacks/userData. No aspect registry, widget class catalogue, automatic state store, or new package.
- `ClayLayoutAdapter.Arrange` copies paths, local IDs, bounds, and managed options into `ArrangedElement` entries in paint/preorder, alongside drawing commands in an `ElementFrame`. Existing `Layout` remains a commands-only convenience. Native IDs/path collision checks and geometry ownership remain unchanged; the frame is safe across subsequent passes/disposal. No native pointers escape.
- `ElementFrame.cs` provides pure HitTest/HitTestPixels: explicit interactive opt-in, last interactive element wins, noninteractive label children do not obscure their parent, rounded hit regions clamp radius to half the smaller axis, half-open rectangle boundaries, viewport clipping, non-finite point rejection, and signed pixel-to-DIP conversion without rounding. DPI zero rejects. Resting geometry only: no presentation transforms, hierarchy clips, input bubbling, blocking noninteractive overlays, or scroll routing. Hit radius is explicit and independent of paint radius; the demo supplies matching values.
- `LayoutExperiment.cs` replaces the STATIC header pill with `AddButton`, a bespoke composition function of background + interaction aspect + label child. Existing application-owned `ButtonModel` chooses normal/hover/pressed background colors; native pointer callbacks reuse existing capture plumbing. Releasing over it increments a managed footer counter. Press/drag off/release cancels; returning before release activates. Up is processed before native capture release, so the subsequent capture-lost event cannot cancel a completed activation. Other elements remain noninteractive.
- Layout-changing keys reset/cancel the press before reflow; activation loss resets the model; native capture loss cancels it. Recreating/disposal suppresses redraws from reentrant native callbacks. Pointer position is queried once after event-driven reflow/recreation so a stationary cursor's hover follows the new bounds (no polling loop). W still recreates the native panel and rechecks monitor/DPI; the count survives all toggles but is lost on exit. One button/action only; state routing by multiple element identities and keyboard button activation are not implemented.
- Simplicity/performance tradeoff: pointer motion only triggers work when ButtonVisual changes. Those changes currently reauthor, rerun Clay, and redraw the whole panel; no separate paint-only cache or dirty element region was introduced. Button geometry/identity remains unchanged across visual states and count updates. The message loop stays blocking at rest; no timer or animation was added.
- Validation: `dotnet build` passed; focused hit-testing/button/integration subset passed all 87 cases; full suite passed all 574 tests; `git diff --check` passed. Added 58 pure cases in `ScratchGround.Tests/ElementFrameTests.cs` and 15 native integration cases in `ScratchGround.Tests/LayoutInteractionTests.cs`. Tests cover opt-in/order/rounded/viewport/DPI hit math, managed-only actions, label-child hits, stable button path across width/spacing/label/order changes, snapshots after adapter disposal, paint-vs-geometry stability, activation/cancellation/capture loss/reflow reset, counter output, and invalid interaction preflight/recovery. Existing native layout and editor tests still pass. No GUI launched by agent.
- Manual checklist: `dotnet run -- layout`; hover/press/release Add (including label), check counter increments once; click rounded cutout corners and noninteractive tiles (no increment); drag off/release (cancel), drag off/back/release (activate); lose focus/capture while pressed (no stuck state or later activation); hold while W/L/O/P changes geometry (cancel); verify count survives toggles and hover follows new geometry without moving pointer; test 125/150/200% DPI if available; Escape/tray Close. Old dock/status bar reference code unchanged in this slice.
- Next: agree a small next step; a border aspect is a useful addition to the composition vocabulary before the separate text-wrapping measurement evaluation. Do not expand into a full widget/state framework or editor reflow without discussion.

### Handoff record: stage 6 slice 2, native Clay geometry trial (user-accepted; committed as d6a80a4)

- Acceptance update: the user reports the layout has no issues and confirms Windows x64-only is the intended target, not a temporary binding limitation to work around. No requirement to support ARM64, x86, or other operating systems. Build/publish configuration remains unchanged (currently AnyCPU with runtime x64 checks); no architecture migration or commit was requested. This accepts the static layout trial, not all of stage 6 or every monitor/DPI edge case. README/PLAN updated only; no build/test rerun for this documentation-only update.
- Proposed next small slice, awaiting approval: return managed element identity/resting bounds alongside drawing commands, resolve pointer hit-testing, and demonstrate hover/press/activation aspects through one bespoke button. Reuse existing button state/capture behavior where appropriate; do not introduce a widget catalogue.

- User answered yes to the proposed narrow `clay-cs` integration behind our API, followed by a separate experimental window. No commit authorized in this turn; preserve the existing tile pilot and builder work.
- `ScratchGround.csproj` pins `Orcolom.Clay_cs` 0.4.0. Source/package metadata and NuGet versions were checked. The native DLL resolves and executes successfully in native integration tests on Windows x64. No copied DLLs, vendored binding, handwritten interop, UI framework, or custom layout algorithm were added. Preserve NuGet's runtime asset when deploying; other process architectures fail with an explicit adapter message.
- `Elements.cs` adds our `ElementSize` Fit/Grow/Fixed and per-axis requests. `ClayLayoutAdapter.cs` owns a context and arena, serializes native access, checks thread affinity, restores the previous current context, captures native error types without throwing across callbacks, and disposes deterministically. Preflight measurement/validation occurs before native layout scopes. Parent-local, length-prefixed paths yield numeric IDs with per-pass collision checks; no persistent interaction/state store yet. Anonymous identity is positional and not suitable for state. Trial bounds: 511 authored elements, 64 nesting levels.
- The adapter sends only layout boxes, never managed aspect/userData pointers or native text. It measures whole strings via `ITextMeasurer` (DirectWrite in the window), supplies intrinsic dimensions, and asks Clay for positions/sizes via `GetElementData`. Text Fit width is implemented as measured-cap native Grow to retain intrinsic maximum while permitting ellipsis shrink; Fit height is measured. Empty native boxes otherwise have no intrinsic text size. Fixed dimensions remain fixed; Grow fills available space. This is a deliberately narrow sizing adapter, not full CSS/flex behavior.
- Paint aspects remain managed. Geometry is copied immediately into our rounded-rectangle/text-box commands in tree order, ignoring Clay's paint output. Command lists contain no native lifetimes and survive subsequent passes. The binding's static pinned-string cache is never used, even for IDs. Padding/gaps reject fractional/out-of-range/non-finite values because Clay stores integral ushort DIPs. Measured single-line text leaves only; wrapping and text-plus-children reject explicitly (compose child labels instead). Clipping/scroll/overlay ordering beyond the existing panel clip is not added.
- `LayoutExperiment.cs` reuses FloatingPanel, graphics/text services, D2DDrawingRenderer, and the blocking shared loop; `Program.cs` exposes `dotnet run -- layout`. `BuildDescription` is a readable scoped DSL example: root column, header with grow spacer, two rows of three grow-sized colored tiles, multilingual child labels, footer. W toggles 1000/680-DIP panel width (monitor-clamped) by recreating the native panel, L toggles long labels, O reverses tiles, P toggles whole-DIP padding/gaps. Rebuild commands only on those events, never every paint/frame. Escape/tray Close exits. No timers, pointer polling, animation, tile interaction, editors, borders, or status-bar replica yet.
- Short work areas force compact spacing below 420-DIP panel height. Minimum supported panel is 240x300 DIPs plus 42-DIP shadow margins; smaller areas or measured overflow report explicit errors before surface creation/redraw rather than hiding controls or violating nine-slice minimum dimensions. Recreating on W re-queries monitor/DPI, but live display/DPI changes remain deferred. Reversing tiles across row parents changes their parent-local identities; do not copy this reparenting behavior into persistent state without deciding identity policy.
- Validation: `dotnet build` passed; 19 native layout integration cases passed; all 501 tests passed; `git diff --check` passed. `ScratchGround.Tests/ClayLayoutTests.cs` verifies actual DLL load/layout, nesting/gaps/padding, grow/fixed/fit text sizing, intrinsic text/style/paint preservation, shrinking long labels, width changes and retained command snapshots, anonymous/separator-containing IDs, repeated dynamic labels/empty passes, context interleaving/disposal, invalid viewport/spacing and unsupported wrapping recovery, all demo toggle combinations at normal sizes, and compact minimum geometry. Measurement tests use a deterministic fake; actual DirectWrite/font shaping and visual behavior require the user check. Review caught/fixed initially unshrinkable text Fit width and small-work-area overflow; added regressions.
- Manual checklist (not run by agent): launch `dotnet run -- layout`; W repeatedly, L, O, P and combinations; verify natural equal-width tile redistribution, header spacer, label ellipsis and no bleed across tiles; inspect Japanese/Arabic/emoji; click away/back and confirm keyboard focus/shortcuts; repeat on another monitor/DPI; confirm short screens choose compact spacing; Escape and tray Close cleanly terminate. Separately verify the unchanged old dock tile pilot. No automated window tests; stage 6 remains incomplete.
- Next (updated after user acceptance): agree the small pointer-interaction slice proposed above, or discuss authoring ergonomics before more implementation. Text wrapping remains a separate evaluation. Do not jump into editor reflow, full dock parity, native text callbacks, a renderer rewrite, or a general aspect registry in one pass.

### Handoff record: stage 6 slice 1, scoped description builder (implemented; not committed)

- Planning checkpoint committed as `24491d2` — `Record scoped UI authoring experiment plan`. Only README/PLAN were committed; the tile pilot remains uncommitted and visually unverified.
- `Elements.cs` introduces a one-pass `UiBuilder`: `using (ui.OpenElement(id, options))` attaches children to the active parent; disposal restores it. Scopes are reference types with idempotent disposal and reject out-of-order close without popping the wrong parent. Normal exception unwinding restores the stack; it does not roll back descriptions already authored.
- `ElementOptions` holds independent layout/background/text data. Layout currently requests only row/column, uniform padding, and gap in logical units; it does not calculate geometry. No inheritance/style stack, border, extensible aspect registry, input/state store, backend interface, package, or renderer behavior was added.
- `Complete` requires closed scopes and returns read-only description snapshots. A new builder is used per pass. Named IDs are ordinal and local to their parent, duplicates among siblings fail early; null IDs support anonymous layout nodes. Persistent state/path mapping is not implemented.
- `ScratchGround.Tests/ElementBuilderTests.cs` demonstrates the DSL and bespoke composition functions. All 14 cases pass: configuration/order, nested scopes, exception cleanup, repeated disposal, invalid close/completion, local IDs, anonymous nodes, immutable builder snapshots, and IDs independent of labels/order. `dotnet build` passed; full suite: 482 passed; `git diff --check` passed. An initial xUnit overload ambiguity in the exception test was fixed with an explicit Action cast.
- No GUI launched; this is a pure authoring checkpoint, not a visual/layout acceptance or completed stage 6. Existing window modes are unchanged by this slice.
- Next decision: recommend a narrow `clay-cs` trial behind these descriptions, checking actual package/native deployment and text-measurement integration before adding it. Then build the new dock-shaped window. No home-grown layout engine was substituted for that decision.

### Handoff record: authoring experiment planning

- User approved the event-driven loop explanation and requested committing notes/plans, then starting the experiment.
- The design and sequence are recorded in stage 6 above. No layout backend/package has been selected; stop for that decision before integration.
- Commit scope is documentation only. Preserve the existing uncommitted tile pilot and its pending visual checklist; do not claim acceptance or commit its code implicitly.
- Next implementation slice is the scoped managed description builder and pure tests. This is not yet a new window, a layout engine, or a completed stage 6.

### Handoff record: stage 5 slice 6, tile drawing-command pilot (implemented; awaiting visual verification; not committed)

- User requested committing undo/redo and moving next. Accepted undo/redo was committed as `af3d331` — `Add per-field text undo and redo`; build, 443 tests, and whitespace checks passed again before commit. This next slice returns to stage 5's renderer-neutral vocabulary, not further text-editor features or a layout-package choice.
- `Drawing.cs` contains plain `DrawColor`, `DrawRect` (logical units), and two command records: `RoundedRectangleCommand` and `TextBoxCommand`. `TileDrawing.Build` generates the existing row-major grid with unchanged 150x100 tiles, 16 spacing, radius 12, text inset 10, palette/label cycling, and wrapping policy. Only tiles fully inside the available rectangle are included. No native types in the producer or commands.
- `D2DDrawingRenderer.cs` borrows existing `GraphicsDevices`/`TextService` and replays commands in order; color and edge-coordinate conversion is confined there. Text still uses the existing DirectWrite layout/cache, wrapping, ellipsis, clipping, color-font rendering, and pixel alignment. The enclosing surface callback still owns target/DPI/transform/dirty clipping. No new renderer resources, packages, backend interface, scheduling, or composition abstraction.
- `Dock.cs` supplies both pixel width and height to content Layout, converts its available tile region to logical units once, builds/reuses the command list, and calls the tile renderer during the existing draw callback. Removed only the former direct tile loop. Button/dots/text fields retain their current native drawing and input paths. This is a small concrete pilot, not a general toolkit or a completed stage 5; fills/strokes/general clip/transform commands are not added speculatively.
- Validation: `dotnet build` passed, all 468 tests passed (25 new drawing cases), and `git diff --check` passed. `ScratchGround.Tests/DrawingTests.cs` covers logical geometry, signed/fractional coordinates, exact fit/edge exclusion/gaps, row-major order, fill-before-text ordering, independent palette cycling, Unicode/style/wrap preservation, insets, and empty palettes. The agent has not launched the GUI.
- Manual checklist: run the dock and compare tile count/positions/colors to the previous checkpoint; check long text ellipsis, Japanese, Arabic, emoji, and multi-line label wrapping/clipping on a monitor large enough to show them; repeat at another DPI if available; edit/select/undo in the fields and click Add item to exercise partial redraws without changing the tile appearance or text stability. No visible change is intended. Next: acceptance before broadening the vocabulary or evaluating a concrete Clay-compatible layout option; package selection remains a discussion point.

### Handoff record: stage 5 slice 5, per-field undo/redo (user-verified)

- Checkpoint commit: `af3d331` — `Add per-field text undo and redo`. The user requested committing this slice and returning to the next drawing/layout checkpoint.

- Acceptance: the user reported undo/redo works well, explicitly including multi-line text. The checklist below records the original acceptance targets, not a claim of separately reported results for every case.

- User approved the proposed undo/redo slice. Previous accepted editing/native-caret checkpoint: `8113e58` — `Add editable text fields and system caret tracking`.
- `TextBuffer.cs` owns up to 100 edit records, each holding before/after immutable text plus selection anchor/caret. Undo/Redo restore the recorded state, not a caret position changed later; reversed selection direction is preserved. Insertion, Backspace/Delete, cut, paste, and selection replacement are undoable. Each text-changing operation is one step, with no grouping of adjacent typing yet. A new edit after undo truncates redo. Navigation, selection-only changes, empty/filtered insertion, boundary deletions, and identical-text replacement do not create history or invalidate redo (identical replacement still collapses selection as before).
- `TextField.cs` routes Ctrl+Z to Undo, Ctrl+Y and Ctrl+Shift+Z to Redo, then uses the existing layout-refresh, ensure-visible, redraw, caret-blink reset, and hidden-native-caret update path. Empty history is a no-op. Histories belong to separate buffers and survive field switching and dock dismiss/summon. `Dock.cs` describes the shortcuts at startup; README is aligned.
- Pure coverage in `ScratchGround.Tests/UndoRedoTests.cs`: 53 focused cases passed, including exact before/after snapshots, forward/reversed/normalized selection, multi-line paste, grapheme merge/deletion, repeated traversal, redo preservation, branch replacement, 100-edit capacity and pruning, per-keystroke granularity, and independent buffers. Final validation: `dotnet build` passed, `dotnet test ScratchGround.Tests` passed all 443 tests, and `git diff --check` passed (line-ending notices only). No GUI launched by the agent.
- Manual checklist: type several characters and undo/redo one character at a time using both redo shortcuts; select forwards/backwards and replace/cut/paste (undo restores the selection and direction; redo restores the edit); undo a multi-line paste as one step; undo/redo emoji and combining-accent deletion; move the caret before undo and verify the original edit positions return; undo then type something different and confirm redo is unavailable; switch fields and confirm independent histories; dismiss/summon and confirm history persists; verify scrolling, visible caret blink, hidden-native-caret emoji anchoring, and focus/Escape remain correct. User acceptance and commit authorization are recorded above.
- Limits: count-bounded history, not byte-bounded; whole immutable strings are retained (neighboring records share references), suitable for the demo's small buffers, not a large-document editor. No typing coalescing, saved history, view/scroll snapshots, wrapped-row caret-affinity snapshots, IME, or rich text. Next: return to the stage 5 drawing vocabulary with a small renderer-neutral command pilot before evaluating a layout package. Leave typing coalescing for later.

### Checkpoint acceptance: editable text and native caret

- The user accepted the keyboard behavior, visible caret, and I-beam cursor, then reported the hidden-native-caret emoji-picker experiment works fine and requested a commit. This supersedes the pending acceptance status in the historical slice records below; no claim of exhaustive testing across every monitor/DPI configuration.
- Checkpoint scope: `TextBuffer.cs` owns edits and word/grapheme movement; `TextNavigation.cs` and `TextService.cs` own row geometry and native text queries; `TextField.cs` owns editable-field interaction, selection presentation, and scrolling; `Utf16Input.cs` assembles character messages; `ClipboardText.cs` owns clipboard interop; `Dock.cs`, `FloatingWindows.cs`, `FloatingPanel.cs`, and `NativeMethods.txt` connect keyboard/mouse/focus and visible/hidden carets. Focused tests cover the pure logic. README reflects this accepted baseline.
- Checkpoint validation: `dotnet build`, all 390 tests, and `git diff --check` passed again before commit (line-ending notices only). Native visual behavior was checked by the user, not by the agent.
- Commit reference: `8113e58` — `Add editable text fields and system caret tracking`.
- Next proposed small slice: undo/redo in the pure text buffer, preserving before/after text and selection and routing Ctrl+Z/Ctrl+Y. Agree history grouping and bounds before implementing. IME/TSF and renderer-neutral drawing commands remain separate decisions; no new slice implemented in this acceptance step.

### Handoff record: hidden native caret experiment (user-verified; included in editing checkpoint)

- User confirmed the visible caret and I-beam cursor now work well. Windows' emoji picker inserts correctly but opens on the primary monitor when the dock is on another monitor. Suspected cause: our composition caret did not publish an OS insertion rectangle. User approved trying a hidden native caret; no full accessibility or TSF/IME work authorized.
- `FloatingPanel.cs` owns a native caret for its input window: CreateCaret with the actual insertion width/line height, SetCaretPos using the same client-pixel rectangle as the custom caret, and DestroyCaret on field blur, native focus loss, scroll-out-of-view, or input-window teardown. CreateCaret starts hidden; ShowCaret is never called. Coordinates are already per-monitor-aware input-window client pixels, not screen coordinates or DIPs. Recreate only for size changes; identical rectangles are deduplicated. Native failures are reported without breaking editing and are not retried continuously within that field-focus session.
- `Dock.cs` reports the insertion rectangle independently of the custom blink visibility, so the native anchor is stable during blink-off. `FloatingWindows.cs` forwards WM_SETFOCUS/WM_KILLFOCUS; actual GetFocus ownership is checked before native creation/movement. No second timer, rendering, global blink setting, TSF text store, IME candidate handling, or UI Automation provider was added. `NativeMethods.txt` requests CreateCaret, DestroyCaret, SetCaretPos, GetFocus, WM_SETFOCUS, and WM_KILLFOCUS.
- Validation: `dotnet build` passed and all 390 unit tests passed. Native focus/caret calls introduce no new pure math; the existing tests do not validate emoji UI or native caret lifecycle. No GUI launched by the agent. Changes remain uncommitted.
- Manual checklist: restart, summon the dock on a secondary monitor (also mixed DPI/negative desktop coordinates if available), click in each field, press Win+period, and compare emoji-panel location with the insertion point. Move via arrows and scrolling, then reopen it and repeat on another monitor. Confirm Unicode insertion still works, only one visible caret appears, blink-off does not change the anchor, Escape/field switching/dismiss/summon and deactivation behave as before, and no hidden-caret errors appear in the console. Picker success is NOT guaranteed: Windows may require more text-service integration or use its own placement policy. If unsuccessful, investigate before expanding scope.

### Handoff record: stage 5 slice 4 fix, visible caret and I-beam cursor (user-verified; not committed)

- Acceptance update: the user reported the caret and mouse cursor both function very well. The pending checklist below is the original handoff, now superseded by that report.

- User confirmed the editing keybindings work, but the insertion caret is not visible. Also requested an I-beam mouse cursor over selectable text boxes.
- Root cause: `FloatingPanel.CreateOverlay` inserted the caret with `AddVisual(overlayVisual, true, null)`. With a null reference visual, TRUE means above no siblings (bottommost), not above all siblings. The caret was behind the panel/shadow. Changed to FALSE and corrected the misleading comment. Explicit reference ordering for panel versus shadow is unchanged. The caret remains its own visual; blinking does not redraw text. Microsoft contract: https://learn.microsoft.com/en-us/windows/win32/api/dcomp/nf-dcomp-idcompositionvisual-addvisual#remarks
- `InputRegion.TextCursor` asks its owner whether a client point uses a text cursor. `FloatingWindows.cs` handles client WM_SETCURSOR, converts the current screen cursor position into client pixels, and sets the shared IDC_IBEAM or IDC_ARROW. Captured mouse moves update it too, because Windows need not send WM_SETCURSOR during capture. Non-client handling stays with DefWindowProc; shared system cursors are never destroyed.
- `Dock.cs` requests the I-beam over either field even when unfocused, retains it during captured field-selection drags, and uses the arrow elsewhere. `NativeMethods.txt` requests WM_SETCURSOR, IDC_IBEAM, and SetCursor.
- Validation: `dotnet build` passed, all 390 unit tests passed, and `git diff --check` passed (line-ending conversion notices only). No new unit test added for the native composition sibling-order flag or cursor APIs; their desktop behavior requires the following manual check.
- Manual checks still pending: focus each field and see a caret above the text, blinking at the configured system rate; type/arrows/Shift selection move it correctly; Escape or deactivation hides it; no text jitter from blinking. Hover both fields while focused/unfocused to see the I-beam; move onto the button/tiles to restore the arrow; drag-select beyond a field and retain the I-beam until release. The agent has not launched the GUI. No commit requested for this fix.

### Handoff record: stage 5 slice 4 addendum, caret and arrow navigation (implemented; awaiting manual verification; not committed)

- User requested a blinking editing caret, arrow movement, Shift-selection, and Ctrl word-block movement. The independent caret visual, focus-gated blink timer, immediate show/reset after edits, Left/Right, and Shift+Left/Right already existed; those paths are retained, with no claim yet that their on-screen behavior was verified in this editing slice. The Windows system preference to disable blinking is respected.
- `TextBuffer.MoveWord` uses the same practical block rules as double-click selection (`WordSelection.WordAt`): words including internal apostrophes, Japanese script runs, punctuation blocks, and individual emoji/symbols. Ctrl+Right consumes the current block and following whitespace; Ctrl+Left skips preceding whitespace and goes to the previous/current block's start. Destinations are snapped outward to grapheme boundaries. Ctrl+Shift keeps the anchor and extends/reverses selection. Without Shift, word navigation starts from the directional end of a selection and then moves a block.
- `TextField.cs` now routes Ctrl+Left/Right and Ctrl+Shift+Left/Right, plus Up/Down and Shift+Up/Down for the multi-line field. Vertical movement retains the desired x across short rows, clears it after pointer/edit/horizontal navigation, and scrolls to reveal the caret. At the first/last row Up/Down reaches the document start/end. Single-line Up/Down is a no-op. Ctrl+Up/Down and Page keys remain outside this slice.
- `TextService.cs` uses cached displayed-row geometry and hit-testing for vertical movement; `TextNavigation.cs` contains the pure adjacent-row calculation. Cached line metrics are sized from the layout's actual line count rather than capped at 512 rows. Pointer/vertical hit-tests retain trailing-edge affinity: at a wrap boundary the caret stays on the chosen row rather than jumping to the next row at the same UTF-16 position. The caret overlay and ensure-visible queries use the same affinity.
- Validation: `dotnet build` passed and all 390 unit tests passed (57 word-navigation cases and 10 row-geometry cases added). GUI not launched by the agent; manual checks pending. No new commit; previous editing work remains uncommitted and preserved.
- Manual checks: focus each field and leave it idle to observe blinking; type/move and confirm the caret appears immediately at the insertion point; Left/Right and Shift+Left/Right; Ctrl+Left/Right and Ctrl+Shift+Left/Right through spaces, punctuation, Japanese, and emoji; in the area Up/Down and Shift+Up/Down through wrapped rows, short/long rows, blank lines, first/last rows, and past the viewport edges; reverse direction and check the original x is retained; mouse click at a wrapped row's end must leave the caret on that row. Confirm Escape still leaves the field before dismissing the dock and no text jitter returns. Next: manual acceptance before deciding another editing slice.

### Handoff record: stage 5 slice 4, basic text editing (implemented; awaiting manual verification; not committed)

- Previous checkpoint committed at the user's request as `e93e04d` — `Extract text fields and add multi-line scrolling`. Build and all 259 tests passed again before that commit; the user reported all manual checks worked well.
- Scope: both fields are editable. `TextBuffer.cs` owns text, UTF-16 selection, grapheme boundaries (StringInfo), replacement, Backspace/Delete, logical Left/Right, paragraph Home/End, document Ctrl+Home/End, and Shift selection. Non-Shift Left/Right collapses a selection to its corresponding end. Inputs normalize line endings to LF; single-line paste replaces line breaks with spaces, tabs become spaces, invalid surrogates and unsupported controls are discarded. Even edits that merge neighboring graphemes leave the caret on a valid boundary.
- `FloatingWindows.cs` routes WM_CHAR independently of virtual keys; `Utf16Input.cs` assembles supplementary characters across two UTF-16 messages. `Dock.cs` routes commands with queued-message GetKeyState modifier state, preserves the field-first Escape rule, and restarts caret blink after actual text input/commands. AltGr text is not mistaken for Ctrl clipboard shortcuts. `TextField.cs` updates its layout after edits, keeps the caret visible vertically or horizontally, and preserves edited text across dismiss/summon (selection and scroll reset on summon). Text is not saved to disk.
- `ClipboardText.cs` uses generated Win32 CF_UNICODETEXT APIs, exports CRLF, and bounds reads by GlobalSize. It owns an allocation until SetClipboardData transfers it to Windows, never frees a borrowed clipboard handle, and always closes the clipboard. Clipboard failures are logged without crashing; Cut deletes only after a successful copy. No busy retries. `NativeMethods.txt` requests these APIs, WM_CHAR, and GetKeyState.
- `TextService.cs` queries the caret directly at the end position (including the empty last line after Enter) and measures trailing whitespace too, so a single-line caret after spaces remains scrollable. The prior snapping fix and independent caret visual are retained. Replacing a selection with identical text still invalidates the highlight even when the buffer text did not change.
- Final validation: `dotnet build` passed; `dotnet test ScratchGround.Tests` passed all 323 tests (47 buffer tests and 17 UTF-16 input tests added); `git diff --check` passed (only repository line-ending conversion notices). Independent review findings were fixed and rechecked. No GUI launched by the agent; manual acceptance is pending.
- Manual checklist: type/replace in both fields; Backspace/Delete remove emoji, ZWJ emoji, and combining accents as a unit; Left/Right and Shift variants select/collapse as described; Home/End reach paragraph bounds, Ctrl+Home/End document bounds; Ctrl+A/C/X/V round-trip Unicode and multi-line text with another app; Enter creates a visible empty last line in the area and does nothing in the header; long header text and trailing spaces keep the caret visible; replacing selected `a` with `a` removes the highlight; focus/Escape, wheel scroll, and no vertical text jitter regressions; edits survive a dismiss/summon and reset on application exit.
- Limits: no undo/redo, IME composition/candidate positioning, Up/Down/Page navigation, word navigation, or visual bidi arrow navigation (arrows follow logical text order); no scrollbar dragging or I-beam cursor; the caret visual still uses the tallest line height at summon time, so later font/height changes are not reflected in its size. Layout cache is bounded but retains recent edited strings until eviction/exit. Next: manual acceptance, then agree the next small slice (vertical navigation or undo/redo are candidates); do not implement IME without reviewing its cost.

### Handoff record: stage 5 slice 3, TextField extraction and a multi-line text area (user-verified)

- Manual acceptance: the user reported that all checks work well, including the extracted header field and multi-line area. Approved for a checkpoint commit before starting editing.

- Scope (user: "extract then the multi line"): typing was NOT part of this; both fields are still read-only. Typing (the buffer, characters, backspace and delete, grapheme-aware arrows, Home and End, Shift selection, the clipboard) is the next editing slice.
- Extraction: `TextField.cs` is a standalone class for a read-only field. It owns its text, selection (`TextSelectionModel`), scroll position (`ScrollModel`), click counter, press and drag state, and its drawing (border that lights with focus, selection band, text, scroll thumb), and tells its owner through two callbacks (invalidate a rectangle; caret moved). `DockContent` no longer holds any field state: it holds two fields, decides which has the keyboard (`DockFocusModel` still decides dock level versus field level), routes pointer events to the field that was hit, shows the one caret overlay at the focused field's caret, and keeps the button, dots, and tiles. Behavior of the single-line field is meant to be unchanged (click, drag, double and triple click, Ctrl+A, dim selection when unfocused, Escape leaving the field).
- Multi-line: a second field (280 x 216 logical units) at the right of the content area, below the header; the tiles now fill the space to its left (the tile grid stops 16 units before it). Its text is several paragraphs (wrapping, a blank line, mixed scripts, right-to-left text, emoji, a combining accent, and more text than fits). It wraps to its width; hit-testing, selection, and the caret use the wrapped layout (`TextShape`: a single line, or wrapped to a width, passed to every `TextService` query so they match what is drawn); the selection is one band per line; double click selects a word and triple click a paragraph (the text between line breaks, `LineSelection`; a wrapped paragraph is one "line" however many rows it takes); the mouse wheel scrolls it (3 lines per notch; `WM_MOUSEWHEEL` is converted to client coordinates and delivered as `InputRegion.Wheel`); the view scrolls to keep the caret visible after a click or drag, and during a drag it scrolls half a line per mouse move while the pointer is above or below the box (a timer could scroll while the pointer is still; not worth the wakeups); a thin scroll thumb shows the position (`ScrollModel.Thumb`). The scroll offset is aligned to whole device pixels so scrolled text stays crisp. The caret is hidden when it is scrolled out of the visible area.
- `TextService` now takes a `TextShape` in `Measure`, `HitTest`, `CharacterAt`, `CaretAt`, and `RangeRects`, adds `DrawText` and `MaxLineHeight`, and caches each layout's line tops and heights as well as its baseline. The caret and the selection bands use whole-line boxes (so they do not step with the fonts of a line's runs); the baseline of the first line is aligned to a whole pixel and text is drawn unsnapped, as before. Other lines of a wrapped paragraph are not individually pixel-aligned (they are drawn unsnapped at their exact positions, so alternate lines can look very slightly softer).
- Pure code with tests (259 tests pass): `ScrollModel` (clamping, reconfiguring, ensure-visible with minimal scrolling, thumb size and position), `LineSelection.LineAt` (line feed, carriage return, and CR LF breaks, empty lines, the end of the text, a long wrapped paragraph), the multi-line layout rectangle. `NativeMethods.txt` gained `ScreenToClient` and `WM_MOUSEWHEEL`.
- Limits: the caret overlay's height is the tallest line height of both fields (a line with a shorter height shows a caret slightly taller than it); no keyboard navigation yet (arrow keys, Page Up and Down, Home and End); a single line longer than its box is clipped, not scrolled; no I-beam cursor; no scroll-bar dragging or clicking; the wheel scrolls the field under the pointer even when another field has focus.
- Validation: `dotnet build` passes and 259 unit tests pass. The agent has not run any window. Awaiting the user's manual check: the header field still behaves exactly as before; the multi-line area shows wrapped text with a thumb on its right edge; clicking places the caret on the right row and column, including inside the Japanese and Arabic paragraphs and the emoji; dragging selects across lines with a level band (also dragging above and below the box scrolls it); double click selects a word, triple click a whole paragraph; Ctrl+A selects everything in the focused field; the wheel scrolls it with crisp text and a moving thumb; the caret hides when scrolled out of view and returns; clicking from one field to the other moves focus and the caret; Escape leaves the field; no vertical jitter of the text between redraws (the earlier snapping fix applies to wrapped text too, so watch the first line and the other lines).

### Handoff record: stage 5 slice 2 addendum 2, caret as its own visual and text alignment (user reports no movement; committed)

- Latest check: after the caret overlay, pixel and baseline alignment, and `NO_SNAP`, the user reported no text movement. Caveat: that run's trace showed a single partial update line and no `CHANGED` line, i.e. the offset never alternated that session, so it did not exercise the failing condition. The earlier run, where it did alternate on every update, is the one that reproduced the movement. Still to do: a quick-clicking session where `CHANGED` lines appear, confirming the text stays still (the trace is kept, printing only when the delta changes). The full explanation is in the stage 3 findings under "Partial updates can come back one pixel apart".

- Manual check of the previous addendum: the user reported that double and triple click work well. The vertical movement of the text was NOT fixed by the level highlight band: the user reported it happens even with no selection, with both English and Japanese text, and only while the caret is there, without a screen recorder running.
- Evidence: the user sent a screen recording of the dock (506 x 164, 30 fps), which was analysed frame by frame with ffmpeg and a small Python script (`obj/measure.py`, `obj/measure2.py`, git-ignored). Measured over about 25 blink cycles: the text's top and bottom rows are 66 and 83 when the caret is visible and 65 and 82 when it is hidden, so the text sits 1 pixel lower whenever the caret shows; the field's border (rows 46 and 99), the text's left edge (column 79), and the tile row (121) are identical in both states. So the text really moves, tied to the caret being drawn. The cause inside Direct2D is not known (the extra primitive after the text in the same partial redraw is the only thing that differs).
- Correction: an earlier reading of the video as a dismissal that recovered (a second toggle) is not supported: the user's console log has no "recovering" line, and the dismissal fade followed by a jump back to full in that video remains unexplained (the end of the recording also dims the whole picture, which looks like the recorder's stop effect).
- Change: the caret is no longer drawn into the dock's surface. `FloatingPanel.CreateOverlay` adds a small independent visual (with its own surface and opacity effect) above the panel and its shadow in the same group, so it moves and scales with the dock; `PanelOverlay.Set` positions it and shows or hides it by changing visual properties only, committing only when something changed. The caret blink toggles that visual's opacity (no surface is redrawn per blink, which is also cheaper), and moving the caret (click, drag, select all) repositions it; the text, selection, and border are redrawn without it. Limits: the overlay is not clipped to the field and is not covered by the dock's fade, so it is hidden when focus is lost and before a dismissal; it is created per summon.
- Follow-up from the user (four screenshots): with the caret moved out of the surface the text still sat on different rows depending on the field's focus state and on clicking back and forth ("no highlight on the box, text is down; click to highlight, text is up"). So the cause is not the caret's drawing; it depends on which redraw last painted the text. Hypothesis (consistent with the video, where caret-on and caret-off redraws used the same rectangle yet differed, and with this report; not yet confirmed by measurement): Direct2D snaps text vertically to whole pixels; a partial redraw translates drawing by `(offset - dirty.TopLeft) * 96/dpi` in logical units, which at 144 DPI is not exact in floating point, and the field text's origin was at a fractional device pixel (the field height minus the line height, halved, gives fractions), so near a half pixel a tiny error flips the snap by one row, differing between a full draw and a partial one, or between partial draws at different texture offsets. Fix: `PixelSnap.Align` (pure, 7 tests; 230 tests pass) puts every text origin on a whole device pixel inside `TextService.Draw`, using the context's current DPI, so nothing ambiguous is left to snap. The caret overlay is kept (it is cheaper and avoids redrawing the surface per blink).
- Second follow-up from the user: "the first few clicks don't cause the change, but after a few it will snap up or down", and without the caret it does not alternate constantly. Something accumulates, which fits the texture offset (or the float noise it produces) changing after a few partial updates. Also, the origin-only snapping above is incomplete: Direct2D snaps the BASELINE (origin plus the first line's baseline offset), and a baseline of a whole number of DIPs at a scale of 1.5 is exactly half a pixel for odd values, a tie that float noise still breaks either way. Changes: `TextService` now caches each layout's first-line baseline (`DWRITE_LINE_METRICS` through `GetLineMetrics`, 0 if unreadable) and `Draw` aligns the baseline with `PixelSnap.AlignBaseline` (pure, tested; 236 tests pass); and `GraphicsDevices.Trace` (set by the dock) prints a line whenever a partial update's texture offset minus the rectangle's origin differs from the previous partial update's (marked CHANGED), to confirm or rule out the offset hypothesis from the console. Not verified: whether the user ran the build with the first snapping fix when reporting this.
- Finding from the trace (user's console log of a session of repeated field clicks): successive partial updates of the same rectangle get texture offsets that alternate strictly between (offset minus rectangle origin) = (0, 0) and (1, 1), e.g. offset (34, 19) then (35, 20) for a rectangle origin of (34, 19): DirectComposition double-buffers partial updates one pixel apart (allowed by its contract: the offset need not equal the rectangle's origin). Our geometry is correct for both (the drawing is translated by `offset - origin`), but the visible text state depends on the parity of the last update that painted the field, because the translation in logical units is `1 * 96/144 = 0.6666667`, which Direct2D scales by 1.5 to 1.0000001 pixels, not exactly 1, while the other parity is exactly 0. A click usually redraws twice (focus, then selection) and ends on the same parity, which is why most clicks look fine and an odd number of redraws shows the other state. The user did not say whether the text still moved in that run (it included the baseline alignment). Hardening: `D2D1_DRAW_TEXT_OPTIONS_NO_SNAP` is now also passed when drawing text, so Direct2D does not snap it vertically itself; with the baseline already on a whole device pixel there is no visible softening, and a 1e-7 pixel translation difference cannot change the result. If the text still moves between redraws, the next step is to make the translation exactly integral in device space (for example by drawing with the context DPI at 96 and the scale in the transform matrix), which is more invasive because the text service reads the context DPI.
- Pitfall for the production notes: partial updates of a composition surface can be handed texture offsets that alternate by one pixel; anything that renders differently for an inexact integral translation (text snapping) will show a one-pixel flicker between redraws.
- Validation: `dotnet build` passes and 236 unit tests pass. Not run by the agent. To verify, the user records another short video of the field with the caret blinking (with and without a selection) and the same measurement is repeated: the text rows should be identical in the caret-on and caret-off states. If they still differ, the cause is not the caret's draw call and the next suspects are partial-redraw pixel snapping of the text and the clip.

### Handoff record: stage 5 slice 2 addendum, level selection band, double and triple click (user-verified; committed)

- Manual check of slice 2 (below): the user reported it works as intended. Escape leaves the field's focus and leaves the selection in place (shown dimmer), which the user considers right; the field's caret and selection live in their own models (`TextSelectionModel`, `CaretBlinkModel`) and persist until the dock is summoned again, though they are held inside `DockContent`, not a standalone field object (extract a `TextField` before there is more than one field).
- Reported problem: when highlighting some taller characters the text seemed to move up and down. Analysis (not reproduced): the text is drawn at a fixed position, so it cannot move; the highlight rectangles and the caret took their top and height from DirectWrite's per-range rectangles, which follow the font of each run, and the Japanese text uses a taller fallback font than Segoe UI, so the band would step up and down as the selection crosses runs. Fix: the highlight and the caret now use only the layout's horizontal extent and span the whole line's height (the measured line height). Unconfirmed until the user checks.
- Requested and implemented: double click selects the word under the pointer and triple click selects the whole line (everything, since the field is a single line); "run" was read as the line. New pure code with tests (218 tests pass): `WordSelection.cs` (`WordSelection.WordAt`: not full Unicode word segmentation but a run of the same kind of character: letters, digits, and underscores of most scripts form words, Han, Hiragana, and Katakana each form their own runs because Japanese has no spaces (so "日本語のテキスト" splits as 日本語 / の / テキスト), runs of white space and of punctuation are selected as runs, an emoji or symbol is selected alone with its marks, zero-width joiners, skin tones, variation selectors, and flag halves, an apostrophe between two letters stays inside the word, and combining marks stay with their letter) and `ClickCounter` (in `TextEditing.cs`: counts rapid clicks 1, 2, 3 then starts again at 1, within the system double-click time and distance; time is injected). Native: `TextService.CharacterAt` returns the character under a point (the cluster hit), not the nearest caret position, so a double click on the right half of a word's last letter still selects that word. The dock reads the system double-click time and distance (`GetDoubleClickTime`, `GetSystemMetrics`), counts clicks only on the field (a click elsewhere resets the sequence), and logs each word or line selected. The window class has no double-click style, so the second click arrives as an ordinary button-down. A press that started on the field no longer logs the button's "released without activating" message. Dragging after a double click does not extend by words (not done).
- Awaiting the user's check: the highlight band and caret now stay level over Latin, Japanese, and mixed selections; double click selects the right word in Latin text, the three Japanese scripts, and the emoji; triple click selects everything; a fourth quick click starts over as a single click; a slow second click is a single click; clicking elsewhere between clicks resets the count.

### Handoff record: stage 5 slice 2, focused dock with a read-only text field (user-verified; committed)

- Decisions (user): (1) while summoned the dock is activated and focused, so clicking another window dismisses it, Escape dismisses it, and dock-level keybinds (navigating items, creating items) work; (2) a focused text field supersedes dock focus: Escape must leave the field first, and only then do dock-level keys (and Escape dismissing) apply, which keeps text editing powerful; (3) IME is not to be implemented automatically: review what it would cost first; (4) proceed with slice 1 of the editing plan (a single-line field with caret and mouse selection, read-only), then iterate.
- Emoji: the user confirmed color emoji render (screenshot of the reordered tile).
- Pure code with tests (191 pass; run with a separate output folder while a dock was running, because a running copy locks `ScratchGround.exe`): `TextEditing.cs` (`TextSelectionModel`: anchor and caret as UTF-16 indices, place/extend/select-all/collapse/clamp, with the selection allowed to run backwards; `CaretBlinkModel`; `DockFocusModel` with `DockFocusCommand`: pressing the field focuses it and (re)starts the blink, pressing elsewhere blurs it, Escape leaves a focused field first and otherwise dismisses, losing activation stops the caret and dismisses); `DockVisibilityModel.DismissRequested` (idempotent; never summons or recovers; applied after a summon finishes) so Escape and deactivation cannot toggle the dock back on; `DockContentLayout.Field` and `DotsStart` (the field sits at the header's left, 260 x 36 logical units, and the dots now start after it; at most 18 dots).
- Native: `TextService` gained `HitTest` (a point to a caret index, from the layout that is drawn; the trailing half of a cluster puts the caret after it), `CaretAt` (the end of the text uses the trailing edge of the last cluster), and `RangeRects` (a range can need several rectangles, retrying with a larger buffer on `E_NOT_SUFFICIENT_BUFFER`). `GraphicsDevices` gained `PushClip`/`PopClip`. `InputRegion` gained `ActivationChanged`, `KeyDown`, and `Timer`; `WM_ACTIVATE` still runs the default procedure (which gives the window the keyboard focus). `CreateInputWindow` has an `activating` option (no `WS_EX_NOACTIVATE`, shown with `SW_SHOW`); `FloatingWindows.TryActivate` calls `SetForegroundWindow` and, if Windows refuses, briefly attaches to the foreground window's thread input and retries (the usual workaround; which path is needed is unverified), and the dock logs whether it got the foreground. `FloatingPanel` gained `Activate`, `StartInputTimer`, and `StopInputTimer`. `NativeMethods.txt` gained `AttachThreadInput`, `GetCaretBlinkTime`, `GetForegroundWindow`, `GetWindowThreadProcessId`, `DWRITE_HIT_TEST_METRICS`, `WM_ACTIVATE`.
- The dock (`Dock.cs` rewritten): the input window is now created at the start of a summon or a recovery (not at rest) as an activating window and given the keyboard immediately, so Escape works while the animation runs; during the animation it captures clicks in the dock's final rectangle. `DockContent` now owns the field, focus, selection, and caret state and reports changes through callbacks (invalidate a rectangle, dismiss, start or stop the caret timer), replacing the button-result plumbing. Field: click places the caret, drag selects (pointer captured), Ctrl+A selects all; text, selection rectangles, and caret come from one cached layout and are clipped to the field; the border lights up while focused; the selection is dimmer when unfocused. The caret blinks at the system's caret blink time on a timer that exists only while the field has focus (no timer, no wakeups otherwise; a blink time of "never" keeps the caret solid; the timer dies with the input window). Dock-level key: `N` adds an item, and does nothing while the field has focus, which demonstrates the supersede rule. Deactivation (another window activated) dismisses the dock and returns focus to whatever Windows activates next.
- Validation: `dotnet build` passes and 191 unit tests pass. The agent has not run any window. Awaiting the user's manual check, with the hotkey path used so far (the keyboard hook fallback): (1) after Win+Space the log says the dock activated, or says Windows refused (and clicking the dock then gives it the keyboard); (2) Escape dismisses the dock; clicking another window dismisses it; (3) N adds an item; (4) clicking the field focuses it (border, solid then blinking caret), clicking in the text places the caret between characters (also inside the Japanese text), dragging selects with a highlight (also dragging out to the left and right of the field, and backwards), Ctrl+A selects all; (5) with the field focused, Escape leaves the field and the dock stays, a second Escape dismisses it, and N does nothing; (6) clicking elsewhere in the dock blurs the field; (7) dismissing while the field is focused and summoning again gives a clean, unfocused field; (8) no caret timer activity when the field is not focused (CPU idle); (9) the Start menu still stays closed after Win+Space in hook mode (the hook lets a swallowed chord's Windows-key release through); (10) summoning with the toggle while the dock is already summoned still dismisses it.
- Not done: typing, arrow keys, Home/End, the clipboard, word selection by double click, an I-beam cursor over the field, scrolling when the text is wider than the field, undo and redo, multi-line, IME (to be costed first), accessibility, and keyboard navigation of the items.
- Next small step: slice 2 of editing, typing (the buffer, character input, backspace and delete, grapheme-aware arrows, Home and End, Shift selection, the clipboard), after this check.

### Handoff record: stage 5 slice 1, DirectWrite text and a measured button label (user-verified; committed)

- Manual check: the user ran it and sent a screenshot at 144% DPI, on a monitor left of and below the primary (the dock's rectangle had X = -1600, Y = 1712, so placement on negative-coordinate monitors is incidentally confirmed), and reported that the text all looks good. The screenshot shows the label "Add item" centered in a button sized for it; the long title ending in an ellipsis inside its tile; Japanese; Arabic reading right to left next to Latin (the paragraph direction stays left to right, so the Arabic run sits at the left of the line, which is expected); Greek and Cyrillic trimmed with an ellipsis; and the wrapping paragraph wrapped and cut off cleanly at the bottom of its tile. Console: layout cache of 7 layouts with 545 to 565 hits and 7 misses over three summons and dismissals, no evictions (the cache survives dismissals, so later summons make no new layouts).
- Gap found while reviewing: the emoji were not visible, because the ellipsis trimmed that label before them, so color emoji were not tested. The label was reordered to put the emoji first (`🙂🎉 Ελληνικά, Кириллица`); not yet seen by the user.

- New `Text.cs` (pure, 9 tests; 163 tests pass): `TextStyle` (family, size in logical units, weight), `TextSize`, `ITextMeasurer` (measure a single unwrapped line without knowing the renderer), `LruCache<TKey,TValue>` (least-recently-used with an eviction callback and hit/miss/eviction counts), and `ButtonMetrics.Width` (label width plus padding, rounded up, never below a minimum). `DockContentLayout.Button` takes the button width as a parameter.
- New `TextService.cs` (native; implements `ITextMeasurer`): DirectWrite shared factory through CsWin32 (`IDWriteFactory`, `IDWriteTextFormat`, `IDWriteTextLayout`); text formats cached per style; laid-out text cached by (text, style, max width, max height, wrap, ellipsis) in a 256-entry LRU that releases evicted layouts. `Measure` and `DrawLine` use the same cached layout (unconstrained, no wrapping), so a box sized from a measurement fits exactly what is drawn. `DrawInBox` draws inside a box and clips to it (`D2D1_DRAW_TEXT_OPTIONS_CLIP`): without wrapping it is one line trimmed with an ellipsis (`SetTrimming` with the ellipsis sign, character granularity); with wrapping it breaks into lines and what does not fit vertically is clipped. Color glyphs are enabled (`ENABLE_COLOR_FONT`). Text uses greyscale anti-aliasing explicitly (`SetTextAntialiasMode`), because the surfaces are premultiplied alpha. `CacheReport()` prints layouts, hits, misses, and evictions; the dock prints it on each dismissal. Created per dock run and disposed with it. A brush is still created per draw call (not cached yet).
- The dock: the button now shows the label "Add item" (Segoe UI 14, semibold) instead of the plus sign, is sized from the measured label (20 units of padding each side, minimum 96), and the label is centered using that same measurement. The placeholder tiles carry labels chosen to exercise the text path: a short word; a title too long for the tile (ellipsis); Japanese; Arabic mixed with Latin (right to left); Greek and Cyrillic with color emoji; and a wrapping paragraph that is clipped at the bottom of its tile. Header redraws (hover, press, dots) replay all of this clipped, so the layout cache is exercised on every frame while dots animate.
- Validation: `dotnet build` passes and 163 unit tests pass. The agent has not run the window. Awaiting the user's manual check: the label is crisp, centered, and the button looks right at the monitor's DPI; the long title ends in an ellipsis and does not spill out of its tile; the wrapping paragraph wraps and is cut off cleanly at the tile's bottom; Japanese, Arabic (reading right to left), Greek, Cyrillic, and the color emoji all render (no empty boxes, no emoji in black and white); text stays sharp during hover/press redraws; no visible slowdown while dots animate (the dots' frame statistics should still be small); and the cache report on dismissal shows mostly hits.
- Known limits, as planned: no editing, hit-testing, per-range formatting, wrapping measurement, or font choice beyond a family name; fonts missing from the machine fall back silently; text on a scaled visual is a stretched bitmap during animations.
- Next small step: depends on the check; then text selection and a single-line editable field, in the staged order from the renderer decision.

### Handoff record: stage 4 addendum, dots bud from the previous dot (user-verified; committed)

- Manual check: the user reported that the first dot animates (it pops in; it cannot bud because there is no previous dot, as designed), every later dot animates "phenomenally" (budding out of the previous one), rapid clicks chain, there is no flicker or tearing, and CPU use peaked at 0.3% and then settled to idle. Console output from a run of 26 rapid activations: 202 frames; redraw CPU time per frame averaged 0.43 ms with a longest of 1.00 ms (record and submit time, not GPU time); longest gap between frames 21.4 ms (about 1.3 frames at 60 Hz, over a run of many overlapping clicks). Reading: the per-frame redraw of a dirty rectangle with the whole content replayed clipped costs about 2.6% of a 16.7 ms frame at this content size, so animating non-visual elements by redrawing is viable here; the cost scales with the number of shapes submitted, so culling shapes outside the dirty rectangle is the first optimization if content grows. Dots stop being added at 24 (the cap), so activations beyond that add no dot (the log still counts them).

- Request: animate each new header dot coming out of the previous one like a cloning cell, as a test of animating elements that are not their own visuals (the dock draws everything into one surface).
- Approach: per-frame partial redraw. `DotStrip.cs` (pure, 14 tests; 154 tests pass) gives each dot's shape as a function of time. A new dot buds from where the previous dot is at that moment: its right edge stretches toward its slot while its left edge lags (so a capsule stretches out of the previous dot, never narrower than a dot), the height pinches to as little as 70% at the neck, then it separates and settles over 0.4 s. The first dot has nothing to bud from, so it pops in from its slot's center with a small overshoot. Dots added in quick succession follow the previous dot's live shape. Dots are now capsules (fully rounded). The dots' rectangle (all slots plus 8 logical units of margin, over the header's height) is redrawn through `FloatingPanel.Redraw` every frame, and frames are produced only while a dot is moving, plus one final frame for the settled state. `DockController.IsAnimating` and `Tick` now drive both the panel animation and the dots; the dots keep moving during a dismissal, and are settled when the dock is next laid out.
- The console reports, when the dots settle: frames, average and longest redraw CPU time per frame (record and submit time, not GPU time), and the longest gap between frames. This is the evidence for the per-frame redraw strategy; the alternative from the stage 3 notes (promoting an element to a temporary visual) is not built.
- Validation: `dotnet build` passes and 154 unit tests pass. The agent has not run the window. Awaiting the user's manual check: does each new dot visibly stretch out of the previous one and separate (and the first pop in); do rapid clicks chain smoothly; any flicker, tearing, or visible seams at the redraw rectangle's edges (especially near the dock's rounded top-left corner); the printed frame times; and idle CPU after the dots settle.
- Not done: culling draw calls outside the dirty rectangle (the whole content is still submitted, clipped), a metaball-style smooth neck (it is two shapes overlapping), and removing dots.

### Handoff record: stage 4, first interactive element (user-verified; not committed)

- The dock now has a header strip with one button (right-aligned, 128x36 logical units, plus sign) above the placeholder tiles. Run `dotnet run -- dock`, press Win+Space (or the fallback hook), then try the button.
- Pure code with tests (140 tests pass): `ButtonModel.cs` (`ButtonModel`: hover, press, release, capture lost; the caller hit-tests and passes `inside`. A press starts only inside the button. While held it looks pressed only while the pointer is over it, and dragging out shows Normal while staying armed. Releasing over it activates it; releasing elsewhere or losing capture cancels, so it cannot stay stuck pressed. A press that starts on the background never activates the button even if released over it. `ButtonResult` reports Changed (needs redraw), Activated, and CaptureWanted) and `DockContentLayout` (header and button rectangles in pixels at any DPI). Hit-testing reuses `HitTesting.Contains`.
- Native: `InputRegion` gained `PointerMoved`, `ButtonDown` (return true to capture), `ButtonUp`, and `CaptureLost`; the input window procedure decodes signed client coordinates, calls `SetCapture` when asked, and on `WM_LBUTTONUP` reports the release before calling `ReleaseCapture` (otherwise the resulting capture-changed message would cancel the press before it could activate). `FloatingPanel.CreateInput(title, region)` and `FloatingPanel.Redraw(dirtyRect)` (replays the draw callback clipped to the rectangle and commits) were added. The input window is exactly the dock's rectangle, so its client coordinates are the dock's pixels. `NativeMethods.txt` gained `GetCapture`, `ReleaseCapture`, `SetCapture`, `WM_CAPTURECHANGED`, `WM_LBUTTONUP`.
- Redraw policy: only when the button's appearance changes, and only the button's rectangle (plus 2 pixels) or, after an activation, the header strip (which shows one dot per activation, up to 24, because there is no text yet). No timers or frames are involved for hover and press. The draw callback still submits every draw call, clipped to the dirty rectangle; culling by the dirty rectangle is a later optimization. The dock content (`DockContent` in `Dock.cs`) holds the state the drawing reads.
- Console output: each release (activated or not), and capture loss, is logged.
- Validation: `dotnet build` passes and 140 unit tests pass. Manual check: the user ran the checklist (hover, press, release activation, drag off and release elsewhere, drag off and back, background press, dismiss while held, flicker, idle) and reported all positive, with no noticeable CPU use. Individual results were not itemized.
- Not done: rounded-corner hit-testing (the button hit area is its rectangle), cursor changes, keyboard activation and focus (the dock is non-activating), pressed-state animation, double-click, and right button.
- Next small step: stage 5, text (DirectWrite) behind a measurement service, starting with a label on the button.

### Handoff record: stage 2 slice 2d, dock summoned by Win+Space (user-verified; committed)

- Manual check: the user ran it with their other program holding Win+Space. The dock fell back to the keyboard hook, the hook summons and dismisses the dock, the tray icon works, and `dotnet run -- statusbar` is unchanged after the refactor. The user accepted the spike. Not individually reported: the dock's size and position, click capture and pass-through, whether the Start menu stayed closed and the input-language switch stayed quiet in hook mode, and whether the other program stopped receiving the key.

- Run with `dotnet run -- dock`. Win+Space (a global hotkey via `RegisterHotKey`, `MOD_WIN | MOD_NOREPEAT`, `VK_SPACE`) shows the dock on the monitor under the cursor, rising in from below with the summon animation (a negative travel of -60 mirrors the bar's drop); pressing it again dismisses it. Toggling during a dismissal recovers the dock (glides back from the last frame); toggling during a summon is remembered and applied when it finishes (twice cancels). The dock has its own tray icon with Close. The key combination is two constants in `Dock.cs`.
- Win+Space is the Windows input-language switcher, and the user also has another program of their own that uses it, so `RegisterHotKey` can fail with error 1409 (confirmed on the user's first run). Windows has no API that says who owns a combination; the failure is only error 1409.
- Hotkey fallback (implemented, awaiting the user's check; decided with the user for this test app): if `RegisterHotKey` fails with 1409 the dock logs why and falls back to a low-level keyboard hook (`KeyboardHookHotKey.cs`, `WH_KEYBOARD_LL`), which sees key presses before hotkey registrations and so takes the combination over from whatever owns it for as long as the dock runs. Pure logic is `HotKeyChord.cs` (`ChordTracker`: swallows the trigger key's press, auto-repeat and release only when exactly the required modifiers are held; modifier keys are never swallowed; reports a single trigger per press; asks for the Start menu to be masked when the chord includes the Windows key) with 12 tests. Native details: the hook procedure compares and returns, reads modifier state with `GetAsyncKeyState` only for the trigger key, ignores injected input, and posts the real work to a hidden window to run on the UI thread (the hook has a time limit); for Win chords it injects a press and release of the unassigned key `VK_E8` so releasing the Windows key does not open the Start menu (the AutoHotkey technique; unverified here). Known limits: the hook does not see keys typed into elevated windows unless the program is elevated; it runs for every key press system-wide while installed; two programs hooking the same key fight by install order (the later hook runs first); antivirus tools may flag keyboard hooks; modifier state is read at the trigger press, so a modifier held before the hook started is handled.
- Decision for the real application (the separate project): prefer `RegisterHotKey`; provide a system setting to use the keyboard hook instead, and warn the user that the combination was already in use by something else (without naming it, since Windows cannot say).
- Unverified: whether releasing the Windows key after the hotkey opens the Start menu in hook mode.
- Size: the "Large" preset is 2/3 of the monitor's work-area width and 2/5 of its work-area height (the user said monitor size; the work area keeps it clear of a taskbar and the numbers differ only by the taskbar), centered horizontally, lifted 12 logical units off the bottom of the work area, with a 20-unit corner radius and a larger shadow (sigma 12, margin 36, offset 6, 50%). New pure code `DockLayout.cs` (`DockPreset`, `DockPlacement.Bottom` reusing `BarLayout`, `DockVisibilityModel` with `DockCommand`) with `DockTests.cs`. Content is placeholder tiles (a grid of rounded rectangles) on a translucent panel; no text yet. Like the bar the dock is non-activating, so it takes no keyboard focus; it is closed by the hotkey toggle or the tray icon, and does not dismiss on an outside click (not requested).
- Refactor (the bar's behavior is meant to be unchanged): the pieces shared by the bar and dock moved into `FloatingWindows.cs` (window classes, visual and input windows, the click-through restyling, the message loop with frame mode only while animating, and callback failure reporting), `FloatingPanel.cs` (`FloatingPanel`: the visual tree, shadow, animation presentation and input window for one rounded panel; `PanelStyle`; `PanelAnimator`, which runs summon, dismiss and recover from elapsed time and commits the hidden first frame before showing), and `GlobalHotKey.cs`. `StatusBar.cs` was reduced to its controller and drawing. `NativeMethods.txt` gained `RegisterHotKey`, `UnregisterHotKey`, `HOT_KEY_MODIFIERS`, `WM_HOTKEY`.
- Validation: `dotnet build` passes and 123 unit tests pass. The agent has not run any window. Awaiting the user's manual check: (dock) the hotkey registers with `RegisterHotKey`, or the log says it fell back to the keyboard hook and the hook then summons the dock with Win+Space (and the Start menu does not open on release, and the input-language switch does not fire); the dock appears on the cursor's monitor at the right size and position with the rise-in animation; pressing again dismisses it and pressing mid-dismissal recovers it; clicks on the dock are captured and clicks on its shadow pass through; no focus stealing; tray icon and Close; and (regression) `dotnet run -- statusbar` still behaves as before the refactor: hover-summon, dismissal, interruption, no flash.
- Next small step: depends on the hotkey result; then the taskbar/Alt+Tab setting and display/DPI change handling.

### Handoff record: stage 2 slice 2c, hover-summon (user-accepted as the baseline; committed)

- Scope decision (user): the status bar is a test of the bar visual composition concept, to be remade in a separate project. It is accepted as a baseline once it shows the concept well. Per-summon window creation is a higher-level choice that could easily become show/hide of a persistent window, so persistent windows, outgoing-bar "ghosts", and a summon-latency timing line are deferred, not needed here. The interruption amendment and the commit-before-show fix below were accepted by the user without an explicit item-by-item check report; the user later re-checked quick monitor switches after the commit-before-show fix and reported no flash: the previous bar dismisses and the new monitor gets a fresh summon animation.

- Manual check (first version): the user reported the bar starts hidden, animates its summon when the cursor reaches the top edge, and summons on another monitor when the cursor goes there. Reported problem: hovering another monitor during the dismiss animation did not stop the dismissal before summoning. Clicking the bar does not focus anything (nothing focusable), so Ctrl+C in the terminal does not close it while the bar has focus; the user says that is fine because the tray icon is the way to close. CPU use was too low to see a change in the hidden or visible states (not a measurement, only that no load was visible).
- Amendment for interruption (implemented, awaiting the user's manual check): `BarVisibilityModel` now interrupts a dismissal. Re-entering the same monitor's hot zone issues `Recover`: the bar glides from the last frame shown back to rest (`Transitions.Recover` with `Presentation.Lerp`, 0.2 s, eased, so there is no jump), and finishing counts as a finished summon. Entering another monitor's hot zone issues `DiscardBar` then `Summon`: the old bar is removed at once and the new one summons. A summon is still not interrupted, but a hot zone on another monitor entered during one now moves the bar when the summon finishes (previously the bar would stay stuck on the first monitor). `BarController` tracks the animation kind and the last presentation. 97 unit tests pass (new tests for recover, discard, move-after-summon, and `Recover`/`Lerp` math); the model's earlier tests that asserted "never interrupt" were replaced. Build passes; the agent has not run it. Please check: hover the same monitor's edge mid-dismissal (it should glide back, not restart), and the other monitor's edge mid-dismissal (the old bar should vanish immediately and the new one summon).

- Flash on quick monitor switches (user report): analysis from the code, not observed. Windows are created and destroyed per summon (not moved). Suspects, most likely first: (1) `StartSummon` set the invisible first frame but did not `Commit` before `Show`, so the bar could appear at rest until the first tick; fixed by committing before showing (build passes; awaiting the user's check); (2) the old bar is destroyed instantly when another monitor is entered mid-dismissal (an abrupt pop); (3) the window is shown before being made layered and click-through. If a flash remains, the next step is to let outgoing bars finish their dismissal as independent "ghosts" while the new one summons (one logical bar in the model, the controller owning several visual instances, only the active one interactive), and only then consider persistent per-monitor bar windows.

### Original record for this slice

- The status bar is now hidden until the cursor touches the top edge of a monitor, and is dismissed about half a second after the cursor leaves it, using the agreed defaults (one bar, on whichever monitor's edge is hovered).
- New pure code with tests (90 pass): `BarVisibility.cs` (`BarVisibilityModel`, a state machine Hidden/Summoning/Visible/Dismissing. Events: hot zone entered/left per monitor, bar entered/left, dismiss timer elapsed, transition finished. Returns commands: Summon on a monitor, BeginDismiss, ArmDismissTimer, CancelDismissTimer. Transitions are never interrupted: an event during a summon or dismiss is remembered and acted on when it finishes, e.g. re-entering during a dismissal summons again, and hovering another monitor dismisses the bar and then summons it there. The model forgets the cursor-over-bar state when the bar is removed, because a destroyed window sends no leave message) and `BarPlacement.TopEdgeZone` (a 2-unit strip on a monitor's full bounds, at least 1 pixel).
- `StatusBar.cs` was rewritten around a `BarController`: one invisible, non-activating, topmost hot-zone window per monitor (from the new `Monitors.All()` using `EnumDisplayMonitors`) reports hover with `TrackMouseEvent`; the bar (`BarWindow`) is created on a summon and destroyed after a dismissal. Summon and dismiss reuse the spike's `Transitions` with a 50-unit travel; the group visual carries the animated offset and scale about the bar's center, the bar and shadow visuals each carry their own opacity (an effect group on a parent applying to its children was not verified, so it is not relied on). The first (invisible) frame is applied before the window is shown. The bar's input window is created only at rest (after the summon) and destroyed when a dismissal starts. The dismiss delay is a one-shot `SetTimer` with a callback, started on leave and cancelled on re-enter (no polling). Frames are produced only while animating (the spike's `PeekMessage`/`DwmFlush` loop, otherwise blocking `GetMessage`). Closing: the tray icon's Close calls `PostQuitMessage`; Ctrl+C posts `WM_QUIT` to the UI thread with `PostThreadMessage`. Shutdown disposes the tray icon, then the controller (timer, bar, hot zones), then the devices. The earlier `plain` diagnostic option was removed.
- `NativeMethods.txt` gained `EnumDisplayMonitors`, `GetCurrentThreadId`, `PostThreadMessage`.
- Known limitations: monitors are enumerated once at startup (no hot-plug or DPI-change handling); the input window is the resting rectangle only; a summon with the cursor already resting over the bar's area is not specially handled; the window is only the bar plus its shadow margin, so the 50-unit drop is clipped to the window and reads as a slide from above; the 2-pixel hot zone blocks clicks on the top 2 pixels of apps beneath it (accepted); fullscreen apps and a taskbar at the top were not considered.
- Validation: `dotnet build` passes and 90 unit tests pass. The agent has not run the window. Awaiting the user's manual check: the bar is hidden at startup; touching the top edge summons it with the animation on that monitor; moving onto the bar keeps it; leaving dismisses it after about half a second; re-entering during the dismissal brings it back; moving to another monitor's top edge moves the bar there; no activation or focus stealing; clicks on the bar are captured and clicks on the shadow pass through; idle CPU is quiet while hidden and while visible; tray Close and Ctrl+C both exit cleanly with no leftover windows or ghost icon.
- Next small step: the dock window with its own tray icon.

### Handoff record: stage 2 slice 2b, tray icon with Close (user-verified, committed)

- New `TrayIcon.cs`: a notification-area icon with a right-click menu containing one command, Close. It owns its own hidden, never-shown window (not the bar's windows, which are non-activating and click-through), which receives the shell's callback message (`WM_APP + 1`; the low word of lParam is the mouse message). Right-click (`WM_RBUTTONUP` or `WM_CONTEXTMENU`) shows the menu at the cursor with `TrackPopupMenuEx` (`SetForegroundWindow` first so the menu dismisses on an outside click, and `WM_NULL` afterwards, as documented for tray menus); Close calls the supplied action, which for the status bar is `RequestClose` (posts `WM_CLOSE` to the visual window, so shutdown is the same clean path as Ctrl+C). The icon is added with `Shell_NotifyIcon(NIM_ADD)`, removed on dispose (`NIM_DELETE`), and added again if Explorer restarts (the registered `TaskbarCreated` message). Window lookup uses a handle-to-instance map so the dock can have its own icon. Managed exceptions in the callback are reported to the console and never escape it. The icon is the system's generic application icon for now. `Ctrl+C` still closes the bar.
- `StatusBar.Run` creates the tray icon after the bar (so it is removed first on shutdown). `NativeMethods.txt` gained `AppendMenu`, `CreatePopupMenu`, `DestroyMenu`, `LoadIcon`, `RegisterWindowMessage`, `SetForegroundWindow`, `Shell_NotifyIcon`, `TrackPopupMenuEx`, `IDI_APPLICATION`, `TRACK_POPUP_MENU_FLAGS`, `WM_APP`, `WM_CONTEXTMENU`, `WM_NULL`, `WM_RBUTTONUP`.
- Project change: `Shell_NotifyIcon`'s structure layout depends on the CPU architecture, so CsWin32 refuses to generate it for AnyCPU. `ScratchGround.csproj` now sets `<CsWin32PlatformTarget>x64</CsWin32PlatformTarget>`; the project is still AnyCPU, but only x64 layouts are generated. Limitation: running as 32-bit or ARM64 would use the wrong structure sizes for the shell call.
- Validation: `dotnet build` passes and 69 unit tests pass (no pure logic was added). The agent has not run the window. Manual check: the user ran it and reported everything was correct (icon in the tray, Close menu, clean exit, no ghost icon, Ctrl+C). Not tested: Explorer restart re-adding the icon.
- Next small step: hover-summon, with the decisions recorded below.

### Handoff record: stage 2 slice 2a, status bar window (appears and works; committed)

- Run with `dotnet run -- statusbar` (`Program.cs` branches on the argument). A floating bar along the top of the work area of the monitor under the cursor: 32 logical units tall, 12 of padding left and right, a 6 top margin, rounded (12) and translucent with placeholder pills, and a soft shadow (sigma 6, margin 18, offset 3, 45% opacity). No text yet.
- Two windows: a click-through visual window (`WS_EX_NOREDIRECTIONBITMAP | TOOLWINDOW | NOACTIVATE | TOPMOST | LAYERED | TRANSPARENT`, the bar plus a 21-unit shadow margin) and an invisible, non-activating input window exactly the bar's rectangle, limited to its rounded shape with `SetWindowRgn`, which captures clicks on the bar and reports hover (`TrackMouseEvent`) with no polling and no timer. Clicks on the shadow margin pass through to the apps beneath. Closing: `Ctrl+C` in the terminal posts `WM_CLOSE` to the visual window (thread-safe), which destroys both windows and quits cleanly; the tray icon is the next slice.
- New pure code, with tests (69 tests pass): `BarLayout.cs` (`BarPreset`, `BarLayout` with the visible bar and window rectangles and `VisualInWindow`, `BarPlacement.Top`; `PixelRect.Inflate` added in `Placement.cs`), and `Shadow.cs` (`ShadowStyle` with pixel margin, reach, border and tile size, and `NineSlice.Compute`). The nine-slice border is now the margin plus a reach of two sigma or the corner radius, whichever is larger (the spike used a fixed two margins), because a 32-unit bar is too thin for a 30-unit border; the shadow surface must be at least twice the border in each direction.
- New native code extracted from the spike's proven pieces: `ComOwner.cs` (release COM objects in reverse), `GraphicsDevices.cs` (the shared Direct3D, Direct2D and DirectComposition device chain, `DrawIntoSurface` with the DPI/offset/clip rules, `FillRoundedRectangle`, and `DrawShadow` with a cached nine-slice tile per DPI and style), and `StatusBar.cs` (class registration, the two window procedures, `BarWindow`). Shared devices: the dock is expected to reuse `GraphicsDevices`. `NativeMethods.txt` gained `PostMessage`.
- Validation: `dotnet build` passes and 69 unit tests pass. The agent has not run the window. Awaiting the user's manual check, with the cursor on the target monitor: placement and size (inset from the sides and top, rounded, translucent, shadow not cut off at the window edges at 150% DPI); absent from the taskbar and Alt+Tab; always on top; clicking the bar does not take focus (type in another app, click the bar, keep typing); a click on the bar does not reach the app beneath (the console prints it); a click on the shadow margin or just above the bar does reach the app beneath; hover prints as the cursor crosses the bar's rounded edge; `Ctrl+C` closes both windows and the process exits; idle behavior (no timer, so no wakeups); and which monitor it picks when the cursor is on a second monitor.
- Known limitations: placement is computed once at startup (no `WM_DPICHANGED` or display-change handling); no tray icon yet; no taskbar/Alt+Tab setting; no device-loss recovery; single-instance window lookup (a second bar needs a handle map); the window's top extends above the monitor by the shadow margin minus the top margin, which is invisible.
- First manual run: the user reported that no status bar appeared (also not when moving the mouse to the top edge). Cause not yet confirmed. Suspected: the visual window was created already layered and click-through, whereas the spike proved the order of building the composition tree and showing the window first and applying those styles afterwards. Changed to the spike's order (`MakeClickThrough` runs after `Show`), added a startup printout of whether each window is visible and its actual rectangle, and added `dotnet run -- statusbar plain`, which skips the layered, click-through styling for diagnosis only. Result of the next run: the bar appears on the monitor where it was started, so applying the layered, click-through styles after the window is shown fixes it (the original cause is now consistent with the creation order, though the `plain` variant was not needed). The user's other checks (taskbar and Alt+Tab, focus, click blocking and pass-through, hover output, Ctrl+C, DPI) were not reported individually. Observation: moving the cursor to another monitor does not move the bar or create another one; placement is computed once at startup by design, and the user expected either following or summoning, which is a feature to design (see the questions in the next bullet).
- Decisions for cursor-driven behavior (the user accepted these defaults): the bar is normally hidden and summoned by hovering the top edge of a monitor; there is one bar that appears on whichever monitor's top edge is hovered (the current-cursor-monitor behavior); it is dismissed when the cursor leaves the bar, after a short delay of about half a second (a one-shot timer started on mouse-leave, so there is still no polling); the hot zone is an invisible, non-activating input window about 2 pixels tall along the top edge of each monitor, which blocks clicks on those pixels of the apps beneath it (event-driven, no idle cost). The summon and dismiss animations from the spike (`Transitions.Summon` and `Dismiss`) are reusable. Order: tray icon with Close first, then hover-summon.
- Next small step: slice 3b, the tray icon with Close, and the hover-summon slice once the questions above are answered.

### Handoff record: stage 3 slice 3g addendum, input window mode (user-verified, committed)

- Added a sixth input mode, `InputWindow` (`I` cycles to it): the spike window becomes fully click-through (`WS_EX_LAYERED | WS_EX_TRANSPARENT`, set once, no timer) and topmost, and a separate empty input window is created over the same rectangle with `WS_EX_NOREDIRECTIONBITMAP | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST`. The input window has no composition target, so it shows nothing; `SetWindowRgn` limits it to exactly the panel's rounded rectangle (no pad). Its own window procedure (`InputWndProc`) returns `HTCLIENT` from `WM_NCHITTEST`, reports hover with `TrackMouseEvent(TME_LEAVE)` (`WM_MOUSEMOVE` first entry and `WM_MOUSELEAVE`), and reports clicks with the zone from `Classify`. `ApplyWindowRegion` now takes a target window and pad. Leaving the mode destroys the input window and restores the style and topmost state. In this mode the spike window cannot be clicked or dragged; Alt+Tab back to press keys.
- Purpose: test the approach that lets the bar block clicks on its body, pass clicks through the shadow margin, and report hover, all without polling.
- Validation: `dotnet build` passes. The agent has not run the window. Manual check: the user ran it with another app behind the margin and reported that it worked: the two-window design gives click-through over the margin, blocking over the panel, and hover, with no polling timer. Because the input window never activates, clicking it does not give keyboard focus to the spike window, so Escape does not close it; that is the intended non-activating behavior (close from the terminal with Ctrl+C, or Alt+Tab to the spike window). Not individually recorded: focus staying with the app underneath, the exact hover output, flicker, and stacking.
- Next small step: build the status bar on the two-window design.

### Handoff record: stage 3 slice 3g (user-verified, committed)

- Goal: how the window handles input over its transparent margin and how a large window can avoid blocking apps beneath it. Five switchable input modes, cycled with the `I` key (the current mode is printed with a description):
  1. `CaptureAll`: the baseline; the whole window drags and captures every click.
  2. `HitTestTransparent`: `WM_NCHITTEST` returns `HTCAPTION` over the panel (drag), `HTCLIENT` over visible cards (clicks), and `HTTRANSPARENT` over the margin. Documented to pass through only to windows on the same thread, so expected not to reach other apps.
  3. `WindowRegion`: `SetWindowRgn` restricts the window to the panel plus a 2-unit pad, as an aliased round-rect region. Also clips drawing, so cards or shadows past the panel edge should be cut off.
  4. `ClickThroughToggle`: `WS_EX_LAYERED | WS_EX_TRANSPARENT`, with `WS_EX_TRANSPARENT` switched on over the margin and off over the panel and cards by a 30 ms timer that polls the cursor (the window receives no mouse input while transparent). Unknown: whether a layered style is compatible with a `WS_EX_NOREDIRECTIONBITMAP` DirectComposition window (it might show nothing).
  5. `TightWindow`: at rest the window is just the panel's rectangle; the root visual is shifted by the inset so the content does not move on screen. `A` grows the window to the full envelope for the animation and shrinks it afterwards. Unknown: whether resizing the window and committing the offset shows a one-frame jump.
- New pure code `HitTesting.cs` (`HitTarget`, `Contains` with left/top inclusive and right/bottom exclusive, `Test` returning the topmost target, `ScaledAboutCenter`) with `HitTestingTests.cs` (13 tests including negative coordinates). `dotnet test ScratchGround.Tests` passes 47/47.
- Hit-testing follows the visible geometry: `Layer.CurrentBounds()` returns the resting offset plus the animated offset, scaled about the center by the resting and animated scale, and `Layer.IsVisible` is false once a card is effectively faded out. `Scene.Classify` tests visible cards (topmost first, following `Z`), then the panel, then the margin. Clicks on cards (the only client areas) print the zone to the console. Hit regions are plain rectangles; rounded corners and rotated transforms are not accounted for. The panel and card rectangles are the interactive area; shadows are not.
- `WM_NCHITTEST` screen coordinates and `WM_LBUTTONDOWN` client coordinates are decoded as signed 16-bit values. Window geometry comes from `GetWindowRect` each time, so dragging the window does not leave stale coordinates. `NativeMethods.txt` gained `CreateRoundRectRgn`, `DeleteObject`, `GetWindowLong`, `GetWindowRect`, `KillTimer`, `SetLayeredWindowAttributes`, `SetTimer`, `SetWindowLong`, `SetWindowPos`, `SetWindowRgn`, `HTCLIENT`, `LAYERED_WINDOW_ATTRIBUTES_FLAGS`, `SET_WINDOW_POS_FLAGS`, `WINDOW_LONG_PTR_INDEX`, `WM_LBUTTONDOWN`, `WM_TIMER`. (`GetWindowLongPtr`/`SetWindowLongPtr` are not generated for this target; the extended style fits in 32 bits so the `Long` forms are used.)
- Validation: `dotnet build` passes and 47 unit tests pass. The agent has not run the window. Manual check: the user ran all five modes with another app behind the margin and reported that every expectation was met, and that the layered window (mode 4) works: the window keeps its layered look and click-through is precise to what is shown. No visual issues, flicker, hit-test errors, or movement were seen in any mode. Taken from that report and the expectations above: `HTTRANSPARENT` does not pass clicks to other apps; `SetWindowRgn` clips drawing to the region; `WS_EX_LAYERED | WS_EX_TRANSPARENT` toggling is compatible with a `WS_EX_NOREDIRECTIONBITMAP` DirectComposition window and gives precise cross-app click-through; the tight window grew and shrank without a visible jump. `Q` squish click test: the user reports that hit-testing follows the visual element (the card's old resting area no longer counts as the card), which is the intended behavior. Not recorded: whether tight-window mode clipped any shadow past the panel edge.
- Design considerations from the results (agent, to settle in the findings): mode 4 polls the cursor every 30 ms for as long as it is active, which conflicts with the idle principle (no wakeups when nothing is happening). A combined design avoids that: a tight window at rest (no margin to block, no polling), growing to the envelope during an animation with the click-through poll running only while animating, and shrinking back afterwards. The catch is shadows: a window tight to the visible shape cannot show a shadow outside it, so for shapes with shadows the rest window must include the shadow margin, and that margin blocks clicks to apps beneath unless click-through polling stays on. Accepting a small blocked margin at rest, or keeping the shadow margin small, are the alternatives.
- Not testable by the agent or likely by the user: negative-coordinate monitors and mixed-DPI monitors (not recorded).
- Next small step: slice 3h (findings write-up), after recording the results.

### Handoff record: stage 3 slice 3f (user-verified, committed)

- Each card now has a shadow as a separate visual behind it. `CreateShadow` makes a shadow visual with its own surface (the card plus a 30-logical-unit transparent margin on every side), its own opacity effect group, and its own scale transform about the card's center (expressed in the shadow's coordinates, so the shadow's offset scales with the card). The shadow is shifted 8 logical units down, uses sigma 10 and 50% black, and is grouped with the card under a group visual that the root orders and offsets, so shadows follow the card's offset, z-order (`Z`), opacity, scale (`Q`), and animation (`A`). `Layer` keeps `Shadow*` state and applies opacity and scale to both visuals.
- Method 1 (blue card): `RenderShadowWithEffect` renders the card's silhouette (opaque black rounded rectangle) into a TARGET bitmap, applies the Direct2D Shadow effect (`CLSID_D2D1Shadow`, blur standard deviation and color set through `SetValue` with raw bytes), and draws the effect output into the shadow surface. Method 2 (orange card): `RenderShadowNineSlice` blurs a small tile once (border two margins wide, around a 2-pixel flat center, because the blur reaches a margin outside and a margin inside the edge) and draws nine stretched regions into the shadow surface. Both cards now use drawn rounding (the clip code remains in `CreateLayer` but nothing uses it; a clipped layer cannot also have a shadow in this spike).
- Refactor: `DrawIntoSurface(surface, width, height, dirtyRect, draw)` is the shared surface draw (DPI, offset, clip, clear); `DrawSurface(layer, dirty)` calls it. New helpers: `CreateTargetBitmap`, `DrawIntoBitmap`, `CreateShadowEffect`, `DrawEffectOutput`.
- Key `X` re-renders both shadows 30 times and prints the CPU time per call (time to record and submit the Direct2D work, not GPU time). `NativeMethods.txt` gained `CLSID_D2D1Shadow`, `D2D1_SHADOW_PROP`, `D2D1_PROPERTY_TYPE`, and `ID2D1Effect`.
- Validation: `dotnet build` passes. The agent has not run the window. Manual check: the user ran it and reported that the shadows work and follow the overlays when they animate, with a screenshot showing both cards with shadows (the orange card overlapping the blue one, the blue card's shadow visible beside it). The console in that screenshot showed a transition line: 19 frames in 290 ms, average 15.3 ms per frame, longest gap 25.3 ms, then idle. `X` timings from the user's console (CPU time to record and submit, not GPU time, over many presses): Shadow effect about 0.2-0.5 ms per call, nine-slice about 0.02-0.08 ms, so nine-slice is roughly 10x cheaper; both are small against a 16.7 ms frame. Neither shadow is re-rendered during an animation (only visual properties change), so the cost matters only when a shadow's size changes. Transitions in the same log that overlapped `X` presses showed a longest frame gap of 34-36 ms versus 17.7 ms for clean runs (average about 16 ms per frame throughout), which is consistent with `X` blocking the UI thread for a frame. Decision (agent recommendation, not yet confirmed by the user): nine-slice is the default shadow for rounded rectangles; the Shadow effect is for arbitrary silhouettes. Not recorded: any visible difference between the two methods, nine-slice seams.
- Unverified assumptions to check: that the effect's blur standard deviation is in DIPs and scales with the DPI (the two shadows should match in extent if so); that `DrawBitmap` with linear interpolation does not leave seams between regions; that the shadow margin (30 units, three sigma) is large enough that the shadow does not look cut off at its surface edge; whether a translucent card (92% alpha) showing the shadow through it looks wrong.
- Next small step: slice 3g (input over transparent margins and visuals outside the window).

### Handoff record: stage 3 slice 3e (user-verified, committed)

- New pure code in `Animation.cs`: `Presentation` (offset X/Y in logical units, scale X/Y about the center, opacity), `Easing` (`OutCubic`, `InCubic`, `OutBack` for overshoot, `OutBounce`), and `Transitions.Summon`/`Dismiss` as pure functions of elapsed seconds. Summon (0.8 s): drops from 90 logical units above with a bounce, fades in over the first 30%, starts squeezed and tall (0.7 x 1.35) and settles through an overshoot to 1 x 1. Dismiss (0.28 s): lifts 36 units, flattens to 0.25 height, widens to 1.15, and fades to 0. Nothing in it depends on how an element is rounded or rendered.
- `AnimationTests.cs` adds 22 tests (easing endpoints and clamping, overshoot and bounce bounds, summon/dismiss start and end states, monotonic opacity, positive scale, negative time). `dotnet test ScratchGround.Tests` passes 34/34.
- `CompositionSpike.cs`: `Layer` now separates resting state (offset, base opacity, base scale) from presentation. `SetPresentation` applies an animated `Presentation` on top of the resting state (offset added, scale multiplied, opacity multiplied), so the resting layout is never modified and the 1/2/Q/arrow keys still work during and after animation. Both cards animate with the same presentation: the blue card (drawn rounding) and the orange card (rounded clip following the scale).
- Frame scheduling: when `Scene.IsAnimating`, the message loop drains messages with `PeekMessage`, calls `Tick()` (computes elapsed time from `Stopwatch`, applies the presentation, `Commit`), then `DwmFlush` to wait for the next composition. When the transition finishes the loop goes back to blocking `GetMessage`, so the app is idle with no frames. `Tick` uses elapsed time, not a frame count, so duration is the same at any refresh rate. If `DwmFlush` fails the loop sleeps 8 ms rather than spinning. Per-transition statistics (frames, average and longest frame gap) are printed to the console.
- Key `A` dismisses the cards, or summons them if hidden. It is ignored while a transition runs; interruption and reversal are a stage 7 question. `NativeMethods.txt` gained `DwmFlush`, `PeekMessage`, `PEEK_MESSAGE_REMOVE_TYPE`, and `WM_QUIT`.
- Validation: `dotnet build` passes and 34 unit tests pass. The agent has not run the window. Manual check: the user ran it and reported that it looks and feels great, that performance never spikes, and that the visual is consistent. Not recorded: the printed frame statistics, idle CPU in Task Manager, and `Q` combined with `A`.
- Design note (agent, from discussion): the compositor does the compositing (surfaces are never redrawn during the animation), but the animation values are computed on the CPU each frame and pushed to visual properties, so this is CPU-driven animation of compositor properties, not compositor-run animation. Elements that live inside a shared surface (for example buttons) should not each get a surface. Candidate approaches: (a) animate by redrawing a dirty rectangle each frame using the same `Presentation` in the draw transform (good for small in-place effects, crisp text, limited to the surface bounds); (b) promote the element to a temporary visual while it animates and demote it afterwards (good for large movement; needs the parent redrawn without it and a z-order plan, since a promoted visual sits above the parent's whole surface). `Presentation` and `Transitions` are reusable for both because they do not depend on how the result is applied.
- Open: `DwmFlush`-paced frames vs `WM_TIMER` or the compositor clock for timing; only translation, scale and opacity are animated here (no rotation); interruption/reversal; hit-testing through the presentation.
- Next small step: slice 3f (shadow as a separate visual).

### Handoff record: stage 3 slice 3d (user-verified, committed)

- Goal: compare drawn rounding with a rounded visual clip, including under non-uniform scale (squish/stretch).
- `CompositionSpike.cs`: the blue card (overlay 1) draws its rounded corners into its surface. The orange card (overlay 2) has a plain rectangle in its surface; a container visual carries an `IDCompositionRectangleClip` with 14 logical units of corner radius, and holds the content visual. Both content visuals have an `IDCompositionScaleTransform` about their center. `Layer` now has an `Outer` visual (the container for the orange card, otherwise the content visual) that the root orders and offsets, plus `Clip`, `Scale`, and `SetScale`. When scale changes, the clip rectangle is set to the scaled bounds, so the clip's radius stays constant while the content stretches. The cards now start side by side (blue left, orange right); arrow keys still move the orange card, `Z` still swaps z-order.
- New key `Q` cycles scale presets on both cards at once: rest, squish (1.25 x 0.55), stretch (0.75 x 1.30). `NativeMethods.txt` gained `IDCompositionRectangleClip` and `IDCompositionScaleTransform`.
- Questions to answer by looking: (1) At rest, which corner edge is smoother (drawn vs clip)? (2) Under squish/stretch, do the blue card's drawn corners become elliptical and the text bar stretch, while the orange card's clipped corners stay circular? (3) Does either look blurry or jagged when scaled? (4) Does moving the orange card over the blue one, and `Z`, still look right with the container/clip? (5) Anything cut off or misaligned when the clip follows the scale?
- Validation: `dotnet build` passes. The agent has not run the window. Manual check: the user ran it, sent screenshots at rest, squish, and stretch, and reported that it behaves as described.
- Decision (user): the bar defaults to drawn rounding that stretches with the content. The rounded clip stays available per layer but is not a priority. Animation primitives are rounding-agnostic (offset, scale, opacity); for clip layers the clip bounds follow the scale (already in `Layer.SetScale`).
- Agent's reading of the screenshots (not confirmed by the user): the clipped orange card's edges look stair-stepped (not anti-aliased) compared with the blue card's smooth drawn edges, and under squish/stretch the blue card's corners distort while the orange card's stay circular. This supports drawn rounding as the default.
- Not tested: clip applied after vs before a transform on the *same* visual (the clip lives on a container so it is unaffected by the child's scale; the clip bounds are updated by us). Whether the clip is anti-aliased is the main thing to observe.
- Next small step: slice 3e (animation driven from our own elapsed-time math: bounce, squish, combined).

### Handoff record: stage 3 slice 3c (committed)

- `CompositionSpike.cs`: `DrawSurface(layer, dirtyRect)` redraws only a rectangle of a layer's surface (a null rectangle redraws everything). `Layer` keeps its surface, pixel size, and draw callback so content can be replayed. The base panel's content depends on state (`tintIndex`, `pillHighlighted`), so a replay can differ from what the surface currently holds.
- Partial update recipe: `BeginDraw` with the dirty RECT (physical pixels, surface coordinates) returns the texture and an offset; the Direct2D transform maps surface point p to texture point `offset + p - dirty.TopLeft`; an axis-aligned clip at the dirty rectangle prevents touching other pixels; `Clear` then replays the draw callback. Observed at 150% DPI on a 960x630 surface: the returned offset equalled the rectangle's own origin (the whole surface texture is returned), but the docs say it need not, so the translation is kept.
- Keys: `H` toggles the blue pill highlight and redraws only the pill's rectangle (plus 6 logical units of margin); `S` changes the panel tint state without redrawing; `R` redraws the whole base surface. Test: `S` (nothing changes), then `H` shows a patch of the new tint around the pill with the rest still on the old tint; `R` repaints everything.
- Bug found and fixed (present since 3a): `ID2D1DeviceContext::SetTarget` does not change the context's DPI, which stays at 96, and the DPI on the bitmap is not used for drawing. Without `SetDpi(dpi, dpi)`, drawing in logical units landed at raw pixel positions: shapes were 1.5x too small at 150%, and partial updates drew outside the update rectangle, where DirectComposition ignores them (so only a full redraw ever showed a change). It was found by bisecting with temporary diagnostic keys (raw-pixel fill, logical-unit fill, staged clip/Clear/replay, a timer-driven slideshow), which are now removed. Lesson: set the Direct2D context DPI every time a target is set; a hands-off sequence is more reliable than manual key presses for visual diagnosis.
- Manual check: the user confirmed partial updates now work and that the surface is larger because the DPI is applied. The 3a/3b size checks at non-100% DPI had been done with the bug present; they now hold at 150% DPI. Not checked: edge quality around the patched pill, resize, device loss (the surface has a fixed size; resizing means a new surface).
- Validation: `dotnet build` passes after the diagnostics were removed. `NativeMethods.txt` is back to the set needed (timer APIs removed).
- Next small step: slice 3d (rounding: drawn rounding vs rounded visual clip).

### Handoff record: stage 3 slice 3b (committed)

- `CompositionSpike.cs` now builds three visuals under an empty root visual, each with its own composition surface: a full-window base panel and two overlapping cards (blue overlay 1, orange overlay 2). Surfaces are drawn once; later changes only touch visual properties. A small `Layer` type holds a visual, its effect group, and its offset. Surface drawing takes a callback, so each layer supplies its own shapes.
- Opacity is set through an `IDCompositionEffectGroup` attached to each visual with `SetEffect` (this interface version has no `SetOpacity` on the visual). Offsets use `SetOffsetX/Y` in physical pixels. Z-order uses `AddVisual(visual, insertAbove, referenceVisual)`.
- Keys in the spike window: `1`/`2` toggle opacity of overlay 1/2, `Z` swaps overlay 2 above/below overlay 1 (remove and re-add), arrow keys move overlay 2. Each change calls `Commit` and redraws no surface.
- Added `IDCompositionEffectGroup` to `NativeMethods.txt`.
- Validation: `dotnet build` passes. The agent has not run the window. Manual check: the user ran it and reported that it works: toggling z-order and opacity works, and overlay 2 can be moved off both other surfaces entirely. Not recorded: whether an overlay is clipped at the window edge, flicker, or DPI behavior.
- Open question to observe: an overlay moved past the window edge is clipped by the window, which sets how much margin shadows and bounce overshoot need.
- Next small step: slice 3c (partial update with `BeginDraw` update rectangle).

### Handoff record: stage 3 slice 3a (committed)

- `PLAN.md` stage 2/3/8 were rewritten for the DirectComposition direction (see stage 3 for the spike slices and decisions).
- Added `CompositionSpike.cs`, run with `dotnet run -- composition` (`Program.cs` branches on the argument after DPI awareness is set). It creates a `WS_EX_NOREDIRECTIONBITMAP` popup window, then a D3D11 (BGRA) device, DXGI device, D2D device and context, and a DirectComposition device, window target, one visual, and one premultiplied-alpha composition surface drawn by Direct2D (a translucent rounded panel inset from the window edge, plus two pills). The window is larger than the panel to leave a transparent margin.
- CsWin32 generated all required interfaces from `NativeMethods.txt` (no Vortice): `D3D11CreateDevice`, `D2D1CreateDevice`, `DCompositionCreateDevice2`, `ID2D1DeviceContext`, `IDCompositionDevice/Target/Visual/Surface`, `IDXGIDevice/Surface`. They are generated as classic marshalled COM interfaces (`ComImport`), so HRESULT failures throw and `Marshal.FinalReleaseComObject` is used for release. `D2D1CreateDevice` takes `D2D1_CREATION_PROPERTIES?` (pass `default` to avoid ambiguity with the pointer overload); `DCompositionCreateDevice2` returns `object` to cast.
- The Direct2D bitmap is created with the monitor DPI, so drawing code uses logical units and the surface is physical pixels. The `BeginDraw` offset is applied as a transform, converted to logical units.
- Exit: Escape or Alt+F4. The whole window is still `HTCAPTION` (draggable); transparent-margin hit-testing is slice 3g.
- Validation: `dotnet build` and `dotnet test ScratchGround.Tests` (12/12) pass. The agent has not run the window. Manual check: the user ran it and confirmed from a screenshot that the surroundings are transparent, the translucent rounded panel composites over the desktop, and the rounded corners and pills are anti-aliased. Not yet confirmed: size at a non-100% DPI monitor and clean exit (Escape/Alt+F4). Observation: the 0.88-alpha panel lets the desktop show through noticeably; adjust alpha as a styling choice.
- Next small step: slice 3b (multiple visuals), after the 3a check.

### Handoff record: stage 2 slice 1 (committed)

- Commit: `Place test window on the cursor's monitor` (find the hash with `git log`; it is not recorded here because this note is part of that commit).

- Added `Placement.cs` (pure logical-to-physical and centering math, `PixelRect`), `Monitors.cs` (cursor monitor lookup: bounds, work area, effective DPI), `Native.cs` (shared `LastError`). `Program.cs` now centers an 800x500 logical window on the work area of the monitor under the cursor, replacing the hardcoded rect.
- Added `ScratchGround.Tests` (xUnit 2.9.3, `net11.0-windows`, references the main project). The main project excludes `ScratchGround.Tests/**` from compilation. Build the tests with `dotnet test ScratchGround.Tests`; a bare `dotnet build` in the root only builds the main project.
- `NativeMethods.txt` gained `GetCursorPos`, `GetDpiForMonitor`, `GetMonitorInfo`, `MonitorFromPoint`, and `MONITOR_FROM_FLAGS`. `POINT` is generated as `System.Drawing.Point` with these bindings.
- Validation: `dotnet build` succeeded; `dotnet test ScratchGround.Tests` passed 12/12 (DPI scaling, centering, work-area offset, negative coordinates, clamping).
- Manual check: the user ran it and reported that it works (window opens centered on the cursor's monitor). Which monitors/DPIs were tried was not recorded, so different-DPI behavior is not specifically confirmed. The agent did not run the window. The whole surface is still a drag region (temporary).
- Decisions: status bar and dock are topmost; each gets a Close-only tray icon (slice 3b).
- Known limitation: placement is computed once at startup; no `WM_DPICHANGED` or display-change handling yet.
- Next small step: slice 2, status bar window (needs a small window owner so two windows can share the window procedure/class).

### Handoff record: stage 2 direction

- No code changed. Stage 2 was reworked from desktop-window behavior to window roles and monitor-relative placement.

### Handoff record: planning baseline

- Current implementation: stage 1, in `Program.cs`; generated API requests in `NativeMethods.txt`.
- Last implementation commit: `b1ac0a1`.
- Next action: agree on the first slice of stage 2 (native frame strategy and resize/client/drag hit-testing).
- Known limitations: popup styles, full-surface dragging, no resizing, fixed pixel dimensions, no monitor-DPI transition handling, no custom drawing or tests.
- Documentation adds no new runtime behavior. No rendering/layout/composition packages have been installed.

## Clipped elements (2026-12-16, branch floating-elements)

`ElementOptions.Clip` (`ElementClip(Horizontal, Vertical)`) maps to Clay's clip config: along a clipped axis the
element's minimum size no longer grows with its children, so it can be laid out smaller than its content (Clay leaves
the children at their sizes), and `ResolveAspects` wraps its subtree in `PushClipCommand`/`PopClipCommand` (its own
border is drawn after the pop). Passenger Scratch uses it so text-built content can't push the status bar out of the
window. `ClipLayoutTests` are written but, like the floating tests, unrun here (no Windows/Starling in the cloud box).

## Clip table sized from the layout capacity (2026-12-17) — superseded

This native-Clay change (clip table sized from the authored cap via `Hovrawl.Clay.Net` 0.5.2) was never merged. The managed
Clay port (stage 19) removed the 100-entry clip table and the Fit-text measurement clip altogether.

## Styled text runs (2026-12-17)

`ElementText.Runs` (`TextRuns`, built with `TextRuns.Create`) styles ranges of one text: colour, weight, italic,
underline, strikethrough and background. `TextBoxCommand.Runs` carries them to the renderer (`StyledTextPayload` in
the render command). `WindowsTextService` applies weight, italic, underline and strikethrough to the DirectWrite layout
(part of the layout cache key, and used by measurement through new `ITextMeasurer`/`ITextLayoutMeasurer` overloads
with default implementations that ignore runs). Colours are DirectWrite drawing effects set for the draw and cleared
after it, since colour-only runs share the plain cached layout; backgrounds are filled from `HitTestTextRange`.
Text with runs is not drawn from the bitmap glyph cache.

- Why: the IRC client draws mIRC colours, bold, nick colours and links by cutting a laid-out line into separately
  drawn pieces (its `StyledTextPainter`). Bold pieces were drawn at plain-text positions, so bold words came out a
  little too wide. With runs, one layout carries everything.
- Tests: `TextRunsTests` (validation, value equality, which runs affect layout) pass in the cloud box. Drawing is
  not verified: needs the Windows desktop.

## Benchmarks and the frame core (2026-12-19, branches perf/baselines and refactor/frame-core)

First step toward other platform hosts ([research](docs/research/platform-backends.md)), with no public API change.

- Measuring: `ScratchGround.Benchmarks` (BenchmarkDotNet, memory diagnoser) covers describe, layout, frame build,
  dirty area, hit testing and clicks on the Dock scene and a 400-row list. `FrameStats` (internal) logs real frames
  and input on Windows when `SCRATCHGROUND_FRAME_STATS` names a file. `PublicApiTests` fails when the public surface
  of ScratchGround.Ui changes, until the snapshot in `ScratchGround.Tests/PublicApi` is regenerated on purpose.
  How to run all three: [docs/performance](docs/performance/README.md).
- Frame core: `Hosting/FrameCore.cs` (internal) now owns the presented frame, layout at the surface size, the dirty
  area against the last rendered frame, hit testing, the press/release/activation bookkeeping and cursor resolution.
  `WindowsUiHost` calls it; its messages, capture, drawing, device-loss retry and composition are unchanged.
- Results (Linux cloud box): allocations identical in every benchmark; frame build and clicks through `FrameCore`
  equal to the old inline logic within noise ([comparison](docs/performance/frame-core-comparison.md)). Tests: 1,465
  passed, the same 26 Win32-only failures as `main` in the cloud box, 3 skipped.
- Awaiting the user: the Windows frame-log scenario and behaviour checklist on `main` and on the branch.
- Next small step, if wanted: shared input types beside the Windows ones.

## Core split: ScratchGround.Ui.Core under the Windows host (2026-12-19, branch refactor/core-split)

Step 4 of the [platform backends](docs/research/platform-backends.md) order, done as package shape A, so other
platform hosts can sit beside the Windows one.

- What moved: `Animation`, `Authoring`, `Hosting` (`FrameCore`), `Layout`, `Presentation`, `Rendering` and `Text` went
  from `ScratchGround.Ui` to the new `ScratchGround.Ui.Core` project (`net11.0`, `IsAotCompatible`, `IsTrimmable`,
  browser listed as a supported platform). `ScratchGround.Ui` keeps `Windows/` and CsWin32 and references the core.
  Namespaces are unchanged (`ScratchGround`), so no app source changes.
- `SharedTextureSurface` closed its DXGI handle with CsWin32's `CloseHandle`; the core has no Win32 bindings (a second
  generated `Windows.Win32` set would clash with the Windows host's), so it now closes the handle through
  `SafeWaitHandle`, which calls `CloseHandle` on Windows, guarded by `OperatingSystem.IsWindows()`.
  `FrameStats` skips the working-set line in the browser.
- Packaging: the SGUI analyzers now ship in `ScratchGround.Ui.Core`; `ScratchGround.Ui` depends on it with all assets
  (`PrivateAssets="none"`), so a Windows app referencing only `ScratchGround.Ui` still gets the rules (checked with a
  throwaway package consumer: SGUI004 fired). The publish workflow packs and pushes both packages with one version.
  `Directory.Build.targets` attaches the analyzer to apps referencing the Windows host, the core or the browser host.
- Stubs: `ScratchGround.Ui.Mac` (`net11.0-macos`) and `ScratchGround.Ui.Ios` (`net11.0-ios`) hold a project file and a
  README describing the planned host. They are not in `ScratchGround.slnx`, since they need Xcode and the Apple
  workloads.
- Checks: `PublicApiTests` now snapshots core plus Windows host together and the snapshot file is unchanged, so the
  public surface a Windows app sees is identical. New tests: the core exports no `Windows*` type and references no
  host. Tests (Linux cloud box): the same 26 Win32-only failures as `main`, everything else passes.
- Awaiting the user: a Windows build and a run of Dock to confirm nothing changed; a package restore from the feed once
  both packages are published.

## Browser host on dotnet wasm (2026-12-19, branch browser/dotnet-wasm, stacked on refactor/core-split)

Step 5 of the [platform backends](docs/research/platform-backends.md) order: the browser host, on Microsoft's
`browser-wasm` runtime first, as agreed. NetWasm is planned separately (docs/research/netwasm-plan.md).

- Shared input in the core: `UiInputEvent`, `UiInputKind`, `UiKey`, `UiPointerButton`, `UiPointerKind`
  (`Hosting/UiInput.cs`), added beside the Windows types; the Windows host is unchanged. Positions are DIPs, text is a
  string with no control characters, wheel deltas use Windows units, `Meta` is the Windows/Command key. `FrameCore`
  gained DIP overloads (`HitTestDips`, `PressDips`, `ReleaseDips`, `ResolveCursorDips`).
- `ScratchGround.Ui.Browser` (`net11.0`, Razor SDK only to ship `wwwroot/scratchground.js` as a static web asset):
  `BrowserUiCanvas` (same hooks as `WindowsUiWindow`), `BrowserUiHost` (mount on a canvas id, frames only on change
  from `requestAnimationFrame`, `FrameCore` for press/activation/cursor, caret timer, capture, errors stop the host and
  fault `Stopped`), `BrowserTextLayout`/`BrowserTextService` (rows, caret, hit tests and selection from canvas
  `measureText`, cached; moved into Core as `TextLineLayout`/`TextLineService` in 0.3.0), `BrowserCommandEncoder` (one op buffer plus string table per frame, text laid out in C#),
  `BrowserImageCache`, `BrowserKeys`. A hidden textarea takes keys and text while the scene reports a focused editor
  (IME, emoji picker, mobile keyboards, paste).
- Example: `Apps/ScratchGround.Web.Client` (the WebAssembly app) and `Apps/ScratchGround.Web.Server` (the app's own
  ASP.NET Core server, page and entry script, strict CSP, precompressed files). No WebAssembly template or hosting
  package.
- Checks (Linux cloud box): solution builds with 0 errors; tests 1,499 passed, the same 26 Win32-only failures, 3
  skipped (31 new browser host tests; API snapshot additions only, plus a new browser snapshot). The example was run
  in headless Chromium 158 at pixel ratio 1.5: page loads under the CSP with no console errors; clicks, hover, swatch
  picks, focus, typing (including a check mark and an emoji through the text field), selection, Enter, wheel scroll,
  paste, animation and resize all drew correctly. A seam from partial redraws at fractional pixel ratios was fixed by
  clearing and clipping in whole device pixels.
- Awaiting the user: the manual checklist in `Apps/ScratchGround.Web.Client/README.md` in a desktop browser (IME,
  real clipboard, touch, Firefox and Safari).
- Limitations: inline IME preedit, accessibility, bold/italic text runs, file drops, async clipboard read.

## NetWasm plan (2026-12-19, branch docs/netwasm-plan, stacked on browser/dotnet-wasm)

Docs only: [Supporting NetWasm beside dotnet wasm](docs/research/netwasm-plan.md). The browser host's C# already
compiles for NetWasm's interop contracts; the planned changes are callbacks at mount in place of `[JSExport]` (NetWasm
has no `getAssemblyExports`), `net10.0` targets on the core and browser host (NetWasm targets `net10.0-netwasm`; copies
of both build for `net10.0` with no source changes), a shared scenes project, a NetWasm example app outside the main
solution, and `blob:` in that page's content security policy. Four decisions are listed for the user.

## NetWasm groundwork: callbacks and net10.0 (2026-12-20, branch browser/callbacks-net10, stacked on docs/netwasm-plan)

Steps 1 and 2 of the [NetWasm plan](docs/research/netwasm-plan.md), at the user's go-ahead; checked on dotnet wasm only.

- `BrowserInterop` has no `[JSExport]` left: `Mount` hands the module an event callback (`Func<int, string?, bool>`)
  and a frame callback (`Action<double>`). An event's numbers wait in a buffer in `scratchground.js` and C# copies
  them with `readEvent`; kinds and argument order are in `BrowserEvents.cs`. `BrowserUiHost.HandleEvent` dispatches
  to the existing handlers, so input behaviour is unchanged.
- The default module URL is a constant passed straight to `JSHost.ImportAsync`, as NetWasm needs.
- `ScratchGround.Ui.Core` and `ScratchGround.Ui.Browser` target `net10.0;net11.0`; the analyzer is packed once.
- Checks (Linux cloud box): solution builds with 0 errors; tests 1,499 passed, the same 26 Win32-only failures, 3
  skipped; both packages pack with `lib/net10.0` and `lib/net11.0`. The demo in headless Chromium behaved as before
  (clicks, typing with emoji, Enter, paste, wheel, animation, resize; no console errors).
- Next, if wanted: step 3 of the plan, the shared scenes project and the NetWasm example app.

## NetWasm example app (2026-12-20, branch browser/netwasm-example, stacked on browser/callbacks-net10)

Step 3 of the [NetWasm plan](docs/research/netwasm-plan.md), at the user's go-ahead.

- `Apps/ScratchGround.Web.Scenes` (`net10.0;net11.0`) holds `DemoCanvas`, moved out of the client; both apps run it.
- `Apps/ScratchGround.Web.NetWasm`: `NetWasm.Sdk/0.17.1`, `net10.0-netwasm`, `JsModule`; one export,
  `scratchGroundDemoMount`, mounts the scene. Not in `ScratchGround.slnx`, since restore downloads NetWasm's tools
  (about 330 MB of packages).
- NetWasm adopted the plain `net10.0` `ScratchGround.Ui.Browser` unchanged, including the callbacks at mount and the
  `Span<double>` import, and bundled `scratchground.js` from its static web assets.
- `BrowserUiHostOptions.ModuleUrl` is removed: NetWasm refuses to build any reachable `JSHost.ImportAsync` whose URL is
  not a constant (NWSDK112), even behind a branch. The module now always loads from the package's static web asset.
- `ScratchGround.Web.Server` serves the NetWasm build at `/netwasm/` with `blob:` added to that page's script policy,
  and maps `.mjs` and NetWasm's symbol files; each page links to the other.
- Checks (Linux cloud box): solution builds; tests 1,499 passed, the same 26 Win32-only failures, 3 skipped. In
  headless Chromium both builds passed the same run (clicks, typing with emoji, Enter, paste, wheel, animation,
  resize; no console errors), and the canvas was pixel-identical between them before the animation started.
  Published size: NetWasm 1.25 MB (0.32 MB gzipped) against 9.7 MB (3.7 MB gzipped) for .NET's runtime; start to
  first frame on localhost about 140 ms against 410 ms. Real-browser frame time and memory (step 4) are not measured.

## Aspire AppHost for the browser examples (2026-12-20, branch browser/aspire-apphost)

At the user's ask, after running the server alone showed nothing (it only serves published folders).

- `Apps/ScratchGround.Web.AppHost` (Aspire 17.0.2, `Aspire.Hosting.AppHost` and `Aspire.Hosting.Dotnet` on
  `Microsoft.NET.Sdk`, as Aspire 17 asks): two executable resources run `dotnet publish` for the client and the NetWasm
  app (Debug by default, `--Configuration Release` to change), and the server starts after both complete, with
  `ClientRoot` and `NetWasmRoot` set. The dashboard links ".NET build" and "NetWasm build" on the server's row.
- No change to the server: Microsoft's `UseWebAssemblyDebugging` proxy is now obsolete (ASPDEPR011; IDEs start
  WebAssembly debugging themselves), so none was added. Whether Visual Studio attaches to this setup is unchecked.
  NetWasm has no browser or IDE debugger yet.
- Checked on Linux: both publishes ran, the server started after them, both pages loaded in headless Chromium with no
  console errors, and the dashboard showed the three resources and both links.

## Low-allocation pipeline, build rules SGUI008–SGUI011, and FramePresentation (2026-12-20, main)

Three checkpoints reducing per-frame managed allocations across `ScratchGround.Ui.Core`, `ScratchGround.Ui`, and
`ScratchGround.Ui.Browser`, adding static guidance rules, and introducing single-pass presentation batching.

### Checkpoint 1 — Core + Host low-allocation internals, reusable `Describe`, option structs, and idle cache trim

- **Core & layout (`ScratchGround.Ui.Core`)**:
  - `Authoring/Elements.cs`: converted the 8 nullable element option types (`ElementBackground`, `ElementBorder`,
    `ElementText`, `ElementImage`, `ElementSharedTexture`, `ElementClip`, `ElementFloating`, `ElementInteraction`) to
    `readonly record struct` (with explicit parameterless constructors on `ElementClip` and `ElementFloating` to
    preserve non-zero defaults); kept `ElementOptions` as `sealed record` to avoid large by-value copies. Converted
    `UiBuilder.ElementScope` to a struct, added `UiBuilder.Reset()`, `TrimExcess()`, and host-pass guards
    (`BeginHostPass`/`EndHostPass` rejecting `Complete()`/`Reset()` inside `Describe` and any use outside `Describe`).
  - `Layout/ClayLayoutAdapter.cs`: flat `PreparedNode` struct list, bounded path/single-clip caches, zero-alloc
    `HashSuffixed`, reusable scratch buffers, default `ElementAspectRenderer` fast path, direct `Arrange(UiBuilder, ...)`,
    and `TrimPathCaches()`.
  - `Rendering/RenderCommandBuffer.cs`, `Rendering/Drawing.cs`, `Rendering/FrameDirtyRegion.cs`, `Hosting/FrameCore.cs`:
    inlined `TextRuns?` onto `RenderCommand` (removing `StyledTextPayload`), added zero-alloc
    `FrameDirtyRegion.Compute(ReadOnlySpan<RenderCommand>, ...)`, and moved double-buffered `RenderCommandBuffer`
    encoding and dirty-diffing into `FrameCore` for both Windows and Browser hosts.
  - `Hosting/IdleCacheTrimPolicy.cs`: pure stage machine (`Active` → `Shallow` → `Deep`) with `NextDelaySeconds`.
- **Windows & Browser hosts (`ScratchGround.Ui`, `ScratchGround.Ui.Browser`)**:
  - `WindowsUiWindow.Describe(UiBuilder ui, ITextLayoutMeasurer layout)`, `WindowsUiHost.Run(Action<UiBuilder, ITextLayoutMeasurer>, ...)`,
    and `BrowserUiCanvas.Describe(UiBuilder ui, ITextLayoutMeasurer layout)` now write into a host-owned reusable
    `UiBuilder`. Updated all in-repo apps (`Dock`, `Emoter`, `Visualiser`, `Library`, `Web.Scenes`, `Designer`, plus
    `CSharpSceneGenerator` and `ProjectWriter`).
  - `WindowsTextService.cs`, `WindowsCommandRenderer.cs`, `WindowsGraphicsDevice.cs`, `WindowsGlyphAtlas.cs`: zero-alloc
    cache lookup before layout creation, `stackalloc` fast paths in `ReadLines`/`RangeRects`/`HitRects`,
    `PrepareEncoded(ReadOnlySpan<RenderCommand>, uint)`, and `TrimCaches`.
  - `WindowsUiHost.cs`: wired automatic one-shot `IdleCacheTrimPolicy` timers for hidden/minimized windows and exposed
    `TrimCaches(int retainTextLayouts = 128)`. Exposed `TrimCaches()` on `BrowserUiHost`.

### Checkpoint 2 — Build rules `SGUI008`–`SGUI011` (`ScratchGround.Ui.Analyzers`)

- Added `UiPerformanceRulesAnalyzer.cs` (registered in `AnalyzerReleases.Unshipped.md`) with:
  - `SGUI008` (Warning): calling `ElementPresentation.TranslateSubtree`/`MapSubtreeToBounds` inside a loop.
  - `SGUI009` (Error): allocating `new UiBuilder()` or calling `UiBuilder.Complete()` inside `WindowsUiWindow.Describe`
    or `BrowserUiCanvas.Describe`.
  - `SGUI010` (Error): unconditionally instantiating `ClayLayoutAdapter`, `TextEditor`, `ScrollModel`, `ScrollArea`,
    `BoundsTransition`, `ScalarTransition`, or `CaretBlinkModel` inside `Describe` or `PresentFrame` (lazy `??=` and
    guarded field cache initialization allowed).
  - `SGUI011` (Warning): boxing `UiBuilder.ElementScope` to `IDisposable` or `object`.
- Added unit tests in `ScratchGround.Tests/UiPerformanceAnalyzerTests.cs` and updated `docs/analyzers.md`,
  `ScratchGround.Ui.Analyzers/README.md`, and `docs/ui/pitfalls.md`.

### Checkpoint 3 — Single-pass `FramePresentation` builder

- Added `ScratchGround.Ui.Core/Presentation/FramePresentation.cs` (reusable via `Begin(ElementFrame)` / `TrimExcess()`):
  batches `TranslateSubtree`/`MapSubtreeToBounds` via `ElementPresentation.Apply` and merges custom draw commands
  (`DrawBeforeElement`, `DrawAfterElement`, `DrawInFlow` before floating elements, `DrawOnTop`) in a single linear
  pass with aligned `CommandSources`. Returns the original `ElementFrame` unchanged when nothing is queued.
- Migrated `Apps/ScratchGround.Dock/DockMotion.cs` from per-tile `MapSubtreeToBounds` loops to `FramePresentation`
  (clearing all 3 `SGUI008` warnings in `Dock`).
- Added `ScratchGround.Tests/FramePresentationTests.cs` and updated `docs/ui/animation-and-presentation.md` plus
  host/getting-started docs and `PublicApi` snapshots.

### Benchmarks & checks (Linux cloud box, .NET 11.0.0-rc.3, Release, BenchmarkDotNet in-process)

| Benchmark | Dock before (`frame-core-comparison.md`) | Dock now | Delta | List400 before | List400 now | Delta |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `Describe` (legacy list) | 26,400 B | 22,720 B | -13.9% | 659,850 B | 597,260 B | -9.5% |
| `DescribeAndArrange` (legacy list) | 63,512 B | 30,033 B | -52.7% | 1,892,169 B | 815,712 B | -56.9% |
| `CoreFrameBuild` (host reusable `UiBuilder` + `FrameCore`) | 63,512 B | 21,856 B | **-65.6%** | 1,892,168 B | 574,542 B | **-69.6%** |
| `DirtyRegion` | 0 B | 0 B | 0 B | 0 B | 0 B | 0 B |
| `HitTestSweep` | 0 B | 0 B | 0 B | 0 B | 0 B | 0 B |

- Build: full `ScratchGround.slnx` (17 projects, including `net10.0;net11.0` core/browser/web-scenes targets) compiles
  with 0 errors and 0 new warnings (only the 13 pre-existing `CS1591` warnings in `WindowsUiWindowChrome.cs` and 2
  `SGUI008` warnings in the untouched `archive/ScratchGround/`).
- Tests: `PublicApiTests`, `UiPerformanceAnalyzerTests`, `FramePresentationTests`, and all non-Win32 tests pass on
  Linux; only the 26 pre-existing Win32-only tests fail on Linux.
- Awaiting the user on Windows / real browser:
  - Run `Apps/ScratchGround.Dock`, `Emoter`, `Visualiser`, and `Designer` on Windows to verify interactive rendering,
    tile reflow/collapse/selection animations (`FramePresentation`), and idle cache trim after hiding/minimizing.
  - Run Native AOT publish on Windows and compare idle/active working set against the previous ~50 MB baseline.
  - Run `Apps/ScratchGround.Web.AppHost` (`.NET WASM` + `NetWasm`) in a desktop browser to verify `DemoCanvas` with
    the reusable `UiBuilder`.

## Responsive layout, round 1: finding what doesn't fit (2026-12-22, branch layout/round1-overflow)

The first of six rounds planned in [docs/research/responsive-layout.md](docs/research/responsive-layout.md). No layout
results change.

- **Overflow finder** (`ScratchGround.Ui.Core/Presentation/LayoutOverflow.cs`, `ElementFrame.FindOverflow()`): lists,
  per container and axis, children that pass the container's content box (a root element: the viewport). Graded
  `Overflow` when the container doesn't clip that axis and `Warning` when it clips without scrolling (the user's rule:
  an area that doesn't scroll is not meant to overflow); clips that scroll aren't reported. Floating elements are
  checked against the viewport only. Parent paths are read segment by segment (`ElementPath.TryGetParent`), since ids
  may contain `/`.
- **Scroll flag**: `ElementClip.ScrollsX` and `ScrollsY` (init, off by default; no layout or drawing change).
  `ScrollArea.Clip()` sets `ScrollsY`.
- **Designer** (`Model/ArtboardPresets.cs`, `Preview/PreviewComposer.cs`, `DesignerScene.cs`): a Sizes dock panel
  (left) with five presets (320x640, 390x844, 844x390, 820x1180, 1280x800; they live in the Designer, not the library),
  `Turn`, red and amber outlines drawn outside the artboard's clip, `Check sizes` over every preset, and findings that
  select their element.
- **Demo** (`Apps/ScratchGround.Web.Scenes`): the description moved to static `DemoScene.Describe(ui, DemoState)`, the
  pattern the new guide recommends so tests can lay a scene out without a host. The root is a vertical `ScrollArea`
  (wheel scrolling, a thumb), padding 28 to 20, the title wraps, and the art row stacks into a column below 372 wide.
- **Docs**: new `docs/ui/responsive-layout.md`; `describing-ui.md` (scroll flag), `designer.md` (Sizes panel),
  `docs/README.md`, Web.Scenes and Tests READMEs.
- **Version** 0.2.0 to 0.3.0 (0.2.0 was never tagged).

Checks (Linux, .NET 11.0.101): solution builds with 0 errors. Tests 1550 pass, 26 fail (the known Win32-only ones:
Emoter 17, LibraryWindowLayout 8, LibraryImage 1), 3 skipped. New: `LayoutOverflowTests` (16), `DesignerSizesPanelTests`
(4), `DemoSceneResponsiveTests` (8, with `ApproximateTextMeasurer`). Public API snapshot: additions only. The published
web client in headless Chromium fits at 320x640, 390x844 and 844x390 and scrolls with the wheel (screenshots in
`docs/research/responsive/after-*.png`).

Awaiting the user on Windows: the Designer's Sizes panel (presets, Turn, outlines, Check sizes, selecting a finding),
and the demo in a real browser at a narrow width. Not run: the finder over Passenger Scratch and HomeSpace.

Next: round 2, ScratchGround's own layout pass with today's behaviour, replacing `ClayLayoutAdapter` with `UiLayout`.

## Responsive layout, round 2: ScratchGround's own layout pass (2026-12-22, branch layout/round2-own-pass)

The second of six rounds in [docs/research/responsive-layout.md](docs/research/responsive-layout.md). Layout results
don't change; the layout engine is now part of the library and of the frame.

- **Layout tree** (`ScratchGround.Ui.Core/Layout/LayoutTree.cs`, `LayoutNode.cs`): the description checks from the old
  adapter, building one node per element straight from `UiBuilder` (or from `ElementDescription`s). Index 0 is the
  viewport; descendants always have larger indices, so the pass walks the tree with plain loops. Fit text keeps its
  measured width as node content instead of a hidden measurement child. Path hashing is gone with Clay's ids, and with
  it the "two paths hash to the same id" exception.
- **Layout pass** (`Layout/LayoutPass.cs`): Clay's sizing and positioning, ported from Clay.Net for the parts
  ScratchGround uses: content sizes from the leaves up, widths root by root, heights back up, heights down, positions.
  Same minimum rules, clip rules, shrink and grow loops, floating attach points and the stalled-step guard (D5).
  Floating nodes are placed in tree order rather than z order, so a floating child with a lower z-index than its
  floating parent is now placed on its parent (Clay used the parent's box from an earlier pass).
- **Frame painter** (`Rendering/FramePainter.cs`): paint order, clip ancestors and drawing commands through
  `ElementAspectRenderer`, unchanged.
- **`UiLayout`** (public) replaces `ClayLayoutAdapter`, which is removed with no forwarder. Same constructor and
  `Arrange`/`Layout` overloads; `HasActiveTransitions` and the frame-time overloads are gone. `LayoutCapacity` stays.
- **`FrameCore`** owns the layout (`SetUpLayout`, `TrimLayoutCaches`, `ReleaseLayout`); both hosts stopped creating
  an adapter.
- **Packages**: `ScratchGround.Ui.Core` no longer depends on `Hovrawl.Clay.Net`, so apps don't need it from the
  GitHub feed. Only `ScratchGround.Tests` references it, for `Reference/ClayReferenceLayout.cs` (the old adapter).
  `Layout/NOTICE.md` carries Clay's zlib notice and ships in the package.
- **Renames**: the Designer, Visualiser, Consumer check, benchmarks, tests, analyzer descriptions (SGUI010 now names
  `UiLayout`) and docs.

Checks (Linux, .NET 11.0.101): solution builds with 0 errors and 0 warnings. Tests 1557 pass, 26 fail (the known
Win32-only ones), 3 skipped. New `LayoutPassReferenceTests`: 4,000 generated descriptions, 100 through the builder and
the web demo at four sizes match the reference within 0.001 DIP, with the same paint order, clip ancestors, commands
and exceptions (a 0.01 DIP shift in the pass makes them fail). Benchmarks (in-process, Linux, idle machine): Dock
describe and arrange 30.6 to 16.6 µs, 400-row list 1.45 to 0.71 ms, allocations unchanged. The web demo renders as
before at 390x844 and 1280x800.

Awaiting the user on Windows: the Dock, Designer and Visualiser running as before. Apps in other repositories that
create `ClayLayoutAdapter` themselves need it renamed to `UiLayout`.

Next: round 3, new layout features in the pass.

## Responsive layout, round 3: new layout options (2026-12-22, branch layout/round3-options)

Names agreed with the user before building.

- **Sizes**: `ElementSize` takes `Min`, `Max` (0 = none) and `Shrink` with `with`; `ElementSizeMode.Percent` (added at
  the end of the enum) and `ElementSize.Percent(fraction)`: a share of the parent's content area less padding and
  gaps, clamped by Min/Max. Fit text keeps shrinking to its Min (0 by default).
- **Alignment**: `ElementAlign { Start, Center, End }` (a byte enum) and `ElementLayout.AlignX`/`AlignY`, as Clay
  places them: along the direction the run moves (never before the start), across it each child.
- **Padding per side**: `ElementPadding(Left, Top, Right, Bottom)` with `All`/`Symmetric`, `ElementLayout.Sides`
  replacing `Padding` when set, and `EffectivePadding`. Text boxes, the overflow finder and `ScrollArea` use it.
- **Aspect ratio**: `ElementLayout.AspectRatio` (width / height), Clay's order: height from width after widths, width
  from height after heights.
- **Wrapped text in the pass**: measured once widths are settled, then heights recomputed up the tree; no second pass.
  Works under rows and Fit-width ancestors (SGUI001 retired: off by default, id kept). Only a Fit height is measured.
  A computed width with no room inside the padding gives no lines instead of throwing.
- **Culling** (`Rendering/FrameCuller.cs`, owned by `FrameCore`): after the app presents a frame, drawing commands
  wholly outside the viewport or their clip are dropped (clip commands kept, command sources kept aligned, nothing
  copied when nothing is dropped). `UiLayout` on its own doesn't cull.
- **Rule SGUI012**: Min/Max, Percent, AspectRatio and `ElementPadding` sides out of range.
- **Designer**: `SizeSpec` Min/Max/Shrink/Percent, `LayoutSpec` Sides/AlignX/AlignY/AspectRatio (left out of scene
  files when unset), inspector fields (`W:`/`H:` cycle through Percent, min/max rows, `X:`/`Y:`, `Shrink W`,
  `Aspect`, `Each side`), the code generator and the importer.

Checks (Linux): solution builds with 0 errors. Tests 1588 pass, 26 fail (the known Win32-only ones), 3 skipped. New:
`LayoutOptionsTests` (26), `DesignerLayoutOptionsTests` (4), an SGUI012 analyzer test; wrapped-text tests that expected
the old rejections now expect layout. `LayoutPassReferenceTests` still match Clay.Net, apart from the cases the
reference rejected. Benchmarks (in-process): Dock frame 16.8 to 18.6 µs, about 1 µs of it describing (each element's
layout record is larger); the 400-row list frame 0.85 to 0.76 ms (culling). The web demo renders as before.

Next: round 4, line breaking in Core.

## Responsive layout, round 4: line breaking in Core (2026-12-22, branch layout/round4-text-core)

- **Core** (`Text/TextLineLayout.cs`, `Text/TextLineService.cs`, internal): the browser host's line layout moved into
  the core library, keyed by `TextStyle` over an `ITextRunMeasure` (width of one run, ascent and descent). Rows break
  at line feeds, after spaces and tabs, and inside a word wider than the row; carets, hit tests, selection rectangles
  and ellipsis come from the rows. `TextLineService` is an `ITextEditorLayout` with a layout cache.
- **Browser host**: `BrowserTextLayout`/`BrowserTextService` removed. `BrowserFonts.cs` keeps the CSS font strings and
  `CanvasFontMeasure` (now an `ITextRunMeasure`); the host and `BrowserCommandEncoder` use `TextLineService`.
- **Windows host**: public `TextLineBreaking { Native, ScratchGround }` and `WindowsUiHostOptions.LineBreaking`
  (default `Native`, unchanged). With `ScratchGround`, `WindowsTextService` asks `TextLineLayout` where wrapped text
  breaks (widths from throwaway unwrapped DirectWrite layouts, cached) and turns each space a row ends on into U+2028
  in the string handed to DirectWrite, so DirectWrite breaks there; indices stay the same, and DirectWrite still
  shapes, draws, hit-tests and breaks over-wide words. Open for review after trying it in Passenger Scratch.

Checks (Linux): solution builds with 0 errors. Tests 1595 pass, 26 fail (the known Win32-only ones), 3 skipped. Line
layout tests moved to `TextLineLayoutTests` (18, including `SoftBreakSpaces`). The web demo renders as before at
390x844. The Windows option is built but not run here; the default path is unchanged.

Next: round 5, a viewport in `Describe` on both hosts.

## Responsive layout, round 5: the viewport in Describe (2026-12-22, branch layout/round5-viewport)

- **Core**: `UiViewport(Width, Height, Scale = 1)` with `IsPortrait` and `IsKnown`; `UiBuilder.Viewport` (settable on a
  builder you own, kept by `Reset`, read-only on the host's builder; negative or non-finite values throw).
  `BeginHostPass` takes the viewport.
- **Hosts**: Windows sets the window's size in DIPs and `dpi / 96`; the browser host the canvas's CSS size and
  `devicePixelRatio`.
- **Designer**: descriptions see the artboard's size; `Check sizes` describes again at each preset; a live widget's
  probe builder copies the viewport.
- **Demo**: `DemoScene` reads `ui.Viewport`: from 720 wide (`TwoPaneWidth`) the controls and the art sit in two panes,
  below it one stacked column (art row stacks below 372). `DemoState.ViewportWidth` removed. Ids unchanged, so editors
  carry over.

Checks (Linux): solution builds with 0 errors. Tests 1607 pass, 26 fail (the known Win32-only ones), 3 skipped. New
`UiViewportTests` (4 + 3 cases); `DemoSceneResponsiveTests` now sets the viewport and checks the switch at 719/720.
`LayoutPassReferenceTests` still match Clay.Net on the demo at four sizes. Headless browser: two panes at 1280x800 and
844x390, one column at 390x844.

Next: round 6, phone input.

## Responsive layout, round 6: phone input (2026-12-22, branch input/round6-phone)

Names agreed with the user before building.

- **Sideways scrolling**: `ScrollAxis { Vertical, Horizontal }` and `new ScrollArea(viewport, ScrollAxis.Horizontal)`
  (the one-argument constructor stays). `Clip`, `Measure`, `EnsureVisible`, `ThumbBounds` and the thumb drag follow the
  axis. New `Wheel(UiInputEvent, detent)` takes only a wheel in the area's own direction (sideways or Shift for a
  horizontal area).
- **Touch**: `HandleTouch(UiInputEvent)` (touch and pen; a press in the measured viewport becomes a drag after 10
  DIPs mostly along the axis, else it is left for another area; the press itself returns false so taps still click),
  `Advance(time)` for flings (exponential slow-down, time constant 0.325 s, stops under 20 DIPs/s or at an end),
  `IsDragging`, `IsFlinging`, `StopFling()`. Velocity from the last 100 ms of samples.
- **Drags never click**: `FrameCore.MovedDips` drops the press when a touch or pen pointer moves past 10 DIPs; the
  browser host calls it. The Windows host reports every pointer as a mouse, so nothing changes there.
- **Keyboard**: `UiViewport.BottomInset`; `scratchground.js` reports the visual viewport's cover of the canvas with each
  resize and on `visualViewport` resize and scroll; the host describes again when only the inset changes.
- **Demo**: twelve swatches in a sideways strip (`SwatchesNarrow`/`SwatchesWide`, one per layout), page and strip
  drag and fling, sideways wheel over the strip, extra bottom padding and the focused editor kept in view while the
  keyboard shows.

Checks (Linux): solution builds with 0 errors. Tests 1619 pass, 26 fail (the known Win32-only ones), 3 skipped. New
`ScrollAreaTouchTests` (8), a `FrameCore` slop test, two demo tests. Headless phone browser (390x600, touch via CDP):
a slow drag scrolls the page, a quick flick flings it to the end, a sideways drag moves the swatch strip, taps still
press. The keyboard inset was not tried on a real phone.

Next: opt-in size classes, a checkpoint of its own.

## Responsive layout: opt-in size classes (2026-12-22, branch layout/size-classes)

Names agreed with the user before building.

- `UiSizeClass { Compact, Medium, Expanded }`; `UiSizeClasses(MediumFrom = 600, ExpandedFrom = 840)` (validated,
  equal breakpoints allowed) with `Default` and `Classify(width)`; `UiViewport.SizeClass(classes = null)` (an unknown
  viewport is Expanded).
- `ResponsiveScene<TState>`: `Describe(ui, state)` picks a layout from the builder's viewport; abstract
  `DescribeCompact`, virtual `DescribeMedium` (falls back to Compact) and `DescribeExpanded` (falls back to Medium);
  virtual `SizeClasses` and `Classify(viewport)`.
- Demo: `DemoScene` is a `ResponsiveScene` with breakpoints 720 and 1100, Compact (one column) and Medium (two panes)
  layouts; `DemoScene.SizeClasses` exposed for tests.

Checks (Linux): solution builds with 0 errors. Tests 1644 pass, 26 fail (the known Win32-only ones), 3 skipped. New
`SizeClassTests` (24 cases). The demo renders as before (one column at 390x844, two panes at 1280x800).

The responsive plan's rounds are done. Next, separately: Passenger Scratch typing speed with the debugger attached.

## Web Designer checkpoint 1: split the Designer (2026-12-23, branch designer/split-core)

Plan: `docs/research/designer-web-plan.md` (draft PR 31). The user asked for all checkpoints, each committed and merged.

- **`ScratchGround.Designer.Core`** (`net11.0`, on `ScratchGround.Ui.Core` and Roslyn syntax): the engine moved here
  unchanged in behaviour, with the same namespaces: `DesignerScene`, `DesignerEditing`, `Model/`, `CodeGen/`,
  `Preview/`, `Runtime/`, `Animation/`, `Shapes/`, `Widgets/`, `Persistence/`, `Project/`.
- **`ScratchGround.Designer`** (`net11.0-windows`): `Program`, `DesignerWindow`, `WindowState` and new
  `DesignerInput`, which turns `WindowsUiInputEvent` into the core's `UiInputEvent` (client pixels to DIPs, a typed
  character to one-character text, keys and buttons by name; dropped files map to null).
- Seams: the engine reads `UiInputEvent`/`UiKey`; typed text goes through `TextEditor.Character` one UTF-16 unit at a
  time, as before. The title-bar drag calls the shell with a DIP delta; the desktop converts it back to pixels with the
  input's DPI (exact for whole-pixel input, tested at 96 to 192 DPI). Surface animation sampling uses the core's
  `PreviewSurfaceAnimation`/`PreviewAnimationTrack`/`PreviewSurfacePresentation` copies
  (`Runtime/PreviewSurfaceAnimation.cs`); generated code still targets the Windows types.
- Different from the plan: no `IDesignerFiles` or `IDesignerShell` interfaces yet. The engine keeps `System.IO`
  (which compiles for `net11.0`), and `RecentProjectsStore`, `ProjectFileWatcher` and `LiveProjectAssemblyHost` stay in
  the core because the scene drives them. The web client will decide in checkpoint 2 whether .NET's in-memory file
  system can serve as its working copy, which would need no file seam in the engine.
- Tests: `ScratchGround.Tests` references both projects; the Designer tests send Windows input through
  `DesignerInput` (a test extension), so they check the same things. New `DesignerWindowsInputTests` (every key maps
  by name, positions and text, DIP to pixel round trip).

Checks (Linux): solution builds with 0 errors. Tests 1651 pass, 26 fail (the known Win32-only ones), 3 skipped.
Awaiting the user on Windows: run the desktop Designer and click through the welcome screen, a project, Preview, Anim
and Sizes; drag the window by its title bar at 100% and at another display scale; type in an inspector field.

## Web Designer checkpoint 2: the data-only web client (2026-12-23, branch designer/web-client)

- **`ScratchGround.Designer.Web`** (`Microsoft.NET.Sdk.WebAssembly`, `net11.0`): `DesignerCanvas` (a
  `BrowserUiCanvas` hosting `DesignerScene`), `WebFiles` (`[JSImport]` calls), `Program`, and its page in `wwwroot/`
  (`index.html`, `app.js`, `app.css`, `designer-web.js` for pickers, downloads and IndexedDB).
- Files: the engine keeps `System.IO`; in the browser it works in .NET's in-memory file system under `/work`. Open
  copies a picked file in; Save writes back through the File System Access handle (Chrome, Edge), else a save picker,
  else a download. Unsaved work goes to IndexedDB 1.5 s after the last change and is restored, marked unsaved, on the
  next load. `navigator.storage.persist()` is asked for on the first store.
- Core additions: `DesignerScene(windowControls: false)` leaves out minimise, maximise and close;
  `ShowStatus(message)` and `MarkUnsaved()` for the shell. Command maps to Ctrl on Apple platforms in the web shell.
- Publish is trimmed with `ScratchGround.Designer.Core`, `Microsoft.CodeAnalysis` and `Microsoft.CodeAnalysis.CSharp`
  rooted and reflection JSON on; `InvariantGlobalization`. 26.4 MB raw, 8.3 MB Brotli (q5), 76 files.
- Local runs: `ScratchGround.Web.Server` serves the publish at `/designer/` (`DesignerRoot`), and
  `ScratchGround.Web.AppHost` publishes it as `publish-designer` and links it.
- Different from the plan: OPFS isn't used; the in-memory file system plus IndexedDB covers a working copy without a
  file seam in the engine. Project opening waits for the GitHub source and the agent.

Checks (Linux, headless Chromium 1280x800): loads in about 0.6 s from a local server; welcome screen, starter sample,
renaming in the inspector, Ctrl+P to Preview and a click that opens the menu overlay, the Anim and Sizes panels,
reload restoring unsaved changes, Save as a download and Open through the file input (with the File System Access
pickers removed). Also loaded through `ScratchGround.Web.Server` at `/designer/`. Tests: new `DesignerShellOptionsTests`.
Not tried: Safari, iPad, the File System Access pickers by hand, the narrow layout (the Designer shell is built for
1280 wide).

## Web Designer checkpoint 3: deploy to Cloudflare (2026-12-23, branch designer/deploy-cloudflare)

- `deploy/designer-web/wrangler.jsonc` (Worker `scratchground-designer`, static assets only, workers.dev on, PR preview
  addresses off), `_headers` (CSP as the example server plus `frame-ancestors 'none'`, `nosniff`, `no-referrer`) and a
  README.
- `.github/workflows/deploy-designer-web.yml`: ubuntu, .NET 11, publish with `CompressionEnabled=false`, copy
  `_headers`, `cloudflare/wrangler-action@v3 deploy` with the `CLOUDFLARE_API_TOKEN` and `CLOUDFLARE_ACCOUNT_ID`
  secrets. Runs on pushes to `main` touching the Designer, the UI libraries, `deploy/designer-web` or itself, and by
  hand.
- The user has no domain yet, so the address is workers.dev; caching is Cloudflare's default (ETag revalidation),
  because `_framework/dotnet.js` and the page aren't fingerprinted.
- `SatelliteResourceLanguages=en` drops Roslyn's translated resource assemblies from the publish.

## Web Designer checkpoint 4: projects from GitHub (2026-12-23, branch designer/github-source)

Added at the user's ask ("connect to GitHub and load a repo and chose projects from that to design even if we don't
have a remote host"; "Save should not auto commit. We would need bespoke ui to show the commit").

- Core: `Sync/WorkingCopy` (a copied project folder against base Git blob IDs: added, modified and deleted files,
  path confinement, `Accept` after a commit), `Sync/LineDiff` (unified-style diff with context, capped at 4,000
  lines), `DesignerShellAction` (shell buttons on the top bar).
- Web: `GitHub/GitHubApi` (HttpClient to api.github.com with the person's token, source-generated JSON),
  `GitHub/GitHubSource` (token, repository, branch and project pickers; copies the project folder into `/work/github`;
  remembers uncommitted changes in IndexedDB; commit = blobs, a tree on the parent's tree, a commit, then a
  fast-forward of the branch or a new branch from the opened commit; refuses when the same files changed on the branch
  since), `WebDialogs` + `wwwroot/dialogs.js` (HTML `<dialog>`s: token with steps, filterable pickers, commit review
  with diffs, message and branch). Save in a GitHub project runs Save -> Proj; Commit… is a shell button.
- CSP: `connect-src 'self' https://api.github.com` in `deploy/designer-web/_headers` and for `/designer` in
  `ScratchGround.Web.Server`.
- Decision: the GitHub dialogs are page HTML, not ScratchGround elements: they're bespoke to the web client, the
  token field is a real password field, and they need no text-field plumbing from the engine.

Checks (Linux): tests 1665 pass, 26 fail (the known Win32-only ones), 3 skipped; new `DesignerWorkingCopyTests` (Git
blob IDs, scope rules, change listing, path confinement, diff). Headless Chromium against a fake api.github.com
holding `Apps/ScratchGround.Web.Scenes`: token, repository picker, project load (2 scenes, 2 models), open DemoScene,
rename, Save, Commit review (2 added files with diffs), commit to main (blobs, tree, commit, branch moved), commit to a
new branch (main untouched), reload reopening the project. Not tried against the real GitHub (needs the user's token).

## Web Designer checkpoint 5: the agent and file sync (2026-12-23, branch designer/agent)

- **`ScratchGround.Designer.Agent`** (`Microsoft.NET.Sdk.Web`, `net11.0`, slim builder): `Program` (loopback
  Kestrel, `/designer` WebSocket, origin check, banner with address and token), `AgentOptions` (project path,
  `--port` default 47120, `--origin`; default origins are the deployed workers.dev address and localhost/127.0.0.1 on
  any port), `AgentToken` (24 random bytes, base64url, kept in the local app data folder, user-only on Unix, compared
  in fixed time), `ProjectFolder` (Designer files only via `WorkingCopy.IsCopied`, refuses `..`, rooted, backslash and
  linked paths, writes and deletes only over the version the client saw), `ProjectWatcher` (300 ms batches),
  `AgentSession` (hello within 15 s, then read/write/delete/ping; pushes `changed`), `AgentProtocol` (one camelCase
  JSON message type, Git blob IDs as file IDs).
- **Web**: `Agent/AgentSource` (ClientWebSocket; copies the project into `/work/agent`; Save in an agent project runs
  Save -> Proj then sends changed files; conflicts ask whether to keep the agent's version or overwrite it; pushed
  changes are taken when not also changed here, then the project is refreshed; ping every 25 s; reconnects with
  back-off and catches up). Open Project now asks GitHub or the agent; the last choice reconnects on reload. CSP
  `connect-src` adds `ws://127.0.0.1:*` and `ws://localhost:*`.
- Fix found while testing: answers to requests made while handling a pushed change came through the same receive loop,
  so the pull now runs beside the loop.

Checks (Linux): tests 1684 pass, 26 fail (the known Win32-only ones), 3 skipped; new `DesignerAgentTests` (listing,
path refusals incl. a symlink, conflict rules, origins, options, token). Manual against a running agent on a copy of
`Apps/ScratchGround.Web.Scenes` in git: headless Chromium opened it through the agent, renamed and saved DemoScene
(`git status` showed `DemoScene.Designer.cs` and `DemoScene.sgscene.json` written), took a change made on disk,
and reconnected after a reload; a WebSocket client was refused for a foreign origin (no upgrade), a wrong token
(close 1008) and `..` paths. Not tried: Windows, Safari, Chrome's Local Network Access prompt from the deployed page.

## Web Designer checkpoint 6: reach the agent through a Cloudflare Tunnel (2026-12-23, branch designer/tunnel)

The user has no domain yet, and Access and named tunnel hostnames need one, so this checkpoint ships the no-domain
path and documents the Access path.

- `ScratchGround.Designer.Agent --tunnel`: `QuickTunnel` starts `cloudflared tunnel --no-autoupdate --url
  http://127.0.0.1:<port>`, reads its output for the `https://<name>.trycloudflare.com` address, prints
  `wss://…/designer`, and stops cloudflared with the agent. Without cloudflared it says how to install it.
- Web: the agent address field accepts `https://`/`http://`/a bare host and turns it into `wss://…/designer`. CSP
  `connect-src` adds `wss://*.trycloudflare.com`.
- Agent README: quick tunnel steps and caveats (new address each start, token-only), and named tunnel + Access steps
  (`cloudflared tunnel create/route dns/run`, an Access app allowing only the user's email with SameSite=None cookies,
  the host added to `_headers`).

Checks (Linux): tests pass as before plus `DesignerQuickTunnelTests`; the agent with `--tunnel` and no cloudflared
prints the install hint and keeps serving locally. Not tried: a real tunnel (cloudflared and trycloudflare.com aren't
reachable from here), the iPad, Access. Awaiting the user: run the agent with `--tunnel` on Windows and connect from
the iPad; decide on a domain for a fixed address with Access.

## Web Designer: a layout that fits tablets, and collapsible side panels (2026-12-23, branch designer/responsive-shell)

From the user's iPad feedback ("make the layout more responsive … We don't need a vertical layout for now. We can't
drag the preview section. I think adding collapse and expand buttons to the panels can help give room to the
visual"). On an iPad in landscape (1180 wide) the top bar and the Inspector ran off the right edge.

- Shell size classes (`UiSizeClasses(MediumFrom: 1000, ExpandedFrom: 1280)` from `ui.Viewport`): side panels 300
  wide when Expanded (the desktop's 1280 default included), 270 when Medium, 240 when Compact. Medium and Compact drop
  the fine scrub buttons (-50ms, 0%, 50%, +50ms); Compact also drops the artboard presets.
- Collapse and expand: each side panel's header has `<<`/`>>` (`dock-collapse:Left|Right`); a collapsed side is a
  54-wide strip with `>>`/`<<` (`dock-expand:…`) and a short tab per panel; picking any panel's tab expands its side.
  Shared by the desktop Designer.
- Nothing pushes the shell wider than the window any more: the small and toggle buttons are `Grow` up to their old
  width with `Shrink` (labels cut short when a row runs out of room), the app name and scene badge shrink, the
  animation readout shrinks, and the top bar, the transport bar and the panel bodies clip sideways.
- Not done: dragging panel edges to resize, a vertical (portrait) layout, dragging the preview to pan.

Checks (Linux): tests pass (the same 26 Win32-only failures); new `DesignerResponsiveShellTests` (fits at 1366, 1180
and 1024 wide, collapse and expand, widths per size class). Headless Chromium at 1180x820 and 1024x768: everything on
screen, both panels collapsed give the preview the full width, a tab on the strip reopens that side.

## Web Designer checkpoint 7: light code editing (2026-12-23, branch designer/code-editing)

The last checkpoint of the plan in draft PR 31: edit a project's C# files in the browser (and the desktop Designer),
with a syntax check, saving through the project's source, and no compile.

- Source panel (`DockPanelId.Source`, left side): the project's `.cs` files (the working copy's skipped folders left
  out, 2000 at most), a Find filter, the first 14 matches; the open file with Save, Revert, Preview or Code, Close;
  up to 8 syntax errors, each jumping to its place.
- The open file shows in the centre in place of the preview (`source-editor`, a multi-line `TextEditor` in Cascadia
  Mono 12): a bar with the file, `Ln, Col`, the error count, Save and Preview. `DesignerEditing.OpenDocument` adds
  code documents: Enter keeps the indent (and swallows the `\r` Windows sends after Enter), Tab inserts four spaces,
  Page Up and Page Down move 20 lines, the wheel scrolls (`TryScroll`), Escape leaves.
- Editors get `SetBounds` only when their bounds change. Setting them every frame scrolled the caret back into view,
  which undid a wheel scroll (and a click after one landed on the wrong line), and measured the whole text each frame.
- Syntax check: `CSharpSyntaxTree.ParseText(...).GetDiagnostics()` errors, 100 at most, half a second after typing
  stops, driven by `HasActiveAnimations`/`AdvanceAnimations`.
- Save (button or Ctrl+S): written with the file's own line endings and byte order mark (`SourceFileText`), then
  `RefreshProject`, then `SourceFileSaved`; the web client sends it to the agent (queued, one send at a time). In a
  GitHub project the autosave after the change keeps it for Commit. A refresh takes changes on disk when there are no
  unsaved edits; with unsaved edits it keeps them and says so. Another file opens only after Save or Revert.
- Not done: syntax colouring, line numbers, completion, find and replace, compile errors.

Checks (Linux): tests pass (the same 26 Win32-only failures); new `DesignerSourceFilesTests` and
`DesignerSourceEditorTests`. Headless Chromium against the agent on a copy of the web demo: opened `DemoState.cs`,
scrolled, clicked a line, deleting a `;` showed "15:26 ; expected", added a line with the indent kept, Ctrl+S wrote
it on the agent's machine (git diff showed the one line) and the status said "Saved 1 file(s)".

## Web Designer: drag to pan the preview, drag to resize the side panels (2026-12-23, branch designer/pan-and-resize)

The user asked for the two items left out of the responsive round ("Can you build those two"): dragging the preview to
pan, and resizing panels by their edges. Both by mouse and touch.

- Pan (`DesignerScene.Gestures.cs`): a press on the preview becomes a pan once it moves 5 DIPs, so a tap still selects
  (Design) or presses (Preview). In Design mode the press selects first; in Preview mode a press that runs an action
  doesn't pan. The middle button pans at once from anywhere on the preview. Not in Shape Studio, which drags its own
  points.
- Resize: a 12-wide handle with a grip line sits between each expanded side panel and the preview (the workspace gap
  is now the handles). Dragging sets that side's width, kept between 200 and 560 and at most 40% of the window; two
  presses within 0.4 s put it back to the size class's width. A collapsed side has no handle. Widths aren't saved
  between sessions.

Checks (Linux): tests pass (the same 26 Win32-only failures); new `DesignerPanAndResizeTests` (mouse and touch pans, a
tap doesn't pan, middle-button pan, resize both sides with the 40% limit and the double press, the shell still fits
at 1366, 1180 and 1024). Headless Chromium at 1180x820 with real touch events: a mouse drag and a touch drag panned
the starter scene, a mouse drag widened the left panel by 80 and a touch drag narrowed the right one to its 200 limit.

## Web Designer: pinch to zoom the preview (2026-12-23, branch designer/pinch-zoom)

The user tried drag-to-pan on the iPad ("That works better") and asked for pinch / two-finger zoom.

- Library (`ScratchGround.Ui.Core`): `UiInputKind.Pinch` and `UiInputEvent.Scale` (the change in finger distance since
  the last pinch event; the position is the midpoint; `IsRepeat` false on a pinch's first event). Public API snapshot
  updated. Hosts report pinches; what they do is the app's.
- Browser host: `scratchground.js` keeps the fingers by pointer id. A second finger cancels the first finger's press and
  the pair sends `EVENT_PINCH` (8); neither finger sends pointer events until both lift; a third is ignored. Safari's
  `gesturestart`/`gesturechange` (trackpad pinch) arrive as pinches too, unless fingers are down. `BrowserUiHost`
  dispatches them with the path under the midpoint at the start.
- Designer: a pinch that starts on the preview zooms about the midpoint (`PreviewComposer.ZoomAt`, which keeps the
  artboard point under it still) and pans as the midpoint moves. Ctrl+wheel now zooms about the pointer, in
  proportion to the turn (a notch is still 12%), so Chrome's trackpad pinch isn't 12% per tiny step. In Design mode a
  finger selects on lift when it didn't pan, so a pan or pinch doesn't change the selection (the mouse still selects
  on press). `DesignerUxTests` resets the view after its zoom step, since zooming at a point pans.

Checks (Linux): tests pass (the same 26 Win32-only failures); new pinch, touch-selection and Ctrl+wheel tests in
`DesignerPanAndResizeTests`. Headless Chromium at 1180x820 with two-finger CDP touch events: pinching 120 to 60 apart
zoomed to 50%, spreading 60 to 240 while moving zoomed to 200% and panned.

## Web Designer: portrait layout (2026-12-23, branch designer/portrait)

The user asked for a vertical layout for the iPad held upright and phones; they approved a first version from
screenshots and asked for the rest.

- `DesignerScene.Portrait.cs` owns it. `UiViewport.IsPortrait` picks the portrait shell; `IsNarrowShell` is portrait
  under 600 wide. The workspace becomes a column: the centre column (canvas or code editor, animation bar), then the
  bottom sheet: a grip (drag for height, min 160, the canvas keeps 180; tap hides/shows; a drag well down hides), the
  tabs of both sides wrapped into even rows, then the active panel in a `ScrollArea` body (touch drag and fling, wheel,
  a thin thumb). The sheet shows the active panel of the side picked last (`SheetPanel`); in portrait
  `IsDockPanelActive` is true only for it. Panel headers' `<<`/`>>` become `Hide` (`sheet-toggle`).
- Top bar: portrait drops the app name, the artboard size and the presets; narrow takes two rows
  (`top-bar-row-scene`, `top-bar-row-actions`). Narrow animation bar drops `100%` and `+Anim`; its zoom button is
  `zoom-fit`. `PreviewComposer.FitIfLarger` zooms a phone's canvas out to fit once per scene and artboard size.
- Hierarchy: all rows in portrait (`HierarchyRowsShown`), the panel sizes to fit, its guide lines are clipped to the
  sheet. A touch drag that becomes a scroll drops a pending row drag and blurs a field it pressed.
- Welcome screen: the cards stack, texts wrap.
- Landscape is unchanged.

Checks (Linux): tests pass (the same 26 Win32-only failures); `DesignerPortraitTests` (7). Headless Chromium at
820x1180 and 390x844: tabs, grip drag and tap, touch scroll of the tree, the phone fit, the stacked welcome screen;
1180x820 landscape unchanged. Awaiting the user: a real iPad turned both ways, a phone, and the desktop Designer on
Windows (a window taller than wide gets the portrait layout there too).

## Designer design pass: centred labels and button feedback (2026-12-23, branch designer/button-feedback)

The user asked for a professional design pass over the Designer UI. A review (screenshots at 1180x820) found seven
groups of fixes; the user picked icons for the buttons, with labels where there is room, and centred labels with tap
feedback first.

- Labels: `DescribeSmallButton` and `DescribeToggleButton` put the label in a centred child (`lbl`, Fit and Shrink,
  so it still shortens with an ellipsis) instead of drawing it from the top-left corner.
- Feedback (`DesignerScene.Buttons.cs`): every shell button carries a `DesignerButtonName` paint aspect. After layout,
  `PaintShellButtons` draws a light layer over the button under the mouse or pen (hover) or the finger (press); a
  tap's press layer stays 0.18 s after the finger lifts so it can be seen (`HasActiveAnimations` covers it). A finger
  never hovers. Tree rows get the same feedback.
- Icons (`Shell/DesignerIcons.cs`): the icon set and `DescribeIconButton` (an icon, plus its label when the caller has
  room for it), drawn as vector strokes on a 16 grid over an `ico` slot. An icon-only button's name shows in the status
  bar while hovered or pressed. Used by the next step.

Checks (Linux): tests pass (the same 26 Win32-only failures); new `DesignerButtonFeedbackTests` (label centred, mouse
hover then press, a finger doesn't hover and a tap's layer fades). Headless Chromium at 1180x820: labels centred, Save
lightens under the mouse. Windows check is the user's.

## Designer design pass: icons on the buttons (2026-12-23, branch designer/button-icons)

The user found the all-word buttons the worst part of the UI and asked for icons as the main sign, with labels where
there is room.

- Icons replace the shorthand (+Ch, +Sb, Dup, Up, Dn, Del, -All, <<, >>, v, Rst, ->, x, X, -, +): add child and
  sibling, duplicate, move up and down, delete, expand and collapse all, collapse and expand a panel, fold, reset,
  edit into, remove, zoom, play and pause, back to the start, loop, step 50 ms, the window controls, and a plus beside
  every "add" word (Bool, Popup, Track, Hover, Press, Key, Star, Wave, Circle, Button, Card, Toolbar, Input, Menu,
  Modal, Scene, Window, Arg, New, Add action).
- Labels when there is room: the top bar names its buttons unless the window is compact (under 1000 wide); the
  transport bar names Play, Reset, Loop and Track when expanded (1280 and up); side panels name their icon buttons from
  360 wide (`WideDockWidth`), Child and Sibling from 300. Panel tabs are icons, with the open tab named; a wide panel
  names them all. The collapsed rail shows a panel's icon instead of its first four letters.
- Shell actions can carry an icon (`DesignerShellAction.Icon`); the browser's Commit has one.
- Template words lose their plus and abbreviation (Button, Card, Toolbar, Menu, Modal) and say "Add a ..." in the
  status bar.
- Portrait (rebased on the portrait layout): the sheet's tabs are icons, with the open tab named and every tab named
  when each has 88 wide; the hierarchy's buttons go by the sheet's width; a phone's own row of file actions names
  them. Track keeps its name beside the zoom's plus, so the two pluses aren't confused.

Checks (Linux): tests pass (the same 26 Win32-only failures); `DesignerButtonFeedbackTests` adds the status-bar name of
an icon-only button and the top bar's labels at 1366 and 820. Headless Chromium at 1180x820, 1600x900, 820x1180 and
390x844. Windows check is the user's.

## Web Designer: open a GitHub project from the welcome screen (2026-12-23, branch designer/welcome-github)

The user, on the iPad: "Does it already have the git support? At the least we cant open a git repo from the home". The
GitHub path was there, behind the welcome screen's "Open Project (.csproj)", which reads like a local file and never
mentions GitHub. A shell can now pass `openProjectActions` to `DesignerScene`; the welcome screen shows them in place of
the .csproj button, and the wording around them stops naming .csproj. The web client passes "Open from GitHub" and
"Open from the Designer agent", which go straight to that source; the project panel's button reads "Open…" and still
asks which. The desktop is unchanged. Checked in headless Chromium at 1180x820 and 820x1180: the buttons show, and
Open from GitHub opens the token dialog.

## Designer design pass: control edges you can see (2026-12-23, branch designer/contrast)

The user chose the rest of the design pass in order; this is the first: contrast.

- Text already met WCAG AA (muted labels 8.6:1 on panels), but the edges of buttons and fields were 1.6 to 1.7:1
  against their panels, under the 3:1 that WCAG 1.4.11 asks of a control's edge, so fields blurred into the panel.
  A new `ControlBorder` (0.37, 0.43, 0.56; 3.5:1 on panels, 3.4:1 on bars) edges every button, toggle, field and
  pickable row; panels and bars keep the quieter `PanelBorder`.

Checks (Linux): tests pass (the same 26 Win32-only failures); new `DesignerContrastTests` checks every pressable
element's edge (3:1) and every label (4.5:1) against what it sits on, landscape and portrait; it fails on the old
colours. Headless Chromium at 1180x820.

## Designer design pass: one interface font (2026-12-23, branch designer/type)

- Type scale in `DesignerScene.cs`: Title 14/600, section Heading 11/700 (capitals), Body 12, button labels 11/600, a
  new Caption 11 for secondary lines, and monospace 11 only for code, values and names as written in code (state
  expressions, action keys, type and member names, paths, the code view).
- Moved to the sans family: the inspector's field names (now level with the middle of their field), hierarchy rows,
  the tree's "Showing" line, the Animation Studio and Actions summaries, the Sizes artboard line, the Find label and the
  drag pill.

Checks (Linux): tests pass (the same 26 Win32-only failures), contrast tests included. Headless Chromium at 1180x820.

## Designer design pass: controls sized for the pointer (2026-12-23, branch designer/touch-sizes)

- `ControlHeight` (`DesignerScene.Buttons.cs`) is 28 with a mouse or pen and 36 with touch, up from a fixed 26 (rows
  of 22 to 26). Buttons, fields, tabs and the rows that hold them use it, and the top bar, transport bar, breadcrumbs
  and source bar grow with it. 36 rather than the 40 first proposed, so a landscape iPad still shows six hierarchy rows,
  both states and the overlay beside the preview.
- The browser shell starts at touch size when the page's pointer is coarse (`isTouchFirst`, `(pointer: coarse)`);
  after that a finger's press switches to touch size and a mouse press back (a pen leaves it).
- Text in a control-height row sits in its middle (`RowTextInset`), as do the top bar's title and scene name.
- Beside the preview the hierarchy shows up to ten rows, as many as fit (`FitHierarchyRows` counts them after layout
  and describes one more frame when that changes), so taller rows never push the panel past the page.
- The side panel tabs name the open tab only when its name fits beside the other icons.

Checks (Linux): tests pass (the same 26 Win32-only failures); new tests for the switch between sizes and for every
element fitting a 1180x820 window at both sizes. `DesignerPortraitTests` scrolls the sheet from the first row, since
the taller rows put "content-row" below the sheet's fold. Headless Chromium at 1180x820 (mouse and touch) and
820x1180 (touch). Real iPad check is the user's.

## Designer design pass: calmer panels (2026-12-23, branch designer/calmer-panels)

- List rows (hierarchy, states, overlays, actions, shapes and layers, project scenes and models, the action picker)
  have no box of their own: only the selected, active or dragged row is filled. They keep hover and press feedback.
- Quiet icon buttons (`DescribeIconButton(quiet: true)`) show only their icon until active or pressed: the tree's fold
  arrows, Expand/Collapse all, a panel's collapse button and the window controls.
- The top bar groups its buttons with thin dividers (`DescribeDivider`): Undo and Redo, then Open, Save and the
  shell's Commit, then Design and Preview, then the artboard presets, then the window controls.
- The icon cache is a `ConcurrentDictionary`, since every Designer in the process shares it (tests run in parallel).

Checks (Linux): tests pass (the same 26 Win32-only failures). Headless Chromium at 1180x820, mouse and touch.

## Designer design pass: small fixes (2026-12-23, branch designer/small-fixes)

- Opening the Shape Studio no longer adds a starter star and marks the scene unsaved; with no shapes it waits for
  Star, Wave or Circle (`EnsureSelectedShape`).
- On a tablet or phone (short of the expanded size class) a scene's artboard is zoomed out to fit the preview the
  first time it is shown (`FitPreviewOnOpen`, which was phone-only); a wide desktop window still starts at 100%.
- The welcome screen's status bar says Ready instead of a node count, its tip describes resizing and collapsing the
  side panels instead of right-clicking, and Open Starter Sample matches the other buttons.

Checks (Linux): tests pass (the same 26 Win32-only failures); new test that opening the Shape Studio leaves the scene
saved. Headless Chromium at 1180x820 with touch: the starter artboard opens at 89%, whole.

### Designer: loader and notices (design pass)
- Blocking file and network work (reading a repository, reopening a project at start) shows a loader over the whole Designer with what it is doing; input waits until it ends. A dialog opening takes it down.
- Results of that work (opened, saved, committed, exported, failed) show as notices at the top right that go after 4 seconds (errors 8), or when tapped. The status bar keeps editing hints.
- Web dialog fields are 16px, so iOS no longer zooms the page in when one gets focus; if the page is left zoomed when a dialog closes, it snaps back, since the canvas takes every touch and a pinch can't zoom the page out.

## Library app in the browser (2026-12-23, branch library/web-port)

Nathan asked to port the library app (Apps/Scratch.Library) to wasm and deploy it, with UX work, a vertical layout as
well as the horizontal one, and notices that don't move the layout.

- **Split:** the app is now `Apps/Scratch.Library.Core` (the scene `LibraryScene`, models, services, theme, icons,
  sample books, `ILibraryPlatform`), `Apps/Scratch.Library` (Windows host: `LibraryWindow`, `WindowsLibraryPlatform`,
  `LibraryInput`) and `Apps/Scratch.Library.Web` (browser host: `LibraryCanvas`, `WebLibraryPlatform`, `wwwroot`).
- **Layouts:** vertical when upright or under 720 wide (group chips that scroll sideways, then one column on a phone,
  two from 600); horizontal otherwise (248-wide sidebar of All, your groups, authors, publishers, and a grid of cards
  300 or wider, up to four columns). Both scroll instead of paging (`ScrollArea`, touch drag and fling). Cards: a cover
  (the EPUB's, or one drawn from the title in a cloth colour), title, authors, publisher, badges, and icon buttons with
  labels where they fit (two rows before dropping labels). Notices top right, a loader for opening and adding, a group
  dialog with picks of existing groups that sits above the on-screen keyboard. Controls 36 for touch, 30 for a mouse.
- **Web:** files under `/library` in MEMFS, copied to IndexedDB (`scratch-library`) after each change and back at start.
  A refused download (usually CORS) shows **Open link** and **Add file** (`BookWorkflow.AttachPublicationAsync`).
- **Crypto:** .NET's browser build has no AES or MD5 (checked: MD5, HMAC-MD5, PBKDF2-MD5 throw, AES is not supported;
  SHA-1/256, HMAC-SHA256, PBKDF2-SHA work). `Services/LcpCrypto.cs` uses the platform on Windows and BouncyCastle 2.7.0
  in a browser. PBKDF2-MD5 is BouncyCastle's everywhere: .NET's PBKDF2 refuses MD5 on every platform, so the profiles
  that use it threw on Windows before too.
- **Unlocking** is built into the web app only with `-p:LibraryUnlock=true` (repository variable `LIBRARY_UNLOCK`),
  for a copy behind Cloudflare Access; the public build leaves it out (Nathan agreed 2026-12-23).
- **Deploy:** `deploy/library-web` + `.github/workflows/deploy-library-web.yml`, Worker `scratch-library` on workers.dev.
- **Tests:** `LibrarySceneTests` (both layouts at seven sizes with no overflow, columns, samples, the group dialog and
  keyboard inset, unlock only where allowed, refused download, managed crypto equals the platform's) replace
  `LibraryWindowLayoutTests`. The Designer tests that imported the old inline `LibraryWindow` now open a copy of it in
  `ScratchGround.Tests/DesignerFixtures/Scratch.Library` (not compiled).
- **Awaiting Nathan:** the Windows app on Windows (it now runs the shared scene); a real phone and iPad.

## Library: remove a book (2026-12-23, branch library/remove-book)

Nathan noticed there was no way to remove a book. Each card now has **Remove** (a quiet button, last). It asks first in
a dialog that says what goes (license, and the downloaded EPUB and cover when there are some), then saves the catalog
without the book and deletes its files (`BookWorkflow.Remove`). In a browser the next store copy drops them from
IndexedDB too (checked headless: the license key is gone after removing, and the library stays empty after a reload).
Sample books only leave the shelf. Test: `LibrarySceneTests.RemovingABookDeletesItsLicensePublicationAndCover`.

## Browser host: separate fingers (2026-12-25, branch touch/1-separate-fingers)

The Adventurers Guild wants to walk with one thumb and turn the camera or tap a button with the other, which the
browser host's automatic pinch (a second finger cancels the first and both turn into `Pinch`) rules out. The library
keeps that default and adds an opt-in instead, leaving gestures to the app.

- `UiInputEvent.PointerId` (Core): which pointer an event is for; 0 when the host doesn't tell pointers apart. The
  browser host now fills it on every pointer event.
- `BrowserUiHostOptions.MultiTouch` (Browser): every finger sends its own events. Only the first finger down on an
  interactive element presses; while it holds the press, other fingers' events carry their position, id and the
  element under them, and press or activate nothing (`BrowserUiHost.HandlePointer`, the "bystander" branch). A
  cancelled finger sends `PointerCaptureLost` with its id; touch `pointerleave` is not sent (`scratchground.js`,
  `setMultiTouch`).
- Windows host unchanged (`PointerId` stays 0).
- Docs: `docs/ui/browser-host.md`.
- **Checks:** builds. The browser host has no automated tests (it needs a page). Not yet tried on a real touch screen;
  the game's own tests drive the finger events it expects.

## Browser host: separate fingers, Safari fix (2026-12-25, branch touch/2-safari-gesture)

On iPhone and iPad, Safari reports two fingers a second time as gesture events, which the host turned into `Pinch`
even with `MultiTouch` on: its check for fingers down only looked at its own pinch tracking, which `MultiTouch` turns
off. `scratchground.js` now counts the fingers down with `MultiTouch` and drops gesture events while any are down
(Safari's trackpad pinch on a Mac still arrives as `Pinch`). The Adventurers Guild guards against the same events on
its side. Not tried on a real device yet.
Also on that branch: Safari on iPad numbers pointers with large negative ids (seen: -1430940260), and the host kept
"no pointer" as -1 with `>= 0` checks, so `CapturePointer` never captured and `ReleaseCapture` never released there.
The pointer-id fields in `BrowserUiHost` are now `int?`. (The Adventurers Guild had the same -1 bug in its own finger
routing; that's what broke two-hand touch on Nathan's iPad.)

## Painted styles S1: the distance painter (2026-12-30, branch style/1-distance-painter)

First of the storybook-look checkpoints (plan in the Adventurers Guild repository, `docs/ui/storybook-ui.md` and
`docs/ui/checkpoints.md`, branch `docs/storybook-ui`). Nathan chose a new package rather than the Kit.

- New package `ScratchGround.Style` (`net11.0`, references only `ScratchGround.Ui.Core`, AOT and trim safe, in the
  solution, own README).
- `Distance/ShapeDistance.cs`: exact signed distances for box, rounded box, pill, circle, chamfered box, slanted box
  (parallelogram) and diamond. `Distance/DistanceField.cs`: `StyleShape` (kind, radius, chamfer, slant; rounds any
  kind by shrink-and-grow; every shape fills its box), `DistanceField` (with `Offset`) and `ShapeField`.
- `Painting/PaintBuffer.cs`: premultiplied float RGBA, `Blend` (source over), `Composite`, `ToPremultipliedBgra`,
  `ToPixelImage` (colour byte never above alpha). `Painting/PaintLayers.cs`: `Coverage` (edge, soft edge, band,
  smoothstep) and the layers `Fill`, `Outline`, `VerticalGradient`, `InnerRim`, `Gloss`, `Dots` (`DotGrid`), `Shadow`.
- Docs: new `docs/style.md` (the idea, each layer's rule, the buffer, costs), linked from `docs/README.md` and the
  root README; picture `docs/ui/style-button-steps.png`.
- Tests (`ScratchGround.Tests/Style/`): distances exact at known points; chamfer, slant (both ways) and diamond match
  a brute-force polygon distance; every kind fills its box; "over" maths; edges antialias over about a pixel; the
  outline band; shadow offset; dots grow toward the fade end; identical bytes for identical calls; output passes
  `PixelImage`'s premultiplied check. A small PNG writer lives in the tests (`StyleArtefacts.cs`, zlib from the base
  library) and writes `artifacts/style/button-steps.png` (git-ignored).
- **Checks:** package builds with no warnings; 22 style tests pass on Linux. The full suite is as main (1280 of
  1283 then; the WIC decoder test is Windows-only and the two public API snapshots already differed on main).
  Not checked: drawing a painted image in the Windows or browser host (nothing here draws one yet; S3 adds the aspect).
- Next: S2, the theme and recipes.

## Painted styles S2: theme, recipes and the style file (2026-12-30, branch style/2-theme-recipes)

- `Theme/StyleTheme.cs`: `StyleRole` (seven roles), `StyleRoleColors` (light, base, dark), `StylePalette`,
  `StyleShadow`, `StyleHalftone` (period, dot radius, strength), `StyleSizeClass` and `StyleSizes`, and `StyleTheme`
  (palette, outline colour and width, corner radius, chamfer, slant, bevel, gloss, halftone, shadow, sizes, font
  family) with `StyleTheme.Storybook`.
- `Recipes/StyleRecipe.cs`: `StyleRecipeKind` (button, panel, tab, round and diamond badge, ribbon, bar body),
  `StyleState` (normal, pressed, selected, disabled), `StyleSlicing` (whole, horizontal, both), the resolved layer
  records (`ShadowLayer`, `FillLayer`, `GradientLayer`, `RimLayer`, `GlossLayer`, `DotsLayer`), `StyleRecipe` and
  `StyleRecipes.Create`. Recipes are code; the file only names them.
- `Recipes/StylePainter.cs`: `StyleFrameKey`, `PixelInsets`, `PaintedFrame` (image, scale, slices, outset for the
  shadow, content padding, tile flags) and `StylePainter.Paint`. Middles are repeated, not stretched: the dot
  pattern repeats every whole number of pixels from the first repeated pixel (`DotGrid` gained an origin), and the
  middle is a whole number of periods.
- `Json/StyleDocument.cs`: `StyleDocument` (version, theme, scales, frames), `StyleFrameEntry`, `StyleJson` (source
  generated, colours as hex, enums as names, newer versions refused) and `StyleDocument.Starter`.
- Docs: `docs/style.md` gains "Themes, recipes and the style file"; picture `docs/ui/style-recipes.png`.
- Tests: JSON round trip, hex colours with and without alpha and a bad colour, newer version refused, frame keys,
  same theme same pixels (and a changed theme differs), the button's exact size and slices at 1x and 2x, panel and
  badge geometry, the repeated middle joining up across and down for five recipes at several scales, and every
  recipe, role and state painting. Artefacts `artifacts/style/recipes.png` and `starter.sgstyle.json`.
- **Checks:** 40 style tests pass on Linux; no warnings in the package. Not checked: the look in a host (S3).
- Next: S3, slicing, the atlas and the aspect.

## Painted styles S3: nine slices, the atlas and aspects (2026-12-30, branch style/3-nine-slice)

- `Frames/SlicedFrame.cs`: `NineSlice` (pure geometry: `SourcePieces`, `Place` with stretching or repeating, clips
  for the last repeat, corners shrinking in proportion below their size) and `SlicedFrame` (nine `PixelImage`
  pieces, `Commands(bounds)` grown by the outset, `ContentBounds`, `NaturalSize`).
- `Frames/StyleAtlas.cs`: `StyleAtlas` (`Bake` from a style file, `Pack`, `TryGetFrame` with nearest-denser choice
  and cached cut frames, `Write`/`ToBytes`/`Read` in the documented "SGAT" format: header, entry table, zlib
  premultiplied pixels) and `StyleAtlasEntry`.
- `Frames/StyleAspects.cs`: `StylePathShape`, `StylePaths` (slanted band, diamond, speech bubble with tail),
  `StyleFrameAspect`, `StyleMeterAspect`, `StylePathAspect` (`FromTheme`) and `StyleAspectRenderer`.
- `Distance/PolygonField.cs`: distance to straight edges, `FromFigures` and `Flatten` (lines and Bezier curves).
- Tests: piece rectangles, placement at many sizes (incl. smaller than the corners and fractional), repeating with
  clips across and both ways, commands grown by the outset with balanced clips and reused piece images, whole badges,
  atlas round trip (byte for byte), no overlap, atlas frames equal fresh painting, nearest-denser scale choice,
  damaged and newer atlases refused, renderer order, meter clip and NaN fraction, path shapes inside their bounds,
  speech bubble tail. A software command rasterizer in the tests (`CommandRasterizer.cs`) draws image, path,
  rectangle, border and clip commands for the pictures.
- Pictures: `docs/ui/style-gallery.png` (the component set through layout and the renderer) and
  `docs/ui/style-five-sizes.png`; artefacts also write `artifacts/style/gallery.sgatlas`.
- **Checks:** 62 style tests pass on Linux, no warnings in the package. Not checked: drawing in the Windows or
  browser host, on a device, or the image command count's cost on an iPad. Text labels wait for S4.
- Next: S4, glyph baking with StbTrueTypeSharp (Nathan approved the dependency on 2026-12-30).

## Painted styles S4: baked lettering (2026-12-30, branch style/4-glyph-baking)

Nathan approved StbTrueTypeSharp for reading fonts on 2026-12-30 (not SixLabors, whose split licence he avoids).

- `ScratchGround.Style` references StbTrueTypeSharp 1.26.13 (Unlicense or MIT, no dependencies) and allows unsafe
  code for it.
- `Text/StyleFont.cs`: reads a TrueType file (outlines with curves flattened, advances, boxes, metrics); checks the
  table directory before stb_truetype sees the bytes (a 4-byte "font" crashed the test host with an access violation
  before the check). `Text/FontKerning.cs`: the package's own bounds-checked GPOS `kern` reader (pair adjustment
  formats 1 and 2, extension lookups, Latin or default script) and old `kern` table fallback, because stb_truetype's
  GPOS reader returned 0 for Fredoka's A-V.
- `Text/GlyphBaker.cs`: `GlyphStyle` (with `Label`, `Colored`, `Ink`), `BakedGlyph`, `BakedGlyphSet` (with cap height)
  and `GlyphBaker.Bake` (polygon field, non-zero, sampled once per pixel; shadow, outline outside the edge, a gradient
  shared by every glyph). `Text/StyleText.cs`: `StyleText.Measure` and `Commands` (pen or box, aligned, centred on
  the capitals), `StyleTextAspect`, `StyleTextAlign`. `StyleAspectRenderer` draws text aspects inside the padding.
- `Distance/SampledDistanceField.cs`; `PolygonField` gained a fill rule (non-zero for fonts).
- Style file version 2: `fonts` (name, file, licence) and `text` (name, font, size, look, role, characters, style);
  null lists are left out of the JSON. Atlas format version 2 adds glyph sets after the frame table; version 1 still
  reads. `StyleAtlas.Bake(document, readFont)`, `TryGetGlyphSet`.
- Test font: `ScratchGround.Tests/Style/Fonts/Fredoka-SemiBold.ttf` (static weight 600 instance of Google Fonts'
  variable Fredoka, overlaps merged with fontTools; OFL 1.1, no Reserved Font Name, licence beside it).
- Tests: font metrics, outlines, missing glyphs and refused bytes (garbage and a cut file); every ASCII character
  baked; advances and kerning against the font; identical glyphs on repeat; outline grows outward without changing
  advance; text commands follow the pen and centre in a box; atlas with glyph sets round trips byte for byte; a
  version 1 atlas still reads; style file with fonts round trips and fails clearly without a font reader or with an
  unlisted font; renderer places text inside the padding.
- Pictures: `docs/ui/style-lettering.png` (banners and numbers), `docs/ui/style-gallery.png` now labelled.
- **Checks:** 73 style tests pass on Linux (run twice); no warnings in the package. Not checked: a host drawing the
  glyph images, text at other scales on a device, CFF fonts (refused).
- Next: S5, the bake command and typed loader.

## Painted styles S5: the bake command, stale atlases and the typed class (2026-12-30, branch style/5-bake-command)

- New console app `ScratchGround.Style.Bake` (packable as the tool `sgstyle-bake`, in the solution, README):
  `sgstyle-bake <style> [--out] [--code --namespace --class] [--check]`; fonts relative to the style file; lists
  missing characters; `--check` exits 1 when the atlas is stale or missing.
- `Baking/StyleBake.cs`: `PainterVersion`, `ComputeHash` (SHA-256 of the style text with line endings made the same,
  the fonts and the painter version), `Bake`, `IsCurrent`, `LoadOrBake` (shipped atlas when current, else bake in
  memory) and `GenerateCode` (partial class: a property per frame and glyph set, `Keys`, `Frame`, `Text`, `Load`).
- Atlas format version 3: the source hash after the header (`SourceHash`, `WithSourceHash`); versions 1 and 2 still read.
- Docs: `docs/style.md` gains "Baking in a build, and the typed class"; READMEs list the new project.
- Tests: hash follows style, fonts and not line endings; the atlas keeps its hash; baking is repeatable byte for
  byte; `LoadOrBake` for current, stale, missing and damaged atlases; the generated class compiles with Roslyn and its
  keys are in the atlas; the command bakes, writes code, checks, and fails cleanly on bad arguments and missing files;
  older atlas versions still read.
- **Checks:** 79 style tests pass on Linux. Not checked: running the tool as an installed .NET tool, or in the
  Guild's build (G1 does that).
- Next: the Guild's G1 (adopt the style on one test screen behind a switch).

## Painted styles: frames snap to screen pixels (2026-12-30, branch style/6-pixel-snap)

- **What changed**: `SlicedFrame.Commands` moves every piece's edges (and the clips around repeated tiles) to the
  nearest whole screen pixel. `SlicedFrame.PixelScale` says which screen: it starts as the frame's own scale, and
  `StyleAtlas.TryGetFrame(key, scale)` returns the frame for `scale` (cached, sharing the same piece images).
  `ForPixelScale` makes one by hand.
- **Why**: in the Adventurers Guild, a small button centred over the hero landed on a half pixel, and the browser drew
  each repeated 12 px tile with soft edges, so faint vertical lines showed between tiles. Medium buttons on whole pixels
  were fine.
- **Files**: `ScratchGround.Style/Frames/SlicedFrame.cs`, `Frames/StyleAtlas.cs`, `docs/style.md`,
  `ScratchGround.Tests/Style/NineSliceTests.cs` (a button at fractional bounds on 1x, 1.5x, 2x and 3x screens: every
  edge on the pixel grid, tiles abutting).
- **Checked**: the 88 style tests pass. **Not checked**: a 1.5x or 3x screen by eye, where the frame is drawn from
  the 2x pictures scaled.

## Painted styles D1: the Style Studio panel (2026-12-30, branch style/7-designer-style-panel)

- **What changed**: a **Style** dock panel in the Designer (right side) edits a `.sgstyle.json`: New (the storybook
  starter), Save (back to its file, or `<Project>.sgstyle.json` beside the project), Find, and a list of the style files
  in the project's repository. It edits each role's light, base and dark colours, the outline colour, and the theme's
  sixteen numbers (outline width, corners, chamfer, slant, bevel, gloss, dots, shadow, sizes) as text fields with `-`
  and `+`. While it is open the viewport shows a gallery painted from the style: the picked role's buttons in each
  state and size, one button per role, panels, tabs, badges, a ribbon, a bar, and the style's lettering when its font
  is beside the file.
- **Layers**: `Style/StyleStudio.cs` is the model (the document, the file, field parsing and clamping, a revision
  number); `Style/StyleStudioGallery.cs` paints frames with `StylePainter` and keeps them until the revision changes,
  then splices draw commands into the viewport the way the Shape Studio does; `DesignerScene.Style.cs` is the panel,
  its actions and its text fields. Designer.Core now references ScratchGround.Style.
- **Files**: the three above, `DesignerScene.cs` and `DesignerScene.Buttons.cs` (the panel id, side, title, icon and
  hooks), `docs/designer.md` (Style Studio section), `ScratchGround.Tests/DesignerStyleStudioTests.cs`.
- **Checked**: 1365 of 1368 tests pass (the same three as on main: WIC on Linux and the two public API snapshots); 5 new
  tests (the panel and gallery, field parsing, save and open and the file search, repainting only on change, lettering
  from the font beside the style). Picture of the gallery: `artifacts/style/designer-style-studio.png`.
- **Not checked**: the panel in the desktop or browser Designer by eye (a GUI is never started from a command here),
  how long a repaint takes in the browser. In the browser Designer, a style outside the project's folder (such as the
  Adventurers Guild's `content/ui`) and font files are not copied from GitHub yet; that is D2 and D3.

## Painted styles D2: fonts, lettering and reference pictures (2026-12-30, branch style/8-designer-fonts-references)

- **What changed**: the Style panel lists and edits the style's lettering sets (name, size, look, role, font; add and
  remove), lists the style's fonts with their licence, and offers the `.ttf` and `.otf` files near the style with
  **Use**, which adds the font with a path relative to the style file and reads OFL from an `OFL.txt` beside it.
  **Compare with** shows a PNG picture beside the gallery.
- **Layers**: `StyleStudio` gains the lettering and font edits and a general `FindFiles`; `Style/PngReader.cs` reads
  8-bit non-interlaced PNGs (grey, RGB, RGBA, palette) into premultiplied BGRA, since the Designer has no decoder on
  every host; the gallery draws the reference in the right two fifths.
- **Why no system fonts**: installed fonts often can't be shipped, and baking puts the glyphs in the app. A font is
  used only from a file the project holds, where its licence can sit beside it.
- **Checked**: 7 Style Studio tests pass (2 new: fonts and lettering edits, PNG reading and the reference beside the
  frames). **Not checked**: the panel by eye.

## Painted styles D3: bake on save, the bake list, and styles in the browser Designer (2026-12-30, branch style/9-designer-bake-web)

- **What changed**: Save in the Style panel also bakes the atlas beside the style (`game.sgstyle.json` to
  `game.sgatlas`) when **Bake on save** is on, with the same source hash as the bake command. A **Bake** section edits
  the style's frame list (kind, role, states, sizes; add and remove). In the browser Designer, a project opened from
  GitHub also copies style files kept outside the project's folder, with the fonts and PNGs beside them; only the style
  files are compared and committed. The browser tells the scene the repository's root (`DesignerScene.RepositoryRoot`)
  so the panel finds those styles, and turns bake on save off (the commit sends text files only).
- **Files**: `Style/StyleStudio.cs` (bake, bake list), `DesignerScene.Style.cs` (bake section, repository root),
  `Sync/WorkingCopy.cs` (style folders, compared style files, copied-only fonts and pictures),
  `ScratchGround.Designer.Web/GitHub/GitHubSource.cs` and `DesignerCanvas.cs`, `docs/designer.md`.
- **Checked**: 22 Style Studio and working copy tests pass (3 new: saving bakes an atlas the bake command's check
  accepts, the bake list edits, a style found through the repository root, and the working copy's style folders).
  The browser Designer builds. **Not checked**: opening a repository from GitHub in the browser Designer (it needs a
  token and a browser), the panel by eye.

## Painted styles D4: pan and zoom the Style gallery (2026-12-30, branch style/10-gallery-pan-zoom)

- **Why**: the zoom buttons, a pinch and a one-finger drag moved the scene canvas's view, which the Style gallery
  ignored, so nothing on screen moved (reported from a phone or iPad).
- **What changed**: `StyleStudioGallery` keeps its own zoom and pan, lays the gallery out once at 100% and moves and
  scales it with `PreviewComposer.TransformCommand`, keeping its origin on the screen's pixel grid. Frames and lettering
  are painted again at the zoomed density in steps (1, 1.5, 2, 3, 4, 6x). `DesignerScene` sends drags, pinches, the
  wheel and the zoom buttons to the gallery while the Style tab shows (`CanvasPanBy`, `CanvasZoomAt`, `CanvasZoomBy`),
  and a press on the gallery only pans (before, a finger lifted there could select an element of the hidden scene).
- **Checked**: 3 new tests, the touch one at computer, iPad and iPhone sizes (drag, pinch about the midpoint, zoom
  buttons, back to 100%, scene view untouched), Ctrl+wheel and wheel, sharper repaint when zoomed. Full suite 1375 of
  1378 (the same 3 as main). **Not checked**: a real pinch in Safari; the browser Designer only deploys from main.

## Fonts an app ships, on Windows (2026-12-31, branch ui/bundled-fonts)

- **Why**: the browser host draws any font its page loads, but the Windows host only knew installed fonts, so an app
  with its own font (the Adventurers Guild's Fredoka) looked different on Windows.
- **What changed**: `WindowsUiHostOptions.Fonts` (init, empty by default) takes the bytes of .ttf or .otf files.
  `Windows/WindowsBundledFonts.cs` puts them in a DirectWrite font collection of their own through `IDWriteFactory5`'s
  in-memory loader; `WindowsTextService` uses that collection for the families it holds and the system's for the rest.
  With no fonts passed, nothing new runs.
- **Docs**: `docs/ui/text-and-editing.md` (Fonts the app ships), `docs/ui/windows-host.md`.
- **Checked** on GitHub's Windows machines: 4 new tests pass (`WindowsBundledFontTests`); the full suite is 1445 of 1449,
  the 4 that fail being ones that fail on main too (two public API snapshots without the multi-touch members,
  `VersionsKeptInOnePlaceGetItThere`, `HashFollowsTheStyleFileFontsAndLineEndingsOnlyAsTheyMatter`). A window with
  Fredoka in three weights was drawn with the Windows test harness of `testing/headless`: each weight, a wrapped row,
  characters the font lacks and system families came out right. **Not checked**: a variable font, a Native AOT build, a
  person's own computer.

## Fully rounded elements can be pressed anywhere (2026-12-31, branch fix/round-hit-test)

- **Why**: hit-testing threw when an element's corners were half its height (or its width) or more, at many places
  between whole pixels: `Bottom` is rounded, so the two corner centres crossed by a hair and `Math.Clamp` refuses that. The
  hosts stop on an exception from input, so moving over or tapping such a button ended the app (found in the Adventurers
  Guild).
- **What changed**: `ElementFrame.ContainsRounded` measures how far a point is outside the corner centres with
  `Math.Max`, which can't throw. `HitTest`, `ResolveCursor` and the test for a popup that captures the pointer all use it.
- **Checked** on Linux: 4 new test cases in `ElementFrameTests` that fail without the fix, and the 801 tests that build
  without the Windows host. **Not checked**: the full suite on Windows, a real window.

## UX testing 1: headless test package (2026-12-30, branch testing/headless)

- **What changed**: `ScratchGround.Testing` runs a `BrowserUiCanvas` with no window or browser. `HeadlessApp` starts it,
  finds elements by id, address, text or action, taps, types, drags, pinches, scrolls and resizes, and moves the clock.
  A failed step lists the steps before it and the elements on screen. Guide: `docs/testing.md`.
- **How**: `BrowserUiHost` now reaches the page through `BrowserPage` (`BrowserPage.cs`, internal). `JsBrowserPage` is the
  real one and calls the same `BrowserInterop` methods as before; `HeadlessPage` in the new package stands in for it and
  sends the events `scratchground.js` sends. So tests run the host's own press, capture, focus and frame code, and no
  copy of it exists. The public API of the browser host is unchanged.
- **Tests**: `ScratchGround.Testing.Tests` (net11.0, any system) covers the driver, the web demo and the Designer's touch
  gestures. `.github/workflows/tests.yml` runs it on Linux and `ScratchGround.Tests` on Windows, on every pull request.
- **Checked** (GitHub Actions on this branch): 40 passed on Linux with 1 skipped (the Designer fault below); all 1445 of `ScratchGround.Tests` pass
  on Windows, after two tests that assumed Linux paths and line endings were corrected and the API snapshots took in
  `MultiTouch` and `PointerId`, merged earlier without them.
- **Decided**: no extra renderer for tests. Pictures come from real hosts: Playwright for browser apps, Windows for
  Windows apps.
- **Found by it and fixed next**: (1) in the Designer on a phone, scrolling the sheet with a finger that starts on a
  hierarchy row moved that element in the scene; a finger now has to pass the scroll distance before a row moves; (2) in
  the web demo, a sideways wheel over the swatches never scrolled them, because `DemoCanvas` looked for `/swatches/` in a
  path that reads `/n8:swatches/`; (3) in the web demo, the focused field stayed behind an on-screen keyboard, because
  `ScrollArea.EnsureVisible` counts the covered part of the page as in view. `DemoCanvas` in ScratchGround.Apps has the
  same two fixes on the branch testing/demo-faults.
- **Not checked**: the browser host in a real browser after the `BrowserPage` change; the package is not published.
- **Next**: browser tests with pictures (Playwright, the driver's tree handed to the page, picture comparison).

## UX testing 2: browser tests with pictures (2026-12-30, branch testing/headless)

- **What changed**: `ScratchGround.Testing.Browser` runs a published web app in a real browser through Playwright, with the
  same steps as the headless app and with pictures. `ScratchGround.Automation` is the app's side: a canvas attaches it
  once, and the page can then ask for the frame. The browser tests run the web demo and the web Designer.
- **How**: both kinds of app are a `UiApp`, which holds the steps, the waits, the failure messages and the checks; a kind
  adds input, time and pictures. `FrameWire` sends each element's place, text, action, clipping, floating and padding as
  JSON and builds an `ElementFrame` from it, so finding, hit testing and overflow checks are the same code as in the app.
  Fingers and pens go through Chromium's own protocol. A published folder is handed to the browser without a server.
- **Pictures**: `AssertPictureAsync` compares with a PNG beside the test, per system, with a little room, and retries for
  two seconds. `[pictures]` in a commit message on a testing/ branch has CI take new ones and commit them. With
  `SCRATCHGROUND_REPORTS` set, a failure leaves a page with its steps, pictures and elements.
- **Renamed** (nothing here is published): `HeadlessElement` is `UiElement`, `HeadlessAppException` is `UiTestException`,
  `HeadlessModifiers` is `UiModifiers`, and `FindOverflow` and `AssertNoOverflow` are async, since a live app has to be asked.
- **Core**: `IUiAutomationHost` (public, internal members) is what a host offers; it costs nothing until something attaches.
- **Not shipped by accident**: a Release build that references `ScratchGround.Automation` fails with SGAUTO01 unless built
  with `-p:UiAutomation=true`. The deployed Designer doesn't reference it.
- **Checked** (GitHub Actions): the headless tests on Linux, the browser tests in Chromium with a mouse, a finger, a pen and
  a keyboard, and `ScratchGround.Tests` on Windows. This also ran the `BrowserPage` change of step 1 in a real browser.
- **Not checked**: Firefox and WebKit, which can be chosen but have no tests; the packages are not published.
- **Next**: Windows tests with pictures.

## UX testing 3: Windows tests with pictures (2026-12-30, branch testing/headless)

- **What changed**: `ScratchGround.Testing.Windows` runs a Windows app's own window in a test, with the same steps as the
  headless and browser apps and with pictures. The app needs no changes. The tests run a small window and the desktop
  Designer.
- **How**: `WindowsUiHost.Automation.cs` gives a test a way onto the window's thread (a posted message, so work waits its
  turn behind input and frames), input as window messages, and a picture of the frame on screen drawn into a bitmap. Key
  presses go through `TranslateMessage`, so they type what the keyboard's layout says.
- **On a computer in use**: once a test takes a window over, the desk's own mouse, keyboard, focus and theme changes are
  left out, and drawing uses WARP, so results don't depend on who is at the computer or its graphics card. None of this
  runs in an app no test has taken over; `WindowsGraphicsDevice` still uses the graphics card there.
- **Core**: `IUiAutomationHost` now also takes input (`AutomatedInput`) and gives pictures, for both hosts.
- **Checked** (GitHub Actions, windows-2025): taps, hover, wheel, typing (with accents and an emoji), Ctrl+Shift+S, resizing,
  an animation, an app that throws, renaming an element in the Designer from the keyboard, no overflow in the Designer
  with DirectWrite's own text widths, and five pictures. `ScratchGround.Tests` passes on Windows with the host changes.
- **Not checked**: other scales than 100%, and a graphics card, which these tests leave out on purpose.
- **Two tests that failed now and then on a busy Windows runner** (`ProjectFileWatcher_DebouncesChangesAndAutoRefreshesDesignerScene`
  and `AppIdsForSingleInstanceAreChecked`, once each) wait for background work; they now give it 30 seconds instead of 5.
- **Limits**: file dialogs can't be answered; no fingers or pens, because the host takes a mouse.
- **Next**: the MCP server.

## UX testing 4: MCP server (2026-12-30, branch testing/headless)

- **What changed**: `ScratchGround.Mcp` is an MCP server that lets an assistant start, read, use and picture an app: `tree`,
  `inspect`, `tap`, `drag`, `type`, `wait`, `screenshot`, `overflow`, `log` and the rest. `docs/mcp.md` says how to set it up.
- **How**: it uses the same steps as the tests (`UiApp`). A web app it starts runs in Playwright. A Windows app, or a page or
  window somebody has open, connects to the server: `UiAutomation.AttachAsync` opens a WebSocket to a port on the same
  computer when the environment variable or page address gives it one, with a token made up for that run.
- **Safety**: an app opens no port and connects nowhere but its own computer; the server starts only what
  `scratchground-apps.json` lists; a Release build that references `ScratchGround.Automation` fails unless it is built with
  `-p:UiAutomation=true`.
- **The Designer** attaches in Debug builds, so an assistant can use it. Its Release build has none of this.
- **Checked** (GitHub Actions): a real MCP client over the protocol on Linux; the web demo started in Chromium; a page
  opened outside the server; the desktop Designer on Windows, started, used and pictured.
- **Not checked**: with an assistant's own app rather than the test's MCP client.
- **Left out** of the first plan: frame timings, use from a plain command line, and connecting a headless test to the server.
- **Limits**: an app that connects itself has no two-finger gestures, and a page can't be resized. A page has to come from
  this computer, or the browser may refuse the connection.
- **Next**: roles and names.

## UX testing 5: roles and names (2026-12-30, branch testing/headless)

- **What changed**: `ElementOptions.Semantics` says what an element is and what to call it (`ElementSemantics`, `UiRole`,
  `UiStates`). Tests find elements with `app.GetByRole(UiRole.Button, "Close")`, an assistant with `role=button:Close`, and
  `tree` and `inspect` show them.
- **How**: nothing has to be given for the common cases. An interaction makes a button named by the text in it, editable text
  a text box with its value and focus, text is text, and a scrolling clip a scroll area. The rest is optional data on the
  element. It isn't used for drawing or layout.
- **Kit and Designer**: Kit buttons, pills, menus, the palette and dialogs give theirs, and `KitButton.Name` names an icon-only
  one. The Designer's icon buttons use the name they already had for the status bar.
- **Fixed on the way**: the first tap with a finger could miss its button in the Designer. Touch makes the buttons bigger,
  and that moved them while the finger was still down. The size now changes when the finger lifts.
- **Checked**: headless tests on Linux and Windows, over the MCP connection, and the public API lists.
- **Not done**: screen readers. This is the data they need, but a Windows UI Automation provider and a mirror in the page
  still wait on decisions in the accessibility note (`docs/research/accessibility.md` on draft PR 25).
- **Next**: Nathan's review of the branch.

## Phase 1: Kit UX controls, headless UX health checks and Kit analyzers (2027-01-01)

- **Why**: Apps built with `ScratchGround.Kit` repeatedly fell into cycling-pill controls, inline layout-pushing drawers,
  and unclipped lists because `KitButtons.Pill` was one line while popups/sheets/scroll views took extensive boilerplate.
- **What changed**:
  - `ScratchGround.Kit/Controls/`: added `KitOverlays`, `KitSelect` (desktop `KitPopups` menu / compact touch `KitSheet`
    bottom sheet), `KitSheet` (`Auto`, `Bottom`, `Left`, `Right` overlay with scrim & Escape dismissal), `KitScrollView`,
    `KitListRow` (with tinted icon badges), and `KitNavBar` (`BottomBar` capsule + `Rail`). All emit semantic roles/names.
  - `ScratchGround.Testing/UxHealth.cs`: added `CheckUxHealthAsync`, `AssertUxHealthAsync`, and
    `AssertOverlayDoesNotReflowAsync` running across responsive viewports and light/dark schemes.
  - `ScratchGround.Kit.Analyzers`: new opt-in Roslyn analyzer packaged with `ScratchGround.Kit` (`SGKIT001` cycling choice
    pills, `SGKIT002` unnamed icon-only `KitButton`, `SGKIT003` stateful Kit controllers instantiated in `Describe`).
  - Installed global `scratchground-ux` skill and linked it from `AGENTS.md`; updated `docs/kit.md` and `ScratchGround.Kit.api.txt`.
- **Checked**: `ScratchGround.Testing.Tests` 69/69 passed (including 4 new Kit & UX health tests); `ScratchGround.Tests`
  Kit/Analyzer/PublicApi subset 92/92 passed.

## Phase 2: Crafted Utility Kit defaults, platform-resolved system fonts and browser font bundling (2027-01-01)

- **Why**: Default `ScratchGround.Kit` themes had loud 3:1 `ControlBorder` outlines everywhere, compressed heading
  hierarchy, hardcoded `"Segoe UI"` across hosts, and separate outlined pills for `KitButtons.Segmented`.
- **What changed**:
  - `ScratchGround.Ui.Core/Text/TextContracts.cs`: added `TextStyle.SystemUi` (`"system-ui"`) and `TextStyle.SystemMono`
    (`"ui-monospace"`).
  - `ScratchGround.Ui/Windows/WindowsTextService.cs`: resolves `SystemUi` to `Segoe UI Variable Text` (fallback
    `Segoe UI`) and `SystemMono` to `Cascadia Mono` (fallback `Consolas`).
  - `ScratchGround.Ui.Browser/`: resolves `SystemUi`/`SystemMono` as unquoted CSS keywords with full fallback chains;
    added `BrowserFontFace` and `BrowserUiHostOptions.Fonts` loaded via `FontFace` into `document.fonts` on mount.
  - `ScratchGround.Kit/Theming/`: added `SubtleBorder`, `HighlightEdge`, and `Secondary` slots (30 total), widened
    `KitTypeScale` hierarchy (`Title: 19`, `Heading: 16`, `DefaultFamily = TextStyle.SystemUi`), raised `TouchControlHeight`
    to 44 DIP, refreshed `Light` and `Dark` to Crafted Utility palettes, and added `SoftTactile`.
  - `ScratchGround.Kit/Controls/`: `KitButtons`, `KitPopups`, `KitDialog`, `KitSelect` use `SubtleBorder` at rest;
    `KitButtons.Segmented` renders a unified pill track with a lifted thumb.
- **Checked**: `ScratchGround.Testing.Tests` 69/69 passed; `ScratchGround.Tests` 1481/1481 passed (including
  `DesignerPaintTests`, `KitThemeTests`, `KitControlTests`, and updated PublicApi snapshots).
## Element transforms (2026-12-24, branch render/1-transforms)

Nathan asked for skew and rotate "commands" that other apps can use, and a full WebGL renderer option to compare with
them on SageClash's tilted table (he ruled out mixing canvas and WebGL layers in one frame). This is the first of
three stacked PRs: transforms; the WebGL renderer; the comparison in SageClash.

- **API:** `ElementOptions.Transform` takes an `ElementTransform` (a `Matrix3x2` and an origin as fractions of the
  bounds; `Rotate`, `Scale`, `Skew`, `Translate`, `Then`, `At`, `Resolve`). Paint-only, applied after layout like CSS.
- **Commands:** `PushTransformCommand(Matrix, Origin)` and `PopTransformCommand` (Rendering/Transforms.cs). The painter
  (FramePainter) wraps a transformed element and its subtree in one pair. Floating children attached to their parent
  reopen their ancestors' transforms (credited to each ancestor); ones attached to the viewport are drawn flat.
  `DrawingClipScope.Validate` now checks clips and transforms as one stack that must nest.
- **Hit-testing:** `ArrangedElement.TransformAncestors` (like `ClipAncestors`); `ElementFrame.HitTest`,
  `ResolveCursor` and clip checks map the point through `WorldTransform` (the element's own transform resolved from
  its current bounds, then its ancestors'). Public helpers `TryMapToLayout`, `MapToFrame`, `WorldTransform`.
- **Presentation:** `ElementPresentation` moves and maps a transform's origin with its element; the matrix stays.
- **Rendering:** the culler keeps everything inside a transform; dirty regions redraw the whole surface when a change
  falls inside a transform; `RenderCommandBuffer` carries the whole matrix; canvas uses `ctx.transform`; Direct2D
  multiplies onto the current transform, clips through a layer with a rectangle mask when the transform turns or skews,
  and skips the glyph cache inside transforms.
- **Rule:** SGUI007 flags constant non-finite `ElementTransform` arguments.
- **Tests:** `ElementTransformTests` (21: painter output, rotate/skew/nested/clip hit-tests, floating, presentation,
  scope checks, buffer, dirty regions, culling, browser ops) and SGUI007 cases. Linux: 1303 of 1304 pass (the one
  failure is the Windows image decoder). Headless Chromium: rotate, skew, scale and a skewed clipped "table" of turned
  cards draw, and taps land on the turned shapes (outside the resting bounds) and miss the corners they left.
- **Awaiting Nathan on Windows:** a transformed element in a window (draws turned; clicks land); a clipped element
  turned 20 degrees (its clip turns, through a layer); text inside a scaled element stays sharp.

## WebGL renderer for the browser host (2026-12-24, branch render/2-webgl, stacked on render/1-transforms)

Second of the three PRs: a full WebGL option, not WebGL layers mixed with Canvas 2D (Nathan: mixed rendering is hard
to reason about).

- **API:** `BrowserUiHostOptions.Renderer` (`BrowserRenderer.Canvas2D`, the default, or `WebGL`), chosen at mount;
  `BrowserUiHost.ActiveRenderer` (falls back to Canvas 2D without WebGL 2); `BrowserUiHost.DrawStats()`.
- **JS:** `wwwroot/scratchground-webgl.js`, imported by scratchground.js only for WebGL. It replays the same op buffer.
  One quad program draws rounded rectangles, borders, ellipses, lines, filled rectangles, text and images with
  distance-to-edge anti-aliasing in the shape's own coordinates; paths and strokes go through stencil-and-cover;
  clips are an upright device rectangle plus up to 8 half-planes for turned clips, tested in the fragment shader; text
  is a run atlas (one entry per string, font and quarter-step scale, rasterized by a 2D canvas, drawn on whole pixels
  when upright). Positions are vec4 so perspective can come later. Context loss: images are kept in JS and re-uploaded;
  a new `BrowserEvents.Redraw` (10) makes the host draw everything again.
- **C#:** `mount` takes the renderer name and resolves to the one used; `drawStats` export.
- **Tests:** `BrowserRendererTests` (opcodes in both modules match the encoder; event numbers; default renderer).
  Linux: 1307 of 1308 pass (the Windows image decoder). Headless Chromium with SwiftShader WebGL 2: the transform demo
  and the ScratchGround.Web demo scene (editors, styled runs, image, shapes, animation, typing and selection) look the
  same on both renderers. Frame times there come from software GL and say nothing about a phone.
- **Batching (found on SageClash's board):** a single convex path fill and any opaque stroke go into the main batch
  as triangles; only other paths and see-through strokes use stencil and cover. New atlas entries are uploaded from a
  scratch canvas sized to the entry, with no `getImageData`. JavaScript time per frame on the board fell from about
  72 ms to 3 ms (headless, software GL), with 15 draw calls a frame instead of about 280.
- **Not checked:** NetWasm (the module's dynamic import), real phones and iPads.

## UI/UX Upgrade — Phase 3: Core Depth & Polish Primitives (2027-01-01, main)

- **Core (`ScratchGround.Ui.Core`)**:
  - Added `CornerRadii` (per-corner radii with `All`, `Top`, `Bottom`, `Left`, `Right` helpers), explicit `DrawBrush` (`Solid`, `Vertical`, `Horizontal`, `Linear` — no implicit `DrawColor` conversion), `ElementShadow`, and `ElementOptions.Shadow`.
  - Extended `ElementBackground`, `ElementBorder`, and `ElementClip` with `Brush` and `Corners` while preserving existing uniform-radius solid constructors and fast paths (`RoundedRectangleCommand` / `RoundedBorderCommand` / `PushClipCommand`).
  - Added `LinearGradientRectCommand`, `GradientBorderCommand`, `BoxShadowCommand`, and `PushRoundedClipCommand` across `FramePainter`, `ElementAspectRenderer`, `FrameCuller`, `FrameDirtyRegion`, `RenderCommandBuffer`, `ElementPresentation`, and `DrawingClipScope.Validate`.
- **Hosts**:
  - **Windows (`ScratchGround.Ui`)**: `WindowsGraphicsDevice` renders linear gradient fills and borders via `ID2D1LinearGradientBrush` + per-corner `ID2D1PathGeometry`, soft drop shadows via Gaussian-weighted multi-ring feathering, and `PushRoundedClip` via `ID2D1DeviceContext::PushLayer` with a rounded geometry mask.
  - **Browser (`ScratchGround.Ui.Browser`)**: Encodes opcodes 13–16 (`LINEAR_GRADIENT_RECT`, `GRADIENT_BORDER`, `BOX_SHADOW`, `PUSH_ROUNDED_CLIP`) in `BrowserCommandEncoder`, replayed in both `scratchground.js` (Canvas 2D) and `scratchground-webgl.js` (WebGL 2 vertex-interpolated gradients + analytic `tanh` Gaussian shadow shader).
  - **iOS (`ScratchGround.Ui.Ios`)**: Added `MetalQuadKind.Shadow` (analytic Gaussian SDF) and vertical gradient interpolation in `MetalQuads.cs` and `MetalShaders.cs`.
- **Kit (`ScratchGround.Kit`)**: Wired `ElementShadow` and directional `HighlightEdge -> SubtleBorder` gradient rims onto `KitPopups`, `KitDialog`, `KitSheet`, and `KitNavBar`.
- **Tests**: `RenderingDepthPrimitiveTests` (including WARP Direct2D rendering), `BrowserRendererTests`, `IosHostTests`, and updated PublicApi snapshots; full `ScratchGround.Tests` + `ScratchGround.Testing.Tests` pass.

## UI/UX Upgrade — Phase 4: Live Procedural SDF Surfaces (2027-01-01, main)

- **Core (`ScratchGround.Ui.Core`)**:
  - Added `SurfaceShapeKind` (`RoundedBox`, `Pill`, `ChamferedBox`, `SlantedBox`), `SurfacePatternKind` (`None`, `HalftoneDots`, `MicroGrain`), `SurfaceStyle`, `SurfaceCommand`, and `SurfaceAspect` (automatically handled by the default `ElementAspectRenderer`).
  - Wired `SurfaceCommand` through `RenderCommandBuffer`, `FrameCuller`, `FrameDirtyRegion` (both `DrawCommand` and `RenderCommand` paths), and `ElementPresentation`.
- **Hosts**:
  - **Windows (`ScratchGround.Ui`)**: `WindowsGraphicsDevice.DrawSurface` renders all four silhouettes natively with Direct2D vector geometries, soft Gaussian shadows, linear gradient fills, clipped procedural halftone dots / micro-grain, specular gloss caps, fading inner rim bevels, and crisp inset outlines (Native AOT safe, zero external shader-compiler DLLs).
  - **Browser (`ScratchGround.Ui.Browser`)**: Added `OP_SURFACE = 17` to `BrowserCommandEncoder`, native Canvas 2D composite drawing in `scratchground.js`, and a dedicated single-quad live analytical GPU SDF shader (`SURFACE_PROGRAM`) in `scratchground-webgl.js`.
  - **iOS (`ScratchGround.Ui.Ios`)**: Added `MetalQuadBuilder.AddSurface` rendering GPU SDF shadow, gradient fill, gloss pill, fading rim, and outline quads (and polygon paths for chamfered/slanted shapes).
- **Kit & Style Bridges**:
  - Added `KitSurfaces` (`CraftedCard`, `SoftTactileButton`, `StorybookButton`, `StorybookPanel`) in `ScratchGround.Kit`.
  - Added `StyleSurfaces` (`StyleSurfaces.Create` / `StyleSurfaces.FromRecipe`) in `ScratchGround.Style` to turn any `StyleTheme` / `StyleRecipe` directly into a live, non-baked responsive `SurfaceStyle`.
- **Tests**: `LiveSurfaceTests`, `BrowserRendererTests`, `PublicApiTests`, plus full `ScratchGround.Tests` and `ScratchGround.Testing.Tests` pass.
