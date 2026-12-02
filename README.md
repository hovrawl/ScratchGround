# ScratchGround

A Windows-only experiment in building a .NET GUI application from scratch.

The purpose is to learn what sits underneath a conventional UI framework: native windowing, drawing, text, layout, interaction, composition, and animation. This is a collaborative, incremental exploration, not an attempt to build a production UI framework up front.

## Direction

- Own the native Win32 window and its appearance, without stock window chrome.
- Generate Windows API bindings with Microsoft.Windows.CsWin32 rather than handwritten P/Invoke declarations.
- Draw with Direct2D and DirectWrite through CsWin32-generated bindings; Vortice remains a possible later wrapper.
- Explore Clay or a compatible layout implementation after drawing and interaction work.
- Evaluate Windows composition for independently animated visuals.
- Keep layout, drawing, composition, animation, and interaction separate where practical.

No Silk.NET or conventional UI framework is used. Bindings and drawing libraries are welcome: the experiment is about understanding and owning the application behavior, not reimplementing every native API binding.

## Current state

The original bootstrap checkpoint is complete:

- A borderless native window created from C#.
- A blocking Windows message loop.
- Native dragging anywhere inside the window.
- Alt+F4 shutdown.
- Per-monitor-v2 DPI awareness enabled at startup.
- A system-provided background brush; no custom drawing backend yet.

Window roles and the composition spike are proven. The status bar supports hover-summon; the dock supports hotkey-summon, a button with budding dots, DirectWrite text, and two editable text fields. Editing, selection/navigation, visible/custom and hidden/native carets, I-beam cursor, multi-line scrolling, and per-field undo/redo are user-verified. A renderer-neutral tile drawing pilot is implemented but still awaiting visual comparison. The `layout` mode starts with an empty six-slot tile strip: Add buds the next sample tile, Remove reverses the last item's motion, and Reset clears the strip. The `O` toggle animates sample items between their original and reversed slots, while `P` animates tile bounds when spacing changes; the user reports both feel natural. Active tiles are selectable by pointer down with a centered squeeze/rebound push pulse. The selection decoration is being tried as a 1-DIP paint-only outline just outside the presented tile fill; it does not add layout space or enlarge the tile's hit region. Its edge alignment and clipping remain pending desktop comparison in `PLAN.md`. All active animations use the active-only UI-thread loop; Add, Remove, and Reset support keyboard focus and Space/Enter activation.

The root `ScratchGround.slnx` contains sibling projects: the application in `ScratchGround/` and tests in `ScratchGround.Tests/`. Build and test from the root with `dotnet build ScratchGround.slnx` and `dotnet test ScratchGround.slnx`; run a mode with `dotnet run --project ScratchGround -- <mode>`.

The plain test window is still a bootstrap. It has no resize edges, custom controls, layout engine, or animation, and it uses no drawing backend; the spike window demonstrates the drawing, animation, shadow, and input techniques separately. Returning `HTCAPTION` for the entire surface means it cannot yet distinguish interactive content from drag regions. Placement happens once at startup; monitor-change handling is still to come. The status bar and dock are separate runnable experiments with custom drawing and input.

## Requirements

- Windows 10 version 1703 or newer for the current DPI-awareness API; a current Windows 10/11 installation is recommended.
- A .NET SDK capable of targeting `net11.0-windows` (a preview SDK may be required).
- NuGet access for the initial package restore.
- **Windows x64 is the intended application target**, confirmed by the user; other architectures are out of scope. The `layout` mode and native layout tests require an x64 process. `Orcolom.Clay_cs` 0.4.0 supplies `Clay.dll` as a NuGet runtime asset; preserve it when deploying. The project remains AnyCPU in its build configuration; this records the supported target, not a change to publishing settings.

The target framework does not currently declare that Windows minimum explicitly. Platform-compatibility warnings (`CA1416`) are intentionally suppressed project-wide; this does not make newer Windows APIs work on older systems.

## Build and run

From the repository root, restore, build, and test the solution:

```sh
dotnet restore ScratchGround.slnx
dotnet build ScratchGround.slnx
dotnet test ScratchGround.slnx
```

Run the application with an explicit project path. For example, `dotnet run --project ScratchGround -- layout` starts the layout experiment; omit `layout` to start the default window.

To try the status bar, run `dotnet run --project ScratchGround -- statusbar`. It is hidden until you move the cursor to the top edge of a monitor, appears there with an animation, and goes away half a second after the cursor leaves it. It cannot take keyboard focus, so close it from its tray icon (right-click, **Close**). Ctrl+C only works while the terminal itself has focus. Close any running copy first, since a running app locks `ScratchGround.exe` and `dotnet run` cannot rebuild it. The console prints each monitor's hot zone at startup.

