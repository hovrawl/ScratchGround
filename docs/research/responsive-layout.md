# Responsive layout: from a desktop window to a portrait phone

Research, 2026-12-21, checked against `main` at `dfc23d5` and Clay.Net 0.6.0 (`hovrawl/clay.net` at `0534ba7`).
Nothing here is built. Rewritten the same day after discussing it: the decisions so far are marked **Decided**, and
the open ones are listed at the end.

The question: which rules does ScratchGround have for UI that resizes well, why do layouts clip when the space
shrinks, and what would it take for one canvas scene to look right on a desktop and on a phone held upright?

## The short version

- **Clipping has one main cause: minimum sizes travel upwards.** A container's minimum size is the sum of its
  children's minimums along its direction, the largest across it, plus padding and gaps, and a Grow element never
  shrinks below it. So one row of Fixed-size children sets a floor for *every* ancestor. When the window is narrower,
  the whole page is laid out wider than the window and cut off at its edge, not just the row that didn't fit.
- **Nothing shrinks or scrolls vertically** unless the app adds a `ScrollArea`, so a short viewport runs off the
  bottom.
- **ScratchGround uses a small part of Clay.** It exposes only `Fit`, `Grow` and `Fixed`. Clay also has min and max,
  percent, child alignment, padding per side and aspect ratio. Clay.Net's own `PORTING.md` lists these under
  "Features to pick up": the adapter was written when Clay was a native library behind a wrapper and never grew past
  that.
- **Decided: ScratchGround gets its own layout pass,** written from Clay's logic for the parts it uses and built into
  how ScratchGround already prepares its element tree. Clay.Net stays a standalone package and becomes a test-only
  reference that the new pass is checked against.
- **Decided: one overflow finder, used by the Designer and by app tests.** Layout needs no window, so the Designer can
  show overflow on its artboard at phone sizes and tests can fail on it on any OS. A clip that doesn't scroll counts
  as a warning.
- **The browser host's resize path is fine.** What phones still need is the layout features above, the viewport in
  `Describe` on every host, and touch scrolling.
- **Decided: line breaking moves into Core,** so labels and editors break the same way on every host, tested on the
  Passenger Scratch editor.
- **Decided: layout becomes a stage of the frame,** split into a layout pass and a frame painter that `FrameCore`
  owns, with one public type for laying out without a host. `ClayLayoutAdapter` goes.
- **Decided: size classes come later** as an opt-in responsive layout feature with app-defined breakpoints, in a
  checkpoint of their own.
- **Six rounds now, and that later checkpoint,** each a draft PR you can run: (1) find the clipping, (2) the own
  layout pass with today's behaviour, (3) the new layout features, (4) text in Core, (5) viewport and portrait
  layouts, (6) phone input.

## What the demo does today

The browser demo (`Apps/ScratchGround.Web.Scenes/DemoCanvas.cs`) in headless Chromium, mobile emulation, at three
phone sizes. The page header above the canvas is the page's own HTML.

| 390 × 844 (most phones, upright) | 320 × 640 (small phone, upright) | 844 × 390 (phone on its side) |
| --- | --- | --- |
| ![390 by 844](responsive/demo-390x844.png) | ![320 by 640](responsive/demo-320x640.png) | ![844 by 390](responsive/demo-844x390.png) |

- **390 wide** fits, just. The title and button labels end in an ellipsis, which is the labels' shrink working.
- **320 wide** is cut off on the right, *including the wrapped intro text*, which could have wrapped narrower. The
  `art` row is `Fixed(96)` + gap 16 + `Fixed(220)` inside the root's padding of 28 each side: 388 DIPs. The swatch
  row is six `Fixed(36)` swatches and five gaps of 10, 322 DIPs with padding. Those floors pass up to the root, so the
  root column is laid out about 388 wide on a 320-wide canvas, and every child that fills the root is too.
