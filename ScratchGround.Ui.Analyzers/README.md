# ScratchGround.Ui.Analyzers

Build rules for apps that use `ScratchGround.Ui`. Each rule (SGUI001–SGUI007) flags code that would throw at runtime
and close the window, such as a text element with children or an element scope that is never closed, so the mistake
shows in the editor and fails the build instead.

| Rule | Checks |
| --- | --- |
| SGUI001 | Wrapped Fit/Grow text sits in a column chain with Fixed or Grow width |
| SGUI002 | Elements with text have no children |
| SGUI003 | Interactive elements have a named id and an action |
| SGUI004 | Sibling ids are unique |
| SGUI005 | Padding and gap are whole numbers of 0 or more; wrapped Fixed text has room inside its padding |
| SGUI006 | `OpenElement` scopes are disposed |
| SGUI007 | Constant sizes, radii, offsets, text styles and text runs are in range |

All rules are errors by default; lower one in `.editorconfig` with `dotnet_diagnostic.SGUI001.severity = warning`.

## How apps get it

- **From the package:** `ScratchGround.Ui` ships this analyzer, so nothing extra is needed.
- **In this repository:** `Directory.Build.targets` attaches it to every project that references `ScratchGround.Ui`.
- **From source in another repository:** add a project reference with `OutputItemType="Analyzer"` and
  `ReferenceOutputAssembly="false"` (see [Getting started](../docs/getting-started.md#using-the-library-from-source-instead)).

## Files

| File | What it holds |
| --- | --- |
| `UiLayoutRulesAnalyzer.cs` | SGUI001–SGUI005: walks `UiBuilder.OpenElement` scopes, including across helper methods |
| `UiValueRulesAnalyzer.cs` | SGUI006–SGUI007: discarded scopes and out-of-range constants |
| `AnalyzerReleases.*.md` | Rule release tracking; add new or changed rules to `Unshipped` |

Targets `netstandard2.0` (Roslyn's requirement). Tests are `ScratchGround.Tests/UiLayoutAnalyzerTests.cs` and
`UiValueAnalyzerTests.cs`. Full reference: [Build rules](../docs/analyzers.md).