To try the dock, run `dotnet run --project ScratchGround -- dock` and press **Win+Space** to show or hide it on the monitor under the cursor (two thirds of the work-area width, two fifths of its height, lifted off the bottom edge). Windows may already own Win+Space (it switches the input language), as may another program; if `RegisterHotKey` fails the dock says so and falls back to a low-level keyboard hook, which takes the combination over while the dock runs. Close it from its tray icon. The dock's header has a button: hover and press change its look, the pointer is captured while it is held, releasing over it adds a dot to the header (each new dot buds out of the previous one like a dividing cell), and pressing then dragging off before releasing cancels it. The console reports the cost of the per-frame redraw when the dots settle. While summoned the dock has the keyboard: Escape (or clicking another window) dismisses it and N adds an item. Clicking one of the two editable text fields (a single line in the header and a scrolling multi-line area) focuses it; the mouse wheel scrolls the multi-line area. Clicking a field: click to place the caret, drag to select, double-click to select a word, triple-click to select the line, Ctrl+A to select all, and Escape leaves the field before it dismisses the dock. The button's label is measured with DirectWrite and the button is sized from it, and the tiles show text in several scripts (Latin, Japanese, Arabic, Greek, Cyrillic, emoji) with trimming and clipping.

To try the new authoring/layout window, run `dotnet run -- layout`. It opens a separate dock-shaped panel on the cursor's monitor. **W** toggles narrow/wide, **L** toggles short/long tile labels and **Add / Add item** on the naturally sized button, **O** reverses the tiles, **P** changes padding/gaps, **B** toggles the button's filled/outline-only appearance, and **Escape** or the tray icon's **Close** exits. Click the panel if it needs keyboard focus. Width changes recreate the native panel; there are no native resize edges. Layout and drawing commands rebuild on these events, not continuously. Short work areas use compact spacing automatically; the trial needs at least 240 × 300 DIPs plus 42-DIP shadow margins on each side and reports an error rather than hiding overflowing content. The header's **Add** button changes fill and inside-border thickness on hover/press and increments the footer's **Clicks** count on release. Press and drag off before releasing to cancel, or drag back onto it before release to activate. Only this element opts into interaction; its label is a noninteractive child. Layout-changing keys and focus/capture loss cancel an in-flight press; the count survives the width/label/order/spacing toggles until exit. Tile labels remain single-line with ellipsis. **R** replaces the tiles with a wrapped paragraph and a label immediately below it. The paragraph defaults to **Grow width** (taking its parent's inner width); **G** cycles **Grow → Fit → Fixed**: Grow fills the parent, Fit prefers the text's natural width up to the available width, and Fixed uses the earlier explicit width. **W** changes available panel width (and the Fixed variant's requested 320/180-DIP width, clamped to the panel), **L** switches short/long text, and **P** changes spacing. DirectWrite-measured height moves the following label. Fit/Grow wrapping currently requires a chain of Fixed/Grow-width columns; row or Fit-width ancestry is explicitly unsupported. All wrapped paragraphs require positive content width after padding. No editing or animation is added.

**Current item-strip controls:** run `dotnet run --project ScratchGround -- layout`; it starts with zero tiles. Add buds the next tile (up to six), Remove reverses the last tile, and Reset clears the strip immediately. Click an active tile to select it with a push pulse and an outside-edge outline; click the background to clear selection. The outline is paint-only and can extend beyond the tile without changing its layout or hit bounds. `O` toggles original/reversed slot order; `P` toggles compact/spacious gaps with retargetable tile-bounds animation. The active sample order remains stable. The footer shows `Items: n`; the earlier layout note's `Clicks` count description is outdated. Tab/Shift+Tab moves through Add, Remove, and Reset; Space activates on release and Enter on press.

To try the DirectComposition spike (a transparent window with an anti-aliased rounded panel, drawn with Direct2D), run `dotnet run --project ScratchGround -- composition`; close it with **Escape** or **Alt+F4**. Extra keys are listed in the console when it starts.

The window opens on the monitor where the cursor is. Drag inside the window to move it. Use **Alt+F4** to close it. A console window is expected while `OutputType` is `Exe`; it keeps startup errors visible during exploration.

Run the tests (pure placement, animation, interaction, text editing, scrolling, and authoring logic, plus native win-x64 Clay layout integration) with:

