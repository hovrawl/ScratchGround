# ScratchGround.Ui.Analyzers

Build rules for apps that use `ScratchGround.Ui`. Correctness rules (SGUI002–SGUI007, SGUI009–SGUI010, SGUI012) are
errors by default; performance rules (SGUI008, SGUI011) are warnings by default. SGUI001 is retired and off.

| Rule | Severity | Checks |
| --- | --- | --- |
| SGUI001 | Off | Retired in 0.3.0: wrapped text now lays out under any ancestor |
| SGUI002 | Error | Elements with text have no children |
| SGUI003 | Error | Interactive elements have a named id and an action |
| SGUI004 | Error | Sibling ids are unique |
| SGUI005 | Error | Padding and gap are whole numbers of 0 or more; wrapped Fixed text has room inside its padding |
| SGUI006 | Error | `OpenElement` scopes are disposed |
| SGUI007 | Error | Constant sizes, radii, offsets, text styles and text runs are in range |
| SGUI008 | Warning | Subtree transforms (`TranslateSubtree`/`MapSubtreeToBounds`) are not called inside loops |
| SGUI009 | Error | Host `Describe` overrides write into the supplied `UiBuilder` instead of allocating or completing one |
| SGUI010 | Error | Stateful UI models (`UiLayout`, `TextEditor`, `ScrollModel`, transitions, etc.) are retained in fields |
| SGUI011 | Warning | `UiBuilder.ElementScope` is not boxed to `IDisposable` or `object` |
| SGUI012 | Error | Size limits, Percent sizes, aspect ratios and padding sides are in range |

Lower or raise any rule in `.editorconfig` with `dotnet_diagnostic.SGUI005.severity = warning`.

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
| `UiPerformanceRulesAnalyzer.cs` | SGUI008–SGUI011: loop transforms, host `UiBuilder` reuse, retained state, and scope boxing |
| `AnalyzerReleases.*.md` | Rule release tracking; add new or changed rules to `Unshipped` |

Targets `netstandard2.0` (Roslyn's requirement). Tests are `ScratchGround.Tests/UiLayoutAnalyzerTests.cs`,
`UiValueAnalyzerTests.cs`, and `UiPerformanceAnalyzerTests.cs`. Full reference: [Build rules](../docs/analyzers.md).
