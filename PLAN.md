# ScratchGround implementation and experiment plan

## Objective

Explore building a Windows .NET GUI application from scratch, collaboratively and in understandable increments. The desired end demonstration is a custom-rendered interface with layout-driven elements, independent presentation animation, and input aligned with what the user sees.

The experiment matters more than creating a reusable framework. A milestone may lead to a documented decision not to pursue a technology. Do not build abstractions for hypothetical backends or promise production-level toolkit features.

Read `AGENTS.md` for collaboration rules and `scratch.md` for the original goals.

## Status and immediate next step

| Stage | Status | Outcome |
| --- | --- | --- |
| 1. Native-window bootstrap | Complete | Borderless HWND and message loop |
| 2. Window roles and placement | Next | Monitor-based placement for a test window, a status bar, and a dock; role styles; settings |
| 3. First drawing backend | Planned | Direct2D shapes with a robust repaint lifecycle |
| 4. First interactive element | Planned | Pointer input, hit-testing, and visible state changes |
| 5. Text and a minimal drawing vocabulary | Planned | DirectWrite text and a small renderer-neutral command list |
| 6. Layout experiment | Planned | Clay or compatible layout producing resting geometry |
| 7. Animation and frame scheduling | Planned | Layout-independent presentation animation |
| 8. Composition experiment | Planned | Independently composited visuals, evaluated against redraw |
| 9. Integration and findings | Planned | End-to-end demo and documented conclusions |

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

## 3. First drawing backend

Question: What is the smallest reliable native drawing path for this window?

- Review and select compatible Vortice Direct2D packages with the user before installation.
- Draw a background, rectangle, rounded rectangle, and line using Direct2D.
- Start with an HWND render target if appropriate. Document that composition later requires a different presentation setup; do not prematurely introduce a swap chain.
- Pair `WM_PAINT` validation with drawing, resize the target on client-size changes, and keep logical drawing size/DPI synchronized.
- Handle minimized/zero-sized windows, render-target recreation, and native resource disposal.
- Replace the bootstrap background-painting behavior deliberately to avoid redundant erases/flicker.

Acceptance: shapes repaint after cover/uncover, resize, and restore; geometry remains correctly scaled; idle behavior is not a busy loop; shutdown releases owned resources. Record how render-target loss was exercised, or mark that check unverified.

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

Acceptance: the demo produces commands consumed by the renderer; text measurement and drawing agree sufficiently for the demo; resource reuse and cleanup are explicit. Editable text, IME, shaping-engine replacement, and rich text are not part of this stage.

## 6. Layout experiment

Question: Does Clay or a compatible implementation fit this element model?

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

## 8. Composition experiment

Question: Does an application-level compositor provide useful benefits for this demo?

- Compare DirectComposition and Windows.UI.Composition desktop interop for the current .NET/rendering stack. Choose one small experiment; record dependencies and minimum OS requirements.
- Distinguish DWM desktop composition (already present) from an application-owned visual tree (not yet present).
- Prototype the drawing-surface/presentation integration and required device/dispatcher lifetimes.
- Animate a small number of independent visuals with transforms/opacity and demonstrate clipping/stacking.
- Decide visual granularity: one surface for the entire UI cannot independently transform its internal elements through the compositor.
- Decide how input geometry stays synchronized with compositor-driven animation. Do not assume CPU-side resting bounds match asynchronous presentation.
- Record differences in complexity, quality, and observed behavior versus the redraw-based stage. Keep conclusions proportional to what was measured.

Acceptance: a small composition-backed demo works, ownership/device recovery responsibilities are documented, and there is a reasoned decision to keep, defer, or reject this path. Skia remains an optional later comparison, not an automatic extra backend.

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
- Do not use Windows resize/maximize/snap behavior. The first window roles are a test window, a status bar, and a dock, with preset, monitor-relative placement (see stage 2).
- No AppBar registration for now.
- Avoid Silk.NET and conventional UI frameworks for this experiment.
- Prefer custom appearance without needlessly discarding native window behavior.
- Suppress `CA1416` as requested; still document actual OS requirements.
- Keep each checkpoint small enough to explain, manually exercise, and commit separately when authorized.

Not yet decided:

- Exact Direct2D/DirectWrite binding packages and versions.
- Layout library/binding.
- Composition API, rendering-surface bridge, and visual granularity.
- Whether a second renderer is useful enough to build.

Not required up front: cross-platform support, a general-purpose widget library, editable text, complete accessibility, docking, multiple windows, installers, or a packaged release. These are real responsibilities for production GUI software, not prerequisites for the first experiments.

## New-thread handoff

Suggested starting prompt:

> Read AGENTS.md, README.md, PLAN.md, and scratch.md, then inspect the current source and Git status. We are learning to build a Windows .NET GUI from scratch together. Start with the next incomplete checkpoint, propose the smallest useful slice and its acceptance checks, and explain it before implementation. Do not implement later stages or commit without asking.

At each handoff, append/update a short checkpoint entry below. Only mark a stage complete after recording its acceptance results; distinguish build success from manual verification.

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
