---
sessionId: session-261205-161138-1o9d
---

# Requirements

### Overview & Goals
Build `ScratchGround.Designer`, a standalone Windows visual scene designer built directly on `ScratchGround.Ui` (`WindowsUiWindow`). The tool lets developers visually construct, inspect, animate, and test `ScratchGround.Ui` scenes (layouts, styles, anchored popups/dropdowns, interactive click rules, and presentation animations) with 100% pixel-faithful live rendering, persist designs as JSON, and export clean C# `UiBuilder` scene code ready to wire to real application data.

### Scope
#### In Scope
- Standalone `ScratchGround.Designer` desktop application (`net11.0-windows`, `WinExe`) added to `ScratchGround.slnx`, consuming `ScratchGround.Ui` with no third-party UI frameworks or external NuGet packages.
- Visual authoring of a `ScratchGround.Ui` element hierarchy (`ElementLayout`, `ElementBackground`, `ElementBorder`, `ElementText`, `ElementInteraction`) with live preview rendering via `ClayLayoutAdapter`.
- Dual **Design** (click-to-select with bounds/padding overlays) and **Preview** (interactive click rules, anchored overlays, and animations) canvas modes.
- Declarative scene state variables (booleans and enums), conditional visibility/style overrides, anchored overlay layers (dropdowns/popups), and `OnClick` state-transition rules.
- Interactive animation testing using `ScratchGround.Ui`'s `ScalarTransition`, `BoundsTransition`, `Easing`, and `ElementPresentation` with play/pause, reset, loop, and timeline scrubbing.
- JSON scene persistence (`.sgscene.json`) via native `WindowsUiHost` Open/Save dialogs.
- C# code generation emitting a standalone `*Scene` class (matching `DockScene`/`VisualiserScene` conventions) plus an optional `WindowsUiWindow` wrapper, with Copy to Clipboard and Export `.cs`.
- Focused automated unit tests in `ScratchGround.Tests` for all pure designer logic.

#### Out of Scope
- Loading, compiling, or round-trip editing arbitrary external C# `WindowsUiWindow.Describe` implementations via Roslyn or `AssemblyLoadContext`.
- Direct drag-to-resize or freeform absolute-pixel positioning of Clay flow elements on the canvas (layout remains Clay-driven via `ElementLayout` properties).
- Image asset management, custom `IElementPaintAspect` plugin loading, or `WindowsUiSurfaceAnimation` (DirectComposition whole-window effects) editing in this initial series of checkpoints.
- Multi-document tabs, undo/redo history beyond `TextEditor`'s built-in field undo, or reusable component libraries/templates (can be added as follow-up checkpoints).

### User Stories
- As a `ScratchGround.Ui` developer, I want to add, reorder, and configure elements in a hierarchy tree and see the exact Clay + Direct2D result live so that I can iterate on layouts without edit-compile-run cycles.
- As a developer designing interactive UI, I want to define boolean/enum states, anchored dropdown/popup overlays, and click rules (e.g., "click `menu-btn` -> toggle `dropdownOpen`") and test them in Preview mode so that I can validate interaction flows before writing app code.
- As a developer tuning motion, I want to attach `ElementPresentation` translation/bounds transitions to elements or overlays and play or scrub them so that I can dial in durations and easing curves visually.
- As a developer moving from design to implementation, I want to save my scene as JSON and export clean C# `UiBuilder` + state/animation code so that I can drop it into a `WindowsUiWindow` and bind it to real domain data.

### Functional Requirements
1. **Live Preview Artboard**: Renders the current `SceneDocument` at configurable logical dimensions (DIPs) using `ScratchGround.Ui`'s real `ClayLayoutAdapter` and `WindowsCommandRenderer`.
2. **Hierarchy & Inspector**:
   - Tree panel supports adding child/sibling elements, deleting, duplicating, and reordering siblings, enforcing `UiBuilder`'s sibling-unique ID rule.
   - Inspector edits all built-in `ElementOptions` aspects: `ElementLayout`, `ElementBackground`, `ElementBorder`, `ElementText`, and `ElementInteraction`, plus artboard size.
