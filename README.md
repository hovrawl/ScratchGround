# ScratchGround

A Windows-only experiment in building a .NET GUI application from scratch.

The purpose is to learn what sits underneath a conventional UI framework: native windowing, drawing, text, layout, interaction, composition, and animation. This is a collaborative, incremental exploration, not an attempt to build a production UI framework up front.

## Direction

- Own the native Win32 window and its appearance, without stock window chrome.
- Generate Windows API bindings with Microsoft.Windows.CsWin32 rather than handwritten P/Invoke declarations.
- Start with Direct2D drawing and DirectWrite text, evaluating Vortice bindings.
- Explore Clay or a compatible layout implementation after drawing and interaction work.
- Evaluate Windows composition for independently animated visuals.
- Keep layout, drawing, composition, animation, and interaction separate where practical.

No Silk.NET or conventional UI framework is used. Bindings and drawing libraries are welcome: the experiment is about understanding and owning the application behavior, not reimplementing every native API binding.

## Current state

The first checkpoint is complete:

- A borderless native window created from C#.
- A blocking Windows message loop.
- Native dragging anywhere inside the window.
- Alt+F4 shutdown.
- Per-monitor-v2 DPI awareness enabled at startup.
- A system-provided background brush; no custom drawing backend yet.

Stage 2 is in progress. The window is now centered on the work area of the monitor under the cursor, at 800x500 logical units scaled to that monitor's DPI (see `Placement.cs`, `Monitors.cs`). Placement math has unit tests.

The window is still a bootstrap. It has no resize edges, custom controls, layout engine, or animation. Returning `HTCAPTION` for the entire surface means it cannot yet distinguish interactive content from drag regions. Placement happens once at startup; monitor-change handling is still to come. The status bar and dock windows are not built yet.

## Requirements

- Windows 10 version 1703 or newer for the current DPI-awareness API; a current Windows 10/11 installation is recommended.
- A .NET SDK capable of targeting `net11.0-windows` (a preview SDK may be required).
- NuGet access for the initial package restore.

The target framework does not currently declare that Windows minimum explicitly. Platform-compatibility warnings (`CA1416`) are intentionally suppressed project-wide; this does not make newer Windows APIs work on older systems.

## Build and run

From this directory:

```sh
dotnet restore
dotnet build
dotnet run
```

The window opens on the monitor where the cursor is. Drag inside the window to move it. Use **Alt+F4** to close it. A console window is expected while `OutputType` is `Exe`; it keeps startup errors visible during exploration.

Run the unit tests (pure placement math only) with:

```sh
dotnet test ScratchGround.Tests
```

There are no automated window tests. Build and unit-test results plus manual window checks are the baseline; do not mistake a successful build for a verified interactive result.

## Project guide

| File | Purpose |
| --- | --- |
| `Program.cs` | Native-window bootstrap and message handling |
| `Placement.cs` | Pure logical-to-physical and centering math |
| `Monitors.cs` | Finds the cursor's monitor: bounds, work area, DPI |
| `Native.cs` | Shared Win32 error helper |
| `ScratchGround.Tests/` | xUnit tests for the pure placement math |
| `NativeMethods.txt` | Requested CsWin32 APIs and constants |
| `ScratchGround.csproj` | .NET target, package references, and compiler settings |
| `PLAN.md` | Milestones, acceptance checks, decisions, and thread handoff |
| `AGENTS.md` | Instructions for coding agents collaborating on the project |
| `scratch.md` | Original rendering and architecture goals |

CsWin32 generates bindings during the build. Add API names to `NativeMethods.txt`; do not edit generated files under `obj/`.

## Next checkpoint

**Window roles and placement:** compute window position and size from monitor geometry and presets. The first targets are a centered test window (placement done), a top status bar, and a bottom dock; the last two get tray icons with a Close command. Windows' resize, maximize, and snap behavior is deliberately avoided; drag and resize are added only where needed.

See [PLAN.md](PLAN.md) for the full progression and a prompt for resuming in a new thread. Future milestones are hypotheses to test, not a promise to build a full toolkit.

## Git checkpoints

The repository starts with `b1ac0a1` — `Add borderless Win32 window using CsWin32`.

Keep experiments in small, reviewable checkpoints. Commit only when requested. The local history can later be pushed to an empty remote repository.