```sh
dotnet test ScratchGround.slnx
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
| `ScalarTransition.cs` | Reusable pure elapsed-time scalar motion with easing, retargeting, and snap |
| `ElementTranslation.cs` | Pure retargetable scalar translation used by the layout presentation spike |
| `BuddingItems.cs` | Bounded sample item strip with reversible per-item budding progress and presentation geometry |
| `ElementPresentation.cs` | Pure transforms for presented element subtrees, including bounds mapping |
| `ItemReflow.cs` | ID-keyed item bounds transitions applied to arranged tile subtrees |
| `TileSelection.cs` | Stable-ID tile selection, presented-frame hit-testing, and independent push-pulse animation |
| `HitTesting.cs` | Pure rectangle hit-testing and scale-about-center geometry |
| `ButtonModel.cs` | Pure button state machine (hover, press, capture, activation) and the dock content layout |
| `DotStrip.cs` | Pure shapes of the header dots, including the cell-division animation |
| `Text.cs` | Pure text types, a text measurer interface, an LRU cache, and button sizing from a label |
| `TextEditing.cs` | Pure text selection, caret blink, click counting, and dock focus rules |
| `ScrollModel.cs` | Pure vertical scroll position, ensure-visible, and scroll thumb |
| `TextField.cs` | An editable text field (single or multi-line): input, selection, scrolling, and drawing |
| `TextBuffer.cs` | Pure text buffer: grapheme-safe edits, bounded undo/redo, character/word navigation, selection replacement, input normalization |
| `TextNavigation.cs` | Pure geometry for Up/Down movement between displayed rows |
| `Utf16Input.cs` | Assembles supplementary characters from UTF-16 character messages |
| `ClipboardText.cs` | Win32 Unicode clipboard access and memory ownership |
| `WordSelection.cs` | Pure word boundaries for double-click selection (Latin, other scripts, Japanese, emoji) |
| `TextService.cs` | DirectWrite measuring and drawing with cached layouts (ellipsis, wrapping, clipping) |
| `BarLayout.cs` | Pure placement of a bar's visible rectangle and window rectangle |
| `Shadow.cs` | Pure shadow sizes and nine-slice geometry |
| `GraphicsDevices.cs` | Shared Direct3D/Direct2D/DirectComposition devices and drawing helpers |
| `Elements.cs` | Our scoped authoring API, aspect data, fit/grow/fixed sizing requests, and transient descriptions |
| `ClayLayoutAdapter.cs` | Owns a native Clay context/arena; `Arrange` returns managed geometry/identity and drawing commands |
| `ElementFrame.cs` | Managed layout snapshots and rounded, viewport-clipped pointer hit-testing in logical/client-pixel coordinates |
| `LayoutPointerState.cs` | Stable-path pointer capture/routing among application-owned button models |
| `LayoutKeyboardState.cs` | Ordered Tab focus, Space/Enter activation, effective keyboard-press visuals, cancellation, and presented-bounds focus indicator |
| `LayoutExperiment.cs` | `layout` window, sample-strip actions, and `BuildDescription` DSL example; layout, pointer, and presentation experiments |
| `Drawing.cs` | Renderer-neutral colors, logical rectangles, rounded-fill/border/text commands, and the pure tile command generator |
| `BorderGeometry.cs` | Pure inside-border ring geometry; outer/inner contours, radius clamping, and thick-border collapse |
| `D2DDrawingRenderer.cs` | Replays tile and layout-experiment commands through the existing Direct2D/DirectWrite backend |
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
| `ScratchGround.slnx` | Root solution containing the application and test projects |
| `ScratchGround.Tests/` | xUnit pure-logic tests and native win-x64 layout integration tests; no automated GUI tests |
| `ScratchGround/NativeMethods.txt` | Requested CsWin32 APIs and constants |
| `ScratchGround/ScratchGround.csproj` | .NET target, package references, and compiler settings |
| `PLAN.md` | Milestones, acceptance checks, decisions, and thread handoff |
| `AGENTS.md` | Instructions for coding agents collaborating on the project |
| `scratch.md` | Original rendering and architecture goals |

Application source files are under `ScratchGround/`; the file names above are relative to that project unless a root path is shown. CsWin32 generates bindings during the build. Add API names to `ScratchGround/NativeMethods.txt`; do not edit generated files under `obj/`.

## Next checkpoint

**Current tile-selection checkpoint — main appearance user-verified; detailed desktop checks pending:** `TileSelection` stores selection by stable ID and runs independent 0.3-second push pulses: centered squeeze to 0.95, rebound to 1.02, and settle at 1. Repeated clicks restart from the current sampled scale; tile clicks select on pointer down, background clicks clear selection, and button clicks preserve it. The selected tile gets a 2-DIP paint-only rounded border outside the presented fill: its inner edge and corner radius match the fill, while the original element bounds, hit region, and Clay layout measurements remain unchanged. Active nonzero tile roots receive rounded hit regions in the presented frame; the outline follows reflow and budding. Removal/Reset clear obsolete selection, wrapping clears selection, and completed surface dismissal settles pulses while retaining selection. The user reports the push animation and following outline look good, confirms the outside-edge outline does not cause layout reflow, and confirms the 2-DIP thickness looks fine. Detailed repeated-click, clipping, DPI, and desktop input checks remain pending.

**Next target to discuss:** keyboard tile selection: arrow-key navigation among active stable IDs, a distinct focus cue, and Space/Enter to select the focused tile. Keep the small interaction model separate from a general widget or accessibility framework.

**Previous tile-bounds checkpoint — O/P appearance user-verified:** `P` changes spacing and animates each active tile's X/Y/width/height into the new Clay bounds. `ItemReflow` uses four per-ID `ScalarTransition`s and retargets from current presented bounds, so it composes with `O` reordering and remains independent of budding and Add motion. `ElementPresentation.MapSubtreeToBounds` maps tile backgrounds, borders, text boxes, and descendant geometry; text font/style stays constant while rounded geometry and border metrics scale with the bounds. Buttons keep their new resting layout and hit geometry. The user reports both reordering and tile-bound animation work well and feel natural. Detailed mixed-interaction, rapid-reversal, clipping, DPI, and pacing checks remain pending; the GUI was not launched by the agent. `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; `dotnet test ScratchGround.slnx` passed all 941 tests; `git diff --check` passed. Checkpoint commit: `Animate tile bounds as spacing changes`.

