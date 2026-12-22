# Accessibility: roles in the element DSL

Research, 2026-12-22. Nothing here is built. Checked against `main` at `1f3c9cb` (after size classes). Follows
[HTML-in-canvas and the browser host](html-in-canvas.md), which suggested semantics in core as its first step.

## The short version

- **Worth it, and it is the main thing between ScratchGround and production use.** Today a screen reader sees one
  window or one canvas with nothing inside. The same tree also serves Windows Voice Access ("click Save"), Magnifier
  following focus, UI test tools built on UI Automation (FlaUI, WinAppDriver, Appium), and agents that read the UI tree.
  Laws that cover software sold to the public (the European Accessibility Act, in force since June 2025; ADA and
  Section 508 in the US) expect it.
- **The DSL part is small.** One optional `Semantics` option on `ElementOptions`, good defaults from what elements
  already have (text, interaction, editable text, scroll areas), and a pass in `FrameCore` that turns the arranged
  frame into a semantics tree each frame. Platform-neutral, testable on Linux, a few hundred lines.
- **The cost is in each platform's adapter.** Windows means a UI Automation provider in the Windows host (`WM_GETOBJECT`,
  fragment providers, a handful of control patterns, change events). That is the bulk of the work. The browser host
  mirrors the same tree as hidden HTML with ARIA. Apple comes when those hosts exist.
- **Immediate mode suits it.** Accessibility APIs pull from a retained tree; ScratchGround rebuilds every frame. The host
  keeps the last semantics tree, diffs the next one by element path, and raises only what changed. Element paths are
  already stable ids for named elements.
- **Two ways to do Windows:** write the provider in C# (no new dependency, all ours, AOT-safe with source-generated COM),
  or use AccessKit, a Rust accessibility toolkit with C bindings and adapters for Windows, macOS, Linux, Android and
  iOS. My suggestion is our own C# provider, with core's roles and properties modelled on AccessKit's schema (which comes
  from Chromium's) so a later switch stays open.

## What screen readers and other tools need

Across UI Automation, NSAccessibility, AT-SPI and ARIA, the same few things:

1. **A tree** of nodes with a role (button, text, edit, list, list item, tab, check box, ...), a name, sometimes a value
   and a description, and states (focused, selected, checked, expanded, disabled, offscreen).
2. **Bounds** in screen coordinates, so magnifiers, touch exploration and "click at" work.
3. **Focus**: which node has keyboard focus, and an event when it moves. This drives Narrator and NVDA more than
   anything else.
4. **Actions** a tool can ask for: invoke, toggle, expand or collapse, select, set value, scroll, set focus.
5. **Change events**: structure changed, property changed, focus changed, invoked. UIA asks providers to raise these
   only when a client is listening (`UiaClientsAreListening`).