- **390 tall** runs off the bottom. The content is taller than the canvas and the root doesn't scroll.

## How sizing works today

From `ScratchGround.Ui.Core/Authoring/Elements.cs` and `Layout/ClayLayoutAdapter.cs` (`Prepare`, `Axis`):

| ScratchGround | Clay axis it becomes | Minimum it adds to its parent |
| --- | --- | --- |
| `Fixed(n)` | `Fixed(n)` | n, always |
| `Grow` | `Grow()` | its own children's minimums plus padding and gaps |
| `Fit` (container) | `Fit(0, 0)` (no max) | its own children's minimums plus padding and gaps |
| `Fit` text width | `FitShrink()` with a measuring child | 0 (shrinks to an ellipsis, or wraps) |
| `Fit` text height | `Fixed(measured height + padding)` | the measured height |
| any axis with `Clip` | as above | none from its children on that axis: they keep their size and are cut off |

Clay lays a row out by giving every child its preferred size, then, when they don't fit, shrinking the largest
shrinkable children towards their minimum (`Clay.Net/Sizing.cs`). Fixed children never shrink. Once every child is at
its minimum the rest overflows: the children are placed past the parent's edge and drawn there, unless an ancestor
clips. A container that clips an axis does not take its children's minimums on that axis (`Clay.Net/Building.cs`),
which is why `Clip` is today's only tool for keeping one crowded row from widening everything above it.

Rules that exist and help: labels shrink to an ellipsis or wrap; wrapped text reflows inside Fixed or Grow columns
(SGUI001); `Clip` stops a minimum travelling up; floating elements take no space; `Describe` re-runs on every resize
on both hosts.

Rules that are missing: min and max on Grow and Fit, percent, child alignment (today: Grow spacers), padding per side,
a wrapping row, one way for `Describe` to see the viewport on every host, and touch scrolling.

Desktop apps clip for the same reason, less often: a window seldom gets as narrow as the sum of its Fixed rails,
toolbars and paddings, but when it does, one panel's floor is pushed onto the whole window. That is likely the cause
in Passenger Scratch and HomeSpace too; not checked here, and the overflow finder would list the actual elements.

## Decided: our own layout pass, from Clay's logic

Clay.Net is about 3,600 lines. The part ScratchGround needs is about 1,000: building the tree and its minimum sizes,
growing and shrinking along and across each axis, and placing children with alignment, floating elements and clip
offsets. Left out: Clay's draw output, borders and corner radii, its text measuring and wrapping, transitions,
pointer handling and scroll containers, and its element ids and hashing.

The adapter (`ClayLayoutAdapter.cs`, 1,262 lines) spends much of its code translating: it turns prepared nodes into
Clay declarations with hashed ids, adds a hidden measuring child to every Fit label, looks each result up again by
id, and runs the whole Clay pass a second time when there is wrapped text. A pass of our own:

- sizes the prepared nodes it already builds (`PreparedNode` with first child and next sibling), with no ids and no
  lookups;
- makes the label shrink a plain option instead of a measuring child;
- wraps text inside the pass the way Clay does internally (widths first, then wrapped heights, then heights), which
  removes the second pass and probably SGUI001, the rule that wrapped text needs a chain of Fixed or Grow columns;
- leaves `ScratchGround.Ui.Core` with no package dependency for layout.

Keeping it safe:

- **Same behaviour first.** The first round reproduces today's layout exactly; new features come after.
- **Differential tests.** The test project references Clay.Net and lays out thousands of generated trees with both,
  requiring identical bounds, the same way Clay.Net was checked against upstream Clay (`PORTING.md`, parity
  testing). The hard parts, grow and shrink distribution and floating placement, are what these tests catch. Clay.Net's
  hang guard (D5) is kept.
