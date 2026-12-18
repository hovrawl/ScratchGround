# ScratchGround.Ui

`ScratchGround.Ui` is a Windows-only .NET library for describing and presenting custom interfaces with a small retained frame pipeline. It is an experiment in removing repeated Win32, Direct2D, DirectWrite, DirectComposition, layout, and text-editing boilerplate—not a widget catalog or an application framework.

The library currently targets `net11.0-windows` and uses CsWin32, Direct2D/DirectWrite, DirectComposition, and Clay. Public types retain the `ScratchGround` namespace.

## What the library owns

- Scoped, transient element descriptions and built-in layout, text, background, border, interaction, and paint-aspect data.
- Clay-backed arrangement into managed element frames, with hierarchical `ElementAddress` lookup.
- Renderer-neutral drawing commands, default aspect resolution, and pure presentation transforms.
- Reusable scalar, bounds, and keyframe animation mechanics.
- Text editing state, selection/navigation/history/scroll behavior, and Windows text shaping, hit-testing, and drawing.
- The optional managed Windows host: owned borderless window, message pump, graphics resources, one DirectComposition surface, input delivery, and cleanup.

## What the application owns

Applications keep domain state, which descriptions to build, focus and tab-stop policy, input meaning, item identity/lifetime, animation durations and choreography, window placement, and decisions about how surfaces are composed. The managed host supplies the animation clock and active-only scheduling. Use plain application methods to compose repeated structures; the library does not require library-defined buttons, lists, or other widgets.

`UiBuilder` creates a fresh description for a layout pass. It is not a persistent reconciled widget tree: keep durable state in the application and rebuild descriptions when that state changes. Named element IDs are unique among siblings, not global. Use `ElementAddress.Root(...).Child(...)` when resolving a named route across repeated subtrees. Anonymous elements have positional paths and should not be used as persistent application identity.

## Basic description and layout

```csharp
using ScratchGround;

var textStyle = new TextStyle("Segoe UI", 16);
var builder = new UiBuilder();
using (builder.OpenElement("panel", new ElementOptions
       {
           Layout = new ElementLayout
           {
               Width = ElementSize.Fixed(280),
               Height = ElementSize.Fixed(96),
               Padding = 12
           },
           Background = new ElementBackground(new DrawColor(0.08f, 0.10f, 0.14f), 8),
           Border = new ElementBorder(new DrawColor(0.35f, 0.42f, 0.54f), 1),
           Text = new ElementText("Hello from the library", textStyle, new DrawColor(0.92f, 0.94f, 0.97f)),
           Interaction = new ElementInteraction("open")
       }))
{
}

IReadOnlyList<ElementDescription> description = builder.Complete();
using var layout = new ClayLayoutAdapter(textMeasurer);
ElementFrame resting = layout.Arrange(description, width: 640, height: 480);
ArrangedElement? target = resting.FindElement(ElementAddress.Root("panel"));
```

Dimensions in descriptions, drawing commands, and frames are logical units (DIPs). The `ITextMeasurer` passed to `ClayLayoutAdapter` must use the same font shaping and measurement rules as the renderer. The managed Windows host supplies its DirectWrite-backed layout and text services itself.

The returned `ElementFrame` is a managed snapshot: it owns its geometry and command provenance rather than retaining Clay's layout state. `ElementPresentation` returns a new presented frame for translations, scaling, or bounds mapping; use the presented frame for hit-testing when that is what is on screen.

## Drawing and aspect customization

`ElementAspectRenderer` converts built-in aspects and application-defined `IElementPaintAspect` data into the existing commands. Override a specific hook and delegate to `base` when the default remains appropriate. `ClayLayoutAdapter` accepts an optional renderer:

```csharp
using var layout = new ClayLayoutAdapter(textMeasurer, new MyAspectRenderer());
```

Backgrounds and underlays are emitted before text and children; borders and overlays are emitted after children. Custom aspect data is paint-only and does not reserve layout space or alter hit-testing. The default renderer ignores unknown aspect data. Custom hooks can emit supported commands, but introducing a new drawing-command type also requires renderer and presentation support.

The current `WindowsUiHost` uses the default aspect renderer internally; inject a custom resolver through `ClayLayoutAdapter` when using the lower-level layout path. The current command vocabulary is deliberately small rather than an open native drawing API.

### Styled text runs

`ElementText.Runs` styles ranges of a text without splitting it into elements: build them with
`TextRuns.Create(text.Length, [new TextRun(start, length, Color: red, Weight: 700, Underline: true)])`. Runs set
colour, weight, italic, underline, strikethrough and background. Weight, italic and the lines are part of layout and
measurement; colour and background only change drawing. Text with runs skips the bitmap glyph cache.

## Clipping and scrolling

