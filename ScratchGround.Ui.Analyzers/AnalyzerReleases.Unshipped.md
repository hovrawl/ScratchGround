; Unshipped analyzer releases
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|------
SGUI006 | ScratchGround.Ui.Usage | Error | ElementScopeNotClosedRule
SGUI007 | ScratchGround.Ui.Usage | Error | InvalidConstantValueRule

### Changed Rules

Rule ID | New Category | New Severity | Old Category | Old Severity | Notes
--------|--------------|--------------|--------------|--------------|-------
SGUI001 | ScratchGround.Ui.Layout | Error | ScratchGround.Ui.Layout | Warning | WrappedTextAncestorRule
SGUI002 | ScratchGround.Ui.Layout | Error | ScratchGround.Ui.Layout | Warning | TextElementHasChildrenRule
SGUI003 | ScratchGround.Ui.Layout | Error | ScratchGround.Ui.Layout | Warning | InteractiveElementIdentityRule
SGUI004 | ScratchGround.Ui.Layout | Error | ScratchGround.Ui.Layout | Warning | DuplicateSiblingIdRule
SGUI005 | ScratchGround.Ui.Layout | Error | ScratchGround.Ui.Layout | Warning | InvalidLayoutGeometryRule