**Consolidated desktop checklist (pending):** run `dotnet run --project ScratchGround -- layout`. The user has accepted the main selection pulse/following behavior and 2-DIP outside border; still check rapid repeated clicks, independent pulses, rounded corners and actual surface-edge clipping, and another DPI if available. Check moving/reflowing/budding hit regions, background clearing, button selection retention, removal/Reset, wrapping, summon/dismiss, and hidden idle. The user has verified the main O reorder and P bounds animations feel natural; still check rapid O/P reversals and combinations, stable identity during row crossings, and final geometry. Inspect text, borders, and rounded corners during P; repeat while budding, adding/removing items, and animating Add with `A`. Also check the strip starts empty, Add buds items, Remove reverses, Reset clears, `R` wrapping, `W` recreation, keyboard focus and Space/Enter behavior, pointer cancellation/capture, clipping, and whether the earlier frame-pacing lag remains perceptible.

**Next step:** ask the user to run the selection and consolidated desktop checklist, then adjust the pulse only from visual feedback. Do not treat automated geometry/hit tests as proof of desktop feel.

**Previous reorder checkpoint — committed and user-verified:** `ItemReflow` originally animated only X/Y for `O` reorder; the user confirmed the reorder animation worked and described it as very nice. Commit: `17f460e` — `Animate item layout reflow`. Detailed interruption, overlap, interaction, clipping, DPI, and pacing checks remain pending.

**Previous surface-animation checkpoint:** `ScalarTransition` and `ElementTranslation` continue to drive Add's independent 0.3-second `OutCubic` motion. `SurfaceTransition` adds a 0.3-second whole-panel transition: Ctrl+Alt+Space toggles between rest and a modest 24-DIP downward, 0.94-scale, transparent presentation. The existing composition transforms the retained panel and shadow together; content is not redrawn for surface-only frames. Input is destroyed and any press cancelled at transition start, restored only at visible rest, and the hidden panel/state are retained until summoned again. Local Add motion remains independent; if dismissal completes while it is still moving, it snaps to its target while hidden. Both motions use `FloatingWindows.RunLoop`, which blocks at rest. At this checkpoint, the build passed with 0 warnings/errors, the focused transition/translation/pointer checks passed 24/24, and the full suite passed 893/893. The GUI was not launched, so appearance, input timing, focus, clipping, and actual frame pacing remain unverified; this does not prove that the earlier lag is resolved. Surface and earlier Add manual checks are included in the consolidated checklist above. `Ctrl+Alt+Space` registration failure is reported through the startup error path if another application owns it.

**Deferred tooling idea:** later, consider an external custom MCP server with an opt-in local app bridge and separate Windows capture/real-input integration, so an agent can inspect the custom element tree, capture the window, and test interactions. This is not the active checkpoint; complete the desktop checks recorded above first. The proposed first tooling slice is `layout`-only inspection of Add/Reset plus a window capture; see [PLAN.md](PLAN.md) for the architecture, safety and threading constraints, and staged follow-up.