6. **Text** for editors: lines, words, caret and selection as ranges (UIA's `TextPattern`). This is the largest single
   piece and can come after the rest.

## What ScratchGround has today

- `ElementOptions` has layout, paint, `Text`, `EditableText`, `Interaction` (a hit target with an action name),
  `Cursor`, `Floating`, `Clip`. No roles, names or states.
- `ArrangedElement` paths and `ElementAddress` give stable ids for named elements; anonymous nodes have positional
  paths.
- Focus belongs to the app. The host only knows whether a `TextEditor` is focused (`IsTextEditorFocused`).
- Activation goes through `OnActivate(ArrangedElement)`, which an accessibility "invoke" can reuse.
- The Windows host owns its `HWND` and `WndProc` (CsWin32, `IsAotCompatible`); no `WM_GETOBJECT` handling.
- The browser host's canvas has an `aria-label` and a hidden text area for typing; nothing else.
- The repo's example apps have about 30 interactive elements, so defaults matter more than per-element work.

## Proposed DSL

A sketch, not a final API.

```csharp
public enum UiRole { None, Generic, Group, Text, Heading, Button, Link, CheckBox, Switch, RadioButton, Tab, TabList,
    TabPanel, List, ListItem, Tree, TreeItem, Menu, MenuItem, TextBox, Slider, ProgressBar, Image, Dialog, Toolbar,
    StatusBar, ScrollArea, Document }

[Flags]
public enum UiStates { None = 0, Focused = 1, Selected = 2, Checked = 4, Mixed = 8, Expanded = 16, Collapsed = 32,
    Disabled = 64, ReadOnly = 128, Required = 256, Busy = 512 }

public readonly record struct ElementSemantics(
    UiRole Role,
    string? Name = null,          // read out; defaults from descendant text
    string? Description = null,   // longer help text
    string? Value = null,         // slider value, text box contents, progress
    UiStates States = UiStates.None,
    int Level = 0,                // heading level, tree depth
    bool Hidden = false);         // decorative: leave it out of the tree

// ElementOptions gains: public ElementSemantics? Semantics { get; init; }
```

**Defaults, so apps get something without work:**

| Element has | Default node |
| --- | --- |
| `Text` | `Text`, name is the content (merged into an interactive parent's name when it is the only text) |
| `Interaction` and no `Semantics` | `Button`, name from its text descendants |
| `EditableText` | `TextBox`, value is the text (single line) |
| `Clip` with `ScrollsX` or `ScrollsY` | `ScrollArea` |
| `Image` and no `Semantics` | left out (decorative) unless the app gives a name |
| Anything else | left out; its children join the nearest included ancestor |

**Analyzer rules,** in the style of the existing SGUI rules: an interactive element with no name a tool could read
(warning), a `Semantics` with `Role.None` and a name (warning). These don't throw at run time, so they stay warnings
under your rule for errors.

**Focus:** the app tells the host which element is focused (a `Focused` state, or one `FocusedElement` address the
scene returns, like `IsTextEditorFocused` today). A tool's "set focus" arrives as an input the app handles. Tab order
and what focus means stay with the app; a focus helper could be a separate, optional piece later.

**Actions:** a tool's invoke, toggle, expand, select or set-value arrives as a new `UiInputKind` (for example
`AccessibilityAction`) with the element's path and the action, so the app handles it beside pointer and keys. Invoke can
also go straight to `OnActivate`, so buttons work with no app code.

## Core: the semantics pass

`FrameCore` builds a flat array of nodes per frame after arrange: path, parent index, role, name, value, states,
bounds, clip. It skips work when no adapter has asked for it (`UiaClientsAreListening` on Windows; the browser host's
mirror switched on). A diff against the last array by path yields added, removed and changed nodes for the adapters.
The Designer and tests can show and check the tree on any platform.

## Windows: two ways

**Our own UI Automation provider (suggested).**

- `WM_GETOBJECT` with `UiaRootObjectId` returns `UiaReturnRawElementProvider` for a fragment root on the window.
- One provider object per node, kept across frames by path, implementing `IRawElementProviderSimple` and
  `IRawElementProviderFragment` (navigate, bounding rectangle, runtime id from the path, set focus), and the root
  `IRawElementProviderFragmentRoot` (element from point, focused element).
- Patterns, in order of value: Invoke, Toggle, ExpandCollapse, SelectionItem, Value, Scroll, then Text for editors.
- Events: focus changed, structure changed, property changed (name, value, toggle state), invoked.
- Providers read an immutable snapshot of the last tree, so a call from UIA on another thread never sees a half-built
  frame. Which thread UIA calls on needs checking on Windows (`ProviderOptions_UseComThreading` marshals to the UI
  thread's apartment).
- AOT: CsWin32 can generate the UIA interfaces (WinForms does this); the provider objects need source-generated COM
  (`[GeneratedComClass]`) so `IsAotCompatible` stays true.
- Rough size: a first version (tree, bounds, focus, Invoke, Toggle, Value, events) is likely 1,500 to 2,500 lines in
  `ScratchGround.Ui`. Text pattern for `TextEditor` is a second piece of similar size.
- Testing: Accessibility Insights for Windows or Inspect, Narrator and NVDA on a real Windows machine, which is yours.

**AccessKit.**

- Push model made for immediate-mode UIs: the toolkit sends a full tree, then incremental updates keyed by integer ids,
  and the adapter answers the platform's queries. Actions come back through a handler.
- Adapters for Windows (UIA), macOS, Linux (AT-SPI), Android and iOS; a web adapter for canvas apps is planned, not
  available. Text inputs are supported; rich text isn't yet.
- C bindings exist (`accesskit-c`); there are no .NET bindings, so we would write the P/Invoke layer and ship a native
  library per platform and architecture. Pre-1.0, with frequent version bumps. MIT or Apache-2.0.
- It would save writing the Windows and Apple adapters, at the cost of a native dependency, which runs against how
  Clay.Net was just brought in-house.

## Browser

The same tree goes to hidden DOM nodes with ARIA roles and names, positioned over the canvas in a transparent layer (the
way Flutter web does it), or inside the canvas with geometry on Chrome 157+ (see the HTML-in-canvas note). Focus moves
with the app's focused element; a screen reader's click on a node becomes an accessibility action. This is cheaper than
the Windows adapter because the browser does the platform work.

## Suggested order

1. Core: `ElementSemantics`, defaults, the semantics pass, a tree view in the Designer, tests. All platforms.
2. Windows provider: tree, bounds, focus, Invoke, Toggle, Value, events. Check with Narrator and NVDA on the Dock.
3. Browser mirror.
4. Text pattern for `TextEditor` (Passenger Scratch's editor is the real test).
5. Apple, when the hosts exist.

## Decisions that are Nathan's

1. Build our own UI Automation provider, or take AccessKit's native library for Windows (and later macOS).
2. How focus reaches the host: a `Focused` state on elements, or one focused address the scene returns.
3. Whether interactive elements default to `Button`, or stay out of the tree until the app gives a role.
4. Whether accessibility actions go to the app as input, or invoke goes straight to `OnActivate`.
5. Whether the first round includes the browser mirror or stops at Windows.

## Sources

- [AccessKit](https://github.com/AccessKit/accesskit) and [accesskit-c](https://github.com/AccessKit/accesskit-c)
- [Implement a server-side UI Automation provider](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-serversideprovider)
- [UiaReturnRawElementProvider](https://msdn.microsoft.com/en-us/library/ee684069.aspx)
- [WinForms' CsWin32-generated IRawElementProviderFragmentRoot](https://source.dot.net/System.Windows.Forms.Primitives/_generated/233/Windows.Win32.IRawElementProviderFragmentRoot.g.cs.html)