- **Benchmarks** before and after (`ScratchGround.Benchmarks`, `docs/performance/`), so Windows doesn't get slower.
- **No adapter left.** See "Where layout sits" below: `ClayLayoutAdapter` is replaced, not renamed.
- **Licence:** Clay is zlib-licensed. The layout folder keeps its notice and says the code is adapted from Clay.

## Decided: where layout sits in the frame

Today `ClayLayoutAdapter` does five jobs in one class: it checks the description, builds the prepared tree, runs Clay
(twice when there is wrapped text), collects bounds, and works out paint order and draw commands. Each host creates
one and hands it to `FrameCore.Arrange`. With the pass our own, it is split by stage:

| Where | What | Visibility |
| --- | --- | --- |
| `Layout/` | The layout tree: checks the description and builds the nodes straight from `UiBuilder` | internal |
| `Layout/` | The layout pass: widths, wrapped text, heights, positions, floating, writing bounds onto the nodes | internal |
| `Rendering/` | The frame painter: paint order and draw commands from the laid-out tree, through `ElementAspectRenderer` | internal |
| `Hosting/FrameCore` | Owns the three, so a frame reads describe, lay out, paint, present, encode, draw. Hosts stop creating adapters | internal |
| one public type (`UiLayout`) | Laying out with no host: a measurer, an optional aspect renderer and a capacity in, an `ElementFrame` out. Used by the Designer, the Visualiser's details panel, the benchmarks, the Consumer check and tests | public |

`ClayLayoutAdapter` is removed. Its `HasActiveTransitions` was always false and its frame-time overload only fed Clay's
transitions, so neither carries over. `LayoutCapacity` stays as the opt-in guard. The change touches 53 test files,
25 doc mentions, the Designer, the Visualiser, the Consumer check and the benchmarks, by the type name only.

## Decided: which Clay ideas to take, and which to leave

