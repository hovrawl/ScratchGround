# ScratchGround implementation and experiment plan

## Objective

Explore building a Windows .NET GUI application from scratch, collaboratively and in understandable increments. The desired end demonstration is a custom-rendered interface with layout-driven elements, independent presentation animation, and input aligned with what the user sees.

The experiment matters more than creating a reusable framework. A milestone may lead to a documented decision not to pursue a technology. Do not build abstractions for hypothetical backends or promise production-level toolkit features.

Read `AGENTS.md` for collaboration rules and `scratch.md` for the original goals.

## Status and immediate next step

| Stage | Status | Outcome |
| --- | --- | --- |
| 1. Native-window bootstrap | Complete | Borderless HWND and message loop |
| 2. Window roles and placement | Proven | Status bar (hover-summoned) and dock (Win+Space) work with tray icons. Taskbar/Alt+Tab setting, display/DPI change handling, drag/resize, and device loss are left for a production application (user decision). |
| 3. Composition presentation and first drawing | Spike complete | DirectComposition spike done (slices 3a-3g, findings below). A proper Direct2D drawing path with a robust lifecycle (device loss, resize, disposal) is still to build. |
| 4. First interactive element | Complete | A clickable button in the dock: hover, press, capture, activation, partial redraw, and budding-dot animation (user-verified) |
| 5. Text and a minimal drawing vocabulary | Planned | DirectWrite text and a small renderer-neutral command list |
| 6. Layout experiment | Planned | Clay or compatible layout producing resting geometry |
| 7. Animation and frame scheduling | Planned | Layout-independent presentation animation |
| 8. Compositor-driven animation and alternatives | Planned | Compositor-run animation vs CPU-driven, Windows.UI.Composition and backdrop blur evaluations |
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

0. **Visual rect vs window rect.** Because shadows extend past an element, the window must be larger than the visible shape. Keep the visual rect (what the presets describe) separate from the window rect (visual rect plus a transparent shadow margin), and let the margin pass clicks through. Settle this once the stage 3 spike shows how much margin is needed.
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

## 3. Composition presentation and first drawing — SPIKE COMPLETE

Question: What is the smallest reliable path to anti-aliased, transparent, multi-surface windows, drawn with Direct2D and presented through DirectComposition?

Why this moved ahead of an HWND render target: an HWND render target presents an opaque window, so anti-aliased rounded floating windows with shadows need an alpha-capable presentation path. The retained node tree (state, z-order, hit-testing, events) is independent of this choice. Presentation affects surface granularity, damage tracking, animation ownership, and hit-testing.

Decisions (agreed with the user):

- Use DirectComposition (plain COM) through CsWin32, not `Windows.UI.Composition`: the WinRT route needs a projection of the Windows SDK, a `DispatcherQueue`, and extra interop. Revisit in stage 8.
- Vortice is not the first reach. It is a possible later convenience wrapper if raw COM becomes too painful. Check packages with the user before installing.
- Do not build throwaway rounding with DWM corner preference or `SetWindowRgn`. Rounding is drawn into an alpha surface or applied as a visual clip; the spike decides.
- Content visuals each hold one swap chain or composition surface. Several visuals per window are the intended design (for example a base and two overlays, plus separate shadow visuals).
- Visuals change only from input (hover, click, summon, dismiss), not continuously. Frames are scheduled only while animating.

Spike (code in `CompositionSpike.cs`, separate from the test window, started with `dotnet run -- composition`). Slices:

- 3a. Bring-up: BGRA Direct3D 11 device, DXGI device, Direct2D device and context, DirectComposition device and window target, `WS_EX_NOREDIRECTIONBITMAP` window, one visual with a composition surface. Draw an anti-aliased rounded rectangle with transparent surroundings. Check alpha, DPI scaling, shutdown.
- 3b. Multiple visuals: a base and two overlays with their own offset, z-order, and opacity.
- 3c. Partial update: `BeginDraw` with an update rectangle; confirm the rest of the surface keeps its contents. Note resize and device-loss behavior.
- 3d. Rounding: drawn rounding vs rounded visual clip; anti-aliasing quality, and whether the clip applies before or after the transform.
- 3e. Animation driven from our own elapsed-time math: bounce (translation with overshoot), non-uniform scale squish, and translate plus scale plus fade combined. Check corner and bitmap quality under scaling, and that frames stop when the animation ends.
- 3f. Shadow as a separate visual: Direct2D `Shadow` effect vs a pre-rendered nine-slice bitmap; compare quality and cost.
- 3g. Input over transparent margins and visuals outside the window. Agreed design principle: at rest the window and visuals are rigid and aligned; animation is the exception. Elements can be flagged as hit-testable-while-animating. For large movement (fly in/out) the hit region is not chased during the animation; for in-place effects (enlarge, shake) the hit region stays on the resting bounds, so input and visual align by design. A visual tree is clipped to its HWND's rectangle, so overshoot needs a larger window, and the larger window must not block clicks on apps beneath. Test, in order: `HTTRANSPARENT` (documented to pass through only to windows on the same thread, so expected to fail for other apps), `SetWindowRgn` over the interactive area (also clips drawing; not synchronized with `Commit`), toggling `WS_EX_LAYERED | WS_EX_TRANSPARENT` while tracking the cursor ourselves, and a tight-at-rest window that grows to the animation envelope only while animating (measure whether resizing the window and committing visual offsets causes a one-frame jump).
- 3h. Findings: record the surface type (swap chain vs composition surface), rounding method, shadow method, margin sizes, and limits, in this file. Done: see "Spike findings" below.

Then the first drawing path for the window roles:

- Draw a background, rectangle, rounded rectangle, and line using Direct2D into the chosen surface type.
- Resize surfaces on size changes, keep logical drawing size and DPI synchronized, and handle zero-sized windows.
- Define device-loss recreation and native resource disposal; shutdown releases owned resources.

Acceptance: the spike windows are transparent with anti-aliased shapes, multiple visuals composite correctly, animations run smoothly and go idle, and each slice's finding is recorded. Mark checks unverified where the agent could not observe them (the desktop is user-verified). Record how device loss was exercised, or mark it unverified.

Spike result: the first four acceptance points are met and user-verified at 150% DPI (see the slice records and the findings below). Device loss was not exercised: unverified. The drawing path for the window roles (surface resize, device-loss recreation, native resource disposal for several windows) is not built yet.

### Spike findings (slice 3h)

**Decisions the spike supports**

- Presentation: DirectComposition through CsWin32 (no Vortice, no `Windows.UI.Composition`) on a `WS_EX_NOREDIRECTIONBITMAP` window. Content is premultiplied-alpha composition surfaces (`IDCompositionSurface`) drawn by Direct2D, one per visual. Several visuals per window each have their own offset, z-order, opacity, and scale. Everything CsWin32 generated works as marshalled COM (failures throw; release with `Marshal.FinalReleaseComObject`).
- Surface type: composition surface, not swap chain. It supports updating a rectangle while the rest keeps its pixels, which suits a retained node tree. The first update must cover the whole surface; the update rectangle's previous contents are undefined, so every pixel in it must be written; the returned offset need not equal the rectangle's origin, so drawing is translated by it. The surface has a fixed size, so resizing means a new surface.
- Rounding: drawn into the surface (anti-aliased, stretches with the content under squish). A rounded visual clip also works and keeps a constant radius, but its edge looked stair-stepped in the screenshots (agent reading, not confirmed by the user), so it is an option, not the default.
- Shadows: a separate visual behind the element, sharing its offset, opacity, and scale. The nine-slice method (blur a small tile once, stretch nine regions) is the default for rounded rectangles: about 0.02-0.08 ms to re-render versus about 0.2-0.5 ms for the Direct2D Shadow effect (CPU submit time, not GPU). The effect remains for arbitrary silhouettes. The shadow surface is the element plus a margin of three standard deviations (30 logical units at sigma 10), shifted down 8 units.
- Animation: values computed on the CPU from elapsed time and pushed to visual properties (not compositor-run animation). The resting layout is separate from the presentation (offset, scale, opacity) applied on top. Frames are produced only while animating: the loop uses `PeekMessage`, a `Tick`, and `DwmFlush`, and returns to blocking `GetMessage` when the transition ends. Observed about 16 ms per frame with no spikes, and idle between transitions. Compositor-run animation is a stage 8 comparison.
- Input: hit-test against the current on-screen bounds (resting plus presentation), topmost first, so input follows what is visible. Over a transparent margin: `HTTRANSPARENT` does not reach other apps; `SetWindowRgn` works but also clips drawing; `WS_EX_LAYERED | WS_EX_TRANSPARENT` toggling works with a DirectComposition window and is precise; a window that is tight at rest and grows to the animation envelope works without a visible jump. A two-window design also works with no polling: a fully click-through visual window plus an invisible, non-activating input window shaped to the interactive area (clicks pass through the margin, are blocked over the shape, and hover is reported).

