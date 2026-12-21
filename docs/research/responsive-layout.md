# Responsive layout: from a desktop window to a portrait phone

Research, 2026-12-21, checked against `main` at `dfc23d5` and Clay.Net 0.6.0 (`hovrawl/clay.net` at `0534ba7`).
Nothing here is built. The question: which rules does ScratchGround already have for UI that resizes well, why do
layouts clip when the space shrinks, and what would it take for one canvas scene to look right on a desktop and on a
phone held upright?

## The short version

- **ScratchGround exposes three sizes and nothing else.** `ElementSize` is `Fit`, `Grow` or `Fixed`. There is no
  minimum, maximum, percentage or alignment (the docs say so and suggest Grow spacers). Clay, underneath, has all of
  them: `Grow(min, max)`, `Fit(min, max)`, `Percent`, child alignment, aspect ratio, and the shrink-past-content
  extension the adapter already uses for labels. Exposing them is small work.
- **Clipping has one main cause: minimum sizes travel upwards.** Clay gives every container a minimum size: the sum of
  its children's minimums along its direction, the largest across it, plus padding and gaps. A Grow element never
  shrinks below that. So one row of Fixed-size children sets a floor for *every* ancestor, and when the window is
  narrower than that floor the whole page is laid out wider than the window and cut off at its edge, not just the
  row that didn't fit. Fixed sizes, padding and gaps are the usual culprits; labels are not, because they already
  shrink to an ellipsis.
- **Nothing shrinks vertically.** A text element's height is fixed once it is measured, and nothing scrolls unless the
  app adds a `ScrollArea`. A short viewport (a phone on its side, or a desktop window made short) runs off the bottom.
- **The browser host's resize path is fine.** A `ResizeObserver` and a pixel-ratio watch re-run `Describe` with the
  new size, in CSS pixels, which are the layout's units. What's missing is not resizing but the rules above, a shared
  way for `Describe` to see the viewport on every host, and touch scrolling.
- **An orientation switch is an app decision, and the app can already make it.** `Describe` runs again on every
  resize, so a scene can pick `Row` or `Column`, show a rail or a tab bar, from the viewport size. The library's part
  is small: hand `Describe` the viewport the same way on every host, and perhaps a helper that names a size class.
- **The Designer is the right place to check this, and code can use the same check.** The Designer already lays a
  scene out with `ClayLayoutAdapter` at an artboard size, with no window behind it. One shared helper in Core that
  arranges a description at several viewport sizes and reports what overflows would serve both: the Designer shows
  it on the artboard (phone presets, red outlines), and app tests run it on any OS in milliseconds.
- **Recommendation:** four small rounds, each runnable: (1) an overflow finder plus a guide to today's rules, used to
  fix the demo at phone sizes; (2) expose Clay's min, max, percent and alignment; (3) the viewport in `Describe` and a
  demo that switches between a landscape and a portrait layout; (4) touch scrolling and the on-screen keyboard. A
  wrapping row (items flowing onto the next line) is the one thing Clay can't do; a pure helper in the app's
  `Describe` covers it, if wanted, after that.

## What the demo does today

The browser demo (`Apps/ScratchGround.Web.Scenes/DemoCanvas.cs`) in headless Chromium, mobile emulation, at three
phone sizes. The page header above the canvas is the page's own HTML.

| 390 × 844 (most phones, upright) | 320 × 640 (small phone, upright) | 844 × 390 (phone on its side) |
| --- | --- | --- |
| ![390 by 844](responsive/demo-390x844.png) | ![320 by 640](responsive/demo-320x640.png) | ![844 by 390](responsive/demo-844x390.png) |

- **390 wide** fits, just. The title and button labels end in an ellipsis, which is the labels' `FitShrink` working.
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
clips. The minimums are worked out when each element closes (`Clay.Net/Building.cs`), and a container that clips an
axis does not take its children's minimums on that axis. That is why `Clip` is today's only tool for keeping one
crowded row from widening everything above it.

Rules that exist and help:

- **Labels shrink.** Fit text width shrinks to 0, with an ellipsis, or wraps when `Wrap` is set.
- **Wrapped text reflows** when its ancestors are Fixed or Grow columns (rule SGUI001), at any width.
- **`Clip` stops a minimum travelling up**, at the cost of cutting the content off. With an offset and `ScrollArea`
  it becomes a scrolling region.
