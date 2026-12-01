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

Stage 2 is in progress and paused for the stage 3 spike. The window is now centered on the work area of the monitor under the cursor, at 800x500 logical units scaled to that monitor's DPI (see `Placement.cs`, `Monitors.cs`). Placement math has unit tests.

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

To try the DirectComposition spike (a transparent window with an anti-aliased rounded panel, drawn with Direct2D), run `dotnet run -- composition`; close it with **Escape** or **Alt+F4**. Extra keys are listed in the console when it starts.

The window opens on the monitor where the cursor is. Drag inside the window to move it. Use **Alt+F4** to close it. A console window is expected while `OutputType` is `Exe`; it keeps startup errors visible during exploration.

Run the unit tests (pure placement, animation, and hit-testing math only) with:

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
| `CompositionSpike.cs` | Stage 3 spike: DirectComposition + Direct2D transparent window |
| `Animation.cs` | Pure easing and summon/dismiss presentation math |
| `HitTesting.cs` | Pure rectangle hit-testing and scale-about-center geometry |
| `ScratchGround.Tests/` | xUnit tests for the pure placement math |
| `NativeMethods.txt` | Requested CsWin32 APIs and constants |
| `ScratchGround.csproj` | .NET target, package references, and compiler settings |
| `PLAN.md` | Milestones, acceptance checks, decisions, and thread handoff |
| `AGENTS.md` | Instructions for coding agents collaborating on the project |
| `scratch.md` | Original rendering and architecture goals |

CsWin32 generates bindings during the build. Add API names to `NativeMethods.txt`; do not edit generated files under `obj/`.

## Next checkpoint

**Composition presentation spike (stage 3):** find out how far DirectComposition with Direct2D drawing gets us: transparent anti-aliased rounded windows, several independent visuals, input-driven animation (bounce, squish, fade), and shadows. Slice 3a (one visual, `dotnet run -- composition`) works: a transparent window with an anti-aliased rounded panel. Slice 3b (a base and two overlay visuals) works. In the spike window, `1`/`2` toggle overlay opacity, `Z` swaps overlay z-order, and the arrow keys move overlay 2. Slice 3c (partial surface updates) works: `H` redraws only a pill's rectangle, `S` changes the tint without redrawing, `R` redraws everything. Slice 3d (drawn vs clipped rounding under scale) works: `Q` cycles squish and stretch presets on both cards. Decision: bars default to drawn rounding that stretches; the rounded clip stays an option. Slice 3e (summon/dismiss animation from elapsed time, frames only while animating) works: `A` dismisses and summons both cards, and the console prints frame statistics. Slice 3f (shadows as separate visuals, Direct2D Shadow effect vs nine-slice) works and follows the cards through animation: `X` prints the CPU time to re-render each shadow. Slice 3g (input over the transparent margin) works: `I` cycles five input modes. Layered click-through and a window that grows only while animating both work without visual problems; the choice between them is still to settle.

After the spike, stage 2 resumes with the status bar (top) and dock (bottom), each with a Close-only tray icon. Windows' resize, maximize, and snap behavior is deliberately avoided; drag and resize are added only where needed.

See [PLAN.md](PLAN.md) for the full progression and a prompt for resuming in a new thread. Future milestones are hypotheses to test, not a promise to build a full toolkit.

## Git checkpoints

The repository starts with `b1ac0a1` — `Add borderless Win32 window using CsWin32`.

Keep experiments in small, reviewable checkpoints. Commit only when requested. The local history can later be pushed to an empty remote repository.
