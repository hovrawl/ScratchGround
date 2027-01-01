# What can go wrong

This page lists every mistake that makes a ScratchGround app throw or misbehave, what guards against it, and what to
do instead. Read it before a big layout, and come back when a window closes unexpectedly.

## Why mistakes close the window

`WindowsUiWindow.Run` stops at the first exception from `Describe`, a hook, layout or drawing, closes the window and
rethrows the exception from `Run`. A description the layout can't handle is therefore a crash, not a warning in the
corner. Most of those descriptions can be seen in the source, so the package ships build rules that make them
compile errors. What is left can only be seen at runtime and is listed further down.

## Caught at build time

The `ScratchGround.Ui` package adds these rules to every project that references it. They are errors: each one is a
description that would throw. [Build rules](../analyzers.md) explains how they work and how to change a severity.

| Rule | Mistake | What happens at runtime | Do this instead |
| --- | --- | --- | --- |
| SGUI002 | An element with `Text` that has children | `NotSupportedException` | Put the text in a child label of a container |
| SGUI003 | `Interaction` on an element without a named id, or with an empty action | `ArgumentException` | `ui.OpenElement("save", new() { Interaction = new ElementInteraction("save") })` |
| SGUI004 | Two siblings with the same id | `ArgumentException` from `OpenElement` | Unique ids among siblings (they only need to be unique under one parent) |
| SGUI005 | Negative or fractional `Padding`/`Gap`; wrapped `Fixed` text no wider than its left and right padding | `ArgumentOutOfRangeException` | Whole numbers of 0 or more; a wider box or less padding |
| SGUI006 | `ui.OpenElement(...)` whose scope is thrown away | `InvalidOperationException` from `Complete`; later siblings become its children | `using (ui.OpenElement(...)) { }` or `using var _ = ui.OpenElement(...);` |
| SGUI007 | A constant that is out of range: negative `ElementSize.Fixed`, border width or radius, interaction radius; `NaN`/infinite clip or floating offsets; `TextStyle` with no family, size 0 or less, weight outside 1–999; `TextRun` with negative start, length 0 or less, weight outside 1–999 | `ArgumentOutOfRangeException` from layout, text drawing or `TextRuns.Create` | Valid values; clamp computed values (see below) |
| SGUI008 | Calling `ElementPresentation.TranslateSubtree` or `MapSubtreeToBounds` inside a loop (warning) | Clones the entire frame's elements and commands on every iteration | Batch transforms with `FramePresentation` or `ElementPresentation.Apply` |
| SGUI009 | Allocating `new UiBuilder()` or calling `ui.Complete()` inside `WindowsUiWindow.Describe` or `BrowserUiCanvas.Describe` | Defeats host buffer reuse; `ui.Complete()` on the host builder throws `InvalidOperationException` | Write elements directly into the `ui` parameter passed to `Describe` |
| SGUI010 | Unconditionally creating `UiLayout`, `TextEditor`, `ScrollModel`, `ScrollArea`, `BoundsTransition`, `ScalarTransition`, or `CaretBlinkModel` inside `Describe` or `PresentFrame` | Resets retained state and allocates every frame | Store it in a field on the window or scene (or lazily initialize with `??=`) |
| SGUI011 | Assigning or returning `UiBuilder.ElementScope` as `IDisposable` or `object` (warning) | Boxes the scope struct on the heap for every element | Use `using (ui.OpenElement(...))` or `using var`, and return `UiBuilder.ElementScope` from helpers |
| SGUI012 | `ElementSize` `Min`/`Max` negative or with `Max` below `Min`; a Percent outside 0 to 1; a negative `AspectRatio`; an `ElementPadding` side that is negative or fractional | `ArgumentOutOfRangeException` from layout | Valid values; clamp computed values |

> **Warning:** The rules only see constants and the structure of your code. A value computed at runtime, such as
> `ElementSize.Fixed(available - 40)` going negative on a small window, or an offset from a division by zero, passes
> the build and still throws. Clamp computed sizes with `MathF.Max(0, ...)` and check divisors.

## Caught only at runtime