3. **Design & Preview Modes**:
   - **Design mode**: Clicking the preview artboard selects the deepest element under the pointer and highlights its bounds/padding guides; state rules do not fire.
   - **Preview mode**: Clicking elements with an `ElementInteraction.Action` evaluates matching `InteractionRule` entries, updates live state, toggles anchored overlays, and triggers bound animations.
4. **States & Anchored Overlays**:
   - Scenes can define named boolean or enum state variables with initial values.
   - Nodes and overlays can bind visibility and style overrides to simple state predicates (`state == value` / `state != value`).
   - Overlays arrange independently of the base layout tree and position relative to an anchor node's arranged `DrawRect` (or fixed artboard coordinates) so popups/dropdowns never push flow siblings around.
5. **Animation Testing**:
   - Tracks bind to a node or overlay path and animate `TranslateSubtree` (X/Y offset) or `MapSubtreeToBounds` (scale / bud-from-anchor) using `ScratchGround.Easing` curves.
   - Transport controls support Play/Pause, Reset, Loop, and manual time scrubbing.
6. **Persistence & Code Generation**:
   - Save/Open `.sgscene.json` files with schema versioning and clear validation errors.
   - Generate deterministic C# code for a `*Scene` class (state fields, `Describe`, overlay composition, `Activate`, `AdvanceAnimations`, `PresentFrame`) with an optional `WindowsUiWindow` wrapper toggle, copyable to clipboard or exportable as `.cs`.

### Non-Functional Requirements
- **Library Boundary**: Keep `ScratchGround.Ui` completely app-agnostic; all designer models, inspector panels, and codegen live in `ScratchGround.Designer`.
- **Thread & Native Safety**: All `ClayLayoutAdapter` passes, rendering, and `WindowsUiHost` dialog calls run on the owning UI thread; never nest `ClayLayoutAdapter.Arrange` calls.
- **No Busy Loop**: The host animation timer runs strictly while preview playback is active (`HasActiveAnimations()` returns `false` at rest or when paused/scrubbing).
- **Testability**: All document, mutation, state evaluation, overlay layout, animation sampling, JSON serialization, and C# codegen logic must be pure and unit-testable without creating an HWND.

# Technical Design

### Current Implementation
`ScratchGround.Ui` provides:
- **Authoring (`ScratchGround.Ui/Authoring/Elements.cs`)**: `UiBuilder` produces immutable `ElementDescription` trees composed of `ElementOptions` (`ElementLayout`, `ElementBackground`, `ElementBorder`, `ElementText`, `ElementImage`, `EditableText`, `ElementInteraction`, `PaintAspects`).
- **Layout (`ScratchGround.Ui/Layout/ClayLayoutAdapter.cs`)**: `ClayLayoutAdapter.Arrange(roots, width, height)` runs Clay on the UI thread under a process-global `NativeGate` (restoring the previous Clay context on exit) and returns a managed `ElementFrame` containing `Elements` (`ArrangedElement` with `Path`, `Bounds`, `Options`), `Commands` (`DrawCommand`), and `CommandSources`.
- **Presentation & Animation (`ScratchGround.Ui/Presentation/ElementPresentation.cs`, `ScratchGround.Ui/Animation/`)**: Pure frame transforms (`TranslateSubtree`, `MapSubtreeToBounds`) and reusable transitions (`ScalarTransition`, `BoundsTransition`, `Easing`).
- **Hosting (`ScratchGround.Ui/Windows/WindowsUiWindow.cs`, `WindowsUiHost.cs`)**: `WindowsUiHost.Run` invokes `Describe(ITextLayoutMeasurer)` → `ClayLayoutAdapter.Arrange` (shell) → `PresentFrame(ElementFrame)` → `WindowsCommandRenderer.Draw`. `WindowsUiHost` also exposes `ShowOpenFileDialog`, `ShowSaveFileDialog`, `SetBounds`, `Minimize`, `Close`, and active-only animation scheduling via `HasActiveAnimations` / `AdvanceAnimations(elapsedSeconds, deltaSeconds)`.
- **Reference Consumer (`ScratchGround.Visualiser/`)**: `VisualiserWindow.cs` and `Canvas/GraphPresenter.cs` demonstrate custom draggable window chrome (`WindowState`), `TextEditor`-backed editing (`VisualiserEditing.cs`), anchored popups, and splicing clipped `DrawCommand` lists into a viewport element during `PresentFrame`.

