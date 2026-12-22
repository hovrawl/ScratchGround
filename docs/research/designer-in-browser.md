# The Designer in a browser

Research, 2026-12-22, checked against `main` at `1f3c9cb` (ScratchGround 0.3.0). Nothing here is built except a
throwaway spike in [designer-browser-spike/](designer-browser-spike/), which is not in the solution. Revised on
2026-12-23 after discussing it: the decisions so far are marked **Decided**.

The question: what are ScratchGround's limits in WebAssembly, and can `ScratchGround.Designer` run in a browser, with
its files in browser storage, or as a remote session whose project and builds live on another machine?

## The short version

- **The Designer's engine already runs in a browser.** Layout, preview, rules and states, animation sampling, the
  Sizes checks and code generation all sit on `ScratchGround.Ui.Core`, which the browser host already runs. What
  ties the Designer to Windows is a thin outer layer: the window shell, file dialogs, file and folder access, the file
  watcher, the clipboard, the Windows-named input types and the live DLL loader.
- **"The browser can't build" is only half true.** It can't run MSBuild, NuGet restore or `dotnet build`. But Roslyn
  itself runs on .NET's WebAssembly runtime: the spike compiled the web demo's real `DemoScene` in the browser runtime
  in 0.6 to 0.9 s once warm, loaded it, described it and laid it out in about 10 ms. That is four to six times slower
  than native, and the first compile takes about 2 s.
- **Two catches came out of the spike.** Code loaded at run time can't be unloaded on this runtime (40 of 40
  "collectible" contexts stayed alive), so each rebuild keeps its assembly until the page or worker restarts. And the
  app can't be trimmed, because the compiled code calls framework members the trimmer removed; that makes the download
  about 12 MB compressed with Roslyn.
- **Browser storage works for the Designer's own files, not for the user's folders.** The site's private file system
  (OPFS) and IndexedDB work in every current browser. Opening a real folder on disk and writing back to it works only
  in Chrome and Edge; Firefox and Safari have said they won't add it.
- **That makes the remote session the strongest shape.** A small agent on the machine that owns the project (local or
  cloud) sends the project's files to the browser and takes saves back. The browser does everything that must be
  instant: layout, preview, animation, size checks, and light code edits.
- **Decided: design first, builds later.** The main use is visual design of the UI and animations, with light code
  editing. None of that needs a compile, so the first version is plain file sync with no compiler in the browser.
  Builds on the agent, and live widgets from the built DLL, come later; compiling in the browser is kept as an option,
  not a plan.