**Decision (user): clicks pass through the shadow margin at rest.** A window that shows a shadow must therefore be click-through over it. The 30 ms click-through poll costs idle wakeups, so it is only acceptable where input is actually needed. Correction (user): the bar itself must block clicks (a click on the bar must not reach the app underneath, even if the bar does nothing); only the shadow margin passes through. So the bar cannot be fully click-through. Options: the polled toggle (tested, costs idle wakeups) or a separate empty input window shaped with `SetWindowRgn` to the bar's rounded rectangle, with the visual window fully click-through. The second is untested: it should need no polling, work across processes, and also give hover messages, at the cost of a second window per bar; z-order between the two should not matter for input because hit-testing skips a click-through window. Test the input-window approach in the spike before building the status bar on it. The user confirmed that the hover question is about summoning a hidden bar by moving to the screen edge: while the bar is hidden there is nothing to hover, so a thin invisible strip window along the edge is needed in that state (to be built and tested later); while the bar is visible, its own input window handles hover. The user also confirmed that shared graphics devices are fine for these test windows because the real applications will be separate projects. The window that grows during an animation (mode 5) still applies for overshoot.

**Pitfalls found**

- Direct2D context DPI: `SetTarget` does not change it and the bitmap DPI is not used for drawing. Call `SetDpi(dpi, dpi)` every time a target is set, or logical-unit drawing lands as raw pixels. This silently broke partial updates, which draw outside the update rectangle and are then ignored.
- Visual diagnosis: a hands-off timed sequence is more reliable than pressing keys; pressing a key between steps can overwrite what you are trying to see.
- Scale about the center is a pixel-space property of the transform, and a clip that should follow a scaled visual must be updated by us. Clip and scale are on separate visuals (container and child) to avoid depending on their order on one visual, which was not tested.
- CsWin32 details: `POINT` is `System.Drawing.Point`; `D2D1CreateDevice` takes `D2D1_CREATION_PROPERTIES?` (pass `default`); `DCompositionCreateDevice2` returns `object` to cast; `GetWindowLongPtr`/`SetWindowLongPtr` are not generated for this target (the extended style fits in 32 bits, so `GetWindowLong`/`SetWindowLong` are used); the generated interfaces are `ComImport` marshalled interfaces.
- Workflow: a running GUI locks `ScratchGround.exe`; close it before `dotnet run` or `dotnet build`.

**Not tested (limits)**

- Device loss and recreation; surface resize; window resize; `WM_DPICHANGED` and mixed-DPI monitors; monitors left of or above the primary (negative coordinates); more than one window and shared devices; text (DirectWrite); compositor-run animation; interrupting or reversing an animation; hit-testing for rounded shapes or rotated transforms; GPU timings and memory per surface; whether nine-slice seams exist (not specifically confirmed); a clip and a transform on the same visual; accessibility.
- Platform: DirectComposition needs Windows 8 or later and the per-monitor DPI API needs Windows 10 1703 or later. The Windows version tested was not recorded.

**Conclusion:** keep this path. Defer `Windows.UI.Composition` and Vortice. Next: resume stage 2 with the status bar and dock on this foundation (a small native-window owner that creates the device chain and visual tree, with the shared-device question decided as the second window appears), add the tray icons, and build the proper drawing path (resize, device loss, disposal).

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

## 8. Compositor-driven animation and alternatives

Question: Does compositor-run animation, or another API, offer useful benefits over the CPU-driven approach from stages 3 and 7?

- Compare DirectComposition animation curves (piecewise cubic segments sampled from our easing) with CPU-driven per-frame updates for smoothness, complexity, and thread-stall behavior.
- Decide how input geometry stays synchronized with compositor-run animation. DirectComposition cannot report an animation's current value, so keep animation definitions as data we can also evaluate for hit-testing.
- Evaluate `Windows.UI.Composition` (spring and expression animations, implicit animation, shadows). Check a scoped C#/WinRT projection (`CsWinRTIncludes`) and the `DispatcherQueue` and desktop interop requirements before adding it.
- Evaluate backdrop blur (blur of what is behind the window) separately from blur of our own content. Check the Windows 11 system backdrop and its limits.
- Evaluate a Vortice migration if the raw COM code has become costly.
- Record differences in complexity, quality, and observed behavior. Keep conclusions proportional to what was measured.

Acceptance: there is a reasoned decision to keep, defer, or reject each alternative, with ownership and device-recovery responsibilities documented. Skia remains an optional later comparison, not an automatic extra backend.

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
- Presentation is DirectComposition via CsWin32 with an alpha-capable, multi-visual design. Vortice is a possible later wrapper. `Windows.UI.Composition` is deferred to stage 8.
- Do not use Windows resize/maximize/snap behavior. The first window roles are a test window, a status bar, and a dock, with preset, monitor-relative placement (see stage 2).
- No AppBar registration for now.
- Avoid Silk.NET and conventional UI frameworks for this experiment.
- Prefer custom appearance without needlessly discarding native window behavior.
- Suppress `CA1416` as requested; still document actual OS requirements.
- Keep each checkpoint small enough to explain, manually exercise, and commit separately when authorized.