### Key Decisions
1. **Isolated Preview Layout Pass + `PresentFrame` Command Splicing**: The designer owns a dedicated `ClayLayoutAdapter` on the UI thread and arranges the designed scene (and each visible overlay) at the artboard's logical dimensions during `PresentFrame` (after the outer shell's `ClayLayoutAdapter.Arrange` completes). The resulting preview `DrawCommand`s are translated to the preview viewport's artboard origin, wrapped in `PushClipCommand`/`PopClipCommand`, and spliced into the shell `ElementFrame` (matching `GraphPresenter.PresentFrame`). *Rationale*: Guarantees 100% pixel fidelity with `ScratchGround.Ui`, keeps artboard coordinates and `ElementPath`s completely isolated from the designer shell, and avoids any modification to `ScratchGround.Ui`.
2. **Base Layout Tree + Anchored Overlay Layers**: Flow elements live in `SceneDocument.RootNodes`; floating popups/dropdowns live in `SceneDocument.Overlays` with an `OverlayAnchor` (target node ID + edge + offset, or fixed artboard X/Y). Overlays are arranged in separate `ClayLayoutAdapter` passes and translated to their resolved anchor `DrawRect`. *Rationale*: Clay does not natively float popups over siblings without shifting layout; this mirrors how `VisualiserScene` already implements anchored popups and maps cleanly to generated C#.
3. **Pure Serializable Document Model (No Live UI Objects in Model)**: `SceneDocument` uses plain immutable/record C# types serialized with `System.Text.Json`, separate from `PreviewRuntimeState` and `PreviewAnimationEngine`. *Rationale*: Keeps authoring, runtime simulation, JSON persistence, and C# codegen cleanly decoupled and fully unit-testable without native handles.
4. **Idiomatic `*Scene` + Optional `WindowsUiWindow` Codegen**: `CSharpSceneGenerator` emits a standalone scene class matching `DockScene`/`VisualiserScene` (`Describe`, `Activate`, `HasActiveAnimations`, `AdvanceAnimations`, `PresentFrame`) with an optional minimal `WindowsUiWindow` wrapper. *Rationale*: Gives developers drop-in code that respects `ScratchGround.Ui`'s separation of window host vs. scene logic.

### Proposed Changes
- Add a new `ScratchGround.Designer` project to `ScratchGround.slnx` (and reference it from `ScratchGround.Tests`), modeled directly on `ScratchGround.Visualiser`'s window host (`WindowsUiWindow`, `WindowState`, `WindowsTextClipboard`, `TextEditor`-based field editing).
- Implement a 4-stage preview pipeline inside `PreviewComposer`:
  1. **Evaluate**: Apply `PreviewRuntimeState` (visibility & style overrides) to `SceneDocument` to emit `ElementDescription` trees via `UiBuilder`.
  2. **Arrange**: Run the isolated `ClayLayoutAdapter` for the base tree at `(Artboard.Width, Artboard.Height)` and for each visible `SceneOverlay`.
  3. **Animate & Position**: Resolve overlay anchors against base `ArrangedElement.Bounds`, apply active `PreviewAnimationEngine` transforms via `ElementPresentation.TranslateSubtree` / `MapSubtreeToBounds`, and retain the final preview `ElementFrame`s for both rendering and hit-testing.
  4. **Splice**: Translate preview commands into the designer shell's `preview-viewport` bounds, clip with `PushClipCommand`/`PopClipCommand`, draw artboard backdrop and (in Design mode) selection bounds/padding overlays, and splice into the shell frame.
