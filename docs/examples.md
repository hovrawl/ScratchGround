# Example apps

The apps under `Apps/` are working programs built on `ScratchGround.Ui`. Read this page to find an example of a
feature before you use it in your own app: each section says what the app does, how to run it, and which files show
which part of the library.

All the apps are Windows apps that reference `ScratchGround.Ui` as a project, so they always build against the library
in the same commit. Your own app uses the `ScratchGround.Ui` package instead; the code is the same. The
[Designer](designer.md) is a tool for making apps and has its own page.

Run any app from the repository root on Windows:

```powershell
dotnet run --project Apps\ScratchGround.Dock
```

The interactive apps open a window, so start them from a desktop session, not from a terminal runner that cannot host
one.

| App | Kind | Native AOT |
| --- | --- | --- |
| [ScratchGround.Dock](#scratchgrounddock) | Window summoned by a global hotkey; layout, text editing and animation showcase | Yes |
| [ScratchGround.Emoter](#scratchgroundemoter) | Background emoji picker with a tray icon | Yes |
| [ScratchGround.Visualiser](#scratchgroundvisualiser) | Program-flow visualiser for C# projects | No |
| [Scratch.Library](#scratchlibrary) | E-book library for LCP-protected publications, on Windows and in a browser | No |
| [ScratchGround.Consumer](#scratchgroundconsumer) | Console check of the library with no window | Yes |
| [ScratchGround.Web](#scratchgroundweb) | A scene in the browser, with the page and server the app owns | No (WebAssembly) |

## ScratchGround.Dock

A floating "layout lab" panel. Press Ctrl+Alt+Space anywhere in Windows to summon it on the monitor under the mouse,
and again (or Esc) to dismiss it. Inside, you add and remove up to six tiles in a three-column grid, select them, edit
each tile's multi-line text (Latin, Japanese, Arabic, Greek, Cyrillic and emoji samples), and flip layout options with
single keys to watch the layout reflow and animate. It is the smallest app that uses most of the library at once, so
start here.

```powershell
dotnet run --project Apps\ScratchGround.Dock
```

Keys (shown at the bottom of the panel): Tab moves between controls, arrows enter and move between tiles, Space or
Enter selects, and `W` width, `O` order, `P` spacing, `B` borders, `A` animation on/off, `T` snap animations, `L`
details, `R` wrapping, `G` sizing. Esc leaves an editor first, then dismisses the panel.

| Feature | Where to look |
| --- | --- |
| A `WindowsUiWindow` subclass with the minimum overrides, started from an STA `Main` | `Program.cs`, `DockWindow.cs` |
| Global hotkey registered in `OnStarted` and handled in `OnGlobalHotKeyPressed` | `DockWindow.cs` |
| Placing the window on the monitor under the cursor (`WindowsUiHost.CursorMonitor`, `WindowsUiGeometry`) and moving it on summon with `Host.SetBounds` | `DockWindow.cs` |
| Presentation padding (room for the surface to scale and move) and hiding from the taskbar | `DockWindow.CreateHostOptions` |
| Describing the UI each frame with `UiBuilder`: Fit, Grow and Fixed sizes, wrapped labels, interactions | `DockScene.Describe` |
| App-owned focus, hover and press state, keyboard navigation across controls and tiles | `DockScene.HandleInput`, `DockScene.HandleKeyDown` |
| Routing pointer, wheel, keyboard and caret-blink input to several `TextEditor`s, with clipboard and focus | `DockEditing.cs` |
| Putting editor snapshots into the presented frame after animation | `DockEditing.UpdateFrame` |
| Item add/remove with `ScalarTransition`, reflow with `BoundsTransition`, press and selection with `ScalarKeyframeCurve`, applied with `ElementPresentation.MapSubtreeToBounds` | `DockMotion.cs` |
| Summon and dismiss on the composition surface with `WindowsUiSurfaceAnimation` and `WindowsUiSurfacePresentation` | `DockVisibility.cs`, plus the `PresentSurface`, `RequestSurfaceAnimation` and `CompleteSurfaceAnimation` overrides in `DockWindow.cs` |

See [Text and editing](ui/text-and-editing.md), [Animation and presentation](ui/animation-and-presentation.md) and
[The Windows host](ui/windows-host.md).

## ScratchGround.Emoter

A background emoji picker. It starts hidden with a tray icon, takes over Win+. and Win+; with a low-level keyboard
hook, and opens a small picker at the mouse pointer. Type to fuzzy-search about 1,900 CLDR emoji, move with the arrow
keys, Page Up/Down or the wheel, and press Enter or click to type the emoji into the app you came from. Ctrl+Enter or
Ctrl+C copies instead. Esc or clicking elsewhere dismisses it. Recent picks come first, and a settings view (from the
tray menu) offers a theme choice and a keep-open option.

```powershell
dotnet run --project Apps\ScratchGround.Emoter
```

Starting it a second time summons the running copy instead of opening another. Quit it from the tray menu; Win+.
then goes back to the Windows emoji panel. Recents and settings are saved in
`%LOCALAPPDATA%\ScratchGround\Emoter\recents.json` and `settings.json`.

| Feature | Where to look |
| --- | --- |
| A window that starts hidden, is summoned from outside, takes focus with `Host.Activate` and `Host.EnsureTopmost`, and dismisses on `FocusLost` | `Ui/EmoterWindow.cs` |
| Summon and dismiss surface animation | `Ui/EmoterVisibility.cs` |
| A single-line `TextEditor` for search, with its own key mapping | `Ui/EmoterScene.cs` (`CreateSearchEditor`, `MapEditorKey`) |
| Describing only the visible rows of a long grid (virtualisation) and a draggable scrollbar with pointer capture | `Ui/EmojiGridViewport.cs`, `Ui/EmoterScene.cs`, `Host.CapturePointer` in `Ui/EmoterWindow.cs` |
| A spring-driven selection highlight advanced from `AdvanceAnimations` | `Ui/SelectionHighlightSpring.cs` |
| Light and dark themes, following the Windows setting | `Ui/EmoterTheme.cs`, `Windows/WindowsThemeDetector.cs` |
| App-side Win32 that the library leaves to apps: a `WH_KEYBOARD_LL` hook, a tray icon, `SendInput` text injection with a clipboard fallback, single-instance handling | `Windows/EmojiShortcutHook.cs`, `Windows/EmoterTrayIcon.cs`, `Windows/EmojiInjector.cs`, `Windows/SingleInstanceGuard.cs` |
| Native AOT-safe interop: CsWin32 without marshalling and `[UnmanagedCallersOnly]` callbacks | `NativeMethods.json`, `Windows/EmojiShortcutHook.cs` |
| Hiding emoji the installed emoji font cannot draw | `Windows/EmojiFontSupport.cs` |

The hooks, tray icon and text injection live in the app on purpose: `ScratchGround.Ui` handles the window and leaves
system-wide behaviour like this to apps.

> **Warning:** A hook running without administrator rights does not see keys pressed in an elevated (administrator)
> window, and Windows blocks `SendInput` into one. In that case the Emoter copies the emoji to the clipboard and says
> so in its footer.

## ScratchGround.Visualiser

A program-flow visualiser for C# code (its window is titled "CodeVis"). Load a `.csproj`, `.sln` or `.slnx`, or a
folder, and it analyses the code with Roslyn, then shows methods as a graph you can pan, zoom and expand, with source
excerpts and details beside it. **Simulate** walks a method's possible paths with branch assumptions. **Real** launches
a prebuilt target under an external `netcoredbg` debug adapter, after you review the launch and give consent, and shows
breakpoints, threads and stack frames with step and continue controls.

```powershell
dotnet run --project Apps\ScratchGround.Visualiser
```

The app starts on built-in sample graphs. Mouse wheel pans the graph, Shift + wheel pans sideways, and Ctrl + wheel
zooms at the pointer.

> **Warning:** Loading a project runs MSBuild evaluation, which can run build tasks and source generators from that
> project. Load only code you trust. Loading needs an installed .NET SDK; the Real view needs `netcoredbg` installed
> separately.

| Feature | Where to look |
| --- | --- |
| A custom title bar: dragging the window by its header, minimise, maximise to the monitor's work area, close | `VisualiserWindow.cs`, `WindowState.cs` |
| Native file and folder dialogs (`Host.ShowOpenFileDialog`, `Host.ShowFolderDialog`) | `VisualiserWindow.cs` |
| Drawing a large custom canvas with `DrawCommand`s added in `PresentFrame`, each tagged with a `DrawCommandSource` | `Canvas/GraphPresenter.cs` |
| Pan and zoom with a camera, and pointer-to-canvas mapping | `Canvas/CanvasCamera.cs`, `Canvas/CanvasInteraction.cs` |
| Scrolling panels by translating a subtree with `ElementPresentation.TranslateSubtree` inside a clip | `VisualiserScene.PresentFrame` |
| An app-drawn dropdown popup, clipped with `PushClipCommand`, with pages | `VisualiserScene.cs` (popup drawing) |
| Background work (Roslyn analysis, the debug adapter) that hands results to the UI thread through a queue the UI drains | `Analysis/AnalysisSession.cs`, `Runtime/RuntimeSession.cs` |
| Text editing in the app's fields | `VisualiserEditing.cs` |
| Owning and disposing app resources with `DisposeApplicationResources` | `VisualiserWindow.cs` |

The Visualiser is not set up for Native AOT publishing; it loads projects with Roslyn workspaces and MSBuild.

## Scratch.Library

A small e-book library for LCP-protected publications, on Windows and in a browser. Add an `.lcpl` license file and the
app shows the title at once, looks up typed metadata links in the background, downloads the publication with progress
and Cancel, reads the cover, author and publisher from the EPUB, and groups books by All, your own groups, author and
publisher. On Windows you can unlock a book: type its passphrase and choose where to save a decrypted EPUB. "Try sample
books" fills the shelf with made-up books, to see the layouts without a license.

The app is three projects: [Scratch.Library.Core](../Apps/Scratch.Library.Core/) holds the scene and the services, and
[Scratch.Library](../Apps/Scratch.Library/) (Windows) and [Scratch.Library.Web](../Apps/Scratch.Library.Web/) (browser)
are thin hosts around it.

```powershell
dotnet run --project Apps\Scratch.Library
```

On Windows, licenses and encrypted publications are kept under `%LOCALAPPDATA%\ScratchGround\Library`; in a browser,
in the page's own storage. The passphrase is never saved, and temporary decrypted files are deleted after export,
cancel, failure or shutdown. The LCP support covers a subset of license profiles, not all of them.

| Feature | Where to look |
| --- | --- |
| One scene shared by a Windows window and a browser canvas, with the platform behind a small interface | `Scratch.Library.Core/LibraryScene.cs`, `ILibraryPlatform.cs` |
| Two layouts chosen from `ui.Viewport`: a sidebar and a grid when wide, chips and one or two columns when upright or narrow | `LibraryScene.Layout.cs` |
| Three `ScrollArea`s (page, sidebar, sideways chips) with wheel, touch drag and fling | `LibraryScene.Interaction.cs` |
| Icons and hover and press layers painted after layout with `FramePresentation` | `LibraryScene.PresentFrame`, `LibraryIcons.cs` |
| Notices at the top right and a loader, as floating elements that never move the layout | `LibraryScene.Overlays.cs` |
| A dialog that stays above the on-screen keyboard (`ui.Viewport.BottomInset`) | `LibraryScene.DescribeDialog` |
| Running work on `Task.Run` and picking up results in `AdvanceAnimations` | `LibraryScene.StartOperation`, `LibraryScene.Advance` |
| Cover images decoded by each platform (`WindowsImageDecoder`, the browser's `createImageBitmap`) into `PixelImage` | `WindowsLibraryPlatform.cs`, `Scratch.Library.Web/WebLibraryPlatform.cs` |
| Files kept in .NET's in-memory file system and copied to IndexedDB after each change | `Scratch.Library.Web/WebLibraryPlatform.cs` |
| Crypto that .NET's browser build lacks (AES, MD5) from BouncyCastle | `Scratch.Library.Core/Services/LcpCrypto.cs` |

> **Warning:** Never touch the UI or call `Host.Invalidate` from a worker thread. The Library only reads results on
> the UI thread, as shown above. See [The Windows host](ui/windows-host.md).

## ScratchGround.Consumer

A console program that uses the library without opening a window. It builds a small element tree, lays it out with
`UiLayout` and a fixed-width text measurer, then checks custom paint aspects, element addresses, hit-testing,
subtree translation and bounds mapping, `BoundsTransition`, `ScalarKeyframeCurve`, `ScalarTransition` with a custom
easing, and WIC image decoding. It prints `Library consumer checks passed.` or throws.

```powershell
dotnet run --project Apps\ScratchGround.Consumer
```

| Feature | Where to look |
| --- | --- |
| Layout without a window, with your own `ITextMeasurer` | `Program.cs` (`FixedTextMeasurer`) |
| A custom `IElementPaintAspect` and an `ElementAspectRenderer` that adds underlay, border and overlay commands | `Program.cs` (`AccentBorderRenderer`) |
| Finding elements by `ElementAddress`, and hit-testing presented frames | `Program.cs` |

It is also the quickest way to check that a Native AOT build of the library runs: see below.

## Native AOT publishing

Dock, Emoter and Consumer set `<PublishAot>true</PublishAot>` in their project files. `publish.ps1` in the repository
root publishes them for `win-x64` into `.\Publish\<Project>`:

```powershell
.\publish.ps1                      # Consumer, Dock and Emoter
.\publish.ps1 Dock                 # one app
.\publish.ps1 Emoter -Clean        # delete the output folder first
.\publish.ps1 Consumer -RunConsumer  # publish, then run the published Consumer
```

Other options are `-Configuration Debug`, `-Runtime <rid>` and `-OutputDir <folder>`. Native AOT needs the Visual
Studio C++ build tools on the machine. `ScratchGround.Ui` is AOT compatible; whether an app is depends on what else it
uses.

## Browser apps

The Starling and Ladybird browser apps (`ScratchGround.Browser.Starling`, `ScratchGround.Browser.Ladybird`) and the
native Ladybird bridge moved to the separate ScratchGround.Browser repository in commit `11f7e2c`. Older notes in
`PLAN.md` and the root `README.md` still mention them under `Apps/`.

## ScratchGround.Tests

`ScratchGround.Tests` is the xUnit test project for the library, the build rules, the Designer and the example apps.
It covers:

- Layout: Fit, Grow and Fixed sizing, wrapped text, floating elements, clipping and scrolling, layout
  capacity.
- Text: measurement contracts, styled runs, and the `TextEditor` (buffer, navigation, word selection and deletion,
  UTF-16 input, undo and redo).
- Drawing, borders, shadows, custom aspects, hit-testing, element addresses and presentation.
- Animation maths: `ScalarTransition`, `BoundsTransition`, `ScalarKeyframeCurve`, surface animations and timing.
- The build rules SGUI002 to SGUI012 (`UiLayoutAnalyzerTests.cs`, `UiValueAnalyzerTests.cs`).
- The Designer: documents, code generation, project scanning and write-back, and compiling generated scenes with
  Roslyn and running them (`RoslynCompileHarness.cs`, `DesignerCompileAndExecuteTests.cs`).
- Each example app's scene and model logic: Dock, Emoter (`Emoter/`), Visualiser and Library.

```powershell
dotnet test ScratchGround.slnx
```

The project targets `net11.0-windows`. Most tests are plain .NET logic, but some call Windows directly and pass only on
Windows: for example `WindowsUiWindowTests.cs` creates a real host window, `LibraryImageTests.cs` decodes images with
WIC, and `RenderingOptimizationTests.cs` asks the DirectWrite text service about fonts. Two kinds of test are skipped
unless you opt in with an environment variable: `SCRATCH_LIBRARY_SAMPLE` (path to an `.lcpl` file for the Library's
sample test) and `SCRATCHGROUND_NETCOREDBG` (path to `netcoredbg` for the Visualiser's debugger tests).

## The archive folder

`archive/` holds the original ScratchGround app the library was extracted from, with its old README and history notes.
It is kept for history, and the test project still references it for legacy regression tests. It is not documented
further; new work goes into `ScratchGround.Ui` and the apps above.

## ScratchGround.Web

A scene running in the browser, on .NET's WebAssembly runtime and on NetWasm. `Apps/ScratchGround.Web.Scenes` holds
the scene, `Apps/ScratchGround.Web.Client` builds it on .NET's runtime, `Apps/ScratchGround.Web.NetWasm` builds the
same scene with NetWasm, and `Apps/ScratchGround.Web.Server` is the app's own ASP.NET Core server with its own pages,
scripts and headers. Unlike the other examples it runs on any OS:

```
dotnet run --project Apps/ScratchGround.Web.AppHost
```

`Apps/ScratchGround.Web.AppHost` is an Aspire AppHost that publishes both builds, then starts the server and links both
pages from its dashboard. Without Aspire, run the two publishes and the server yourself:

```
dotnet publish Apps/ScratchGround.Web.Client -c Release -o artifacts/web-client
dotnet publish Apps/ScratchGround.Web.NetWasm -c Release -o artifacts/web-netwasm   # optional, served at /netwasm/
dotnet run --project Apps/ScratchGround.Web.Server
```

| Feature | Where to look |
| --- | --- |
| A `BrowserUiCanvas` mounted from `Main` on the page's canvas | `ScratchGround.Web.Client/Program.cs` |
| Hover, clicks, `TextEditor`s driven by the shared `UiInputEvent`, styled runs, an image, shapes and an animation | `ScratchGround.Web.Scenes/DemoCanvas.cs` |
| The same scene mounted from a NetWasm export instead of `Main` | `ScratchGround.Web.NetWasm/Program.cs`, `app.mjs` |
| The page and its entry script starting the runtime | `ScratchGround.Web.Server/wwwroot` (NetWasm: `ScratchGround.Web.NetWasm/index.html`) |
| Serving the published files precompressed with a strict content security policy | `ScratchGround.Web.Server/Program.cs` |

See [The browser host](ui/browser-host.md).