**Latest text checkpoint:** editable fields and system-caret tracking were user-verified and committed as `8113e58` (the earlier extraction and multi-line scrolling checkpoint is `e93e04d`). The user has verified the editing keybindings, visible caret, and I-beam hover cursor. The hidden native caret has also been user-verified for system emoji-picker placement. Both fields accept typing, Backspace/Delete, Left/Right by grapheme, Ctrl+Left/Right by word block, Home/End by paragraph, Ctrl+Home/End by document, Shift selection, and Ctrl+A/C/X/V. Up/Down moves between displayed rows in the multi-line field, retaining the desired horizontal position across short rows; Shift+Up/Down selects across rows. Ctrl+Shift+Left/Right extends the selection by word blocks. The focused caret is shown immediately after input and blinks at the system rate (or stays solid if system blinking is disabled). A corrected composition sibling order puts it above the panel rather than behind it. Selectable text fields use the I-beam mouse cursor, including during captured selection drags; other dock content uses the arrow. Enter adds a newline only in the multi-line field; pasted newlines and tabs become spaces in the single-line field. Long header text scrolls to keep the caret visible. Edits survive dismiss/summon but are lost when the application exits. IME, Ctrl+Up/Down, Page navigation, and visual bidi arrow navigation are not implemented (Left/Right follow logical text order).

**Native caret experiment:** the custom caret remains the only visible one. A hidden Win32 caret mirrors its client-coordinate position and line height while a field has keyboard focus, so Windows can discover the insertion geometry. It has no separate timer and is destroyed on field blur, focus loss, or dock teardown. This is not TSF/IME integration or a UI Automation provider. The user reported that emoji-panel placement now works with this integration; exhaustive multi-monitor/DPI coverage remains unverified.

Try selecting and replacing text, deleting an emoji or combining-accent sequence, inserting lines at the end, and clipboard round-trips with another app. Check blinking at rest, Left/Right, Shift+arrows, Ctrl+Left/Right, Ctrl+Shift+Left/Right, and Up/Down across short/long wrapped rows and blank lines. Also check horizontal scrolling through trailing spaces and that typing over an identical selected character clears the highlight.

**Stage 3 composition spike: complete.** `dotnet run --project ScratchGround -- composition` runs it (the keys are listed in the console). Transparent anti-aliased rounded windows, several independent visuals, partial surface updates, input-driven animation, shadows as separate visuals, and input over the transparent margin all work. The decisions, pitfalls, and untested limits are recorded in [PLAN.md](PLAN.md).

**Undo/redo slice: user-verified and committed as `af3d331`.** The user confirmed it works well, including multi-line text. Ctrl+Z undoes; Ctrl+Y or Ctrl+Shift+Z redoes in the focused field. Each field keeps up to 100 text-changing edits and restores the recorded text, caret, and selection direction together. Paste/cut/replacement are single steps; consecutive typing is not grouped yet. Selection/caret movement and no-op edits create no history and preserve redo; a new text change after undo discards the redo branch. History survives field switching and dock dismiss/summon but is not saved on exit. The bound is an edit count, not a byte limit: snapshots retain recent text strings. Scroll position and wrapped-row affinity are not snapshots; the restored caret is scrolled into view.

**Drawing-command pilot: implemented, awaiting a visual check.** The dock tiles now produce plain rounded-rectangle and text-box commands (`Drawing.cs`), consumed by `D2DDrawingRenderer.cs`. Colors and geometry use renderer-neutral data in logical units; native conversion, shaping, clipping, ellipsis, and pixel alignment stay in the backend. Commands are built once at dock layout and reused on redraws. The tiles should look unchanged, including palette order, spacing, multilingual labels, wrapping, ellipsis, and clipping. Editable fields, button, dots, and composition remain on their existing paths; this is not yet a complete drawing vocabulary or a layout engine.

**Scoped authoring/Clay trial: user-accepted.** The user approved trying `Orcolom.Clay_cs` 0.4.0 behind our own API. `LayoutExperiment.BuildDescription` is the authoring example: `using (ui.OpenElement("id", new() { ... })) { ... }` configures an element before its children and restores its parent automatically. `ClayLayoutAdapter` sends layout-only boxes to Clay, queries geometry, then resolves managed backgrounds and text into our drawing commands. Whole labels are measured and drawn by DirectWrite; no text/aspects or IDs go through the binding's global pinned-string cache. Fit text width propagates whole-label intrinsic measurement through native layout-only children and can shrink for ellipsis; grow consumes available space; fixed remains explicit. Padding/gaps must be integral DIPs for Clay (fractional requests fail rather than silently rounding). Native contexts are owned, thread-affine, serialized, and restored around each pass. The geometry-only context is reinitialized in its existing arena per pass to discard native clip bookkeeping; returned commands contain no borrowed native pointers.

