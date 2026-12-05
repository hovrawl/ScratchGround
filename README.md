# ScratchGround

ScratchGround is a Windows-only .NET GUI library experiment: build custom interfaces with a small description/layout/presentation pipeline, and keep application state and interaction policy in the consuming app.

## Start here

- [`ScratchGround.Ui/README.md`](ScratchGround.Ui/README.md) — library responsibilities, API usage, text editing, animations, hosting, and current limits.
- [`ScratchGround.Dock/`](ScratchGround.Dock/) — the runnable graphical consumer and current worked example.
- [`ScratchGround.Visualiser/`](ScratchGround.Visualiser/) — the fixture- and source-backed program-flow visualiser and its navigable graph canvas.
- [`ScratchGround.Designer/`](ScratchGround.Designer/) — the standalone visual scene designer with live Clay preview, state/overlay simulation, animation testing, JSON persistence, and C# scene code generation.
- [`Scratch.Library/`](Scratch.Library/) — LCPL-backed library import, download progress/cancel, metadata/cover, and passphrase-based EPUB export.
- [`ScratchGround.Consumer/`](ScratchGround.Consumer/) — terminating library-only checks that do not open a window.
- [`ScratchGround.Tests/`](ScratchGround.Tests/) — automated layout, editor, presentation, animation, and application regressions.
- [`archive/ScratchGround/`](archive/ScratchGround/) — the original experiment, retained as a historical comparison and test dependency.
- [`archive/EXPERIMENT_HISTORY.md`](archive/EXPERIMENT_HISTORY.md) — the previous repository README and its historical notes.
- [`scratch.md`](scratch.md) — original design notes; intentionally preserved.
- [`PLAN.md`](PLAN.md) — milestone history, current state, known limits, and next checkpoint.

## Build and run

From the repository root on Windows:

```powershell
dotnet build ScratchGround.slnx
dotnet test ScratchGround.slnx
dotnet run --project ScratchGround.Consumer
dotnet run --project ScratchGround.Dock
dotnet run --project ScratchGround.Visualiser
dotnet run --project ScratchGround.Designer
dotnet run --project Scratch.Library
```

The dock and visualiser are interactive GUIs; launch them from a desktop session rather than a terminal runner that cannot host an interactive window.

## Current checkpoint

`ScratchGround.Designer` (Stages 1–8 + Vector Shape Studio & Widget Toolbox) is implemented in `ScratchGround.slnx` as a standalone `WindowsUiWindow` visual scene designer built on `ScratchGround.Ui`. `ScratchGround.Ui` now supports renderer-neutral `EllipseCommand` and `PathCommand` (lines, quadratic/cubic Beziers, arcs) with Direct2D rendering, `ElementPresentation` transforms, and `[UiWidgetAttribute]` (`30972c9`). `ScratchGround.Designer` includes a Visual Shape Studio (`Shape` toggle) for designing custom vector shapes with draggable vertex/curve handles, attaching them to nodes, and exporting `IElementPaintAspect` + `ElementAspectRenderer` C# (`b90138b`), plus a Roslyn-powered `[UiWidget]` Widget Toolbox (`Widgets` toggle) that scans projects/files and inserts widget calls directly into generated `Describe` code, alongside templates, partial-class re-export, full toolset coverage, undo/redo, and pan/zoom. Solution build passed with 0 warnings/errors and `dotnet test ScratchGround.slnx` passed 1,249 tests (0 failed, 3 existing opt-in skipped). Interactive desktop checks and the next planned phase (dedicated Animation Designer + custom animation attachment UI, then live project import/sync) are documented in `PLAN.md`.

`Scratch.Library` now has `All`, manual, author, and publisher group navigation, plus two book-detail cards per page. Adding an LCPL shows its publication-link title (or filename fallback) immediately while a cancellable loader checks only explicitly typed OPDS/Readium JSON metadata links; it never downloads the publication for this lookup. Download/progress/Cancel and decrypt/export remain explicit card actions. Manual groups persist in the LCPL catalog. Licenses and encrypted publications remain under `%LOCALAPPDATA%\ScratchGround\Library`; temporary decrypted EPUBs are removed after export, cancellation, failure, and orderly shutdown. Background operations never invalidate or render from worker threads; the host polls only while work is pending. Publisher, author, and cover metadata can still be extracted from the downloaded EPUB when available; missing details have an honest fallback. The existing managed LCP helper supports a bounded subset, not every license/profile or publication format. Native interaction and successful decryption of the user's passkey-protected sample remain desktop checks; see `PLAN.md`.

Dock and Visualiser now derive from `WindowsUiWindow`: their STA entry points only construct, run, and dispose an application-owned window. Virtual hooks hide the one-time callback wiring while scenes and application policy remain separate. The host supplies elapsed/delta animation seconds with active-only scheduling. Dock registers its global binding from `OnStarted`; explicit runtime registration/removal allows one active binding, with automatic shutdown cleanup. See the library README for lifetime and failure semantics.

The library-backed dock includes Clay layout, renderer-neutral drawing commands, default and lower-level custom aspect resolution, managed element animation, native DirectComposition surface animation, text editing, and a library-managed Win32 host. The accepted text-editing checkpoint is committed as `8d34ffa` (`Extract reusable text editing`). The original application remains available under `archive/ScratchGround` and in the solution for legacy regression coverage; new reusable work belongs in `ScratchGround.Ui` and its consumer examples.

