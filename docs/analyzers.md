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

### SGUI001: wrapped Fit/Grow text needs a column chain

Wrapped text measures its height from its width. With `Fit` or `Grow` width, that width is only known after layout,
which works when every ancestor is a `Column` with `Fixed` or `Grow` width. A `Row` or a `Fit`-width ancestor breaks
it and layout throws `NotSupportedException`.

```csharp
using (ui.OpenElement("row", new() { Layout = new(ElementDirection.Row) { Width = ElementSize.Grow } }))
{
    // error SGUI001: broken by 'row'
    using (ui.OpenElement("note", new() { Layout = new() { Width = ElementSize.Grow },
        Text = new ElementText(longText, body, ink, Wrap: true) })) { }
}
```

Fix: give the text a `Fixed` width (`Width = ElementSize.Fixed(280)`), or make the chain columns. The rule follows
helper methods across the project, including helpers with a `wrap` parameter.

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

Returning the scope from a helper (`IDisposable Panel(UiBuilder ui) => ui.OpenElement("panel");`) is fine; the
caller's `using` closes it.

### SGUI007: constant values the library rejects

Flags constants that are out of range for:

| Where | Allowed |
| --- | --- |
| `ElementSize.Fixed(v)`, `new ElementSize(ElementSizeMode.Fixed, v)` | finite, 0 or more |
| `ElementBorder` `Width`, `Radius`; `ElementInteraction` `Radius` | finite, 0 or more |
| `ElementClip` and `ElementFloating` `OffsetX`, `OffsetY` | finite |
| `TextStyle` | a family that isn't empty, size above 0, weight 1–999 |
| `TextRun` | start 0 or more, length above 0, weight 1–999 |

It checks constructor arguments, object initialisers and `with` expressions. Values computed at runtime are not
checked: clamp them yourself.

## Changing a rule's severity

Every rule is an error by default. To make one a warning (for example while you migrate old code), add it to an
`.editorconfig` next to your project:

```ini
[*.cs]
dotnet_diagnostic.SGUI001.severity = warning
```

`none` turns a rule off. A one-off suppression works too:
`#pragma warning disable SGUI001` ... `#pragma warning restore SGUI001`.

> **Warning:** Lowering a rule doesn't make the layout work. The same code still throws when the window draws it.

## What the rules can't see

The rules read source, so they can't check values computed at runtime, element counts against `LayoutCapacity`,
nesting depth, or threads. [What can go wrong](ui/pitfalls.md) lists those.

## Working on the analyzer

- Source: `ScratchGround.Ui.Analyzers/UiLayoutRulesAnalyzer.cs` (SGUI001–SGUI005) and `UiValueRulesAnalyzer.cs`
  (SGUI006–SGUI007). It targets `netstandard2.0` as Roslyn requires.
- Tests: `ScratchGround.Tests/UiLayoutAnalyzerTests.cs` and `UiValueAnalyzerTests.cs` compile small sources and check
  the diagnostics.
- Record new or changed rules in `AnalyzerReleases.Unshipped.md`; the release-tracking analyzer warns otherwise.
- When you add a runtime check to `ScratchGround.Ui`, consider whether a rule can catch it at build time.