- **Floating elements take no space**, so popups don't widen anything. A Grow floating element sizes to its anchor.
- **`Describe` re-runs on resize** on both hosts, so the app can choose a different layout for a different size.

Rules that are missing:

- **No minimum or maximum on Grow and Fit.** A reading column can't say "fill, but no wider than 720", and a sidebar
  can't say "shrink to 200 but no further" (today it is Fixed and never shrinks, or Grow and has no floor).
- **No percentage.** "A third of the width" needs three Grow siblings and nothing else in the row.
- **No alignment.** Centring needs Grow spacers on both sides, which also add nothing to the minimum but do cost two
  elements each time.
- **No wrapping row.** A toolbar or a row of swatches can't flow onto a second line. Clay has no flex-wrap.
- **No shared viewport in `Describe`.** The browser host has `Host.Width` and `Host.Height` in DIPs; the Windows host
  has `Host.Bounds` in pixels and `Host.Dpi`. An app shared between hosts (like `ScratchGround.Web.Scenes`) has no one
  way to ask how much room it has.
- **No touch scrolling.** `ScrollArea` handles the wheel and a thumb drag. In the browser, touch and pen arrive as
  the primary button, and the canvas sets `touch-action: none`, so on a phone a finger can't scroll anything.

## Why desktop apps clip too

The same mechanism, less often: a desktop window seldom gets as narrow as the sum of its Fixed rails, toolbars and
paddings, but when it does, or when one panel holds a long row of Fixed items, the panel's minimum is pushed onto the
whole window. It is likely that most of the clipping in Passenger Scratch and HomeSpace comes from Fixed widths,
padding and gaps in rows that don't clip, and from tall content without a scroll area. That isn't checked here; the
overflow finder in round 1 would list the actual elements.

## Options

### A. Guide towards today's rules (no library change)

A "Responsive layout" page under `docs/ui/` with the mechanism above and a few patterns:

- Make the page's outer column a vertical `ScrollArea`, so a short viewport scrolls instead of cutting.
- Put `Clip = new ElementClip(Horizontal: true, Vertical: false)` on a row that may not fit, so its floor stays in the
  row.
- Prefer Grow for panels and Fit for content; keep Fixed for things that really have one size (icons, swatches).
- Keep padding and gaps small at small sizes: they are part of every minimum.

This costs nothing and fixes the demo, but leaves "fill up to 720 and centre" and "shrink to 200, no further"
impossible.

### B. Expose what Clay already does

Mirror Clay's sizing in `ElementSize` and `ElementLayout`, keeping today's names and defaults:

```csharp
Width = ElementSize.Grow with { Min = 200, Max = 720 }   // fill, within limits
Width = ElementSize.Fit with { Min = 44 }                // e.g. a touch target that never gets smaller
Width = ElementSize.Percent(0.33f)                       // of the parent's content width, 0 to 1
Layout = new ElementLayout(ElementDirection.Row) { AlignX = ElementAlign.Center, AlignY = ElementAlign.Center }
```