The user accepted the static layout and Windows x64 as the intended target. That checkpoint (including the scoped builder and drawing-command pilot) was committed as **`d6a80a4` — `Add scoped authoring and Clay layout trial`**, after another passing build and all 501 tests. This is general visual acceptance of the layout, not separately verified results for every monitor/DPI edge case or the old dock tile-pilot checklist.

**Composed-button slice: user-accepted.** `ElementOptions.Interaction` opts an element into managed pointer targeting with an application action and corner radius. `ClayLayoutAdapter.Arrange` returns an `ElementFrame` with read-only managed element paths/bounds/options and drawing commands. Hit-testing walks interactive elements back-to-front, ignores noninteractive labels, uses rounded resting bounds and the viewport clip, and converts signed client pixels to fractional DIPs without rounding. Clay never handles pointer input or application actions.

`LayoutExperiment.AddButton` composes the background, interaction aspect, and child label; an application-owned `ButtonModel` controls color and activation. No widget class, delegate in native userData, global state registry, or extra rendering loop was added. Hover/press changes currently rebuild the description/layout and redraw the whole panel only when the visual changes; a paint-only/dirty-region optimization is deferred. Moving/resizing presentation transforms and hierarchy-specific clipping are not supported by this hit-testing slice.

The last build and all **574 tests** passed, including 58 new pure hit-testing cases and 15 native layout/interaction cases. The user confirms the Add button works, the counter increments, and relayout changes do not cause a misclick. This records the reported checks, not exhaustive verification of every capture-loss, rounded-corner, or DPI edge case. The interaction slice was committed as **`c2278d1` — `Add composed element pointer interaction`**, after another passing build and all 574 tests. The original dock/status bar are untouched by the follow-up border slice.

**Border aspect: user-verified for visible border and fill toggling.** `ElementOptions.Border` is independent of background/text/interaction and emits a `RoundedBorderCommand` after the element's content/children. Borders are uniform, inside-aligned, and paint-only: they reserve no layout space and do not alter padding or hit regions. Width/radius support fractional DIPs; zero width is a no-op. The backend fills an alternate-rule outer/inner geometry ring, so an outline-only element leaves its centre untouched, including with translucent colors. Corners clamp to the available size; a border consuming the interior fills the whole outer shape. Reserve content clearance explicitly with padding. Per-edge widths, dashes, and outside alignment are not added.

The user supplied screenshots and confirms the border is visible and **B** fills/empties the interior as intended. The border and label remain in both variants. This verifies the reported appearance/toggle behavior, not every hover/press, alpha, input-regression, or DPI case in the original checklist. Hover and press are implemented to thicken the border to 2 and 3 DIPs without moving the label. The last build and all **644 tests** passed (38 new pure border-geometry cases and 32 native border-aspect cases); whitespace checks passed. No GUI launched by the agent. The border slice was committed as **`6f9338c` — `Add independent inside-border aspect`**, after another passing build and all 644 tests.

**Intrinsic Fit sizing: user-verified for label/width changes.** The former capped-Grow bridge did not give Fit parents any preferred text width, causing padding-only containers. A Fit text leaf now contains an internal fixed-width, zero-height measurement box under a horizontally clipped native Fit wrapper. Clay propagates its preferred width through ancestors while allowing the wrapper to shrink; DirectWrite still measures/draws the entire original label once. No native text/string cache, text callback, or managed layout algorithm was introduced. Helpers never appear in managed frames, paint, or hit-testing. The nested-border test no longer needs its explicit-width workaround.

The Add button now uses default Fit width, as does its child label. **L** switches **Add / Add item** to demonstrate size changes from content alone. The user confirms the label and width change as expected and accepts documenting the 100-Fit-text limit while continuing. This does not imply exhaustive verification of all DPI/input edge cases. No GUI launched by the agent. The Fit checkpoint build and all **664 tests** passed, including 20 new native Fit-sizing cases. Committed as **`6b89f24` — `Fix intrinsic text sizing in Clay layouts`**.

