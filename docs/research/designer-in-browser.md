# The Designer in a browser

Research, 2026-12-22, checked against `main` at `1f3c9cb` (ScratchGround 0.3.0). Nothing here is built except a
throwaway spike in [designer-browser-spike/](designer-browser-spike/), which is not in the solution.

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
  cloud) reads and writes files, watches them and runs `dotnet build`. The browser does everything that is instant:
  layout, preview, animation, size checks. Data edits never wait for a build; C# edits either compile in the browser
  (fast, approximate) or go back to the agent (slower, exact).
- **dotnet wasm, not NetWasm, for the Designer.** NetWasm compiles a closed world: it can't load code compiled at run
  time, so it can't host live widgets or Roslyn compiles. It could only run a data-only Designer.
- **Suggested order:** split the Designer's shell from its engine (Windows unchanged), then a data-only browser
  Designer, then projects from a folder, then the agent, then builds through it, then remote machines.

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
| Sizes and overflow checks | `dotnet build` of the project, and its diagnostics |
| Syntax import of scenes and widgets | The built DLL and its dependencies, sent as bytes |
| Generated C# (shown, then sent to be written) | Writing generated files back |
| Optional fast compile of edited widgets | |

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
`project.open`, `files.list`, `file.read`, `file.write`, `files.changed` (pushed), `build.run`, `build.result`
(diagnostics plus assembly bytes). `.sgscene.json` is already the scene's exchange format.

### Reloading after a build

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

Each round is a small, runnable checkpoint, and the Windows Designer keeps working after each one.

1. **Split the Designer's shell from its engine.** Move `DesignerScene` and its helpers onto Core's neutral
   `UiInputEvent`, a neutral surface-animation sample type, and three small seams: the project's files, dialogs, and
   clipboard. `DesignerWindow` stays the Windows shell and converts input. No browser code yet; the test suite proves
   nothing changed.
2. **A data-only Designer in the browser.** A `BrowserUiCanvas` shell, with `.sgscene.json` open and save through
   OPFS, file pickers and downloads, plus the starter sample, Sizes and Preview. Untrimmed only if Roslyn is in; this
   round can trim.
3. **Projects from a folder.** Chromium's folder picker, or a one-way folder upload into OPFS elsewhere; Roslyn syntax
   import and source-read widgets in the browser.
4. **The agent, local.** A `dotnet` tool that serves the Designer and the WebSocket, with file read, write and watch.
   `Save -> Proj` writes on the machine.
5. **Builds through the agent.** `build.run`, diagnostics in the Designer, DLL bytes into the preview. Then, if it
   earns its place, a fast in-browser compile of edited widgets in a Web Worker.
6. **Other machines.** Tunnels and the token for a cloud or second machine, and an Aspire resource for the agent.

## Open questions

- Is the first target "the Designer at `localhost` on my own machine" (rounds 1 to 5), or a hosted Designer reached from
  anywhere (round 6 and the Local Network Access prompt)?
- Should widgets the Designer previews move into a `net11.0`, Core-only project in your apps, or should the agent build
  a design target for them?
- Is a 12 MB first load acceptable for the full Designer, or should the data-only Designer load first and Roslyn arrive
  later, when a project opens?
- Does the browser Designer need to write to a real folder without the agent? That would be Chrome and Edge only.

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
