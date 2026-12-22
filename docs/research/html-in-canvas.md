# HTML-in-canvas and the browser host

Research, 2026-12-22. Nothing here is built. Checked against `main` at `64d901f` (after layout round 2). Web facts were
read on 2026-12-21 and 2026-12-22 from the pages listed under [Sources](#sources).

## The short version

- **What it is.** Chrome 157 (October 2026) shipped an API that lets a `<canvas>` lay out real DOM children and draw
  live snapshots of them into its 2D, WebGL or WebGPU context, while the browser keeps their accessibility, hit testing,
  focus and other page features. Edge follows Chromium. Firefox and Safari don't have it and haven't committed to it;
  Mozilla's engineers have argued against it. So every use needs a fallback.
- **What it gives ScratchGround most:** an accessibility tree with real geometry, and a way to put real HTML (links,
  a rich document, a native form) inside a ScratchGround layout at a place in its paint order.
- **What it doesn't fix:** IME composition, the code editor, and our own text layout. Composition formatting is one of
  the things the browser deliberately never paints into a canvas. For inline composition, `EditContext` (Chromium since
  121) is the better fit.
- **Suggested shape, in line with "the library handles the minimum, apps decide":**
  1. *Semantics, owned by the library.* A small, platform-neutral way to say what an element is (role, name, state) in
     `ScratchGround.Ui.Core`. The browser host mirrors it into hidden DOM nodes: inside the canvas with geometry on
     Chrome 157+, and as a positioned transparent layer elsewhere. Pixels still come from ScratchGround. Windows UI
     Automation and Apple accessibility can read the same data later.
  2. *An HTML slot, a primitive the app fills.* An element option that says "this element's pixels come from a DOM
     element the app owns". The library sizes it to the element's arranged rect, draws it at the right place in paint
     order with clipping, and routes hit testing to it. The app writes the HTML and its JavaScript. Elsewhere it falls
     back to a DOM overlay at the same rect.
  3. *Not this:* generating HTML for every element and letting the browser draw the scene. That is a second layout
     engine and a second renderer, works only in Chromium, and turns ScratchGround into a DOM framework.
- **So, to the question of who writes the HTML:** apps define HTML per element only where they want real HTML (slots).
  Everything else gets semantics from the library, not HTML from the app.

## The API, briefly

From the WICG spec and explainer and Chrome's docs:

- `content="drawable"` on the `<canvas>` lays its children out as DOM (default `fallback` keeps today's fallback
  behaviour). Each child that will be drawn needs the `drawable` attribute, which makes it an isolated paint root.
  Chromium 147 to 156 used a `layoutsubtree` attribute behind `chrome://flags/#canvas-draw-element`; it was renamed at
  157, which broke libraries built during the trial.
- The canvas fires a `paint` event once per rendering update, after the browser has painted, with `changedElements`.
  Canvas drawing in the handler shows in the same frame. DOM changes made there show next frame; DOM changes made in
  `requestAnimationFrame` (which runs before `paint`) show in the same frame. `canvas.requestPaint()` asks for a `paint`
  with no DOM change.
- `ctx.drawElementImage(element, dx, dy[, dw, dh])` (also with a source rect) draws the latest snapshot, from the
  border box. In 2D it also sets the element's geometry from the arguments and the context transform, so hit testing and
  accessibility bounds follow the pixels.
- `canvas.updateElementGeometry(element, { canvasTransform, canvasClip, preserveHitTestOrder })` sets geometry without
  drawing (needed for WebGL and WebGPU). `clearElementGeometry` takes an element out of hit testing and marks it
  offscreen for assistive technology. `getElementTransform` reads it back.
- `captureElementImage` returns a transferable `ElementImage` for workers and `OffscreenCanvas`.
- WebGL: `texElementSubImage2D`. WebGPU: `GPUQueue.drawElementImageToTexture`.
- Drawable children aren't hit-testable until they have geometry. They are in the accessibility tree from the start,
  without bounds until drawn or given geometry; `aria-hidden` and `inert` apply as usual.
- Detection: make a canvas, set `content = "drawable"`, check it reads back `"drawable"`.

**Never painted into the canvas** (privacy): cross-origin images, iframes, `url()` and SVG references; system colours
and preferences; spelling and grammar markers; visited-link styles; pending autofill; subpixel text anti-aliasing;
caption and video controls; **IME pop-ups and composition formatting**. Find-in-page highlights, scrollbars, form
control looks, caret blink and forced colours are painted.

## Where browsers stand

| Browser | Status |
| --- | --- |
| Chrome, Edge | On by default from 157. 147 to 156 behind a flag with the old attribute name. |
| Firefox | No position. Mozilla engineers on the standards-positions issue argue against rich UIs in canvas, and raise fingerprinting, web-compatibility ("pixel oracle") and ad-block-detection concerns. |
| Safari | No position. The first request was replaced by a new one with no label yet. |

One blog post cites StatCounter at about 19% of page views from Safari and Firefox (October 2026). A ScratchGround app
on the web has to work without it.

## What the browser host does by hand today

From `ScratchGround.Ui.Browser` and `docs/ui/browser-host.md`:

- **Drawing:** one op buffer per frame from `requestAnimationFrame`, replayed on a 2D context, with dirty rects.
- **Text:** measured with `measureText`, rows, carets, hit tests and selection laid out by `BrowserTextLayout`. Bold and
  italic runs don't change the font yet.
- **Hit testing, press, activation, cursor:** all in `FrameCore`, from the arranged scene.
- **Keyboard and focus:** the canvas takes keys. Focus inside the scene is the app's (core has no focus model).
- **Text input:** a hidden `<textarea>` near the press point while a `TextEditor` is focused, so IME, dead keys,
  dictation, mobile keyboards and paste work. Composition shows only in the system's candidate window, not inline.
- **Clipboard:** write through the async API; paste arrives as text input.
- **Accessibility:** none. Screen readers see one canvas and its `aria-label`. Core has no roles or names
  (`TextEditor` and the Windows host say the same).

## What HTML-in-canvas would change, item by item

| Area | Today | With HTML-in-canvas | Without it (fallback) | Worth it? |
| --- | --- | --- | --- | --- |
| Accessibility tree | Nothing | Hidden DOM nodes inside the canvas with real bounds, so screen readers, magnifiers and touch exploration find them where they're drawn | Same nodes as a transparent layer positioned over the canvas (the approach Flutter web takes), or as canvas fallback content without bounds | **Yes.** Needs semantics in core first; the API makes the browser side cleaner, not possible for the first time |
| Focus and keyboard for assistive tech | None | Focusable nodes with roles; activating one from a screen reader can be turned into the element's action | Same, on the overlay layer | Yes, with semantics |
| Hit testing | Core does it | Only needed for real DOM content drawn in slots | Overlay elements take their own pointer events | Keep core's; DOM only for slots |
| Links | Drawn text plus an action | A real `<a href>` in a slot: middle-click, context menu, copy link, status bar URL | Overlay link | Yes, as a slot use |
| Rich content (Markdown preview, docs, a form) | Must be rebuilt as elements | Real HTML in a slot, clipped and ordered with the scene | Overlay; always on top, no rounded clip | Yes, as a slot use |
| Text rendering (bidi, complex scripts, bold/italic) | Our own rows over `measureText` | Possible for slots. Using it for ordinary text needs DOM measurement fed into our layout, which costs a forced layout or a frame of lag | n/a | Not for ordinary text. Fix bold/italic in the canvas first |
| Selection, copy, find-in-page, translate | Only inside `TextEditor` | Work inside slots (DOM text). Find-in-page can't scroll our scroll areas to a match | Overlay slots get them too | Slots only |
| IME composition | Candidate window only | **Not painted** (privacy rule) | Same as today | No. Look at `EditContext` instead |
| Code editor | `TextEditor` + canvas | A native `<textarea>` can't carry atoms, colouring or our selection model | n/a | No |
| Spellcheck, autofill | None | Not painted | n/a | No |

## How it would plug into the browser host

This is a sketch for discussion, not a plan of record.

1. **Semantics in core (all platforms).** An optional `ElementSemantics` on `ElementOptions` with a role (button,
   link, text, heading, list, list item, text box, image, group, ...), a name, and a few states (selected, checked,
   expanded, disabled). Text elements and interactive elements could infer a default role and name so most apps get
   something for free; an app can override or hide. `FrameCore` produces a flat list per frame: element path, role,
   name, state, arranged rect, clip, and whether it is focusable. Nothing else in core changes, and the Windows host can
   ignore it until it does UI Automation.
2. **Browser host: a semantics mirror.** `scratchground.js` keeps one hidden DOM node per semantics entry, keyed by path,
   and updates only what changed each frame (one interop call with a buffer, like the draw ops). On Chrome 157+ the
   nodes are `drawable` children of the canvas and get `updateElementGeometry`; they are never drawn. Elsewhere they sit
   in a transparent, absolutely positioned layer over the canvas. A screen reader's click or focus on a node becomes an
   activation or a focus request on that path, which the app handles as it does any input.
3. **Browser host: HTML slots.** A new paint-only option, for example `ElementHtml(string DomId)`. The app creates that
   DOM element (with its HTML and JavaScript) as a child of the canvas or hands it to the host. Per frame the host sets
   its CSS size to the arranged rect, and in the replay calls `drawElementImage` at that point in the op stream, inside
   the current clip. That means replay moves from `requestAnimationFrame` to the canvas's `paint` event, with describe,
   layout and DOM updates staying in `requestAnimationFrame` so everything shows in one frame. Pointer events that land
   on a slot go to the slot, not to the scene. Fallback: the element sits in the overlay layer at the same rect.
4. **Text input stays as it is.** Separately, `EditContext` (Chromium 121+) could give inline composition for
   `TextEditor`, with the hidden textarea as the fallback. That is its own piece of work.

## What stays with the app

- The page, the server, how .NET starts (as today).
- The HTML inside a slot and all its JavaScript, styles and events.
- Which elements need semantics beyond the defaults, and the words for names.
- Focus order and what focus means in the scene (core still has no focus model).
- Whether to use slots at all, given they behave a bit differently in Firefox and Safari.

## Costs and risks

- **Two paths to keep working.** Every HTML-in-canvas path needs its overlay fallback, tested in Firefox and Safari.
- **The API is young.** It changed names at 157 and broke Three.js and PixiJS releases. Expect more change.
- **Frame structure.** Drawing in the `paint` event is a change to `scratchground.js` and to how `BrowserUiHost`
  schedules frames. Needs measuring.
- **Per-element cost.** Each `drawable` element is an isolated paint root with snapshots. Hundreds of semantics nodes
  as drawables may cost more than hidden nodes in an overlay. Measure before choosing the inside-the-canvas placement.
- **Interop.** One buffer per frame for semantics changes, like draw ops, so it shouldn't add many calls.
- **Size agreement.** ScratchGround's layout must own a slot's size. A slot that wants to size itself (Fit) needs a DOM
  measurement and either a forced layout or one frame of lag.

## Decisions that are Nathan's

1. Add a platform-neutral semantics option to core, or keep accessibility out of the library for now.
2. Add the HTML slot primitive, and is an overlay fallback (always on top, square clip) acceptable in Firefox and Safari.
3. Use the Chromium-only paths at all while Firefox and Safari don't have them.
4. Which first: semantics, slots, or `EditContext` for inline IME.
5. Whether any app (Passenger Scratch, HomeSpace) needs links or rich HTML soon, which sets the priority for slots.

## Sources

- [HTML-in-Canvas overview, Chrome for Developers](https://developer.chrome.com/docs/web-platform/html-in-canvas)
- [HTML-in-Canvas concepts](https://developer.chrome.com/docs/web-platform/html-in-canvas/concepts)
- [Chrome 157 announcement](https://developer.chrome.com/blog/html-in-canvas)
- [WICG explainer](https://github.com/WICG/html-in-canvas) and [spec](https://wicg.github.io/html-in-canvas/)
- [html-in-canvas.dev overview](https://html-in-canvas.dev/docs/overview/) (flag and old attribute name)
- [Mozilla standards-positions issue 1076](https://github.com/mozilla/standards-positions/issues/1076)
- [WebKit standards-positions issue 403](https://github.com/WebKit/standards-positions/issues/403)
- [HTML-in-Canvas is for canvas you already have](https://www.gabs.app/blog/html-in-canvas-chrome-157) (browser share,
  library breakage)
- [EditContext support, web-features explorer](https://web-platform-dx.github.io/web-features-explorer/features/edit-context)