Pinned-binding tradeoff: Clay 0.4.0 has a 100-entry native clip/scroll record array. The adapter explicitly limits each pass to **100 Fit-width text leaves** (Grow/Fixed text does not consume that budget), alongside the existing 511-authored-element limit. Its native geometry context is reinitialized in the same owned arena every pass, preventing removed/replaced labels from accumulating records. This resets native caches/state and adds initialization work; it does not allocate a fresh unmanaged arena every frame or reset our managed input state. This source-verified use of the public initializer needs reevaluation when upgrading Clay or introducing native stateful features. Stress tests cover repeated disjoint sets of 100 labels, empty/reordered passes, context isolation, snapshots, and limit recovery.

**Fixed-width wrapping: visual appearance user-accepted.** `ElementText.Wrap` now supports text leaves with an explicit Fixed outer width and positive content width after padding. `ITextLayoutMeasurer` exposes whole-paragraph shaped measurement; `TextService` implements it using its existing DirectWrite path. Clay receives box width and measured height; the existing text command/backend handles wrapping, with no native Clay text or per-word callbacks. Fit height follows the full measured paragraph; explicit Fixed/Grow heights retain their existing behavior (vertical overflow is clipped when drawn). **R/W/L** in the layout window demonstrate wrapping, width/content changes, and the following label's vertical flow. Single-line Fit/ellipsis and the original dock/status bar are unchanged. Fixed wrapped leaves consume no Fit measurement clips.

The fixed-width checkpoint's `dotnet build` and all **716 tests** passed, including 52 new wrapped-layout cases with deterministic fake metrics (geometry, whole-string forwarding, invalid requests/recovery, height modes, snapshots, clip-budget isolation, and demo variants). This validates the adapter/native geometry, not real-font rendering. No GUI launched by the agent. Manually run `dotnet run -- layout`, press R, then L/W/P; check all lines and multilingual text fit the paragraph border and the following label remains below it. Toggle R back to compare tiles; verify Add/B/counter and press-then-R cancellation still work. Repeat at another DPI if available. The user supplied a screenshot and accepted the paragraph's appearance and following-label placement. The remaining specific toggle/input/DPI checks are not individually verified. Checkpoint commit: **`d8ffbd4` — `Add fixed-width wrapped text layout`**.

**Grow-width wrapping: user-accepted.** `ClayLayoutAdapter` now supports wrapped Grow-width text beneath a chain of columns whose widths are Fixed or Grow, including a top-level paragraph in the viewport. The first Clay pass resolves width with provisional text height; whole-paragraph DirectWrite measurement happens outside native layout and the global native lock; a second Clay pass positions measured Fit heights and following siblings. Final paragraph widths must exactly match those measured or the adapter reports an unsupported negotiation instead of drawing mismatched text. Fixed/Grow text heights keep their earlier semantics. Single-line/Fixed-only trees still use one native pass; trees with Grow-wrapped text use exactly two, with no retry loop. Both passes reuse the existing arena; they add work and transient managed snapshots, not a performance optimization. The authoring/drawing boundary is unchanged, and Grow wrapping consumes no Fit measurement clips.

Validation: `dotnet build` and all **783 tests** passed, including 68 new Grow-wrapping cases; whitespace checks passed. Coverage includes nested columns, natural height/sibling reflow, multiple paragraphs, fractional widths, all height modes, intact Unicode strings, unsupported ancestry, invalid metrics and recovery, snapshot/context isolation, measurement outside the native lock, mixed sizing/clip budgets, and demo variants. One earlier Grow-rejection theory case was removed because that request is now supported; Fit rejection remains tested. Tests use deterministic metrics, not real-font visual verification. No GUI launched by the agent. Try `dotnet run -- layout`: R for the paragraph, L for long text, W/P for width/spacing, G for Grow versus Fixed; check border clearance, line reflow, and the label below, then Add/B/counter and press-then-G/R cancellation. The user reports this works well; individual input/DPI edge checks are not separately verified. Committed as **`b57e720` — `Add column Grow-width text wrapping`**.

**Constrained Fit wrapping: user-accepted.** A wrapped Fit leaf now prefers the whole text's unwrapped width (plus padding), but shrinks to the available width and wraps when constrained. It shares Grow's Fixed/Grow-width column-ancestry restriction and bounded two-pass path: whole-string natural measurement seeds the existing intrinsic-width helper, Clay resolves width, DirectWrite measures the paragraph at that exact content width, then Clay positions the measured height. Final width equality is checked. No new public sizing vocabulary, native text callbacks, word splitting, maximum-width API, or iterative layout solver was added. A width-constrained parent supplies the cap. Wrapped Fit labels share the existing **100 Fit-text clip budget** with single-line Fit labels; Grow/Fixed consume none. All wrapped content widths must be positive: zero-natural-width Fit paragraphs (including empty strings) currently fail explicitly rather than receiving an invented width. Explicit Fixed/Grow widths remain available for empty text.