`ElementOptions.Clip` cuts an element's children off at its bounds; `ElementClip.OffsetX`/`OffsetY` scroll them by that distance inside it (an offset on an unclipped axis is ignored). Arranged elements record their clipping ancestors in `ArrangedElement.ClipAncestors`, and hit-testing and cursor resolution only reach an element inside those ancestors' bounds in the same frame. The application owns the offset and its range. `ScrollModel` has the arithmetic; the optional `ScrollArea` adds measuring a viewport's content from an arranged frame, wheel steps, keep-in-view, and thumb geometry and dragging, for vertical scrolling:

```csharp
private readonly ScrollArea pageScroll = new(ElementAddress.Root("settings").Child("page"));

// Describe: the viewport clips and scrolls; its children use Fit or Fixed heights.
using (ui.OpenElement("page", new() { Layout = new(ElementDirection.Column) { Width = ElementSize.Grow, Height = ElementSize.Grow }, Clip = pageScroll.Clip() }))
{
    // ...
}

// After arranging: re-arrange if the content shrank and the offset was pulled back into range.
if (pageScroll.Measure(frame)) { /* arrange again */ }

// Wheel over the page:
if (pageScroll.Wheel(input.WheelDelta)) { /* redraw */ }
```

## Text editing

Keep one `TextEditor` instance per application-owned editable field. The application decides which element has focus and routes input; the editor does not implement a global focus manager. Reuse the same `ITextEditorLayout` used for drawing so shaping, pointer hit-testing, caret placement, selection rectangles, and wrapping agree.

After layout provides an editor's current bounds, call `TextEditor.SetBounds(bounds, layout)`. Put `editor.Snapshot(caretVisible)` in that element's `ElementOptions.EditableText`; the renderer draws the snapshot. Route the relevant key, character, pointer, wheel, and focus changes to the editor, then rebuild the description when its visible state changes. `Apps/ScratchGround.Dock/DockEditing.cs` is the current end-to-end example of application-owned focus and routing.

The editor supplies selection, keyboard navigation/editing, undo/redo, clipboard integration through `ITextClipboard`, pointer selection, multiline scrolling, and a custom caret. Native IME composition and UI Automation/accessibility integration are not implemented yet; bidirectional navigation is not a full text-control implementation.

## Animation and presentation

`ScalarTransition`, `BoundsTransition`, `ScalarKeyframeCurve`, and `Easing` provide reusable mechanics, not scheduling or application policy. The caller supplies sample times, durations, easing, and targets; use `ElementPresentation` to map animation values onto a frame while retaining a separate resting layout.

For whole-surface effects, `WindowsUiHostCallbacks` can provide `WindowsUiSurfaceAnimation` tracks that DirectComposition plays independently of content redraws. The application still chooses choreography and input policy. Presentation headroom can be requested with `WindowsUiHostOptions.PresentationPaddingDips`; the enlarged margin is click-through and does not change content layout or input coordinates.

## Managed Windows host

For the ordinary standalone path, derive an application-owned window from `WindowsUiWindow`, supply `WindowsUiHostOptions` to its base constructor, and override `Describe`. Optional hooks include `OnStarted`, `OnInput`, `OnActivate`, focus/animation queries, and frame/surface presentation. `DockWindow` and `VisualiserWindow` are worked examples; their STA entry points only construct, run, and dispose the window. The base owns one sealed `WindowsUiHost` and builds one lifetime callback bundle internally, not a subscription list. It never invokes application overrides from its constructor. `Run` is single-use; `DisposeApplicationResources` releases derived resources before host disposal, with both cleanup paths attempted on failure.