- Build a three-pane designer UI in `DesignerScene`:
  - **Top bar**: Custom draggable chrome, scene title + dirty indicator, **Design / Preview** mode toggle, **Open / Save / Export C#** buttons, artboard preset selector, and window controls.
  - **Left pane**: Node Hierarchy tree + Overlays list + State Variables & Rules list.
  - **Center pane**: Live Preview Artboard viewport + bottom Animation Transport bar (Play/Pause, Reset, Loop, Scrub slider).
  - **Right pane**: Context-sensitive Inspector for the selected Node, Overlay, State Variable, Rule, or Animation Track.

### Data Models / Contracts
```csharp
namespace ScratchGround.Designer.Model;

public sealed record SceneDocument(
    int SchemaVersion,
    string Name,
    ArtboardSpec Artboard,
    IReadOnlyList<SceneNode> RootNodes,
    IReadOnlyList<SceneOverlay> Overlays,
    IReadOnlyList<SceneStateVariable> States,
    IReadOnlyList<InteractionRule> Rules,
    IReadOnlyList<AnimationTrackSpec> Animations);

public sealed record ArtboardSpec(float Width, float Height, DrawColorSpec BackgroundColor);

public sealed record SceneNode(
    string? Id,
    LayoutSpec Layout,
    BackgroundSpec? Background,
    BorderSpec? Border,
    TextSpec? Text,
    InteractionSpec? Interaction,
    StateCondition? VisibleWhen,
    IReadOnlyList<NodeStateOverride> Overrides,
    IReadOnlyList<SceneNode> Children);

public sealed record SceneOverlay(
    string Id,
    OverlayAnchor Anchor,
    StateCondition? VisibleWhen,
    SceneNode Root);

public sealed record OverlayAnchor(
    string? TargetNodeId, // null => fixed artboard coordinates
    OverlayEdge Edge,     // BottomLeft, BottomRight, TopLeft, Center, Fixed
    float OffsetX,
    float OffsetY);

public sealed record SceneStateVariable(
    string Name,
    StateValueKind Kind,  // Bool | Enum
    string InitialValue,
    IReadOnlyList<string> AllowedValues);

public sealed record StateCondition(string StateName, string ExpectedValue, bool Negate = false);

public sealed record InteractionRule(
    string TriggerAction,
    string TargetStateName,
    StateMutationKind Mutation, // Toggle | Set | Cycle
    string? Value = null);

public sealed record AnimationTrackSpec(
    string Id,
    string TargetPath,          // node path or overlay id
    AnimationKind Kind,         // Translate | MapBounds
    StateCondition? ActiveWhen, // null => manual playback only
    double DurationSeconds,
    EasingKind Easing,          // Linear | OutCubic | InCubic | OutBack | OutBounce
    float FromX, float FromY, float ToX, float ToY,
    float FromScaleX = 1f, float FromScaleY = 1f);
```

### File Structure
```text
ScratchGround.slnx                                    (modified: add ScratchGround.Designer)
ScratchGround.Tests/ScratchGround.Tests.csproj        (modified: reference ScratchGround.Designer)
ScratchGround.Tests/
  DesignerDocumentTests.cs                            (added)
  DesignerEditingTests.cs                             (added)
  DesignerStateTests.cs                               (added)
  DesignerAnimationTests.cs                           (added)
  DesignerPersistenceAndCodeGenTests.cs               (added)
ScratchGround.Designer/
  ScratchGround.Designer.csproj                       (added)
  app.manifest                                        (added)
  Program.cs                                          (added)
  DesignerWindow.cs                                   (added)
  WindowState.cs                                      (added)
  DesignerScene.cs                                    (added)
  DesignerEditing.cs                                  (added)
  Model/
    SceneDocument.cs                                  (added)
    SceneDocumentMutations.cs                         (added)
    SampleScenes.cs                                   (added)
  Preview/
    PreviewComposer.cs                                (added)
    PreviewHitResult.cs                               (added)
  Runtime/
    PreviewRuntimeState.cs                            (added)
    PreviewAnimationEngine.cs                         (added)
  Persistence/
    SceneJsonSerializer.cs                            (added)
  CodeGen/
    CSharpSceneGenerator.cs                           (added)
```