| Mistake | Exception | What to do |
| --- | --- | --- |
| More elements than a `LayoutCapacity` tier you chose (127 / 511 / 1023 / 2047). There is no limit by default (`Unlimited`) | `ArgumentException` naming `LayoutCapacity` | Pick a larger tier or `Unlimited`, or describe only the visible rows of a long list |
| Nesting more than 64 levels deep | `ArgumentException` | Flatten the description |
| Using a `UiLayout` (or the host) from another thread | `InvalidOperationException` | Do work on a worker, then `Host.PostInvalidate()` and describe on the UI thread |
| Reusing a `UiBuilder` after `Complete` without calling `Reset()`, calling `Complete` twice, or calling `Complete`/`Reset` on a host-owned `UiBuilder` inside `Describe` | `InvalidOperationException` | Write into the host's `ui` in `Describe`, or call `Reset()` between standalone passes |
| Closing scopes out of order (manual `Dispose` calls) | `InvalidOperationException` | Use `using` so scopes close in reverse order |
| Wrapped text in a custom layout path whose measurer is not an `ITextLayoutMeasurer` | `NotSupportedException` | Use the measurer the host passes to `Describe`, or implement `ITextLayoutMeasurer` |
| Wrapped `Fit`/`Grow` text whose width changes after its height is measured | `InvalidOperationException` | Give the text or its parent a `Fixed` width |
| Negative or non-finite computed sizes, radii or offsets | `ArgumentOutOfRangeException` | Clamp computed values |
| A computed `TextStyle` with an empty family, size 0 or less, or weight outside 1–999 | `ArgumentOutOfRangeException` when it is measured or drawn | Validate styles built from settings or user input |
| `TextRuns.Create` with runs that overlap, are unsorted, or run past the text | `ArgumentException` | Build runs in order from the text you show |
| `TextEditor.SetBounds` with a width or height of 0 or less (a collapsed panel) | `ArgumentOutOfRangeException` | Skip `SetBounds` until the element has a size |
| A `PixelImage` whose bytes are not premultiplied BGRA of exactly width × height × 4 | `ArgumentException` | Decode with `WindowsImageDecoder.Decode`, or premultiply yourself |
| Drawing commands you add in `PresentFrame` with `NaN` coordinates or a line width of 0, or unbalanced clip commands | Exception when the frame is drawn | Check values before adding commands; pair every `PushClipCommand` with a `PopClipCommand` |
| A transform or clip closed out of order (`PopTransformCommand` while a clip opened inside it is still open), or left open | `InvalidOperationException` when the frame is drawn | Close scopes in reverse order of opening |
| `ElementTransform` made from a `NaN` or infinite angle, factor, distance or origin (SGUI007 catches constants) | `ArgumentOutOfRangeException` when it is made | Check computed values, for example an angle from a division |
| Registering a global hotkey another program owns, or a second hotkey without unregistering | `Win32Exception` / `InvalidOperationException` | Catch it in `OnStarted` and pick another chord; call `UnregisterGlobalHotKey()` first |

## Things that are silently ignored

These don't throw, but don't do what you might expect:

- **Paint aspects in a window.** `WindowsUiHost` lays out with the default `ElementAspectRenderer`, which ignores
  `ElementOptions.PaintAspects`. Custom renderers only work with your own `UiLayout`; in a window, draw extra
  commands in `PresentFrame` (see [Drawing and custom aspects](drawing-and-custom-aspects.md)).
- **A clip offset on an axis that isn't clipped** is ignored.
- **Background radius** is not checked; a negative or `NaN` radius draws something undefined.
- **Hit-testing only finds interactive elements.** Clicking a label inside a button reaches the button; an element
  without `Interaction` is never the target of `OnActivate`.
- **Anonymous elements** (no id) get positional paths that change when siblings change. Don't key state on them.
- **A transform with a scale of 0** draws nothing and can't be hit; `TryMapToLayout` returns false for it.
- **Commands added in `PresentFrame` next to a transformed element** (`DrawBeforeElement`, `DrawAfterElement`) sit
  outside its transform, in its parent's coordinates. Give them the element's transform yourself if they should turn.
- **Monitor DPI changes** are not followed. Moving the window to another monitor keeps the old DPI until you call
  `Host.SetBounds(bounds, newDpi)`.

## Crashes from the old native Clay binding

ScratchGround first laid out with a native Clay library through a C# binding. That caused crashes that are gone since
the switch to the managed C# port (`Hovrawl.Clay.Net` 0.6.0, PLAN.md stage 19):

| Old crash | Cause | Now |
| --- | --- | --- |
| `CLAY_ERROR_TYPE_INTERNAL_ERROR` on screens with many labels (the IRC client's settings page) | clay.h fixed its clip table at 100 entries, and every `Fit`-width text used a measurement clip | No clip table limit; `Fit` text uses `FitShrink` instead of a clip |
| More than 100 `Fit` labels rejected up front | The guard for the crash above | Gone |
| `PlatformNotSupportedException` outside Windows x64 | The native library was built for win-x64 only | Layout runs anywhere .NET runs (tests run on Linux); drawing is still Windows-only |
| Layout state shared between adapters | Clay's current context was process-global, guarded by a lock | One managed `ClayContext` per adapter |
| Wrong layout in Native AOT builds | `Clay.static.lib` was built with 4-byte enums while the binding expected 1-byte ones | No native library to link |
| Arena exhaustion when the native element count was too small | Fixed arena sized from `LayoutCapacity` | No arena and no limit by default; `LayoutCapacity` is an optional cap |

Since 0.3.0 layout is ScratchGround's own pass, adapted from Clay's rules, so none of these can come back. Its sizes
are checked against the Clay port in the tests (`LayoutPassReferenceTests`).

## Where these were found

The list comes from the throw sites in `ScratchGround.Ui` (`UiBuilder`, the layout tree's checks and `UiLayout.Arrange`,
`WindowsTextService`, `TextRuns`, `TextEditor`, `PixelImage`, the renderer and the host), the errors the managed Clay
port can report (`Clay.Net/Errors.cs`), the commit history (`54f4740` managed port, `69a520c` clip table, `50066cb`
AOT enum fix, `18cdc04` first analyzer) and pull requests #3 and #4.