`Grow` and `Fit` are static properties today, and C# can't have a `Grow(min, max)` method beside a `Grow` property, so limits are init properties (`Min`, `Max`, default 0 meaning none) set with `with`; existing code keeps compiling. `Percent` is a new `ElementSizeMode` member added at the end of the enum. Each maps to one Clay field the adapter already sets to a default, so it should cost little layout time. New checks
(min above max, percent outside 0 to 1, non-finite values) would get SGUI rules and analyzer support like the existing
ones. Possibly also `Shrink: true` on Grow (Clay.Net's `GrowShrink`), which lets a panel shrink below its content
without cutting it, for content that copes with being squeezed. Aspect ratio is in Clay too, useful for images; it can
wait.

### C. Let `Describe` see the viewport, and name size classes

The library hands every host's `Describe` the same thing, for example `ui.Viewport` with width and height in DIPs,
the scale, and `IsPortrait`. The app decides what to do with it, which keeps to the rule that the library does the
minimum. Optionally, one small helper names a size class, so apps don't each invent breakpoints:

```csharp
UiSizeClass size = ui.Viewport.WidthClass;   // Compact under 600 DIPs, Medium under 840, Expanded from 840
var direction = size == UiSizeClass.Compact ? ElementDirection.Column : ElementDirection.Row;
```

The 600 and 840 breakpoints are the common window size classes on phones and tablets; they'd be defaults the app can
ignore or replace. Orientation alone is a weak signal (a desktop window can be tall, a tablet on its side is wide but
roomy), so width classes are the better switch and `IsPortrait` the extra hint.

What an app does with it, for the cases you mentioned:

- **Landscape:** side rail, list and detail side by side (`Row`).
- **Portrait:** a bottom tab bar instead of the rail, the list and the detail as one column, or the detail as its own
  screen with a back button (`Column`, or a different `Describe` branch).
- **Very short:** collapse headers and keep one scrolling column.

This needs no layout engine change. Because the description is rebuilt every frame, switching layout at a
breakpoint is just a branch in `Describe`. Keeping state in the app (as now) means the switch keeps editors, scroll
offsets and selection, as long as ids stay the same in both layouts.

### D. A wrapping row

Clay has no flex-wrap, and adding it to the layout engine would mean a second measuring pass. Two cheaper ways:

- **In the app:** a pure helper chunks items into rows from their widths (Fixed widths are known; text widths come
  from `layout.Measure`) and the available width from the viewport, then `Describe` opens one `Row` per chunk.
  Testable on Linux, no engine change, one frame behind only if the available width comes from the arranged frame.
- **In the library:** the same helper shipped in Core. Only if two apps want it.

### E. Find the overflow

A pure function over an arranged frame that lists content that doesn't fit its parent, with optional red outlines in
debug builds. It explains the cause in each app instead of guessing, and it can run in tests at phone and desktop
sizes. This is the cheapest thing with the most immediate use.

Each finding is per axis, and graded by what the parent does on that axis:

| Parent on that axis | Content larger than its box | Grade |
| --- | --- | --- |
| Doesn't clip | Drawn past the edge, or cut off by some ancestor or the canvas edge | Overflow (the worst case) |
| Clips, and doesn't scroll | Cut off at the parent's edge | Warning: an area that doesn't scroll is assumed not to be meant to overflow |
| Clips and scrolls | Reachable by scrolling | Fine, not reported |

A label that shrinks to an ellipsis is not reported: the label itself got smaller, nothing overflowed. A text
editor's own scrolling is inside one element and not reported either.

**What "scrolls" means needs one small addition.** Today an `ElementClip` from `ScrollArea.Clip()` is the same value
as a plain clip: at the top of the list both have offset 0, so the finder can't tell them apart. Two ways:

- **A flag on the clip** (recommended): `ElementClip` gains `ScrollsX` and `ScrollsY` (names to settle), and
  `ScrollArea.Clip()` sets the vertical one. A clip without the flag on an axis is a plain clip there. It doesn't
  change layout or drawing, and it also tells a host which areas a touch drag should scroll (option F).
- **Infer it:** a non-zero offset means scrolling. Wrong at offset 0, which is the usual case, so not enough alone.

`ScrollArea` today scrolls vertically only and its clip cuts both axes, so wide content in a scrolling list would be
a horizontal warning, which matches the rule: it isn't meant to overflow sideways.

### F. Phone input

For a scene to be usable on a phone, not just look right:

- Drag to scroll and fling in `ScrollArea` for touch pointers (the host already reports `PointerKind`).
- The on-screen keyboard: on phones it covers the canvas rather than resizing it, so the host should follow
  `window.visualViewport` and give `Describe` the visible height, or the app should scroll the focused editor into
  view.
- Touch targets around 44 DIPs: a guideline, plus `Fit with { Min = 44 }` from option B.
- Notches and rounded corners are the page's business (CSS `env(safe-area-inset-*)` around the canvas), not the
  library's.

## Using the Designer, and the same helpers in code

`ScratchGround.Designer` previews a scene by calling `ClayLayoutAdapter.Arrange(descriptions, artboardWidth,
artboardHeight)` (`Preview/PreviewComposer.cs`). A layout is a pure function of the description and two numbers, so
checking a scene at a phone size needs no browser and no window: arranging the demo at 320 × 640 is the same call
with different numbers. The screenshots above took a headless browser; the check itself doesn't.

That makes one set of helpers, in `ScratchGround.Ui.Core`, useful twice:

| Helper (names to settle) | What it does | In the Designer | In code |
| --- | --- | --- | --- |
| `LayoutViewport` presets | Named sizes: small phone 320 × 640, phone 390 × 844, phone on its side 844 × 390, tablet 820 × 1180, desktop 1280 × 800 | Artboard presets beside today's 640 × 420 and 800 × 600, and a portrait/landscape swap button | The sizes a test arranges at |
| Overflow finder (option E) | From an arranged frame: each element that doesn't fit its parent, per axis, by how much, graded overflow (parent doesn't clip) or warning (parent clips but doesn't scroll), and the nearest ancestor that set the floor (Fixed sizes, padding and gaps in a row that doesn't clip) | Red outlines for overflow and amber for warnings on the artboard, and a list in a panel; a "Check sizes" action that arranges at every preset and lists the sizes that overflow | `Assert.Empty(...)` in an app's tests, or a debug overlay in a running app |
| Viewport in the builder (option C) | `ui.Viewport` (width, height, scale, size class) | Set from the artboard, so a scene that branches on size class previews its portrait layout when the artboard is a phone | Set by each host from its own size; set by tests from the preset |
| New size options (option B) | `Grow(min, max)`, `Fit(min, max)`, `Percent`, alignment | Inspector fields, saved in `.sgscene.json` (`SizeSpec` gains min and max), and written by the code generator | Used directly |