### Architecture Diagram
```mermaid
graph LR
  UI[DesignerScene & Inspector] --> Mut[SceneDocumentMutations]
  Mut --> Doc[SceneDocument]
  Doc --> Json[SceneJsonSerializer]
  Doc --> Gen[CSharpSceneGenerator]
  Doc --> Eval[PreviewRuntimeState]
  Eval --> Comp[PreviewComposer]
  Anim[PreviewAnimationEngine] --> Comp
  Comp --> Clay2[Preview ClayLayoutAdapter]
  Clay2 --> Pres[ElementPresentation]
  Pres --> Splice[DesignerWindow.PresentFrame]
  UI --> Shell[Shell ClayLayoutAdapter]
  Shell --> Splice
  Splice --> Render[WindowsCommandRenderer]
```

### Risks
- **Clay `NativeGate` / Thread Affinity & Capacity Limits**: `ClayLayoutAdapter` is thread-affine and has bounded element/wrapping capacities. *Mitigation*: Run the preview `ClayLayoutAdapter` strictly on the UI thread inside `PresentFrame` (never nested inside another `Arrange`), reuse a single `ClayLayoutAdapter` instance disposed in `DisposeApplicationResources`, and catch/display layout exceptions (e.g., unconstrained wrapped text) as a non-crashing banner inside the preview viewport instead of crashing the designer.
- **Duplicate Sibling IDs or Invalid Identifiers in Codegen**: `UiBuilder` throws on duplicate sibling IDs, and invalid C# identifiers break generated code. *Mitigation*: Enforce sibling-unique IDs in `SceneDocumentMutations`, and sanitize/validate C# class, namespace, and state field names in `CSharpSceneGenerator`.
- **Wrapped Text Measurement Mismatch**: Preview layout must use the exact same `ITextLayoutMeasurer` (`WindowsTextService`) as rendering. *Mitigation*: Capture the host's `ITextLayoutMeasurer` passed into `WindowsUiWindow.Describe` and supply it to the preview `ClayLayoutAdapter` (never create a divergent measurer).
- **Busy Animation Loop**: Polling animations when paused or scrubbing violates `ScratchGround.Ui` guidelines. *Mitigation*: `HasActiveAnimations()` returns `true` only when `PreviewAnimationEngine` has a running live transition or active playback transport; manual scrubbing invalidates once per pointer move.

# Testing

### Validation Approach
- **Automated Unit & Integration Tests (`ScratchGround.Tests`)**: All pure designer logic—document translation, tree mutations, state/rule evaluation, anchored overlay positioning, animation sampling/retargeting, preview hit-testing, JSON serialization, and C# code generation—is tested with `dotnet test ScratchGround.slnx` without opening a native window. Layout tests use a deterministic stub `ITextLayoutMeasurer` (matching existing `ScratchGround.Tests` layout tests) so `ClayLayoutAdapter` arrangement and `PresentFrame` splicing are verified end-to-end.
- **Build Verification**: Run `dotnet build ScratchGround.slnx` after every stage with 0 warnings/errors.
- **Manual Desktop Validation Checklist** (for the user to run interactively via `dotnet run --project ScratchGround.Designer`, since GUI windows are not launched from non-interactive command runners):
  - Window drag, minimize, maximize/restore, close, and crisp DPI rendering.
  - Adding/reordering/deleting nodes, editing text/color/layout fields, and clicking elements in Design mode to verify selection guides.
  - Switching to Preview mode, clicking a button to open/close an anchored dropdown/popup, and verifying sibling layout does not shift.
  - Playing, pausing, resetting, and scrubbing an animation track with smooth frame cadence and idle CPU when stopped.
  - Saving a `.sgscene.json` file, reopening it, and pasting/exporting generated C# into a test `WindowsUiWindow` to verify visual parity.

