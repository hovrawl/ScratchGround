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

Applications keep domain state, which descriptions to build, focus and tab-stop policy, input meaning, item identity/lifetime, animation timing and choreography, window placement, and decisions about how surfaces are composed. Use plain application methods to compose repeated structures; the library does not require library-defined buttons, lists, or other widgets.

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

The returned `ElementFrame` is a managed snapshot: it owns its geometry and command provenance rather than retaining Clay's native memory. `ElementPresentation` returns a new presented frame for translations, scaling, or bounds mapping; use the presented frame for hit-testing when that is what is on screen.

## Drawing and aspect customization

`ElementAspectRenderer` converts built-in aspects and application-defined `IElementPaintAspect` data into the existing commands. Override a specific hook and delegate to `base` when the default remains appropriate. `ClayLayoutAdapter` accepts an optional renderer:

```csharp
using var layout = new ClayLayoutAdapter(textMeasurer, new MyAspectRenderer());
```

Backgrounds and underlays are emitted before text and children; borders and overlays are emitted after children. Custom aspect data is paint-only and does not reserve layout space or alter hit-testing. The default renderer ignores unknown aspect data. Custom hooks can emit supported commands, but introducing a new drawing-command type also requires renderer and presentation support.

The current `WindowsUiHost` uses the default aspect renderer internally; inject a custom resolver through `ClayLayoutAdapter` when using the lower-level layout path. The current command vocabulary is deliberately small rather than an open native drawing API.

## Text editing

Keep one `TextEditor` instance per application-owned editable field. The application decides which element has focus and routes input; the editor does not implement a global focus manager. Reuse the same `ITextEditorLayout` used for drawing so shaping, pointer hit-testing, caret placement, selection rectangles, and wrapping agree.

After layout provides an editor's current bounds, call `TextEditor.SetBounds(bounds, layout)`. Put `editor.Snapshot(caretVisible)` in that element's `ElementOptions.EditableText`; the renderer draws the snapshot. Route the relevant key, character, pointer, wheel, and focus changes to the editor, then rebuild the description when its visible state changes. `ScratchGround.Dock/DockEditing.cs` is the current end-to-end example of application-owned focus and routing.

The editor supplies selection, keyboard navigation/editing, undo/redo, clipboard integration through `ITextClipboard`, pointer selection, multiline scrolling, and a custom caret. Native IME composition and UI Automation/accessibility integration are not implemented yet; bidirectional navigation is not a full text-control implementation.

## Animation and presentation

`ScalarTransition`, `BoundsTransition`, `ScalarKeyframeCurve`, and `Easing` provide reusable mechanics, not scheduling or application policy. The caller supplies sample times, durations, easing, and targets; use `ElementPresentation` to map animation values onto a frame while retaining a separate resting layout.

For whole-surface effects, `WindowsUiHostCallbacks` can provide `WindowsUiSurfaceAnimation` tracks that DirectComposition plays independently of content redraws. The application still chooses choreography and input policy. Presentation headroom can be requested with `WindowsUiHostOptions.PresentationPaddingDips`; the enlarged margin is click-through and does not change content layout or input coordinates.

## Managed Windows host

For the ordinary standalone path, create a `WindowsUiHost` on the UI thread and call `Run` once. The host owns the window, blocking message loop, Direct2D/DirectWrite/DirectComposition resources, and disposal. `Run` asks the application to describe the initial frame and subsequent activated frames, and delivers input through `WindowsUiHostCallbacks`; callbacks run on the owning UI thread. The application owns the meaning of input, scene state, focus traversal, and placement.

`WindowsUiHost.CursorMonitor` and `WindowsUiGeometry` can be used to choose signed physical-pixel window bounds for a monitor. The current host is fixed-size unless the application explicitly calls `SetBounds`. It does not expose an application-owned-HWND/message-loop attachment API yet. Do not run `WindowsUiHost.Run` on a worker thread or from a terminal session that cannot host an interactive GUI.

After the host window has been created, `ShowOpenFileDialog` and `ShowFolderDialog` can show owner-bound Windows Common Item Dialogs on the owning UI thread. File filters use `WindowsUiFileDialogFilter` with semicolon-separated patterns; both methods return a managed filesystem path or `null` on cancellation, and the host keeps its HWND private. File and folder selection are separate dialog modes, and the calls are synchronous/modal rather than background operations.

`WindowsUiInputEvent` reports wheel input through `WheelDelta` in signed native 120-unit detents (including partial detents), along with the current `Shift` and `Control` states. `HorizontalWheel` distinguishes horizontal wheel input; wheel coordinates are client pixels at the event's DPI, like other pointer coordinates. Applications choose whether those gestures scroll, pan, or zoom.

## Runnable examples and validation

From the repository root on Windows:

```powershell
dotnet build ScratchGround.slnx
dotnet test ScratchGround.slnx
dotnet run --project ScratchGround.Consumer
dotnet run --project ScratchGround.Dock
```

The console consumer validates library behavior without opening a native window. `ScratchGround.Dock` is the graphical consumer and currently demonstrates custom application state, animation, focus/navigation policy, editing, summon/dismiss, and presentation padding. Run it interactively to validate desktop rendering and input.

## Current limits

- Windows x64 only; the Clay adapter uses process-global native state and is thread-affine.
- Wrapped Fit/Grow text has a constrained ancestor-layout requirement and the adapter has bounded capacities; see its exceptions and regression tests.
- The managed host owns its HWND and pump. External-window hosting, runtime display-change handling, and device-loss recreation are not implemented.
- Native IME composition, UI Automation/accessibility, and a general-purpose control/widget set are out of scope.
- The library is currently consumed as a project reference in this repository; package publishing is not configured.

This README describes the checked-in implementation, not a promise of production completeness. See the repository `PLAN.md` for checkpoint status and pending manual validation.
