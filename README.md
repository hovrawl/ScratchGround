# ScratchGround

ScratchGround is a Windows-only .NET GUI library experiment: build custom interfaces with a small description/layout/presentation pipeline, and keep application state and interaction policy in the consuming app.

## Start here

- [`ScratchGround.Ui/README.md`](ScratchGround.Ui/README.md) — library responsibilities, API usage, text editing, animations, hosting, and current limits.
- [`ScratchGround.Dock/`](ScratchGround.Dock/) — the runnable graphical consumer and current worked example.
- [`ScratchGround.Visualiser/`](ScratchGround.Visualiser/) — the fixture-driven program-flow visualiser and its navigable graph canvas.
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
```

The dock and visualiser are interactive GUIs; launch them from a desktop session rather than a terminal runner that cannot host an interactive window.

## Current checkpoint

The library-backed dock includes Clay layout, renderer-neutral drawing commands, default and lower-level custom aspect resolution, managed element animation, native DirectComposition surface animation, text editing, and a library-managed Win32 host. The accepted text-editing checkpoint is committed as `8d34ffa` (`Extract reusable text editing`). The original application remains available under `archive/ScratchGround` and in the solution for legacy regression coverage; new reusable work belongs in `ScratchGround.Ui` and its consumer examples.

`ScratchGround.Visualiser` now provides the first canvas checkpoint: a chromeless shell with a rounded surface and border, taskbar-aware minimise and application-controlled work-area maximise/restore, a deliberately nonfunctional source-loading entry, and selectable fixture nodes. Its pan/zoom camera, graph routing, arrowheads, and traveling direction pulses are application-owned; cubic routes are sampled into the library's line-segment primitive and clipped to the viewport. In the canvas, unmodified vertical scrolling pans vertically, horizontal wheel or Shift+vertical scrolling pans horizontally, and Ctrl+scroll zooms at the pointer. This is fixture data only, not source analysis or an observed execution trace. The solution build passed with 0 warnings/errors and all 1,090 tests passed. The updated rounded window and wheel gestures still need desktop verification; see `PLAN.md`.

This repository is an evolving Windows-specific learning project, not a released package or production-complete UI framework. Review `PLAN.md` for the precise current limitations and manual checks that remain pending.

## Next checkpoint

After the user checks the visualiser canvas on the Windows desktop, begin the next source-analysis checkpoint with a bounded backend compatibility/accuracy comparison and ask before selecting or adding a package. Do not begin runtime debugger work until the source-analysis checkpoint is handed off and the separate adapter-feasibility gate is approved.