For the code side to check a real app scene, the scene's description has to be callable without a host. Today
`Describe` is a protected method of `WindowsUiWindow` or `BrowserUiCanvas`. The Designer's live preview already has
the convention that works: a `static` method taking `UiBuilder` first (`[UiWidget]`). A scene written as
`static void Describe(UiBuilder ui, MyState state)`, called from the window's or canvas's `Describe`, can be previewed
by the Designer, arranged in tests at every preset, and shared between hosts, as `ScratchGround.Web.Scenes` does now.
That is guidance, not a requirement: apps that don't split it out lose only the automated check.

Limits: the Designer is a Windows app, so its changes can only be built here, not run; you'd check them on Windows.
Text measured in tests uses whichever measurer the test passes, so widths can differ slightly from the browser's
`measureText` or DirectWrite; a test should check the floor (no overflow), not exact pixels. Core has no measurer that runs everywhere today (each test file defines its own fake), so round 1 would add a simple approximate one for tests and the Designer's checks to share, with the real host measurer used where it's available.

## Recommendation

Do A, E, B, C and F, in four rounds, each a draft PR you can run, with the Designer and code helpers built in the
same round as the feature they show:

1. **Find and explain the clipping.** The overflow finder (E) with its overflow and warning grades, the scroll flag on `ElementClip` that `ScrollArea` sets, and the viewport presets in Core, with tests. In the
   Designer: phone presets, a portrait/landscape swap, red outlines and a "Check sizes" list. The "Responsive layout"
   guide (A). The demo scene fixed at 320 × 640, 390 × 844 and 844 × 390 with today's rules (a scrolling root and
   clipped rows), checked by a test at those sizes and by headless browser screenshots in the PR. Optionally run the
   finder over Passenger Scratch and HomeSpace scenes to list their overflowing elements.
2. **Min, max, percent and alignment** (B), with SGUI rules, tests and docs, plus the Designer's inspector fields,
   scene file and code generator.
3. **Viewport and size classes** (C) on both hosts and in the Designer's artboard, and a demo that switches between a
   two-pane landscape layout and a stacked portrait one, checked at the presets.
4. **Phone input** (F): touch drag scrolling with fling, and the on-screen keyboard. Browser only; nothing for the
   Designer.

The wrapping row (D) can follow if the guide or the apps show it's needed.

Decisions that are yours:

- Whether the library should name size classes, or only give the viewport and leave breakpoints to apps.
- Whether `Grow` should get a shrink option, or minimums and clips should be the only tools.
- Whether to start with round 1 alone, or 1 and 2 together.
- Whether the helpers' Designer half goes in each round (as above), or in one Designer round after the library work.