File drops are off by default. A window that wants them passes `acceptsFileDrops: true` in `WindowsUiHostOptions`; files and folders dropped from Explorer or the desktop then arrive as one `FilesDropped` input with their full paths in `Paths`, the client point they landed on and the element path under it. The host only reads the drop (Windows' `WM_DROPFILES`) and lets it through when the app runs elevated; it shows no drag highlight, and deciding what a drop means is left to the app.

Construct, run, and dispose on the same UI thread. Hooks run synchronously there: slow handlers block message processing just as callbacks do. The protected `Host` exposes native operations without giving scenes ownership of the window. `OnStarted` runs after the first frame and native/rendering initialization, before message pumping. The lower-level `WindowsUiHost.Run`/`WindowsUiHostCallbacks` API remains available for composition-based callers.

`AdvanceAnimations(double elapsedSeconds, double deltaSeconds)` receives host-monotonic seconds since `Run` and the interval since the preceding active animation tick. The first delta is measured from timer activation; restarting after idle excludes that idle interval. Delayed ticks are not clamped. Existing scenes use elapsed time for absolute-time transitions; incremental animation can use delta. The host's content timer still runs only while `HasActiveAnimations` reports work, not as a continuous update loop. Native DirectComposition playback remains separate and uses its completion wakeup. Low-level callers may supply either legacy `AdvanceAnimations` or `AdvanceAnimationFrame`, not both.

### Runtime global hotkeys

Call `Host.RegisterGlobalHotKey(chord)` from `OnStarted` or a later UI-thread hook and handle presses in `OnGlobalHotKeyPressed`. Call `Host.UnregisterGlobalHotKey()` to remove it; unregister first to change the chord. There is at most one active binding per host: registering another without removal throws rather than accumulating handlers. Removal with no binding is harmless; shutdown removes any remaining registration automatically.

```csharp
protected override void OnStarted() =>
    Host.RegisterGlobalHotKey(new WindowsUiHotKey(WindowsUiKey.Space, control: true, alt: true));

private void ChangeBinding(WindowsUiHotKey chord)
{
    Host.UnregisterGlobalHotKey();
    Host.RegisterGlobalHotKey(chord);
}
```

Registration requires a live native window and can fail with `Win32Exception` if another application owns the chord. After a failed replacement the previous binding is no longer registered; callers can catch the failure and choose recovery. Re-registration uses a fresh ID so queued presses for a removed binding cannot invoke its replacement. IDs are bounded to the Windows application range; exhaustion throws rather than reusing a stale ID. Low-level callers provide `GlobalHotKeyPressed` before running and may register from `Started`. Constructor-option `HotKey` remains supported for compatibility, but Dock no longer uses it. No multicast subscriptions or per-binding native callback delegates are introduced.

`WindowsUiHost.CursorMonitor` and `WindowsUiGeometry` can be used to choose signed physical-pixel window bounds for a monitor. The current host is fixed-size unless the application explicitly calls `SetBounds`. It does not expose an application-owned-HWND/message-loop attachment API yet. Do not run `WindowsUiHost.Run` on a worker thread or from a terminal session that cannot host an interactive GUI.

After the host window has been created, `ShowOpenFileDialog` and `ShowFolderDialog` can show owner-bound Windows Common Item Dialogs on the owning UI thread. File filters use `WindowsUiFileDialogFilter` with semicolon-separated patterns; both methods return a managed filesystem path or `null` on cancellation, and the host keeps its HWND private. File and folder selection are separate dialog modes, and the calls are synchronous/modal rather than background operations.

`ShowSaveFileDialog` provides the equivalent owner-bound Save As operation with a suggested filename, default extension, and overwrite confirmation. It selects a destination only; copying, cancellation, and temporary-file cleanup remain application responsibilities. `Scratch.Library` demonstrates this separation: download/decryption/export run on a worker, and completion plus the native dialog run on the UI thread. Its active-only frame callback consumes a coalesced progress snapshot while pending, then stops at idle; there is no cross-thread host access or async native callback.

`WindowsImageDecoder.Decode` uses WIC to produce immutable, tightly packed premultiplied BGRA `PixelImage` data (default limit: 16,777,216 pixels). It can run on a worker and returns no retained native resources. Set `ElementOptions.Image = new ElementImage(image)` with explicit layout dimensions to emit an `ImageCommand`; presentation translation/scaling applies to the destination bounds. `WindowsCommandRenderer` maintains a bounded 64-entry LRU `ID2D1Bitmap1` cache keyed by `PixelImage` reference. Images stretch to those bounds: aspect-ratio/fit choices belong to the application, as demonstrated by the library cover. There is no intrinsic sizing, image-specific rounded mask, animation, EXIF orientation, or color-profile policy; installed WIC codecs determine accepted formats, and decode failures need an app-owned fallback.

`WindowsUiInputEvent` reports wheel input through `WheelDelta` in signed native 120-unit detents (including partial detents), along with the current `Shift` and `Control` states. `HorizontalWheel` distinguishes horizontal wheel input; wheel coordinates are client pixels at the event's DPI, like other pointer coordinates. Applications choose whether those gestures scroll, pan, or zoom.

## Runnable examples and validation

From the repository root on Windows:

```powershell
dotnet build ScratchGround.slnx
dotnet test ScratchGround.slnx
dotnet run --project Apps\ScratchGround.Consumer
dotnet run --project Apps\ScratchGround.Dock
```

The console consumer validates library behavior without opening a native window. `ScratchGround.Dock` is the graphical consumer and currently demonstrates custom application state, animation, focus/navigation policy, editing, summon/dismiss, and presentation padding. Run it interactively to validate desktop rendering and input.

## Current limits

- Windows only (rendering and hosting). Layout uses the managed Clay port (`Hovrawl.Clay.Net` 0.6.0, from the clay.net repository): each `ClayLayoutAdapter` owns its own context, there is no native Clay library, and the adapter is thread-affine.
- Wrapped Fit/Grow text has a constrained ancestor-layout requirement and the adapter has bounded capacities; see its exceptions and regression tests.
- The managed host owns its HWND and pump. External-window hosting and runtime display-change handling are not implemented; device-loss recreation (`D2DERR_RECREATE_TARGET` / `DXGI_ERROR_DEVICE_REMOVED` / `DXGI_ERROR_DEVICE_RESET`) is handled by recreating the graphics device, bitmap cache, and composition tree.
- Native IME composition, UI Automation/accessibility, and a general-purpose control/widget set are out of scope.
- The library is currently consumed as a project reference in this repository; package publishing is not configured.

This README describes the checked-in implementation, not a promise of production completeness. See the repository `PLAN.md` for checkpoint status and pending manual validation.