### Key Scenarios
1. **Document-to-Preview Pipeline**: A multi-level `SceneDocument` translates via `UiBuilder`, arranges via `ClayLayoutAdapter` at artboard size, and splices clipped `DrawCommand`s into the `preview-viewport` slot of a shell `ElementFrame`.
2. **Hierarchy & Inspector Edits**: Adding child/sibling nodes, reordering, deleting, and updating layout/style/text properties produces valid `SceneDocument` snapshots and updates arranged bounds immediately.
3. **Interactive Dropdown/Popup Flow**: Clicking an element with `Action = "toggle-menu"` in Preview mode toggles `menuOpen`, causes the anchored `SceneOverlay` to arrange below the button's `DrawRect`, and routes clicks inside the overlay before clicks on underlying base elements.
4. **Animation Playback & Scrubbing**: Toggling `menuOpen` retargets a `MapSubtreeToBounds` or `TranslateSubtree` track mid-flight without positional jumps; scrubbing to `t = 0`, `t = duration/2`, and `t = duration` deterministically produces expected transformed bounds; `HasActiveAnimations` returns `false` once settled or paused.
5. **JSON Round-Trip & C# Codegen**: Saving and loading a scene with nodes, overlays, states, rules, and animations preserves all fields identically; `CSharpSceneGenerator` emits syntactically valid C# (verified via `CSharpSyntaxTree.ParseText` with zero syntax diagnostics) for both scene-only and `WindowsUiWindow`-wrapped modes.

### Edge Cases
- **Layout Failure Resilience**: A user configures wrapped `Fit` text inside an unconstrained container (which causes `ClayLayoutAdapter.Arrange` to throw). `PreviewComposer` catches the layout error and renders an error diagnostic banner in the preview viewport instead of crashing the designer.
- **Duplicate Sibling IDs**: Attempting to rename or add a node with a sibling's existing ID is rejected with a validation message before reaching `UiBuilder`.
- **Missing Anchor or Target Path**: Deleting a node referenced by an `OverlayAnchor` or `AnimationTrackSpec` degrades gracefully (overlay falls back to fixed origin / track is skipped with a warning) rather than throwing.
- **Malformed JSON**: Loading a truncated, unknown-schema-version, or invalid `.sgscene.json` file surfaces a clear status message without corrupting the current scene.
- **Codegen Identifier Sanitization**: Scene names or state variable names containing spaces, hyphens, or leading digits are safely converted into valid C# identifiers.

### Test Changes
- Add `ScratchGround.Tests/DesignerDocumentTests.cs` (Stage 1).
- Add `ScratchGround.Tests/DesignerEditingTests.cs` (Stage 2).
- Add `ScratchGround.Tests/DesignerStateTests.cs` (Stage 3).
- Add `ScratchGround.Tests/DesignerAnimationTests.cs` (Stage 4).
- Add `ScratchGround.Tests/DesignerPersistenceAndCodeGenTests.cs` (Stage 5).
- Reference `ScratchGround.Designer` from `ScratchGround.Tests/ScratchGround.Tests.csproj`.

# Delivery Steps

### ✓ Step 1: Stage 1: Project scaffold, scene document model, and isolated preview canvas
`ScratchGround.Designer` builds, launches a live `WindowsUiWindow`, and renders a starter scene document inside an isolated preview artboard.