Renderer decision (user agreed after discussion): keep Direct2D with DirectWrite behind an imgui-style command-list boundary, for a Windows-only, single-executable, performant app. Reasons: no extra native dependency, native DirectComposition surface interop (which Skia lacks on Windows, as far as is known; SkiaSharp's current D3D support was not verified), and the Windows text stack. Skia remains the choice only if custom shaders, heavy vector scenes, SVG/Lottie, or cross-platform are wanted later. Consequences to plan for: text measurement must come from the same DirectWrite layout that draws (a measurement service behind the command list, with layouts cached by text, font, size, and width); production code must cache brushes, geometries, and layouts (the spike creates a brush per fill); for production interop prefer CsWin32 without marshalling or Vortice over `ComImport` marshalling (per-call overhead, not Native AOT compatible), to be re-evaluated in the real application; Direct2D draws greyscale (not ClearType) text on premultiplied-alpha surfaces, and text is a stretched bitmap while a visual is scaled during an animation.

Editable text (stage 5 and later): DirectWrite supplies shaping, layout, and hit-testing, but not an editor. To build: the buffer, caret, selection, grapheme-aware navigation, undo/redo, clipboard, scrolling, a caret blink timer that runs only while focused, optional spell check. A separate layer is needed: keyboard focus (the bar and dock are non-activating, so the editing window must take focus, owned by the input window), IME (basic IME messages first, Text Services Framework later), and accessibility (UI Automation). Planned order: read-only text and measurement, single-line editing, multi-line with selection/undo/clipboard, then IME and accessibility.

Not yet decided:

- Whether the Direct2D/DirectWrite bindings come from CsWin32 alone or Vortice (CsWin32 is tried first).
- Layout library/binding.
- Surface type per visual (swap chain or composition surface), rounding method, shadow method, and visual granularity (stage 3 spike).
- Whether a second renderer is useful enough to build.

Not required up front: cross-platform support, a general-purpose widget library, editable text, complete accessibility, docking, multiple windows, installers, or a packaged release. These are real responsibilities for production GUI software, not prerequisites for the first experiments.

## New-thread handoff

Suggested starting prompt:

> Read AGENTS.md, README.md, PLAN.md, and scratch.md, then inspect the current source and Git status. We are learning to build a Windows .NET GUI from scratch together. Start with the next incomplete checkpoint, propose the smallest useful slice and its acceptance checks, and explain it before implementation. Do not implement later stages or commit without asking.

At each handoff, append/update a short checkpoint entry below. Only mark a stage complete after recording its acceptance results; distinguish build success from manual verification.

### Handoff record: stage 5 slice 2 addendum, level selection band, double and triple click (implemented, awaiting the user's check; committed)

- Manual check of slice 2 (below): the user reported it works as intended. Escape leaves the field's focus and leaves the selection in place (shown dimmer), which the user considers right; the field's caret and selection live in their own models (`TextSelectionModel`, `CaretBlinkModel`) and persist until the dock is summoned again, though they are held inside `DockContent`, not a standalone field object (extract a `TextField` before there is more than one field).
- Reported problem: when highlighting some taller characters the text seemed to move up and down. Analysis (not reproduced): the text is drawn at a fixed position, so it cannot move; the highlight rectangles and the caret took their top and height from DirectWrite's per-range rectangles, which follow the font of each run, and the Japanese text uses a taller fallback font than Segoe UI, so the band would step up and down as the selection crosses runs. Fix: the highlight and the caret now use only the layout's horizontal extent and span the whole line's height (the measured line height). Unconfirmed until the user checks.
- Requested and implemented: double click selects the word under the pointer and triple click selects the whole line (everything, since the field is a single line); "run" was read as the line. New pure code with tests (218 tests pass): `WordSelection.cs` (`WordSelection.WordAt`: not full Unicode word segmentation but a run of the same kind of character: letters, digits, and underscores of most scripts form words, Han, Hiragana, and Katakana each form their own runs because Japanese has no spaces (so "日本語のテキスト" splits as 日本語 / の / テキスト), runs of white space and of punctuation are selected as runs, an emoji or symbol is selected alone with its marks, zero-width joiners, skin tones, variation selectors, and flag halves, an apostrophe between two letters stays inside the word, and combining marks stay with their letter) and `ClickCounter` (in `TextEditing.cs`: counts rapid clicks 1, 2, 3 then starts again at 1, within the system double-click time and distance; time is injected). Native: `TextService.CharacterAt` returns the character under a point (the cluster hit), not the nearest caret position, so a double click on the right half of a word's last letter still selects that word. The dock reads the system double-click time and distance (`GetDoubleClickTime`, `GetSystemMetrics`), counts clicks only on the field (a click elsewhere resets the sequence), and logs each word or line selected. The window class has no double-click style, so the second click arrives as an ordinary button-down. A press that started on the field no longer logs the button's "released without activating" message. Dragging after a double click does not extend by words (not done).
- Awaiting the user's check: the highlight band and caret now stay level over Latin, Japanese, and mixed selections; double click selects the right word in Latin text, the three Japanese scripts, and the emoji; triple click selects everything; a fourth quick click starts over as a single click; a slow second click is a single click; clicking elsewhere between clicks resets the count.

### Handoff record: stage 5 slice 2, focused dock with a read-only text field (user-verified; committed)

- Decisions (user): (1) while summoned the dock is activated and focused, so clicking another window dismisses it, Escape dismisses it, and dock-level keybinds (navigating items, creating items) work; (2) a focused text field supersedes dock focus: Escape must leave the field first, and only then do dock-level keys (and Escape dismissing) apply, which keeps text editing powerful; (3) IME is not to be implemented automatically: review what it would cost first; (4) proceed with slice 1 of the editing plan (a single-line field with caret and mouse selection, read-only), then iterate.
- Emoji: the user confirmed color emoji render (screenshot of the reordered tile).
- Pure code with tests (191 pass; run with a separate output folder while a dock was running, because a running copy locks `ScratchGround.exe`): `TextEditing.cs` (`TextSelectionModel`: anchor and caret as UTF-16 indices, place/extend/select-all/collapse/clamp, with the selection allowed to run backwards; `CaretBlinkModel`; `DockFocusModel` with `DockFocusCommand`: pressing the field focuses it and (re)starts the blink, pressing elsewhere blurs it, Escape leaves a focused field first and otherwise dismisses, losing activation stops the caret and dismisses); `DockVisibilityModel.DismissRequested` (idempotent; never summons or recovers; applied after a summon finishes) so Escape and deactivation cannot toggle the dock back on; `DockContentLayout.Field` and `DotsStart` (the field sits at the header's left, 260 x 36 logical units, and the dots now start after it; at most 18 dots).
- Native: `TextService` gained `HitTest` (a point to a caret index, from the layout that is drawn; the trailing half of a cluster puts the caret after it), `CaretAt` (the end of the text uses the trailing edge of the last cluster), and `RangeRects` (a range can need several rectangles, retrying with a larger buffer on `E_NOT_SUFFICIENT_BUFFER`). `GraphicsDevices` gained `PushClip`/`PopClip`. `InputRegion` gained `ActivationChanged`, `KeyDown`, and `Timer`; `WM_ACTIVATE` still runs the default procedure (which gives the window the keyboard focus). `CreateInputWindow` has an `activating` option (no `WS_EX_NOACTIVATE`, shown with `SW_SHOW`); `FloatingWindows.TryActivate` calls `SetForegroundWindow` and, if Windows refuses, briefly attaches to the foreground window's thread input and retries (the usual workaround; which path is needed is unverified), and the dock logs whether it got the foreground. `FloatingPanel` gained `Activate`, `StartInputTimer`, and `StopInputTimer`. `NativeMethods.txt` gained `AttachThreadInput`, `GetCaretBlinkTime`, `GetForegroundWindow`, `GetWindowThreadProcessId`, `DWRITE_HIT_TEST_METRICS`, `WM_ACTIVATE`.
- The dock (`Dock.cs` rewritten): the input window is now created at the start of a summon or a recovery (not at rest) as an activating window and given the keyboard immediately, so Escape works while the animation runs; during the animation it captures clicks in the dock's final rectangle. `DockContent` now owns the field, focus, selection, and caret state and reports changes through callbacks (invalidate a rectangle, dismiss, start or stop the caret timer), replacing the button-result plumbing. Field: click places the caret, drag selects (pointer captured), Ctrl+A selects all; text, selection rectangles, and caret come from one cached layout and are clipped to the field; the border lights up while focused; the selection is dimmer when unfocused. The caret blinks at the system's caret blink time on a timer that exists only while the field has focus (no timer, no wakeups otherwise; a blink time of "never" keeps the caret solid; the timer dies with the input window). Dock-level key: `N` adds an item, and does nothing while the field has focus, which demonstrates the supersede rule. Deactivation (another window activated) dismisses the dock and returns focus to whatever Windows activates next.
- Validation: `dotnet build` passes and 191 unit tests pass. The agent has not run any window. Awaiting the user's manual check, with the hotkey path used so far (the keyboard hook fallback): (1) after Win+Space the log says the dock activated, or says Windows refused (and clicking the dock then gives it the keyboard); (2) Escape dismisses the dock; clicking another window dismisses it; (3) N adds an item; (4) clicking the field focuses it (border, solid then blinking caret), clicking in the text places the caret between characters (also inside the Japanese text), dragging selects with a highlight (also dragging out to the left and right of the field, and backwards), Ctrl+A selects all; (5) with the field focused, Escape leaves the field and the dock stays, a second Escape dismisses it, and N does nothing; (6) clicking elsewhere in the dock blurs the field; (7) dismissing while the field is focused and summoning again gives a clean, unfocused field; (8) no caret timer activity when the field is not focused (CPU idle); (9) the Start menu still stays closed after Win+Space in hook mode (the hook lets a swallowed chord's Windows-key release through); (10) summoning with the toggle while the dock is already summoned still dismisses it.
- Not done: typing, arrow keys, Home/End, the clipboard, word selection by double click, an I-beam cursor over the field, scrolling when the text is wider than the field, undo and redo, multi-line, IME (to be costed first), accessibility, and keyboard navigation of the items.
- Next small step: slice 2 of editing, typing (the buffer, character input, backspace and delete, grapheme-aware arrows, Home and End, Shift selection, the clipboard), after this check.

### Handoff record: stage 5 slice 1, DirectWrite text and a measured button label (user-verified; committed)

- Manual check: the user ran it and sent a screenshot at 144% DPI, on a monitor left of and below the primary (the dock's rectangle had X = -1600, Y = 1712, so placement on negative-coordinate monitors is incidentally confirmed), and reported that the text all looks good. The screenshot shows the label "Add item" centered in a button sized for it; the long title ending in an ellipsis inside its tile; Japanese; Arabic reading right to left next to Latin (the paragraph direction stays left to right, so the Arabic run sits at the left of the line, which is expected); Greek and Cyrillic trimmed with an ellipsis; and the wrapping paragraph wrapped and cut off cleanly at the bottom of its tile. Console: layout cache of 7 layouts with 545 to 565 hits and 7 misses over three summons and dismissals, no evictions (the cache survives dismissals, so later summons make no new layouts).
- Gap found while reviewing: the emoji were not visible, because the ellipsis trimmed that label before them, so color emoji were not tested. The label was reordered to put the emoji first (`🙂🎉 Ελληνικά, Кириллица`); not yet seen by the user.

- New `Text.cs` (pure, 9 tests; 163 tests pass): `TextStyle` (family, size in logical units, weight), `TextSize`, `ITextMeasurer` (measure a single unwrapped line without knowing the renderer), `LruCache<TKey,TValue>` (least-recently-used with an eviction callback and hit/miss/eviction counts), and `ButtonMetrics.Width` (label width plus padding, rounded up, never below a minimum). `DockContentLayout.Button` takes the button width as a parameter.
- New `TextService.cs` (native; implements `ITextMeasurer`): DirectWrite shared factory through CsWin32 (`IDWriteFactory`, `IDWriteTextFormat`, `IDWriteTextLayout`); text formats cached per style; laid-out text cached by (text, style, max width, max height, wrap, ellipsis) in a 256-entry LRU that releases evicted layouts. `Measure` and `DrawLine` use the same cached layout (unconstrained, no wrapping), so a box sized from a measurement fits exactly what is drawn. `DrawInBox` draws inside a box and clips to it (`D2D1_DRAW_TEXT_OPTIONS_CLIP`): without wrapping it is one line trimmed with an ellipsis (`SetTrimming` with the ellipsis sign, character granularity); with wrapping it breaks into lines and what does not fit vertically is clipped. Color glyphs are enabled (`ENABLE_COLOR_FONT`). Text uses greyscale anti-aliasing explicitly (`SetTextAntialiasMode`), because the surfaces are premultiplied alpha. `CacheReport()` prints layouts, hits, misses, and evictions; the dock prints it on each dismissal. Created per dock run and disposed with it. A brush is still created per draw call (not cached yet).
- The dock: the button now shows the label "Add item" (Segoe UI 14, semibold) instead of the plus sign, is sized from the measured label (20 units of padding each side, minimum 96), and the label is centered using that same measurement. The placeholder tiles carry labels chosen to exercise the text path: a short word; a title too long for the tile (ellipsis); Japanese; Arabic mixed with Latin (right to left); Greek and Cyrillic with color emoji; and a wrapping paragraph that is clipped at the bottom of its tile. Header redraws (hover, press, dots) replay all of this clipped, so the layout cache is exercised on every frame while dots animate.
- Validation: `dotnet build` passes and 163 unit tests pass. The agent has not run the window. Awaiting the user's manual check: the label is crisp, centered, and the button looks right at the monitor's DPI; the long title ends in an ellipsis and does not spill out of its tile; the wrapping paragraph wraps and is cut off cleanly at the tile's bottom; Japanese, Arabic (reading right to left), Greek, Cyrillic, and the color emoji all render (no empty boxes, no emoji in black and white); text stays sharp during hover/press redraws; no visible slowdown while dots animate (the dots' frame statistics should still be small); and the cache report on dismissal shows mostly hits.
- Known limits, as planned: no editing, hit-testing, per-range formatting, wrapping measurement, or font choice beyond a family name; fonts missing from the machine fall back silently; text on a scaled visual is a stretched bitmap during animations.
- Next small step: depends on the check; then text selection and a single-line editable field, in the staged order from the renderer decision.

### Handoff record: stage 4 addendum, dots bud from the previous dot (user-verified; committed)

- Manual check: the user reported that the first dot animates (it pops in; it cannot bud because there is no previous dot, as designed), every later dot animates "phenomenally" (budding out of the previous one), rapid clicks chain, there is no flicker or tearing, and CPU use peaked at 0.3% and then settled to idle. Console output from a run of 26 rapid activations: 202 frames; redraw CPU time per frame averaged 0.43 ms with a longest of 1.00 ms (record and submit time, not GPU time); longest gap between frames 21.4 ms (about 1.3 frames at 60 Hz, over a run of many overlapping clicks). Reading: the per-frame redraw of a dirty rectangle with the whole content replayed clipped costs about 2.6% of a 16.7 ms frame at this content size, so animating non-visual elements by redrawing is viable here; the cost scales with the number of shapes submitted, so culling shapes outside the dirty rectangle is the first optimization if content grows. Dots stop being added at 24 (the cap), so activations beyond that add no dot (the log still counts them).

- Request: animate each new header dot coming out of the previous one like a cloning cell, as a test of animating elements that are not their own visuals (the dock draws everything into one surface).
- Approach: per-frame partial redraw. `DotStrip.cs` (pure, 14 tests; 154 tests pass) gives each dot's shape as a function of time. A new dot buds from where the previous dot is at that moment: its right edge stretches toward its slot while its left edge lags (so a capsule stretches out of the previous dot, never narrower than a dot), the height pinches to as little as 70% at the neck, then it separates and settles over 0.4 s. The first dot has nothing to bud from, so it pops in from its slot's center with a small overshoot. Dots added in quick succession follow the previous dot's live shape. Dots are now capsules (fully rounded). The dots' rectangle (all slots plus 8 logical units of margin, over the header's height) is redrawn through `FloatingPanel.Redraw` every frame, and frames are produced only while a dot is moving, plus one final frame for the settled state. `DockController.IsAnimating` and `Tick` now drive both the panel animation and the dots; the dots keep moving during a dismissal, and are settled when the dock is next laid out.
- The console reports, when the dots settle: frames, average and longest redraw CPU time per frame (record and submit time, not GPU time), and the longest gap between frames. This is the evidence for the per-frame redraw strategy; the alternative from the stage 3 notes (promoting an element to a temporary visual) is not built.
- Validation: `dotnet build` passes and 154 unit tests pass. The agent has not run the window. Awaiting the user's manual check: does each new dot visibly stretch out of the previous one and separate (and the first pop in); do rapid clicks chain smoothly; any flicker, tearing, or visible seams at the redraw rectangle's edges (especially near the dock's rounded top-left corner); the printed frame times; and idle CPU after the dots settle.
- Not done: culling draw calls outside the dirty rectangle (the whole content is still submitted, clipped), a metaball-style smooth neck (it is two shapes overlapping), and removing dots.

### Handoff record: stage 4, first interactive element (user-verified; not committed)

- The dock now has a header strip with one button (right-aligned, 128x36 logical units, plus sign) above the placeholder tiles. Run `dotnet run -- dock`, press Win+Space (or the fallback hook), then try the button.
- Pure code with tests (140 tests pass): `ButtonModel.cs` (`ButtonModel`: hover, press, release, capture lost; the caller hit-tests and passes `inside`. A press starts only inside the button. While held it looks pressed only while the pointer is over it, and dragging out shows Normal while staying armed. Releasing over it activates it; releasing elsewhere or losing capture cancels, so it cannot stay stuck pressed. A press that starts on the background never activates the button even if released over it. `ButtonResult` reports Changed (needs redraw), Activated, and CaptureWanted) and `DockContentLayout` (header and button rectangles in pixels at any DPI). Hit-testing reuses `HitTesting.Contains`.
- Native: `InputRegion` gained `PointerMoved`, `ButtonDown` (return true to capture), `ButtonUp`, and `CaptureLost`; the input window procedure decodes signed client coordinates, calls `SetCapture` when asked, and on `WM_LBUTTONUP` reports the release before calling `ReleaseCapture` (otherwise the resulting capture-changed message would cancel the press before it could activate). `FloatingPanel.CreateInput(title, region)` and `FloatingPanel.Redraw(dirtyRect)` (replays the draw callback clipped to the rectangle and commits) were added. The input window is exactly the dock's rectangle, so its client coordinates are the dock's pixels. `NativeMethods.txt` gained `GetCapture`, `ReleaseCapture`, `SetCapture`, `WM_CAPTURECHANGED`, `WM_LBUTTONUP`.
- Redraw policy: only when the button's appearance changes, and only the button's rectangle (plus 2 pixels) or, after an activation, the header strip (which shows one dot per activation, up to 24, because there is no text yet). No timers or frames are involved for hover and press. The draw callback still submits every draw call, clipped to the dirty rectangle; culling by the dirty rectangle is a later optimization. The dock content (`DockContent` in `Dock.cs`) holds the state the drawing reads.
- Console output: each release (activated or not), and capture loss, is logged.
- Validation: `dotnet build` passes and 140 unit tests pass. Manual check: the user ran the checklist (hover, press, release activation, drag off and release elsewhere, drag off and back, background press, dismiss while held, flicker, idle) and reported all positive, with no noticeable CPU use. Individual results were not itemized.
- Not done: rounded-corner hit-testing (the button hit area is its rectangle), cursor changes, keyboard activation and focus (the dock is non-activating), pressed-state animation, double-click, and right button.
- Next small step: stage 5, text (DirectWrite) behind a measurement service, starting with a label on the button.

### Handoff record: stage 2 slice 2d, dock summoned by Win+Space (user-verified; committed)

- Manual check: the user ran it with their other program holding Win+Space. The dock fell back to the keyboard hook, the hook summons and dismisses the dock, the tray icon works, and `dotnet run -- statusbar` is unchanged after the refactor. The user accepted the spike. Not individually reported: the dock's size and position, click capture and pass-through, whether the Start menu stayed closed and the input-language switch stayed quiet in hook mode, and whether the other program stopped receiving the key.

- Run with `dotnet run -- dock`. Win+Space (a global hotkey via `RegisterHotKey`, `MOD_WIN | MOD_NOREPEAT`, `VK_SPACE`) shows the dock on the monitor under the cursor, rising in from below with the summon animation (a negative travel of -60 mirrors the bar's drop); pressing it again dismisses it. Toggling during a dismissal recovers the dock (glides back from the last frame); toggling during a summon is remembered and applied when it finishes (twice cancels). The dock has its own tray icon with Close. The key combination is two constants in `Dock.cs`.
- Win+Space is the Windows input-language switcher, and the user also has another program of their own that uses it, so `RegisterHotKey` can fail with error 1409 (confirmed on the user's first run). Windows has no API that says who owns a combination; the failure is only error 1409.
- Hotkey fallback (implemented, awaiting the user's check; decided with the user for this test app): if `RegisterHotKey` fails with 1409 the dock logs why and falls back to a low-level keyboard hook (`KeyboardHookHotKey.cs`, `WH_KEYBOARD_LL`), which sees key presses before hotkey registrations and so takes the combination over from whatever owns it for as long as the dock runs. Pure logic is `HotKeyChord.cs` (`ChordTracker`: swallows the trigger key's press, auto-repeat and release only when exactly the required modifiers are held; modifier keys are never swallowed; reports a single trigger per press; asks for the Start menu to be masked when the chord includes the Windows key) with 12 tests. Native details: the hook procedure compares and returns, reads modifier state with `GetAsyncKeyState` only for the trigger key, ignores injected input, and posts the real work to a hidden window to run on the UI thread (the hook has a time limit); for Win chords it injects a press and release of the unassigned key `VK_E8` so releasing the Windows key does not open the Start menu (the AutoHotkey technique; unverified here). Known limits: the hook does not see keys typed into elevated windows unless the program is elevated; it runs for every key press system-wide while installed; two programs hooking the same key fight by install order (the later hook runs first); antivirus tools may flag keyboard hooks; modifier state is read at the trigger press, so a modifier held before the hook started is handled.
- Decision for the real application (the separate project): prefer `RegisterHotKey`; provide a system setting to use the keyboard hook instead, and warn the user that the combination was already in use by something else (without naming it, since Windows cannot say).
- Unverified: whether releasing the Windows key after the hotkey opens the Start menu in hook mode.
- Size: the "Large" preset is 2/3 of the monitor's work-area width and 2/5 of its work-area height (the user said monitor size; the work area keeps it clear of a taskbar and the numbers differ only by the taskbar), centered horizontally, lifted 12 logical units off the bottom of the work area, with a 20-unit corner radius and a larger shadow (sigma 12, margin 36, offset 6, 50%). New pure code `DockLayout.cs` (`DockPreset`, `DockPlacement.Bottom` reusing `BarLayout`, `DockVisibilityModel` with `DockCommand`) with `DockTests.cs`. Content is placeholder tiles (a grid of rounded rectangles) on a translucent panel; no text yet. Like the bar the dock is non-activating, so it takes no keyboard focus; it is closed by the hotkey toggle or the tray icon, and does not dismiss on an outside click (not requested).
- Refactor (the bar's behavior is meant to be unchanged): the pieces shared by the bar and dock moved into `FloatingWindows.cs` (window classes, visual and input windows, the click-through restyling, the message loop with frame mode only while animating, and callback failure reporting), `FloatingPanel.cs` (`FloatingPanel`: the visual tree, shadow, animation presentation and input window for one rounded panel; `PanelStyle`; `PanelAnimator`, which runs summon, dismiss and recover from elapsed time and commits the hidden first frame before showing), and `GlobalHotKey.cs`. `StatusBar.cs` was reduced to its controller and drawing. `NativeMethods.txt` gained `RegisterHotKey`, `UnregisterHotKey`, `HOT_KEY_MODIFIERS`, `WM_HOTKEY`.
- Validation: `dotnet build` passes and 123 unit tests pass. The agent has not run any window. Awaiting the user's manual check: (dock) the hotkey registers with `RegisterHotKey`, or the log says it fell back to the keyboard hook and the hook then summons the dock with Win+Space (and the Start menu does not open on release, and the input-language switch does not fire); the dock appears on the cursor's monitor at the right size and position with the rise-in animation; pressing again dismisses it and pressing mid-dismissal recovers it; clicks on the dock are captured and clicks on its shadow pass through; no focus stealing; tray icon and Close; and (regression) `dotnet run -- statusbar` still behaves as before the refactor: hover-summon, dismissal, interruption, no flash.
- Next small step: depends on the hotkey result; then the taskbar/Alt+Tab setting and display/DPI change handling.

### Handoff record: stage 2 slice 2c, hover-summon (user-accepted as the baseline; committed)

- Scope decision (user): the status bar is a test of the bar visual composition concept, to be remade in a separate project. It is accepted as a baseline once it shows the concept well. Per-summon window creation is a higher-level choice that could easily become show/hide of a persistent window, so persistent windows, outgoing-bar "ghosts", and a summon-latency timing line are deferred, not needed here. The interruption amendment and the commit-before-show fix below were accepted by the user without an explicit item-by-item check report; the user later re-checked quick monitor switches after the commit-before-show fix and reported no flash: the previous bar dismisses and the new monitor gets a fresh summon animation.

- Manual check (first version): the user reported the bar starts hidden, animates its summon when the cursor reaches the top edge, and summons on another monitor when the cursor goes there. Reported problem: hovering another monitor during the dismiss animation did not stop the dismissal before summoning. Clicking the bar does not focus anything (nothing focusable), so Ctrl+C in the terminal does not close it while the bar has focus; the user says that is fine because the tray icon is the way to close. CPU use was too low to see a change in the hidden or visible states (not a measurement, only that no load was visible).
- Amendment for interruption (implemented, awaiting the user's manual check): `BarVisibilityModel` now interrupts a dismissal. Re-entering the same monitor's hot zone issues `Recover`: the bar glides from the last frame shown back to rest (`Transitions.Recover` with `Presentation.Lerp`, 0.2 s, eased, so there is no jump), and finishing counts as a finished summon. Entering another monitor's hot zone issues `DiscardBar` then `Summon`: the old bar is removed at once and the new one summons. A summon is still not interrupted, but a hot zone on another monitor entered during one now moves the bar when the summon finishes (previously the bar would stay stuck on the first monitor). `BarController` tracks the animation kind and the last presentation. 97 unit tests pass (new tests for recover, discard, move-after-summon, and `Recover`/`Lerp` math); the model's earlier tests that asserted "never interrupt" were replaced. Build passes; the agent has not run it. Please check: hover the same monitor's edge mid-dismissal (it should glide back, not restart), and the other monitor's edge mid-dismissal (the old bar should vanish immediately and the new one summon).

- Flash on quick monitor switches (user report): analysis from the code, not observed. Windows are created and destroyed per summon (not moved). Suspects, most likely first: (1) `StartSummon` set the invisible first frame but did not `Commit` before `Show`, so the bar could appear at rest until the first tick; fixed by committing before showing (build passes; awaiting the user's check); (2) the old bar is destroyed instantly when another monitor is entered mid-dismissal (an abrupt pop); (3) the window is shown before being made layered and click-through. If a flash remains, the next step is to let outgoing bars finish their dismissal as independent "ghosts" while the new one summons (one logical bar in the model, the controller owning several visual instances, only the active one interactive), and only then consider persistent per-monitor bar windows.

### Original record for this slice

- The status bar is now hidden until the cursor touches the top edge of a monitor, and is dismissed about half a second after the cursor leaves it, using the agreed defaults (one bar, on whichever monitor's edge is hovered).
- New pure code with tests (90 pass): `BarVisibility.cs` (`BarVisibilityModel`, a state machine Hidden/Summoning/Visible/Dismissing. Events: hot zone entered/left per monitor, bar entered/left, dismiss timer elapsed, transition finished. Returns commands: Summon on a monitor, BeginDismiss, ArmDismissTimer, CancelDismissTimer. Transitions are never interrupted: an event during a summon or dismiss is remembered and acted on when it finishes, e.g. re-entering during a dismissal summons again, and hovering another monitor dismisses the bar and then summons it there. The model forgets the cursor-over-bar state when the bar is removed, because a destroyed window sends no leave message) and `BarPlacement.TopEdgeZone` (a 2-unit strip on a monitor's full bounds, at least 1 pixel).
- `StatusBar.cs` was rewritten around a `BarController`: one invisible, non-activating, topmost hot-zone window per monitor (from the new `Monitors.All()` using `EnumDisplayMonitors`) reports hover with `TrackMouseEvent`; the bar (`BarWindow`) is created on a summon and destroyed after a dismissal. Summon and dismiss reuse the spike's `Transitions` with a 50-unit travel; the group visual carries the animated offset and scale about the bar's center, the bar and shadow visuals each carry their own opacity (an effect group on a parent applying to its children was not verified, so it is not relied on). The first (invisible) frame is applied before the window is shown. The bar's input window is created only at rest (after the summon) and destroyed when a dismissal starts. The dismiss delay is a one-shot `SetTimer` with a callback, started on leave and cancelled on re-enter (no polling). Frames are produced only while animating (the spike's `PeekMessage`/`DwmFlush` loop, otherwise blocking `GetMessage`). Closing: the tray icon's Close calls `PostQuitMessage`; Ctrl+C posts `WM_QUIT` to the UI thread with `PostThreadMessage`. Shutdown disposes the tray icon, then the controller (timer, bar, hot zones), then the devices. The earlier `plain` diagnostic option was removed.
- `NativeMethods.txt` gained `EnumDisplayMonitors`, `GetCurrentThreadId`, `PostThreadMessage`.
- Known limitations: monitors are enumerated once at startup (no hot-plug or DPI-change handling); the input window is the resting rectangle only; a summon with the cursor already resting over the bar's area is not specially handled; the window is only the bar plus its shadow margin, so the 50-unit drop is clipped to the window and reads as a slide from above; the 2-pixel hot zone blocks clicks on the top 2 pixels of apps beneath it (accepted); fullscreen apps and a taskbar at the top were not considered.
- Validation: `dotnet build` passes and 90 unit tests pass. The agent has not run the window. Awaiting the user's manual check: the bar is hidden at startup; touching the top edge summons it with the animation on that monitor; moving onto the bar keeps it; leaving dismisses it after about half a second; re-entering during the dismissal brings it back; moving to another monitor's top edge moves the bar there; no activation or focus stealing; clicks on the bar are captured and clicks on the shadow pass through; idle CPU is quiet while hidden and while visible; tray Close and Ctrl+C both exit cleanly with no leftover windows or ghost icon.
- Next small step: the dock window with its own tray icon.

### Handoff record: stage 2 slice 2b, tray icon with Close (user-verified, committed)

- New `TrayIcon.cs`: a notification-area icon with a right-click menu containing one command, Close. It owns its own hidden, never-shown window (not the bar's windows, which are non-activating and click-through), which receives the shell's callback message (`WM_APP + 1`; the low word of lParam is the mouse message). Right-click (`WM_RBUTTONUP` or `WM_CONTEXTMENU`) shows the menu at the cursor with `TrackPopupMenuEx` (`SetForegroundWindow` first so the menu dismisses on an outside click, and `WM_NULL` afterwards, as documented for tray menus); Close calls the supplied action, which for the status bar is `RequestClose` (posts `WM_CLOSE` to the visual window, so shutdown is the same clean path as Ctrl+C). The icon is added with `Shell_NotifyIcon(NIM_ADD)`, removed on dispose (`NIM_DELETE`), and added again if Explorer restarts (the registered `TaskbarCreated` message). Window lookup uses a handle-to-instance map so the dock can have its own icon. Managed exceptions in the callback are reported to the console and never escape it. The icon is the system's generic application icon for now. `Ctrl+C` still closes the bar.
- `StatusBar.Run` creates the tray icon after the bar (so it is removed first on shutdown). `NativeMethods.txt` gained `AppendMenu`, `CreatePopupMenu`, `DestroyMenu`, `LoadIcon`, `RegisterWindowMessage`, `SetForegroundWindow`, `Shell_NotifyIcon`, `TrackPopupMenuEx`, `IDI_APPLICATION`, `TRACK_POPUP_MENU_FLAGS`, `WM_APP`, `WM_CONTEXTMENU`, `WM_NULL`, `WM_RBUTTONUP`.
- Project change: `Shell_NotifyIcon`'s structure layout depends on the CPU architecture, so CsWin32 refuses to generate it for AnyCPU. `ScratchGround.csproj` now sets `<CsWin32PlatformTarget>x64</CsWin32PlatformTarget>`; the project is still AnyCPU, but only x64 layouts are generated. Limitation: running as 32-bit or ARM64 would use the wrong structure sizes for the shell call.
- Validation: `dotnet build` passes and 69 unit tests pass (no pure logic was added). The agent has not run the window. Manual check: the user ran it and reported everything was correct (icon in the tray, Close menu, clean exit, no ghost icon, Ctrl+C). Not tested: Explorer restart re-adding the icon.
- Next small step: hover-summon, with the decisions recorded below.

### Handoff record: stage 2 slice 2a, status bar window (appears and works; committed)

- Run with `dotnet run -- statusbar` (`Program.cs` branches on the argument). A floating bar along the top of the work area of the monitor under the cursor: 32 logical units tall, 12 of padding left and right, a 6 top margin, rounded (12) and translucent with placeholder pills, and a soft shadow (sigma 6, margin 18, offset 3, 45% opacity). No text yet.
- Two windows: a click-through visual window (`WS_EX_NOREDIRECTIONBITMAP | TOOLWINDOW | NOACTIVATE | TOPMOST | LAYERED | TRANSPARENT`, the bar plus a 21-unit shadow margin) and an invisible, non-activating input window exactly the bar's rectangle, limited to its rounded shape with `SetWindowRgn`, which captures clicks on the bar and reports hover (`TrackMouseEvent`) with no polling and no timer. Clicks on the shadow margin pass through to the apps beneath. Closing: `Ctrl+C` in the terminal posts `WM_CLOSE` to the visual window (thread-safe), which destroys both windows and quits cleanly; the tray icon is the next slice.
- New pure code, with tests (69 tests pass): `BarLayout.cs` (`BarPreset`, `BarLayout` with the visible bar and window rectangles and `VisualInWindow`, `BarPlacement.Top`; `PixelRect.Inflate` added in `Placement.cs`), and `Shadow.cs` (`ShadowStyle` with pixel margin, reach, border and tile size, and `NineSlice.Compute`). The nine-slice border is now the margin plus a reach of two sigma or the corner radius, whichever is larger (the spike used a fixed two margins), because a 32-unit bar is too thin for a 30-unit border; the shadow surface must be at least twice the border in each direction.
- New native code extracted from the spike's proven pieces: `ComOwner.cs` (release COM objects in reverse), `GraphicsDevices.cs` (the shared Direct3D, Direct2D and DirectComposition device chain, `DrawIntoSurface` with the DPI/offset/clip rules, `FillRoundedRectangle`, and `DrawShadow` with a cached nine-slice tile per DPI and style), and `StatusBar.cs` (class registration, the two window procedures, `BarWindow`). Shared devices: the dock is expected to reuse `GraphicsDevices`. `NativeMethods.txt` gained `PostMessage`.
- Validation: `dotnet build` passes and 69 unit tests pass. The agent has not run the window. Awaiting the user's manual check, with the cursor on the target monitor: placement and size (inset from the sides and top, rounded, translucent, shadow not cut off at the window edges at 150% DPI); absent from the taskbar and Alt+Tab; always on top; clicking the bar does not take focus (type in another app, click the bar, keep typing); a click on the bar does not reach the app beneath (the console prints it); a click on the shadow margin or just above the bar does reach the app beneath; hover prints as the cursor crosses the bar's rounded edge; `Ctrl+C` closes both windows and the process exits; idle behavior (no timer, so no wakeups); and which monitor it picks when the cursor is on a second monitor.
- Known limitations: placement is computed once at startup (no `WM_DPICHANGED` or display-change handling); no tray icon yet; no taskbar/Alt+Tab setting; no device-loss recovery; single-instance window lookup (a second bar needs a handle map); the window's top extends above the monitor by the shadow margin minus the top margin, which is invisible.
- First manual run: the user reported that no status bar appeared (also not when moving the mouse to the top edge). Cause not yet confirmed. Suspected: the visual window was created already layered and click-through, whereas the spike proved the order of building the composition tree and showing the window first and applying those styles afterwards. Changed to the spike's order (`MakeClickThrough` runs after `Show`), added a startup printout of whether each window is visible and its actual rectangle, and added `dotnet run -- statusbar plain`, which skips the layered, click-through styling for diagnosis only. Result of the next run: the bar appears on the monitor where it was started, so applying the layered, click-through styles after the window is shown fixes it (the original cause is now consistent with the creation order, though the `plain` variant was not needed). The user's other checks (taskbar and Alt+Tab, focus, click blocking and pass-through, hover output, Ctrl+C, DPI) were not reported individually. Observation: moving the cursor to another monitor does not move the bar or create another one; placement is computed once at startup by design, and the user expected either following or summoning, which is a feature to design (see the questions in the next bullet).
- Decisions for cursor-driven behavior (the user accepted these defaults): the bar is normally hidden and summoned by hovering the top edge of a monitor; there is one bar that appears on whichever monitor's top edge is hovered (the current-cursor-monitor behavior); it is dismissed when the cursor leaves the bar, after a short delay of about half a second (a one-shot timer started on mouse-leave, so there is still no polling); the hot zone is an invisible, non-activating input window about 2 pixels tall along the top edge of each monitor, which blocks clicks on those pixels of the apps beneath it (event-driven, no idle cost). The summon and dismiss animations from the spike (`Transitions.Summon` and `Dismiss`) are reusable. Order: tray icon with Close first, then hover-summon.
- Next small step: slice 3b, the tray icon with Close, and the hover-summon slice once the questions above are answered.

### Handoff record: stage 3 slice 3g addendum, input window mode (user-verified, committed)

- Added a sixth input mode, `InputWindow` (`I` cycles to it): the spike window becomes fully click-through (`WS_EX_LAYERED | WS_EX_TRANSPARENT`, set once, no timer) and topmost, and a separate empty input window is created over the same rectangle with `WS_EX_NOREDIRECTIONBITMAP | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST`. The input window has no composition target, so it shows nothing; `SetWindowRgn` limits it to exactly the panel's rounded rectangle (no pad). Its own window procedure (`InputWndProc`) returns `HTCLIENT` from `WM_NCHITTEST`, reports hover with `TrackMouseEvent(TME_LEAVE)` (`WM_MOUSEMOVE` first entry and `WM_MOUSELEAVE`), and reports clicks with the zone from `Classify`. `ApplyWindowRegion` now takes a target window and pad. Leaving the mode destroys the input window and restores the style and topmost state. In this mode the spike window cannot be clicked or dragged; Alt+Tab back to press keys.
- Purpose: test the approach that lets the bar block clicks on its body, pass clicks through the shadow margin, and report hover, all without polling.
- Validation: `dotnet build` passes. The agent has not run the window. Manual check: the user ran it with another app behind the margin and reported that it worked: the two-window design gives click-through over the margin, blocking over the panel, and hover, with no polling timer. Because the input window never activates, clicking it does not give keyboard focus to the spike window, so Escape does not close it; that is the intended non-activating behavior (close from the terminal with Ctrl+C, or Alt+Tab to the spike window). Not individually recorded: focus staying with the app underneath, the exact hover output, flicker, and stacking.
- Next small step: build the status bar on the two-window design.

### Handoff record: stage 3 slice 3g (user-verified, committed)

- Goal: how the window handles input over its transparent margin and how a large window can avoid blocking apps beneath it. Five switchable input modes, cycled with the `I` key (the current mode is printed with a description):
  1. `CaptureAll`: the baseline; the whole window drags and captures every click.
  2. `HitTestTransparent`: `WM_NCHITTEST` returns `HTCAPTION` over the panel (drag), `HTCLIENT` over visible cards (clicks), and `HTTRANSPARENT` over the margin. Documented to pass through only to windows on the same thread, so expected not to reach other apps.
  3. `WindowRegion`: `SetWindowRgn` restricts the window to the panel plus a 2-unit pad, as an aliased round-rect region. Also clips drawing, so cards or shadows past the panel edge should be cut off.
  4. `ClickThroughToggle`: `WS_EX_LAYERED | WS_EX_TRANSPARENT`, with `WS_EX_TRANSPARENT` switched on over the margin and off over the panel and cards by a 30 ms timer that polls the cursor (the window receives no mouse input while transparent). Unknown: whether a layered style is compatible with a `WS_EX_NOREDIRECTIONBITMAP` DirectComposition window (it might show nothing).
  5. `TightWindow`: at rest the window is just the panel's rectangle; the root visual is shifted by the inset so the content does not move on screen. `A` grows the window to the full envelope for the animation and shrinks it afterwards. Unknown: whether resizing the window and committing the offset shows a one-frame jump.
- New pure code `HitTesting.cs` (`HitTarget`, `Contains` with left/top inclusive and right/bottom exclusive, `Test` returning the topmost target, `ScaledAboutCenter`) with `HitTestingTests.cs` (13 tests including negative coordinates). `dotnet test ScratchGround.Tests` passes 47/47.
- Hit-testing follows the visible geometry: `Layer.CurrentBounds()` returns the resting offset plus the animated offset, scaled about the center by the resting and animated scale, and `Layer.IsVisible` is false once a card is effectively faded out. `Scene.Classify` tests visible cards (topmost first, following `Z`), then the panel, then the margin. Clicks on cards (the only client areas) print the zone to the console. Hit regions are plain rectangles; rounded corners and rotated transforms are not accounted for. The panel and card rectangles are the interactive area; shadows are not.
- `WM_NCHITTEST` screen coordinates and `WM_LBUTTONDOWN` client coordinates are decoded as signed 16-bit values. Window geometry comes from `GetWindowRect` each time, so dragging the window does not leave stale coordinates. `NativeMethods.txt` gained `CreateRoundRectRgn`, `DeleteObject`, `GetWindowLong`, `GetWindowRect`, `KillTimer`, `SetLayeredWindowAttributes`, `SetTimer`, `SetWindowLong`, `SetWindowPos`, `SetWindowRgn`, `HTCLIENT`, `LAYERED_WINDOW_ATTRIBUTES_FLAGS`, `SET_WINDOW_POS_FLAGS`, `WINDOW_LONG_PTR_INDEX`, `WM_LBUTTONDOWN`, `WM_TIMER`. (`GetWindowLongPtr`/`SetWindowLongPtr` are not generated for this target; the extended style fits in 32 bits so the `Long` forms are used.)
- Validation: `dotnet build` passes and 47 unit tests pass. The agent has not run the window. Manual check: the user ran all five modes with another app behind the margin and reported that every expectation was met, and that the layered window (mode 4) works: the window keeps its layered look and click-through is precise to what is shown. No visual issues, flicker, hit-test errors, or movement were seen in any mode. Taken from that report and the expectations above: `HTTRANSPARENT` does not pass clicks to other apps; `SetWindowRgn` clips drawing to the region; `WS_EX_LAYERED | WS_EX_TRANSPARENT` toggling is compatible with a `WS_EX_NOREDIRECTIONBITMAP` DirectComposition window and gives precise cross-app click-through; the tight window grew and shrank without a visible jump. `Q` squish click test: the user reports that hit-testing follows the visual element (the card's old resting area no longer counts as the card), which is the intended behavior. Not recorded: whether tight-window mode clipped any shadow past the panel edge.
- Design considerations from the results (agent, to settle in the findings): mode 4 polls the cursor every 30 ms for as long as it is active, which conflicts with the idle principle (no wakeups when nothing is happening). A combined design avoids that: a tight window at rest (no margin to block, no polling), growing to the envelope during an animation with the click-through poll running only while animating, and shrinking back afterwards. The catch is shadows: a window tight to the visible shape cannot show a shadow outside it, so for shapes with shadows the rest window must include the shadow margin, and that margin blocks clicks to apps beneath unless click-through polling stays on. Accepting a small blocked margin at rest, or keeping the shadow margin small, are the alternatives.
- Not testable by the agent or likely by the user: negative-coordinate monitors and mixed-DPI monitors (not recorded).
- Next small step: slice 3h (findings write-up), after recording the results.

### Handoff record: stage 3 slice 3f (user-verified, committed)

- Each card now has a shadow as a separate visual behind it. `CreateShadow` makes a shadow visual with its own surface (the card plus a 30-logical-unit transparent margin on every side), its own opacity effect group, and its own scale transform about the card's center (expressed in the shadow's coordinates, so the shadow's offset scales with the card). The shadow is shifted 8 logical units down, uses sigma 10 and 50% black, and is grouped with the card under a group visual that the root orders and offsets, so shadows follow the card's offset, z-order (`Z`), opacity, scale (`Q`), and animation (`A`). `Layer` keeps `Shadow*` state and applies opacity and scale to both visuals.
- Method 1 (blue card): `RenderShadowWithEffect` renders the card's silhouette (opaque black rounded rectangle) into a TARGET bitmap, applies the Direct2D Shadow effect (`CLSID_D2D1Shadow`, blur standard deviation and color set through `SetValue` with raw bytes), and draws the effect output into the shadow surface. Method 2 (orange card): `RenderShadowNineSlice` blurs a small tile once (border two margins wide, around a 2-pixel flat center, because the blur reaches a margin outside and a margin inside the edge) and draws nine stretched regions into the shadow surface. Both cards now use drawn rounding (the clip code remains in `CreateLayer` but nothing uses it; a clipped layer cannot also have a shadow in this spike).
- Refactor: `DrawIntoSurface(surface, width, height, dirtyRect, draw)` is the shared surface draw (DPI, offset, clip, clear); `DrawSurface(layer, dirty)` calls it. New helpers: `CreateTargetBitmap`, `DrawIntoBitmap`, `CreateShadowEffect`, `DrawEffectOutput`.
- Key `X` re-renders both shadows 30 times and prints the CPU time per call (time to record and submit the Direct2D work, not GPU time). `NativeMethods.txt` gained `CLSID_D2D1Shadow`, `D2D1_SHADOW_PROP`, `D2D1_PROPERTY_TYPE`, and `ID2D1Effect`.
- Validation: `dotnet build` passes. The agent has not run the window. Manual check: the user ran it and reported that the shadows work and follow the overlays when they animate, with a screenshot showing both cards with shadows (the orange card overlapping the blue one, the blue card's shadow visible beside it). The console in that screenshot showed a transition line: 19 frames in 290 ms, average 15.3 ms per frame, longest gap 25.3 ms, then idle. `X` timings from the user's console (CPU time to record and submit, not GPU time, over many presses): Shadow effect about 0.2-0.5 ms per call, nine-slice about 0.02-0.08 ms, so nine-slice is roughly 10x cheaper; both are small against a 16.7 ms frame. Neither shadow is re-rendered during an animation (only visual properties change), so the cost matters only when a shadow's size changes. Transitions in the same log that overlapped `X` presses showed a longest frame gap of 34-36 ms versus 17.7 ms for clean runs (average about 16 ms per frame throughout), which is consistent with `X` blocking the UI thread for a frame. Decision (agent recommendation, not yet confirmed by the user): nine-slice is the default shadow for rounded rectangles; the Shadow effect is for arbitrary silhouettes. Not recorded: any visible difference between the two methods, nine-slice seams.
- Unverified assumptions to check: that the effect's blur standard deviation is in DIPs and scales with the DPI (the two shadows should match in extent if so); that `DrawBitmap` with linear interpolation does not leave seams between regions; that the shadow margin (30 units, three sigma) is large enough that the shadow does not look cut off at its surface edge; whether a translucent card (92% alpha) showing the shadow through it looks wrong.
- Next small step: slice 3g (input over transparent margins and visuals outside the window).

### Handoff record: stage 3 slice 3e (user-verified, committed)

- New pure code in `Animation.cs`: `Presentation` (offset X/Y in logical units, scale X/Y about the center, opacity), `Easing` (`OutCubic`, `InCubic`, `OutBack` for overshoot, `OutBounce`), and `Transitions.Summon`/`Dismiss` as pure functions of elapsed seconds. Summon (0.8 s): drops from 90 logical units above with a bounce, fades in over the first 30%, starts squeezed and tall (0.7 x 1.35) and settles through an overshoot to 1 x 1. Dismiss (0.28 s): lifts 36 units, flattens to 0.25 height, widens to 1.15, and fades to 0. Nothing in it depends on how an element is rounded or rendered.
- `AnimationTests.cs` adds 22 tests (easing endpoints and clamping, overshoot and bounce bounds, summon/dismiss start and end states, monotonic opacity, positive scale, negative time). `dotnet test ScratchGround.Tests` passes 34/34.
- `CompositionSpike.cs`: `Layer` now separates resting state (offset, base opacity, base scale) from presentation. `SetPresentation` applies an animated `Presentation` on top of the resting state (offset added, scale multiplied, opacity multiplied), so the resting layout is never modified and the 1/2/Q/arrow keys still work during and after animation. Both cards animate with the same presentation: the blue card (drawn rounding) and the orange card (rounded clip following the scale).
- Frame scheduling: when `Scene.IsAnimating`, the message loop drains messages with `PeekMessage`, calls `Tick()` (computes elapsed time from `Stopwatch`, applies the presentation, `Commit`), then `DwmFlush` to wait for the next composition. When the transition finishes the loop goes back to blocking `GetMessage`, so the app is idle with no frames. `Tick` uses elapsed time, not a frame count, so duration is the same at any refresh rate. If `DwmFlush` fails the loop sleeps 8 ms rather than spinning. Per-transition statistics (frames, average and longest frame gap) are printed to the console.
- Key `A` dismisses the cards, or summons them if hidden. It is ignored while a transition runs; interruption and reversal are a stage 7 question. `NativeMethods.txt` gained `DwmFlush`, `PeekMessage`, `PEEK_MESSAGE_REMOVE_TYPE`, and `WM_QUIT`.
- Validation: `dotnet build` passes and 34 unit tests pass. The agent has not run the window. Manual check: the user ran it and reported that it looks and feels great, that performance never spikes, and that the visual is consistent. Not recorded: the printed frame statistics, idle CPU in Task Manager, and `Q` combined with `A`.
- Design note (agent, from discussion): the compositor does the compositing (surfaces are never redrawn during the animation), but the animation values are computed on the CPU each frame and pushed to visual properties, so this is CPU-driven animation of compositor properties, not compositor-run animation. Elements that live inside a shared surface (for example buttons) should not each get a surface. Candidate approaches: (a) animate by redrawing a dirty rectangle each frame using the same `Presentation` in the draw transform (good for small in-place effects, crisp text, limited to the surface bounds); (b) promote the element to a temporary visual while it animates and demote it afterwards (good for large movement; needs the parent redrawn without it and a z-order plan, since a promoted visual sits above the parent's whole surface). `Presentation` and `Transitions` are reusable for both because they do not depend on how the result is applied.
- Open: `DwmFlush`-paced frames vs `WM_TIMER` or the compositor clock for timing; only translation, scale and opacity are animated here (no rotation); interruption/reversal; hit-testing through the presentation.
- Next small step: slice 3f (shadow as a separate visual).

### Handoff record: stage 3 slice 3d (user-verified, committed)

- Goal: compare drawn rounding with a rounded visual clip, including under non-uniform scale (squish/stretch).
- `CompositionSpike.cs`: the blue card (overlay 1) draws its rounded corners into its surface. The orange card (overlay 2) has a plain rectangle in its surface; a container visual carries an `IDCompositionRectangleClip` with 14 logical units of corner radius, and holds the content visual. Both content visuals have an `IDCompositionScaleTransform` about their center. `Layer` now has an `Outer` visual (the container for the orange card, otherwise the content visual) that the root orders and offsets, plus `Clip`, `Scale`, and `SetScale`. When scale changes, the clip rectangle is set to the scaled bounds, so the clip's radius stays constant while the content stretches. The cards now start side by side (blue left, orange right); arrow keys still move the orange card, `Z` still swaps z-order.
- New key `Q` cycles scale presets on both cards at once: rest, squish (1.25 x 0.55), stretch (0.75 x 1.30). `NativeMethods.txt` gained `IDCompositionRectangleClip` and `IDCompositionScaleTransform`.
- Questions to answer by looking: (1) At rest, which corner edge is smoother (drawn vs clip)? (2) Under squish/stretch, do the blue card's drawn corners become elliptical and the text bar stretch, while the orange card's clipped corners stay circular? (3) Does either look blurry or jagged when scaled? (4) Does moving the orange card over the blue one, and `Z`, still look right with the container/clip? (5) Anything cut off or misaligned when the clip follows the scale?
- Validation: `dotnet build` passes. The agent has not run the window. Manual check: the user ran it, sent screenshots at rest, squish, and stretch, and reported that it behaves as described.
- Decision (user): the bar defaults to drawn rounding that stretches with the content. The rounded clip stays available per layer but is not a priority. Animation primitives are rounding-agnostic (offset, scale, opacity); for clip layers the clip bounds follow the scale (already in `Layer.SetScale`).
- Agent's reading of the screenshots (not confirmed by the user): the clipped orange card's edges look stair-stepped (not anti-aliased) compared with the blue card's smooth drawn edges, and under squish/stretch the blue card's corners distort while the orange card's stay circular. This supports drawn rounding as the default.
- Not tested: clip applied after vs before a transform on the *same* visual (the clip lives on a container so it is unaffected by the child's scale; the clip bounds are updated by us). Whether the clip is anti-aliased is the main thing to observe.
- Next small step: slice 3e (animation driven from our own elapsed-time math: bounce, squish, combined).

### Handoff record: stage 3 slice 3c (committed)

- `CompositionSpike.cs`: `DrawSurface(layer, dirtyRect)` redraws only a rectangle of a layer's surface (a null rectangle redraws everything). `Layer` keeps its surface, pixel size, and draw callback so content can be replayed. The base panel's content depends on state (`tintIndex`, `pillHighlighted`), so a replay can differ from what the surface currently holds.
- Partial update recipe: `BeginDraw` with the dirty RECT (physical pixels, surface coordinates) returns the texture and an offset; the Direct2D transform maps surface point p to texture point `offset + p - dirty.TopLeft`; an axis-aligned clip at the dirty rectangle prevents touching other pixels; `Clear` then replays the draw callback. Observed at 150% DPI on a 960x630 surface: the returned offset equalled the rectangle's own origin (the whole surface texture is returned), but the docs say it need not, so the translation is kept.
- Keys: `H` toggles the blue pill highlight and redraws only the pill's rectangle (plus 6 logical units of margin); `S` changes the panel tint state without redrawing; `R` redraws the whole base surface. Test: `S` (nothing changes), then `H` shows a patch of the new tint around the pill with the rest still on the old tint; `R` repaints everything.
- Bug found and fixed (present since 3a): `ID2D1DeviceContext::SetTarget` does not change the context's DPI, which stays at 96, and the DPI on the bitmap is not used for drawing. Without `SetDpi(dpi, dpi)`, drawing in logical units landed at raw pixel positions: shapes were 1.5x too small at 150%, and partial updates drew outside the update rectangle, where DirectComposition ignores them (so only a full redraw ever showed a change). It was found by bisecting with temporary diagnostic keys (raw-pixel fill, logical-unit fill, staged clip/Clear/replay, a timer-driven slideshow), which are now removed. Lesson: set the Direct2D context DPI every time a target is set; a hands-off sequence is more reliable than manual key presses for visual diagnosis.
- Manual check: the user confirmed partial updates now work and that the surface is larger because the DPI is applied. The 3a/3b size checks at non-100% DPI had been done with the bug present; they now hold at 150% DPI. Not checked: edge quality around the patched pill, resize, device loss (the surface has a fixed size; resizing means a new surface).
- Validation: `dotnet build` passes after the diagnostics were removed. `NativeMethods.txt` is back to the set needed (timer APIs removed).
- Next small step: slice 3d (rounding: drawn rounding vs rounded visual clip).

### Handoff record: stage 3 slice 3b (committed)

- `CompositionSpike.cs` now builds three visuals under an empty root visual, each with its own composition surface: a full-window base panel and two overlapping cards (blue overlay 1, orange overlay 2). Surfaces are drawn once; later changes only touch visual properties. A small `Layer` type holds a visual, its effect group, and its offset. Surface drawing takes a callback, so each layer supplies its own shapes.
- Opacity is set through an `IDCompositionEffectGroup` attached to each visual with `SetEffect` (this interface version has no `SetOpacity` on the visual). Offsets use `SetOffsetX/Y` in physical pixels. Z-order uses `AddVisual(visual, insertAbove, referenceVisual)`.
- Keys in the spike window: `1`/`2` toggle opacity of overlay 1/2, `Z` swaps overlay 2 above/below overlay 1 (remove and re-add), arrow keys move overlay 2. Each change calls `Commit` and redraws no surface.
- Added `IDCompositionEffectGroup` to `NativeMethods.txt`.
- Validation: `dotnet build` passes. The agent has not run the window. Manual check: the user ran it and reported that it works: toggling z-order and opacity works, and overlay 2 can be moved off both other surfaces entirely. Not recorded: whether an overlay is clipped at the window edge, flicker, or DPI behavior.
- Open question to observe: an overlay moved past the window edge is clipped by the window, which sets how much margin shadows and bounce overshoot need.
- Next small step: slice 3c (partial update with `BeginDraw` update rectangle).

### Handoff record: stage 3 slice 3a (committed)

- `PLAN.md` stage 2/3/8 were rewritten for the DirectComposition direction (see stage 3 for the spike slices and decisions).
- Added `CompositionSpike.cs`, run with `dotnet run -- composition` (`Program.cs` branches on the argument after DPI awareness is set). It creates a `WS_EX_NOREDIRECTIONBITMAP` popup window, then a D3D11 (BGRA) device, DXGI device, D2D device and context, and a DirectComposition device, window target, one visual, and one premultiplied-alpha composition surface drawn by Direct2D (a translucent rounded panel inset from the window edge, plus two pills). The window is larger than the panel to leave a transparent margin.
- CsWin32 generated all required interfaces from `NativeMethods.txt` (no Vortice): `D3D11CreateDevice`, `D2D1CreateDevice`, `DCompositionCreateDevice2`, `ID2D1DeviceContext`, `IDCompositionDevice/Target/Visual/Surface`, `IDXGIDevice/Surface`. They are generated as classic marshalled COM interfaces (`ComImport`), so HRESULT failures throw and `Marshal.FinalReleaseComObject` is used for release. `D2D1CreateDevice` takes `D2D1_CREATION_PROPERTIES?` (pass `default` to avoid ambiguity with the pointer overload); `DCompositionCreateDevice2` returns `object` to cast.
- The Direct2D bitmap is created with the monitor DPI, so drawing code uses logical units and the surface is physical pixels. The `BeginDraw` offset is applied as a transform, converted to logical units.
- Exit: Escape or Alt+F4. The whole window is still `HTCAPTION` (draggable); transparent-margin hit-testing is slice 3g.
- Validation: `dotnet build` and `dotnet test ScratchGround.Tests` (12/12) pass. The agent has not run the window. Manual check: the user ran it and confirmed from a screenshot that the surroundings are transparent, the translucent rounded panel composites over the desktop, and the rounded corners and pills are anti-aliased. Not yet confirmed: size at a non-100% DPI monitor and clean exit (Escape/Alt+F4). Observation: the 0.88-alpha panel lets the desktop show through noticeably; adjust alpha as a styling choice.
- Next small step: slice 3b (multiple visuals), after the 3a check.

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