`ScratchGround.Visualiser` has a fixture-driven canvas (committed as `3d6bf8e`) and loads trusted C# projects/solutions through Roslyn Workspaces `5.9.0`. Its `Load` workflow offers separate native File/Folder modes; file selection filters `.csproj`, `.sln`, and `.slnx`, while folder selection prefers a sole top-level solution and asks when candidates are ambiguous. The scene shows the workspace name, a project dropdown covering loaded source references, evaluated configuration choices, and target-framework choices. It indexes methods and executable/top-level entry points, displays bounded caller/callee graph expansion and original source excerpts, and offers Simulate with branch assumptions, separate callback-entry scenarios, and a hypothetical stack. Callback registration and later host dispatch are separate links; async continuations and external/unresolved calls remain boundaries. The view is static source possibility data, not an observed stack or predicted pixels. Project evaluation may execute MSBuild tasks or generators; the UI warns to use trusted source, and it does not launch the target application during analysis. The bounded Real slice now launches one explicitly selected prebuilt target through the externally configured `netcoredbg 3.2.0-1092`, after a launch review and explicit consent. It supports a source breakpoint, observed physical thread stacks, thread selection, step-in/over/out, continue, and ending the owned session. It does not build the target, bundle/install the adapter, attach to another process, record calls, or claim verified runtime-to-source/build mapping: path/line matches are only static candidates and PDB/build identity remains unverified.

The current UX refinement uses a compact `CodeVis` title bar with a draggable header region that excludes the window controls, press feedback on buttons, and graph-local Fit/Reset overlays. Header dragging compensates for the client-origin shift after each accepted window move. `No Workspace` opens an anchored File/Folder menu; project, configuration, and TFM choices use the same app-composited popup, which buds down from its anchor and retracts back into it on dismissal. Each opening captures the button width; the popup stays that wide unless measured option text or pagination needs more room, capped to the window. Selection contents are arranged separately so they cannot expand the shell or push its rounded bottom off-screen. Details scroll within the remaining panel space; source excerpts have a separately clipped vertical/horizontal scroll area, handing vertical wheel motion to the outer pane at the inner limit without adding hidden excerpt lines to the outer scroll range. Method search is hidden until a command palette exists; choose a graph node to inspect or start Simulate. Build passed with 0 warnings/errors, all 1,131 solution tests passed, and the terminating Consumer check passed. Native drag smoothness, animation cadence, popup appearance, and physical wheel behavior remain desktop checks.

Source loading now shows an animated indeterminate bar, the current Roslyn operation or analysis stage/project, elapsed time, and Cancel loading. Roslyn reports project operations, not a trustworthy overall percentage; stage-local project counts are labeled separately. Progress is coalesced and generation-checked before the UI consumes it. The user confirms loading completes successfully and the progress display explains the compilation delay. Solution build passed with 0 warnings/errors, all 1,122 tests passed, and the consumer passed. Cancellation/reload, failure paths, and the broader Simulate desktop checklist remain pending in `PLAN.md`.

This repository is an evolving Windows-specific learning project, not a released package or production-complete UI framework. Review `PLAN.md` for the precise current limitations and manual checks that remain pending.

## Next checkpoint

Review the updated library UI from a desktop session: run `dotnet run --project Scratch.Library`, check All/manual/author/publisher navigation and card paging, assign/remove a manual group, then add an LCPL and confirm its title appears before the metadata loader. Cancel the lookup and confirm the item remains usable; test a license with a typed metadata link and one without. Download and cancel/retry while observing progress, verify metadata/cover and catalog persistence after restart, then try wrong/correct passphrases, Save As cancellation, and close during work. Confirm temporary-file cleanup; no passphrase is saved. Review these checks before adding reader UI or broader LCP support.

Validate this window-coordinator slice interactively: Dock hotkey summon/dismiss/reversal and hidden idle, editing, Close, and cursor-monitor placement; Visualiser dragging/window controls, native pickers, loading, popups, animation, and shutdown. Also exercise runtime hotkey removal/re-registration and a conflicting chord from a UI-thread handler. Automated tests passed 1,150 with 2 existing opt-in debugger tests skipped; the affected project build passed without warnings/errors. The solution build is blocked by separate in-progress `Scratch.Library` export-service dependencies; that work was not modified. No desktop behavior or Native AOT publish was verified in this pass.

Run the interactive Real checklist before expanding runtime functionality: from a desktop session, launch `dotnet run --project ScratchGround.Visualiser`, load a trusted workspace, select a source-backed method, open Real, select the external adapter and prebuilt target, review the exact executable/working directory/breakpoint, and confirm consent. Verify the breakpoint result, observed process/thread/stack labels, thread selection, step-in/over/out, continue (so the target UI can respond again), and End session. Also recheck the existing canvas, loading, and Simulate UX. The GUI has not been launched for this implementation pass; native dialog, layout, and interaction behavior remain unverified. Further source/build/PDB identity matching and any recorded-flow capability remain separate follow-up decisions.