- **Decided: split the Designer into projects.** A shared `ScratchGround.Designer.Core` holds the engine, the existing
  desktop app stays `ScratchGround.Designer`, and a new `ScratchGround.Designer.Web` is the browser client, so the
  bespoke web shell never changes the desktop app. See [Splitting the Designer](#splitting-the-designer).
- **dotnet wasm, not NetWasm, for the web client.** The Designer uses Roslyn to read sources, and live widgets later
  need code loaded at run time; NetWasm compiles a closed world and supports neither as far as its docs say.
- **Suggested order:** split the projects (desktop unchanged), a data-only web client, the agent's file sync, light
  code editing, then builds through the agent.

## Your assumptions, checked

| Assumption | Verdict | Why |
| --- | --- | --- |
| The browser itself can't build | Partly wrong | No MSBuild, NuGet or `dotnet build`. Roslyn compiles and the runtime loads the result, measured below. A browser compile has to supply what MSBuild normally does: references, implicit usings, defines, language version. |
| Our files could be browser storage | Right, with limits | OPFS or IndexedDB hold a working copy anywhere. Writing back to the user's real project folder only works in Chromium. |
| A remote session that loads the project locally and fires builds back | Right, and the best fit | The Designer's split is natural: everything that must be instant is pure Core code, and everything that needs the machine is files and builds. |
| Builds are cheap because the lib is small | Mostly right | On the agent, yes. In the browser, the compile itself is the cost (about 0.7 s for a 400-line scene), not ScratchGround's size. |
| The Designer already simulates descriptions instantly | Right | `PreviewComposer` builds the preview from the `.sgscene.json` model, and widgets without a built DLL are previewed by reading their source. Neither needs a compile. |

## What the Designer depends on

`ScratchGround.Designer` is a `net11.0-windows` `WinExe` of about 20,000 lines that references the Windows host
(`ScratchGround.Ui`) and `Microsoft.CodeAnalysis.CSharp` 5.9.0. It starts no threads of its own.

| Dependency | Where | Browser answer |
| --- | --- | --- |
| Window shell: title bar move, minimise, maximise, monitors | `DesignerWindow.cs`, `WindowState.cs` | Not needed; the page is the window. Drop those actions in the browser shell. |
| Open and save dialogs | `DesignerWindow.cs` (`Host.ShowOpenFileDialog`, `ShowSaveFileDialog`) | `<input type="file">` and a download everywhere; `showOpenFilePicker` and `showSaveFilePicker` on Chromium only. Or the agent lists files. |
| File and folder access, about 70 calls | `ProjectWorkspace`, `ProjectWriter`, `CSharpSceneImporter`, `WidgetCatalog`, `PreviewWidgetResolver`, `SceneJsonSerializer`, `RecentProjectsStore`, `DesignerScene` and others | `File.*` works on the runtime's in-memory file system, which is lost on reload. Needs one seam ("the project's files") with a disk, a browser storage and an agent implementation. |
| Recent projects in `%LOCALAPPDATA%` | `RecentProjectsStore.cs` | IndexedDB or OPFS. |
| File watcher, `FileSystemWatcher` plus a timer | `ProjectFileWatcher.cs` | None in the browser. The agent pushes changes; timers themselves work. |
| Clipboard | `WindowsTextClipboard` passed to `DesignerScene` | The browser host already has a clipboard; reading is async, so paste arrives as text input, as it does in the browser host today. |
| Input types | `DesignerScene`, `DesignerEditing` use `WindowsUiInputEvent`, `WindowsUiKey` | Core has the neutral `UiInputEvent` and `UiKey`, which the browser host sends. The Windows host has no conversion between the two yet, so the Designer should move to the neutral types and the Windows shell convert. |
| Surface animation types | `PreviewAnimationEngine`, `PreviewComposer` use `WindowsUiSurfaceAnimation`, `WindowsUiSurfacePresentation` | Only sampled in managed code for the preview, so a neutral copy of the sample type is enough. The code generator emits these names as text, which can stay. |
| Live DLL: newest `bin/**/<Project>.dll` into a collectible `AssemblyLoadContext` | `LiveProjectAssemblyHost.cs` | Loading bytes works (spike); unloading doesn't. The bytes come from the agent or an in-browser compile. |
| Roslyn, syntax only, for import, widget source preview and the write-back parse check | `Project/*`, `Widgets/WidgetCatalog.cs` | Works. Parsing the Designer's own 266 KB `DesignerScene.cs` took 0.4 to 0.9 s (native 0.1 s). |
| Text fields in the inspector | `TextEditor` through the host | The browser host draws editors and routes keys through its hidden text field. Bold and italic runs and inline IME text are still missing there. |

Nothing in the Designer needs Direct2D, DirectWrite or the composition layer directly; it reaches them only through
`WindowsUiWindow`.

## Simulation from data, or from compiled code

The Designer previews a scene in three ways, and only the last needs a compiler:

1. **From the design file.** Elements, states, rules, overlays, tracks, shapes and mocks in `.sgscene.json` become
   `UiBuilder` calls in `PreviewComposer`. Pure Core code; works in the browser as is.
2. **From widget source.** Without a DLL, `PreviewWidgetResolver` reads a widget's method with Roslyn's syntax tree
   and expands it, up to 8 levels. Needs the source text only.
3. **From the built DLL** (`Live DLL`). `[UiWidget]` methods and `ElementAspectRenderer`s run for real. Needs compiled
   code: from the agent's build, or compiled in the browser.

So a browser Designer is useful at step 1, more useful with step 2, and only needs builds for step 3.

That is why design and animation work need no compile: everything the Animation Studio and the Sizes panel preview
comes from step 1. Until builds arrive, two things are missing in the browser: project shapes that paint through your
own `ElementAspectRenderer` (they draw only from the built DLL), and widgets the source reader can't expand, which show
as `[Widget]` placeholders. Both return with builds through the agent.

## Splitting the Designer

**Decided:** the Designer becomes a shared core and one project per client, so the web client can be as bespoke as it
needs without touching the desktop app, and both share the same engine, libraries and build rules.

| Project | Target | Holds |
| --- | --- | --- |
| `ScratchGround.Designer.Core` | `net11.0` class library; references `ScratchGround.Ui.Core` and `Microsoft.CodeAnalysis.CSharp` | The engine: `DesignerScene`, `DesignerEditing`, `Model/`, `Persistence/SceneJsonSerializer`, `CodeGen/`, `Preview/`, `Runtime/`, `Animation/`, `Shapes/`, `Widgets/`, and the importers, writer and workspace in `Project/`. Plus the seams below and, later, the agent's message types. |
| `ScratchGround.Designer` | `net11.0-windows` `WinExe`, as today | The desktop shell: `Program`, `DesignerWindow`, `WindowState`, disk files, Win32 dialogs, the `FileSystemWatcher`, recent projects in `%LOCALAPPDATA%`, and `LiveProjectAssemblyHost`. Keeps its name, so `dotnet run --project ScratchGround.Designer` and the docs still work. |
| `ScratchGround.Designer.Web` | `net11.0` `Microsoft.NET.Sdk.WebAssembly` app on `ScratchGround.Ui.Browser` | The browser shell: a `BrowserUiCanvas`, its page and script, browser storage, file pickers and downloads, and the client side of the agent connection. |
| `ScratchGround.Designer.Agent` (later) | `net11.0` console app or `dotnet` tool | Serves the web client's files and the WebSocket; reads, writes and watches the project; runs builds once that round comes. |

What moving the engine into the core needs. Each is a small seam, not a framework:

- **Input.** `DesignerScene` and `DesignerEditing` take Core's `UiInputEvent` and `UiKey` instead of the Windows types.
  The desktop shell converts `WindowsUiInputEvent` before passing it on; the browser host already sends `UiInputEvent`.
- **Surface animation.** `PreviewAnimationEngine` and `PreviewComposer` sample `WindowsUiSurfaceAnimation` and
  `WindowsUiSurfacePresentation` in managed code; the core gets its own small sample type. `CodeGen/` and
  `ProjectWriter` only write these names into generated text, which stays as it is.
- **The project's files.** The about 70 `File`, `Directory` and path calls across `Project/`, `Widgets/`, `Preview/` and
  `Persistence/` go through one interface: list, read, write, exists, last write time, under a project root. Disk on
  the desktop; browser storage or the agent on the web.
- **The shell.** Open and save dialogs, window actions (close, minimise, maximise, move) and the clipboard come from the
  client. Core already has `ITextClipboard`; the dialogs and window actions are a few callbacks, and the web client
  simply doesn't offer the window actions.
- **Watching and live DLLs.** File change events and the live assembly come from the client: `FileSystemWatcher` and
  the bin folder on the desktop, the agent's pushed changes (and later its builds) on the web.

The build rules come along without new wiring: `Directory.Build.targets` attaches the SGUI analyzer to any project in
the repository that references `ScratchGround.Ui.Core`, which all three will. `ScratchGround.Tests` reaches Designer
internals today through `InternalsVisibleTo` on the desktop project; that moves to the core.

## Compiling in the browser

The spike ([designer-browser-spike/](designer-browser-spike/)) is a `Microsoft.NET.Sdk.WebAssembly` app that compiles
C# with Roslyn 5.9.0 against the .NET 11 reference assemblies and `ScratchGround.Ui.Core`, loads the result into a
collectible context, calls it and lays out the result with `UiLayout`. It ran under Node 22, which uses the same .NET
WebAssembly runtime (Mono interpreter, .NET 11.0.1) on V8, Chrome's engine. A real browser was not tried; expect
similar numbers in Chrome and Edge, and check Firefox and Safari. The native column is the same program as a Linux
console app.

| Step | Browser runtime | Native |
| --- | --- | --- |
| Load 176 reference assemblies as metadata | about 60 ms | about 20 ms |
| Tiny widget (one method), first compile | 1.9 to 2.6 s | 1.5 s |
| Tiny widget, warm | 55 to 140 ms | 9 to 29 ms |
| `DemoScene.cs` + `DemoState.cs` (about 400 lines), first compile | 1.9 to 2.2 s | 1.2 s |
| `DemoScene` + `DemoState`, warm | 0.64 to 0.9 s | 0.12 to 0.2 s |
| Load, describe and lay out `DemoScene` at 390 x 844 (32 elements) | 6 to 25 ms | 7 to 25 ms |
| Parse `DesignerScene.cs` (266 KB), syntax only | 0.4 to 0.9 s | 0.1 to 0.13 s |
| 40 compiles loaded and unloaded, contexts still alive after GC | 40 of 40 | 1 of 40 |

What it took, and what that means for a browser Designer:

- **`concurrentBuild: false`.** By default Roslyn's CLS compliance check waits on worker tasks, which throws
  `PlatformNotSupportedException` on the single-threaded runtime. With it off, everything compiles.
- **MSBuild's defaults by hand.** The demo scene didn't compile until the spike added the `global using` lines that
  `ImplicitUsings` generates. A browser compile has to rebuild the project's compile settings: references, global
  usings, nullable, language version, defines, and any source generators. Reading them from the `.csproj` covers the
  common case; the agent can hand over the exact compiler arguments its build used (MSBuild reports them with `ProvideCommandLineArgs`) for the rest.
- **Reference assemblies travel with the app.** The 176 .NET reference assemblies are 6.5 MB, about 1.2 MB compressed.
  NuGet packages the project uses would also have to be fetched as reference assemblies; the browser can't restore.
- **No trimming.** With trimming on, the loaded scene failed with a `TypeLoadException` for `System.MathF`, which the
  trimmer had removed from the framework because the host never used it. With trimming off the spike downloads about
  12.3 MB compressed (Roslyn about 3 MB of it), against 8.6 MB trimmed.
- **No unloading.** The runtime keeps every loaded assembly, so memory grows with each rebuild. A rebuild of a scene is
  tens of kilobytes, so hundreds of rebuilds a session are fine; restarting the page or a worker gets it back.
- **The compile blocks for 0.7 s.** On the page's only thread that freezes the canvas. Run Roslyn in a Web Worker with
  its own .NET runtime (DotNetLab, the C# compiler playground at lab.razor.fyi, does this) and send the compiled bytes
  to the page, which loads them in about 1 ms. Not tried in the spike.
- **Analyzers.** The SGUI build rules are a `netstandard2.0` analyzer, so in principle the browser compile could run
  them too and show rule errors while you edit. Not tried.

An in-browser compile is good for a fast preview of edited widget code. It is not a build: it can't run MSBuild
targets, restore packages or match the app's exact output, so the agent's build stays the source of truth.

## Storage in the browser

| Option | Support | Fits |
| --- | --- | --- |
| The runtime's in-memory file system (`File.*` as is) | Everywhere | Scratch files only; gone on reload. |
| Origin private file system (OPFS) | Chrome and Edge 86, Firefox 111, Safari 15.2 | The Designer's working copy of a project. Private to the site and invisible to the user; fast synchronous access from a worker. |
| IndexedDB | Everywhere | Recent projects, settings, a project as key-value blobs. |
| File System Access (`showDirectoryPicker`, `showOpenFilePicker`, `showSaveFilePicker`) | Chrome and Edge 86, Chrome on Android 132. Firefox and Safari oppose it | The only way to open and write back to a real project folder from a page. Chromium only, so never the only path. |
| `<input type="file" webkitdirectory>` and downloads | Everywhere | Read a folder once into OPFS; export files or a zip. One-way each time. |
| The agent | Any browser | Files stay on the machine that builds them. |

Site storage can be cleared by the user and evicted under storage pressure or when the site isn't used for a while.
`navigator.storage.persist()` asks the browser to keep it; Safari decides by its own rules (for example, more readily
for a Home Screen web app). So OPFS is a cache or a working copy, never the only copy of someone's project.

## The remote session

### What runs where

| In the browser (instant) | On the agent (the project's machine) |
| --- | --- |
| The Designer UI, scene model, undo | The project folder: list, read, write, rename |
| Layout, preview, rules and states, animation sampling | Watching files and pushing changes |
| Sizes and overflow checks | Writing saved and generated files back |
| Syntax import of scenes and widgets, light code edits | Later: `dotnet build` and its diagnostics |
| Generated C# (shown, then sent to be written) | Later: the built DLL and its dependencies, sent as bytes |
| Maybe, much later: a fast compile of edited widgets | |

The browser keeps the open project in its private storage (OPFS) as a working copy, so edits survive a reload and a
dropped connection; Save sends the changed files to the agent, which stays the owner of the real files.

The agent would be a small `dotnet` tool started in the project folder, much like `dotnet watch`. It could also be a
resource in the existing Aspire AppHost (`Apps/ScratchGround.Web.AppHost`), which already publishes the browser builds.

### The connection

- **The agent serves the Designer.** It hosts the static Designer files at `http://localhost:<port>` and a WebSocket on
  the same origin. No cross-origin or local network rules apply, and the Designer's version matches the agent's. This
  is the simplest first step.
- **A hosted Designer talks to a local agent.** An `https://` page can reach `ws://localhost`, but Chrome now asks the
  user for Local Network Access permission first, and the agent must check the page's origin. Possible, but a second
  step.
- **A cloud or other machine.** The agent listens only on that machine's loopback, and the browser reaches it through
  an authenticated tunnel (SSH port forwarding, a dev tunnel, or the cloud environment's own forwarding). The Designer
  doesn't need to know it's remote; builds just take longer to arrive.

A WebSocket with small JSON messages is enough; the payloads are file text, a build result and DLL bytes. For example:
`project.open`, `files.list`, `file.read`, `file.write`, `files.changed` (pushed), and later `build.run` and
`build.result` (diagnostics plus assembly bytes). `.sgscene.json` is already the scene's exchange format.

### Reloading after a build (later)

Data edits apply at once, with no round trip. After a C# edit the agent builds and sends the new DLL; the browser loads
it next to the old one (it can't unload) and the preview switches to it. Two things to settle:

- **Which DLL.** Apps target `net11.0-windows` and reference the Windows host. The browser can load such a DLL, but a
  widget that touches a Windows type fails when it runs. Widgets and scenes the Designer previews should live in a
  project that targets `net11.0` and references only `ScratchGround.Ui.Core`, or the agent builds such a target for
  the Designer. This also matches the desktop Designer's rule that the app's ScratchGround version must match the
  Designer's.
- **Hot reload.** .NET's own hot reload applies edits to running code, but it isn't needed here: the preview calls
  widget methods fresh each frame, so loading a new assembly is the reload.

### Security of the build trigger

A build runs code on the agent's machine: MSBuild targets, analyzers and source generators from the project. Anyone who
can talk to the agent can therefore run code there, so:

- Listen on loopback only (`127.0.0.1`, `::1`), never on all interfaces; remote machines go through a tunnel that
  authenticates.
- Require a random token that the agent prints when it starts (as Jupyter does), and check the WebSocket's `Origin`
  header.
- Offer fixed verbs only: build this project, with no command line, arguments or paths from the browser.
- Keep file access inside the project folder: resolve every path, refuse `..` and links that lead outside.
- Run live widgets in the browser, not on the agent. The browser sandbox is a smaller risk than the desktop Designer's
  `Live DLL`, which runs project code inside the Designer's own process today.

## dotnet wasm or NetWasm

| | dotnet wasm (Microsoft's runtime) | NetWasm |
| --- | --- | --- |
| Runs the Designer's Core engine | Yes | Yes (Core already builds for `net10.0`) |
| Roslyn parse and compile | Yes, measured | Not tried; its compile model is closed-world and broad reflection is unsupported |
| Loads code compiled at run time (live widgets) | Yes, no unloading | No: closed-world compilation |
| Download | Large: about 12 MB compressed untrimmed with Roslyn | Much smaller for a data-only Designer |
| Threads | Single thread, Web Workers possible | No managed threads or worker execution |

The Designer needs run-time loading for live widgets and Roslyn for import, so dotnet wasm is the runtime for it. A
NetWasm build would only make sense as a small, fast-starting "viewer" of `.sgscene.json` files, which is a second
product, not a port.

## Suggested rounds

The [implementation plan](designer-web-plan.md) turns these into checkpoints, with deployment to Cloudflare.

Each round is a small, runnable checkpoint, and the desktop Designer keeps working after each one.

1. **Split the Designer into projects.** Create `ScratchGround.Designer.Core` and move the engine into it behind the
   seams in [Splitting the Designer](#splitting-the-designer); `ScratchGround.Designer` becomes the desktop shell over
   it. No browser code yet. The test suite, plus a run of the desktop Designer on Windows, show nothing changed.
2. **A data-only web client.** `ScratchGround.Designer.Web` on the browser host: open and save `.sgscene.json` through
   browser storage, file pickers and downloads, with the starter sample, the Animation Studio, Sizes and Preview. No
   compiler, so it can be trimmed.
3. **The agent's file sync.** `ScratchGround.Designer.Agent` serves the web client on `localhost` with a WebSocket and
   the token: open a project, send its files over, push changes, take saves back. Scene import from source and
   source-read widget previews work from the synced files.
4. **Light code editing.** Open a `.cs` file from the project in a text editor inside the web client, with the
   Designer's syntax parse to catch errors before Save. No compile.
5. **Builds through the agent.** `dotnet build` on the agent, its diagnostics in the Designer, and the built DLL loaded
   into the preview for live widgets and project shapes.
6. **Other machines, and only if they earn it, browser compiles.** Tunnels for a cloud or second machine, an Aspire
   resource for the agent, and a fast in-browser compile in a Web Worker if waiting for the agent's build turns out to
   be the slow part.

## Open questions

- Is the first target "the web client at `localhost`, served by the agent on my own machine" (rounds 2 to 5), or a
  hosted web client reached from anywhere (round 6 and Chrome's Local Network Access prompt)?
- Should the `WindowsUiInputEvent` to `UiInputEvent` conversion live in the desktop Designer only, or in the Windows
  host, where other apps that share scenes with the browser host could use it too?
- Should the agent's message types sit in `ScratchGround.Designer.Core`, or in their own small project shared by the
  web client and the agent?
- Later, for builds: should widgets the Designer previews move into a `net11.0`, Core-only project in your apps, or
  should the agent build a design target for them?

## Sources

- The spike in [designer-browser-spike/](designer-browser-spike/), run on 2026-12-22 with .NET SDK 11.0.101 and Node 22.
- [File system access](https://web-platform-dx.github.io/web-features-explorer/features/file-system-access), web
  features explorer: support and the Firefox and Safari positions.
- [The origin private file system](https://web.dev/articles/origin-private-file-system), web.dev: OPFS support and
  worker access.
- [Updates to storage policy](https://webkit.org/?p=14403), WebKit: Safari quotas, eviction and `persist()`.
- [Local Network Access](https://developer.chrome.com/docs/modern-web-guidance/guides/security/local-network-access),
  Chrome: what a public page needs to reach `localhost`, WebSockets included.
- [DotNetLab](https://github.com/jjonescz/DotNetLab): Roslyn in Blazor WebAssembly, with compiles in a Web Worker.
- [NetWasm limitations](https://github.com/zion-sati/NetWasm/blob/main/docs/LIMITATIONS.md): closed-world compilation,
  no broad reflection, no managed threads.