- Create `ScratchGround.Designer/ScratchGround.Designer.csproj` (`net11.0-windows`, `WinExe`, `app.manifest`, `InternalsVisibleTo("ScratchGround.Tests")`, referencing only `ScratchGround.Ui`) and add it to `ScratchGround.slnx` and `ScratchGround.Tests/ScratchGround.Tests.csproj`.
- Implement the core pure document model in `ScratchGround.Designer/Model/SceneDocument.cs` (`SceneDocument`, `ArtboardSpec`, `SceneNode`, layout/background/border/text/interaction specs) plus a built-in starter sample scene (`SampleScenes.cs`) demonstrating a toolbar, button, and card layout.
- Implement `ScratchGround.Designer/Preview/PreviewComposer.cs` to translate a `SceneDocument` into `ElementDescription` trees via `UiBuilder`, arrange them on the UI thread with an isolated `ClayLayoutAdapter`, and splice clipped, artboard-offset `DrawCommand`s into the designer's preview viewport during `PresentFrame` (mirroring `ScratchGround.Visualiser/Canvas/GraphPresenter.cs`).
- Implement `ScratchGround.Designer/DesignerWindow.cs` (deriving from `WindowsUiWindow` with custom draggable title bar, minimize/maximize/close controls, and `WindowState`) and `ScratchGround.Designer/DesignerScene.cs` with the three-pane shell layout (Hierarchy, Preview Canvas, Inspector).
- Add automated unit tests in `ScratchGround.Tests/DesignerDocumentTests.cs` covering document-to-`UiBuilder` translation, isolated `ClayLayoutAdapter` arrangement, and `PresentFrame` command splicing.

### ✓ Step 2: Stage 2: Node hierarchy tree, property inspector, and Design-mode canvas selection
Users can build and edit any `ScratchGround.Ui` element hierarchy via the tree panel, property inspector, and Design-mode canvas selection.

