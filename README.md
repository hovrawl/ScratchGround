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

Stage 2 is in progress; it paused for the stage 3 composition spike, which is now complete (the spike window is a separate exploration, started with `dotnet run -- composition`). The test window is centered on the work area of the monitor under the cursor, at 800x500 logical units scaled to that monitor's DPI (see `Placement.cs`, `Monitors.cs`). Placement math has unit tests.

The plain test window is still a bootstrap. It has no resize edges, custom controls, layout engine, or animation, and it uses no drawing backend; the spike window demonstrates the drawing, animation, shadow, and input techniques separately. Returning `HTCAPTION` for the entire surface means it cannot yet distinguish interactive content from drag regions. Placement happens once at startup; monitor-change handling is still to come. The status bar and dock windows are not built yet.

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

To try the status bar, run `dotnet run -- statusbar`. It is hidden until you move the cursor to the top edge of a monitor, appears there with an animation, and goes away half a second after the cursor leaves it. It cannot take keyboard focus, so close it from its tray icon (right-click, **Close**). Ctrl+C only works while the terminal itself has focus. Close any running copy first, since a running app locks `ScratchGround.exe` and `dotnet run` cannot rebuild it. The console prints each monitor's hot zone at startup.

To try the dock, run `dotnet run -- dock` and press **Win+Space** to show or hide it on the monitor under the cursor (two thirds of the work-area width, two fifths of its height, lifted off the bottom edge). Windows may already own Win+Space (it switches the input language), as may another program; if `RegisterHotKey` fails the dock says so and falls back to a low-level keyboard hook, which takes the combination over while the dock runs. Close it from its tray icon. The dock's header has a button: hover and press change its look, the pointer is captured while it is held, releasing over it adds a dot to the header (each new dot buds out of the previous one like a dividing cell), and pressing then dragging off before releasing cancels it. The console reports the cost of the per-frame redraw when the dots settle. While summoned the dock has the keyboard: Escape (or clicking another window) dismisses it and N adds an item. Clicking one of the two read-only text fields (a single line in the header and a scrolling multi-line area) focuses it; the mouse wheel scrolls the multi-line area. Clicking a field: click to place the caret, drag to select, double-click to select a word, triple-click to select the line, Ctrl+A to select all, and Escape leaves the field before it dismisses the dock. The button's label is measured with DirectWrite and the button is sized from it, and the tiles show text in several scripts (Latin, Japanese, Arabic, Greek, Cyrillic, emoji) with trimming and clipping.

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
| `ButtonModel.cs` | Pure button state machine (hover, press, capture, activation) and the dock content layout |
| `DotStrip.cs` | Pure shapes of the header dots, including the cell-division animation |
| `Text.cs` | Pure text types, a text measurer interface, an LRU cache, and button sizing from a label |
| `TextEditing.cs` | Pure text selection, caret blink, click counting, and dock focus rules |
| `ScrollModel.cs` | Pure vertical scroll position, ensure-visible, and scroll thumb |
| `TextField.cs` | A read-only text field (single or multi-line): selection, scrolling, pointer handling, and drawing |
| `WordSelection.cs` | Pure word boundaries for double-click selection (Latin, other scripts, Japanese, emoji) |
| `TextService.cs` | DirectWrite measuring and drawing with cached layouts (ellipsis, wrapping, clipping) |
| `BarLayout.cs` | Pure placement of a bar's visible rectangle and window rectangle |
| `Shadow.cs` | Pure shadow sizes and nine-slice geometry |
| `GraphicsDevices.cs` | Shared Direct3D/Direct2D/DirectComposition devices and drawing helpers |
| `ComOwner.cs` | Releases COM objects in reverse order |
| `StatusBar.cs` | The status bar test window: top-edge hot zones, a click-through visual window, and an invisible input window |
| `BarVisibility.cs` | Pure state machine for when the bar is summoned and dismissed |
| `TrayIcon.cs` | A notification-area icon with a Close menu |
| `Dock.cs` | The dock test window, shown and hidden by Win+Space |
| `DockLayout.cs` | Pure dock placement and the dock's show/hide state machine |
| `FloatingPanel.cs` | A rounded panel with shadow, animation, and input window, shared by the bar and dock |
| `FloatingWindows.cs` | Shared window classes, input windows, click-through restyling, and the message loop |
| `GlobalHotKey.cs` | A system-wide hotkey through `RegisterHotKey` |
| `KeyboardHookHotKey.cs` | The fallback: a hotkey taken with a low-level keyboard hook |
| `HotKeyChord.cs` | Pure logic for which key events make up a hotkey chord |
| `ScratchGround.Tests/` | xUnit tests for the pure placement math |
| `NativeMethods.txt` | Requested CsWin32 APIs and constants |
| `ScratchGround.csproj` | .NET target, package references, and compiler settings |
| `PLAN.md` | Milestones, acceptance checks, decisions, and thread handoff |
| `AGENTS.md` | Instructions for coding agents collaborating on the project |
| `scratch.md` | Original rendering and architecture goals |

CsWin32 generates bindings during the build. Add API names to `NativeMethods.txt`; do not edit generated files under `obj/`.

## Next checkpoint

**Latest text checkpoint: user-verified.** Both read-only fields work, including wrapping, selection, focus, and multi-line scrolling. Next is basic editing: character input, deletion, grapheme-aware navigation, Shift-selection, and the clipboard; IME and undo/redo are separate evaluations.

**Stage 3 composition spike: complete.** `dotnet run -- composition` runs it (the keys are listed in the console). Transparent anti-aliased rounded windows, several independent visuals, partial surface updates, input-driven animation, shadows as separate visuals, and input over the transparent margin all work. The decisions, pitfalls, and untested limits are recorded in [PLAN.md](PLAN.md).

**Next: resume stage 2 on the composition foundation.** The status bar window works (`dotnet run -- statusbar`), and its Close-only tray icon works. Hover-summon is implemented and awaiting a manual check. The dock (Win+Space with a keyboard-hook fallback, and its own tray icon) works. Next are the taskbar/Alt+Tab setting and display change handling, plus a proper drawing path with resize, device-loss recovery, and disposal. Windows resize, maximize, and snap behavior is deliberately avoided; drag and resize are added only where needed.

See [PLAN.md](PLAN.md) for the full progression and a prompt for resuming in a new thread. Future milestones are hypotheses to test, not a promise to build a full toolkit.

## Git checkpoints

The repository starts with `b1ac0a1` — `Add borderless Win32 window using CsWin32`.

Keep experiments in small, reviewable checkpoints. Commit only when requested. The local history can later be pushed to an empty remote repository.