| Clay feature | Decision | Why |
| --- | --- | --- |
| Percent, min and max on Grow and Fit, shrink past content | Take (round 3) | The sizing rules responsive layouts need |
| Child alignment on both axes | Take (round 3) | Replaces Grow spacers: no extra elements, works beside Grow siblings and across the axis |
| Padding per side | Take (round 3) | Today one value covers all four sides |
| Aspect ratio | Take (round 3) | Images and similar |
| Culling | Take the principle (round 3) | ScratchGround builds and sends draw commands for every element today, even ones scrolled out of view. Skip elements fully outside the viewport or a clip ancestor, checked on the **presented** frame so an element animating into view isn't skipped |
| Text measuring and wrapping | Wrap inside our pass (round 3); line breaking moves into Core (round 4) | Clay has no caret, hit test or selection, so it can't serve an editor |
| Scroll containers | Leave; borrow the ideas (round 5) | Clay keeps the offset; ScratchGround apps own theirs. Borrow drag and fling (time-based, not Clay's fixed decay per frame) and a horizontal axis for `ScrollArea` |
| Pointer hit-testing | Leave | Clay's uses the resting layout; ScratchGround hit-tests the presented frame for `ElementPresentation` moves |
| Transitions | Leave | Would duplicate `ScalarTransition`, `BoundsTransition` and presentation, and take control from apps |
| Overlay colour, borders per side, dividers between children, corner radius per corner | Not Clay's to give | Clay only copies these into its own draw output, which ScratchGround ignores. They are paint work either way; add them later only if wanted |
| Wrapping rows (items flowing onto the next line) | Not in Clay | Easier to add once the pass is ours; later, if wanted |

## Decided: overflow finder, in the Designer and in code

The Designer previews a scene with `ClayLayoutAdapter.Arrange(descriptions, artboardWidth, artboardHeight)`
(`Preview/PreviewComposer.cs`). Layout is a pure function of the description and two numbers, so checking a phone
size needs no browser and no window.

**The finder** (in Core, because both the Designer and app tests call it) is a function over an arranged frame. It is
a runtime and test check, not a build rule: overflow depends on the viewport and on measured text, which only exist
after layout. Each finding is per axis and graded by the parent:

| Parent on that axis | Content larger than its box | Grade |
| --- | --- | --- |
| Doesn't clip | Drawn past the edge, or cut off by an ancestor or the canvas edge | Overflow |
| Clips, and doesn't scroll | Cut off at the parent's edge | Warning: an area that doesn't scroll is not meant to overflow |
| Clips and scrolls | Reachable by scrolling | Fine, not reported |

A label that shrinks to an ellipsis is not reported (the label got smaller; nothing overflowed), and nor is a text
editor's own scrolling.

**The scroll flag.** At offset 0 a `ScrollArea` clip and a plain clip are the same value, so `ElementClip` gains two
init properties, `ScrollsX` and `ScrollsY` (decided), off by default. `ScrollArea.Clip()` sets the
vertical one, so existing scroll areas get it with no change. A hand-built clip with an offset sets it itself or shows
as a warning. It doesn't change layout or drawing, and it later tells a host which areas a touch drag should scroll.

**In the Designer:** phone presets for the artboard (320 × 640, 390 × 844, 844 × 390, plus tablet and desktop) and a
portrait/landscape swap, red outlines for overflow and amber for warnings, and a "Check sizes" list that arranges at
every preset. The presets live in the Designer, not the library. The Designer, being a Windows app, is built here and
run by you.

**In code:** an app test arranges a scene at the sizes it cares about and asserts the finder returns nothing. For that,
the scene's description has to be callable without a host. The Designer's live preview already uses the convention
that works: a `static` method with `UiBuilder` first. A scene written as `static void Describe(UiBuilder ui, MyState
state)`, called from the window's or canvas's `Describe`, can be previewed, tested and shared between hosts, as
`ScratchGround.Web.Scenes` does now. Text widths in tests come from whichever measurer the test passes; each test file
has its own fake today, so a simple approximate measurer goes in the Designer and the test projects, not the package.

## Viewport and portrait layouts

`Describe` already runs again on every resize, so switching layout at a size is a branch in `Describe`, and app-owned
state (editors, scroll offsets, selection) survives the switch as long as ids stay the same. What's missing is one way
to read the size on every host: the browser host has `Host.Width` and `Host.Height` in DIPs, the Windows host
`Host.Bounds` in pixels and `Host.Dpi`. Proposed: `ui.Viewport` with width and height in DIPs, the scale and
`IsPortrait`, set by each host, by the Designer from its artboard, and by tests.

Width is the better switch than orientation (a desktop window can be tall; a tablet on its side is wide). Typical uses:

- **Wide:** side rail, list and detail side by side.
- **Narrow:** a bottom tab bar instead of the rail, list and detail stacked or as separate screens.
- **Short:** collapse headers and keep one scrolling column.

**Decided: size classes come later, opt-in.** Round 5 only gives `Describe` the viewport. A later checkpoint adds
responsive layouts for apps that want them, in the same shape as `ElementAspectRenderer` (a base the library provides
that an app can override or replace): the library names three classes (Compact, Medium, Expanded), the app sets the
width each one starts at, the app provides a layout for each class, and the frame picks the layout for the current
size. Apps that don't opt in branch in `Describe` themselves, or not at all.

## Phone input

- Drag to scroll and fling in `ScrollModel` and `ScrollArea` for touch pointers, time-based, plus a horizontal axis.
  The host already reports `PointerKind`; the canvas sets `touch-action: none`, so today a finger can't scroll.
- The on-screen keyboard covers the canvas rather than resizing it; the browser host can follow `window.visualViewport`
  and give `Describe` the visible height.
- Touch targets around 44 DIPs: a guideline, using `Min` on Fit from round 3.
- Notches and rounded corners are the page's business (CSS `env(safe-area-inset-*)`), not the library's.

## Decided: line breaking in Core

Today each host breaks lines its own way: DirectWrite on Windows, and the browser host breaks rows itself from
measured widths (`BrowserTextLayout.cs`, about 390 lines, which also gives caret, hit tests and selection). Moving that
approach into Core, with hosts only measuring and drawing runs:

- lines break the same way on Windows, the browser, Mac and iOS, for labels and editors alike;
- the layout pass knows the lines, so wrapped heights come in one pass;
- apps decide wrapping, tab width and "break anywhere" for code at runtime;
- caret, hit tests and selection (`ITextEditorLayout`) are written once, so a new host gets editors with no editor
  code of its own;
- it can be tested on Linux.

The cost: simple rules to start (break after spaces, inside a word wider than the row, never inside a character),
where DirectWrite is smarter for Thai, CJK and right-to-left text; and more measure calls, one per word, cached as the
browser host does now. If that matters later, a host can supply where breaks are allowed (DirectWrite can report
break points) while Core still decides the lines. The Passenger Scratch editor is where it gets tested first.

## Rounds

Each round is a draft PR you can run, with its Designer part in the same round.

1. **Find the clipping.** The overflow finder and `ScrollsX`/`ScrollsY` in Core, with tests. In the Designer: artboard
   presets, the portrait/landscape swap, outlines and the "Check sizes" list. A "Responsive layout" guide under
   `docs/ui/` with today's rules (a scrolling root, clipped rows, Fixed only for things with one size). The demo fixed
   at the three phone sizes with today's rules, checked by a test and by headless browser screenshots. Optionally, the
   finder run over Passenger Scratch and HomeSpace scenes to list their overflowing elements.
2. **Our own layout pass, same behaviour.** The layout tree and pass in `Layout/`, the frame painter in `Rendering/`,
   `FrameCore` owning them, the public layout type replacing `ClayLayoutAdapter`, the Clay.Net package reference moved
   to the test project, differential tests, benchmarks before and after, the zlib notice. Layout results don't change.
   *Done in PR 24: layout runs about twice as fast and matches Clay.Net on thousands of generated layouts.*
3. **New layout features.** Wrapped text inside the pass (still measured by the host; the second pass goes and SGUI001
   likely goes), percent, min, max and shrink, child alignment, padding per side, aspect ratio, and culling on the
   presented frame. New SGUI rules for bad values. In the Designer: inspector fields, the scene file, the code
   generator and the C# importer.
4. **Text in Core.** The line breaker and `ITextEditorLayout` in Core, from the browser host's approach; hosts measure
   and draw runs; labels and editors on both hosts switch to it. Checked in the Passenger Scratch editor with wrapping
   on and off.
5. **Viewport and portrait layouts.** `ui.Viewport` on both hosts, in the Designer's artboard and in tests, and a demo
   that switches between a two-pane landscape layout and a stacked portrait one, checked at the presets.
6. **Phone input.** Drag and fling, a horizontal `ScrollArea`, and the on-screen keyboard in the browser host.

Later, its own checkpoint: **opt-in responsive layouts** with size classes, as above.

How existing code is affected: rounds 1 and 2 change no layout results; round 2 replaces `ClayLayoutAdapter` with
the new public type. Round 3 only adds options whose defaults match today (min and max 0 meaning none, alignment at
the start), except that wrapped text moving into the pass may change line heights slightly where the two-pass result
differed. Round 4 changes where lines break on Windows, which is the round to watch in Passenger Scratch. New members
of `ElementSizeMode` go at the end of the enum.

## Answered before implementation

- **The public layout type** is `UiLayout`.
- **`ClayLayoutAdapter`** is removed in round 2, with no obsolete forwarder.
- **Each round is merged as it is done.**
- **Round 4** keeps DirectWrite's line layout as a Windows host option only if it is a simple code path with no
  noticeable bloat or performance loss. Whether to keep it is reviewed later.
- **The version** goes to 0.3.0 (0.2.0 was never tagged or published).