- Implement `ScratchGround.Designer/Model/SceneDocumentMutations.cs` for immutable/validated tree operations: add child, add sibling, delete node, duplicate subtree, move up/down, reparent, and sibling-unique ID validation.
- Build the Hierarchy panel in `DesignerScene.cs` with collapsible/indented node rows, active selection highlight, and add/delete/reorder action buttons.
- Build the Inspector panel and `ScratchGround.Designer/DesignerEditing.cs` (following `ScratchGround.Visualiser/VisualiserEditing.cs` and `ScratchGround.Ui`'s `TextEditor` pattern) to edit node ID, `ElementLayout` (direction, width/height `Fit`/`Grow`/`Fixed` + value, padding, gap), `ElementBackground` (RGBA + radius), `ElementBorder` (RGBA + width + radius), `ElementText` (content, font family, size, weight, wrap, color), `ElementInteraction` (action name, radius), and artboard dimensions/presets.
- Implement Design-mode canvas hit-testing (`PreviewComposer.HitTest`) so clicking inside the preview artboard selects the deepest `ArrangedElement` and draws selection bounds/padding guide overlays via `RoundedBorderCommand`.
- Add automated tests in `ScratchGround.Tests/DesignerEditingTests.cs` covering tree mutations, duplicate sibling ID rejection, inspector property parsing/clamping, and artboard-to-viewport hit-testing.

### ✓ Step 3: Stage 3: Scene states, anchored overlays, and Preview-mode interaction rules
Users can define scene state variables, anchored dropdown/popup overlays, and click rules, then test them interactively in Preview mode.

- Extend `SceneDocument` with `SceneStateVariable` (boolean or string-enum with initial value), `SceneOverlay` (named overlay root tree with `OverlayAnchor` targeting a node ID + edge/offset or fixed artboard coordinates, plus a `VisibleWhen` condition), `NodeStateOverride` (conditional visibility or background/border/text overrides), and `InteractionRule` (triggering on `ElementInteraction.Action` to `Toggle`, `Set`, or `Cycle` a state variable).
- Implement `ScratchGround.Designer/Runtime/PreviewRuntimeState.cs` to hold live preview state values, evaluate visibility/style overrides against `SceneDocument`, and execute `InteractionRule` actions on click.
- Extend `PreviewComposer` to arrange visible `SceneOverlay` trees in separate `ClayLayoutAdapter` passes, resolve their target anchor `DrawRect` from the base `ElementFrame`, position each overlay relative to its anchor (clamped or offset within the artboard), and composite overlay commands and hit-test regions above the base frame.
- Add the Design / Preview mode toggle to the toolbar, a State & Rules section to the side panel (create/edit state variables, toggle live values, attach click rules, add/configure anchored overlays), and route Preview-mode canvas clicks to `PreviewRuntimeState.Activate`.
- Add automated tests in `ScratchGround.Tests/DesignerStateTests.cs` covering boolean/enum rule transitions, conditional visibility/style overrides, anchored overlay positioning, and overlay-first hit-testing.

### ✓ Step 4: Stage 4: Animation testing and presentation playback
Users can attach `ScratchGround.Ui` presentation animations to nodes or overlays and test them with live playback and timeline scrubbing.

- Extend `SceneDocument` with `AnimationTrackSpec` targeting a node or overlay path, bound to a state condition or manual trigger, supporting `TranslateSubtree` (X/Y `ScalarTransition` offsets) and `MapSubtreeToBounds` (scale/bud-from-anchor `BoundsTransition`), with configurable duration and `ScratchGround.Easing` curve (`Linear`, `OutCubic`, `InCubic`, `OutBack`, `OutBounce`).
- Implement `ScratchGround.Designer/Runtime/PreviewAnimationEngine.cs` driving real `ScalarTransition` / `BoundsTransition` instances for live state-triggered playback (retargeting smoothly on mid-flight state flips) plus deterministic time-sampling at an explicit scrub position `t` in `[0, duration]`.
- Wire `DesignerWindow.HasActiveAnimations` and `AdvanceAnimations(double elapsedSeconds, double deltaSeconds)` to `PreviewAnimationEngine` so the host timer runs strictly while preview playback is active (no busy loop when idle or paused).
- Apply active track transforms via `ElementPresentation.TranslateSubtree` and `ElementPresentation.MapSubtreeToBounds` inside `PreviewComposer` before command splicing, and add an Animation inspector + bottom transport bar (Play/Pause, Reset, Loop, Scrub slider/time readout).
- Add automated tests in `ScratchGround.Tests/DesignerAnimationTests.cs` covering easing curve mapping, live transition retargeting, deterministic scrubbing, active-only scheduling flags, and `ElementPresentation` frame output.

### ✓ Step 5: Stage 5: JSON scene persistence and C# code generation
Users can save and open `.sgscene.json` scene files and generate clean, idiomatic C# `ScratchGround.Ui` scene code ready to drop into an application.

- Implement `ScratchGround.Designer/Persistence/SceneJsonSerializer.cs` using `System.Text.Json` with versioned schema (`schemaVersion: 1`), strict validation, and clean error messages for malformed files; wire Open/Save/Save As toolbar actions through `WindowsUiHost.ShowOpenFileDialog` and `ShowSaveFileDialog` with dirty-state tracking.
- Implement `ScratchGround.Designer/CodeGen/CSharpSceneGenerator.cs` to emit a formatted, deterministic C# `*Scene` class containing typed state fields, `Describe(ITextLayoutMeasurer)` (`UiBuilder` + `ElementOptions`), anchored overlay arrangement, `Activate(string? action)` rule switch, `HasActiveAnimations` / `AdvanceAnimations(double)` / `PresentFrame(ElementFrame)` animation wiring, plus an optional minimal `WindowsUiWindow` host wrapper toggle.
- Add a Code Export panel/modal in `DesignerScene.cs` with C# preview, Copy to Clipboard (`WindowsTextClipboard`), Export `.cs` via `ShowSaveFileDialog`, class/namespace name inputs, and the `Include WindowsUiWindow wrapper` toggle.
- Add automated tests in `ScratchGround.Tests/DesignerPersistenceAndCodeGenTests.cs` verifying JSON round-trip fidelity, invalid-file error handling, and C# code generation structure (including validating that generated code compiles cleanly with Roslyn/CSharpSyntaxTree or exact golden assertions).
- Update `PLAN.md` and `README.md` with checkpoint status, build/test results, and manual desktop validation checklists.