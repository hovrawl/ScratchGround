# Build rules (ScratchGround.Ui.Analyzers)

The `ScratchGround.Ui.Analyzers` project is a Roslyn analyzer that checks how your code uses `UiBuilder` and the
element types while you type and build. Every rule flags code that would throw at runtime and close the window, so
the rules are errors by default. This page lists the rules, how they get into your project, and how to tune them.

## How the rules reach your project

| You use ScratchGround.Ui as | The rules come from |
| --- | --- |
| The `ScratchGround.Ui` NuGet package | The package itself (`analyzers/dotnet/cs`). Nothing to add. |
| A project in this repository | `Directory.Build.targets`, which attaches the analyzer to every project that references `ScratchGround.Ui` (except `ScratchGround.Tests`, which runs it on purpose against bad code) |
| A project reference from another repository (a submodule) | A second project reference: see [Using the library from source](getting-started.md#using-the-library-from-source-instead) |

## The rules

### SGUI001: retired in 0.3.0

This rule reported wrapped `Fit` or `Grow` text under a `Row` or a `Fit`-width ancestor, which layout used to reject.
Since 0.3.0 layout settles every width before it measures wrapped text, so that text lays out under any ancestor. The
rule is off by default and its id is not reused.

### SGUI002: text elements must be leaves

An element with `Text` is measured as a whole string and can't hold children. Put the text in a child of a container.

### SGUI003: interactive elements need a name and an action

`Interaction` needs a named id (hit-testing and `OnActivate` report it by path) and a non-empty action.

### SGUI004: sibling ids must be unique

Two children of the same parent can't share an id. Ids only need to be unique among siblings; use
`ElementAddress.Root(...).Child(...)` to find an element by route.

### SGUI005: padding, gap and wrapped width

`Padding` and `Gap` must be whole numbers from 0 (layout never rounds them). Wrapped text with a `Fixed` width needs
`Width - 2 × Padding` above 0.

### SGUI006: element scopes must be closed

`OpenElement` returns a scope that must be disposed. If its result is thrown away (`ui.OpenElement("x");` or
`_ = ui.OpenElement();`), every later sibling becomes its child and `Complete` throws `InvalidOperationException`.

```csharp
ui.OpenElement("header");                 // error SGUI006
using (ui.OpenElement("header")) { }      // fine
using var body = ui.OpenElement("body");  // fine: closes at the end of the block
```

Returning the scope from a helper (`UiBuilder.ElementScope Panel(UiBuilder ui) => ui.OpenElement("panel");`) is fine;
the caller's `using` closes it without boxing.

### SGUI007: constant values the library rejects

Flags constants that are out of range for:

| Where | Allowed |
| --- | --- |
| `ElementSize.Fixed(v)`, `new ElementSize(ElementSizeMode.Fixed, v)` | finite, 0 or more |
| `ElementBorder` `Width`, `Radius`; `ElementInteraction` `Radius` | finite, 0 or more |
| `ElementClip` and `ElementFloating` `OffsetX`, `OffsetY` | finite |
| `ElementTransform.Rotate`, `Scale`, `Skew`, `Translate`, `At` arguments; `new ElementTransform(...)` origins | finite |
| `TextStyle` | a family that isn't empty, size above 0, weight 1–999 |
| `TextRun` | start 0 or more, length above 0, weight 1–999 |

It checks constructor arguments, object initialisers and `with` expressions. Values computed at runtime are not
checked: clamp them yourself.

### SGUI008: batch subtree transforms outside loops (warning)

Calling `ElementPresentation.TranslateSubtree` or `ElementPresentation.MapSubtreeToBounds` inside a `for`, `foreach`,
`while`, or `do` loop allocates a full copy of the frame's elements and commands on every iteration. Collect transforms
into a reusable `FramePresentation` (or `SubtreeTransform` span with `ElementPresentation.Apply`) and build once after
the loop.

### SGUI009: use the host-supplied `UiBuilder` in `Describe`

`WindowsUiWindow.Describe(UiBuilder ui, ITextLayoutMeasurer layout)` and
`BrowserUiCanvas.Describe(UiBuilder ui, ITextLayoutMeasurer layout)` receive a host-owned `UiBuilder` whose backing
buffers are reused across frames. Allocating `new UiBuilder()` inside `Describe` throws away that reuse, and calling
`ui.Complete()` on the host-owned builder throws `InvalidOperationException` at runtime.

### SGUI010: retain stateful UI objects across frames

Instantiating `UiLayout`, `TextEditor`, `ScrollModel`, `ScrollArea`, `BoundsTransition`, `ScalarTransition`,
or `CaretBlinkModel` unconditionally inside `Describe` or `PresentFrame` resets its state and allocates every frame.
Store it in a field on the window or scene and reuse it across frames (lazy `??=` or guarded cache initialisation into a
field is allowed).

### SGUI011: avoid boxing `UiBuilder.ElementScope` (warning)

`UiBuilder.ElementScope` is a value type so `using (ui.OpenElement(...))` and `using var scope = ui.OpenElement(...);`
allocate nothing. Assigning or returning it as `IDisposable` or `object` boxes it on the heap for every element. Keep
the concrete `UiBuilder.ElementScope` type.

### SGUI012: layout options out of range

`ElementSize` `Min` and `Max` must be finite and 0 or more, and a `Max` other than 0 must not be below `Min`. A Percent
size must be from 0 to 1 (so `ElementSize.Percent(0.5f)` is half). `ElementLayout.AspectRatio` must be finite and 0 or
more, and each side of an `ElementPadding` a whole number from 0 to 65535. Layout throws
`ArgumentOutOfRangeException` otherwise.

```csharp
var size = ElementSize.Grow with { Min = 200, Max = 100 }; // error SGUI012: Max below Min
var half = ElementSize.Percent(50);                         // error SGUI012: from 0 to 1
```

## Changing a rule's severity

Correctness rules (`SGUI002`–`SGUI007`, `SGUI009`, `SGUI010`, `SGUI012`) are errors by default; performance guidance rules
(`SGUI008`, `SGUI011`) are warnings by default. To change any rule in your project, add it to an `.editorconfig` next to
your project:

```ini
[*.cs]
dotnet_diagnostic.SGUI005.severity = warning
```

`none` turns a rule off. A one-off suppression works too:
`#pragma warning disable SGUI005` ... `#pragma warning restore SGUI005`.

> **Warning:** Lowering a rule doesn't make the layout work. The same code still throws when the window draws it.

## What the rules can't see

The rules read source, so they can't check values computed at runtime, element counts against `LayoutCapacity`,
nesting depth, or threads. [What can go wrong](ui/pitfalls.md) lists those.

## Working on the analyzer

- Source: `ScratchGround.Ui.Analyzers/UiLayoutRulesAnalyzer.cs` (SGUI001–SGUI005), `UiValueRulesAnalyzer.cs`
  (SGUI006, SGUI007, SGUI012), and `UiPerformanceRulesAnalyzer.cs` (SGUI008–SGUI011). It targets `netstandard2.0` as Roslyn
  requires.
- Tests: `ScratchGround.Tests/UiLayoutAnalyzerTests.cs`, `UiValueAnalyzerTests.cs`, and
  `UiPerformanceAnalyzerTests.cs` compile small sources and check the diagnostics.
- Record new or changed rules in `AnalyzerReleases.Unshipped.md`; the release-tracking analyzer warns otherwise.
- When you add a runtime check to `ScratchGround.Ui`, consider whether a rule can catch it at build time.
