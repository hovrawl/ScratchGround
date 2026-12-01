# ScratchGround implementation and experiment plan

## Objective

Explore building a Windows .NET GUI application from scratch, collaboratively and in understandable increments. The desired end demonstration is a custom-rendered interface with layout-driven elements, independent presentation animation, and input aligned with what the user sees.

The experiment matters more than creating a reusable framework. A milestone may lead to a documented decision not to pursue a technology. Do not build abstractions for hypothetical backends or promise production-level toolkit features.

Read `AGENTS.md` for collaboration rules and `scratch.md` for the original goals.

## Status and immediate next step

| Stage | Status | Outcome |
| --- | --- | --- |
| 1. Native-window bootstrap | Complete | Borderless HWND and message loop |
| 2. Custom desktop-window behavior | Next | Resize edges, drag regions, maximize/restore, DPI geometry |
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

## 2. Custom desktop-window behavior — NEXT

Question: How much familiar desktop behavior can we retain while owning the entire visible frame?

Work in small slices:

1. Review suitable window styles and custom non-client handling. Move beyond the popup bootstrap without reintroducing visible stock chrome.
2. Implement `WM_NCCALCSIZE`/related handling as needed for the chosen frame strategy; preserve relevant DWM/default behavior deliberately.
3. Implement `WM_NCHITTEST` with resize edges/corners, a designated drag region, and an ordinary client region for future controls.
4. Define logical units and DPI-scaled resize margins, drag-region geometry, initial size, and minimum size. Handle `WM_DPICHANGED` and its suggested bounds.
5. Respect monitor work areas on maximize; review restore, double-click drag-region behavior, and taskbar/Alt+Tab presence.
6. Extract a small native-window owner if needed to keep the entry point readable. Define callback error reporting and cleanup without a broad application framework.

Acceptance checks:

- [ ] Borderless appearance remains intact, including when maximized.
- [ ] All edges/corners resize with appropriate cursor feedback.
- [ ] Only the designated drag region moves the window; ordinary content receives client input.
- [ ] Minimum size, maximize/restore, Alt+F4, and taskbar behavior are sensible.
- [ ] Maximizing respects the taskbar/work area.
- [ ] Resize/hit-test coordinates work on monitors left/above the primary monitor.
- [ ] Moving between different-DPI monitors updates geometry without obvious size or hit-test errors.
- [ ] Build passes; manual checks and any unavailable monitor configurations are recorded.

Do not add a renderer, layout library, or custom caption buttons in this stage unless separately agreed. Retaining Alt+F4 is enough to close the prototype.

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

### Handoff record: planning baseline

- Current implementation: stage 1, in `Program.cs`; generated API requests in `NativeMethods.txt`.
- Last implementation commit: `b1ac0a1`.
- Next action: agree on the first slice of stage 2 (native frame strategy and resize/client/drag hit-testing).
- Known limitations: popup styles, full-surface dragging, no resizing, fixed pixel dimensions, no monitor-DPI transition handling, no custom drawing or tests.
- Documentation adds no new runtime behavior. No rendering/layout/composition packages have been installed.