Validation: `dotnet build` and all **849 tests** passed, including 66 new Fit-wrapping cases; whitespace checks passed. Tests cover natural versus constrained widths, nested column padding/gaps, sibling reflow, height modes, intact Unicode/newlines, fractional widths, validation/recovery, mixed sizing and clip limits, owned snapshots, context isolation, and demo sizing cycles. Two earlier rejection tests were updated to retain unsupported Fit-parent coverage and positively exercise the newly supported Fit leaf. Read-only review found no concrete correctness/context/lifetime issues. Tests use deterministic metrics, not visual font verification. No GUI launched by agent. Try `dotnet run -- layout`: R, then G to Fit; short text should hug its content instead of filling the panel. L for long text, W/P for constraints; all lines and the following label should remain correctly placed. G cycles on to Fixed and back to Grow; check Add/B/count and press-then-G cancellation. The user accepted the visual result and authorized committing as `Add constrained Fit-width text wrapping`; individual input/DPI edge checks are not separately verified.

**Two-button interaction slice: user-accepted; committed as `170709f` (`Add solution and two-target layout interaction`).** `LayoutExperiment` composes Add and Reset as bespoke application-owned compositions with separate `ButtonModel`s and visuals. `LayoutPointerState` maps stable arranged paths to those models; native capture remains on the input window, hover follows the current hit target, and release activates only the original pressed path when the pointer is still over it. Add-to-Reset and Reset-to-Add releases cannot activate the other target. Capture loss, panel recreation, and key-driven relayout cancel unfinished presses. This remains application-owned composition, not a widget framework.

Validation: `dotnet build ScratchGround.slnx` passed with 0 warnings and 0 errors; 74 focused layout/interaction/border tests and all **857 tests** passed. Coverage includes independent visuals, both cross-button release directions, drag-away-and-back activation across rebuilt frames, background/duplicate down, capture loss, and relayout reset. The user tested the desktop slice and reports it works well; individual checklist results and other DPI configurations were not itemized. No GUI was launched by the agent.

**Layout checkpoint note:** the static Add presentation has since been extended by reusable timed motion, whole-surface summon/dismiss, keyboard interaction, and this six-item budding experiment. Broader layout rules, hierarchy clipping/scrolling, and editor reflow remain deferred; see `PLAN.md` for the slice history and current desktop checklist.

This is not a completed layout milestone: row-based wrapping, Fit-width container ancestry, clipping/scrolling hierarchy, and editor reflow remain separate small steps. Keyboard focus/activation is implemented for the bespoke Add/Remove/Reset controls, not as a general widget or accessibility system. The item strip is a six-slot sample-list demonstration, not a dynamic item-source abstraction; controls activate application actions and active sample tiles are selectable for visual feedback. Item budding and reflow animate via CPU-updated drawing commands without changing resting layout; reflow matches stable sample IDs across parent-local path changes. Bounds reflow changes tile draw geometry while retaining text font/style; Add motion, item motion, tile selection pulses, and whole-surface presentation remain separate, retargeting position/bounds but not velocity. Surface hit-testing stays disabled during its transition. Fit/Grow wrapping under row/Fit-width ancestors remains explicitly rejected, as are text elements with children; use a child label inside a container. Item and button state are owned explicitly by the application. See stage 6 in `PLAN.md` for details. IME/TSF integration remains separate.

The shared loop in `FloatingWindows.RunLoop` blocks on Windows messages while settled and ticks only while animation is active. Input and caret timers wake it as needed; retained surfaces stay visible without continuous redraw. Immediate-mode authoring can therefore rebuild on invalidation, not on every monitor refresh. Precise frame scheduling and coalesced layout/paint/presentation invalidation are future work, not existing features.

Window-role experiments are accepted as a baseline; taskbar/Alt+Tab settings, display/DPI changes, and robust device-loss/resize lifecycle remain deferred. Windows resize, maximize, and snap behavior is deliberately avoided; drag and resize are added only where needed.

See [PLAN.md](PLAN.md) for the full progression and a prompt for resuming in a new thread. Future milestones are hypotheses to test, not a promise to build a full toolkit.

## Git checkpoints

The repository starts with `b1ac0a1` — `Add borderless Win32 window using CsWin32`.

Keep experiments in small, reviewable checkpoints. Commit only when requested. The local history can later be pushed to an empty remote repository.
