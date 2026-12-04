---
sessionId: session-261204-075101-1nih
---

# Requirements

### Goal
Build a Windows C#/.NET program-flow visualiser using `ScratchGround.Ui`, with **Simulate** (guided source walkthrough) and **Real** (observed execution) capabilities. Start at the application's entry point or any selected method and follow startup, callback/event registration, drawing-related code, and interaction handlers. Library source projects remain first-class inputs without requiring `Main` or a UI.

### Consecutive checkpoints
**1. Canvas proof:** a new runnable application with chromeless shell, top-right minimise/maximise-restore/close controls, a top-menu loading entry, and an application-owned graph viewport showing clearly labelled fixture data with eased connectors, arrowheads, and a traveling directional pulse. Pan, cursor-anchored zoom, select nodes, reset view, and fit graph. The loading entry explains that real loading arrives in the next checkpoint; it must not pretend to load code.

**2. Source analysis / Simulate, immediately next:** evaluate analysis backends, agree the choice, then load a C# project or solution and replace fixtures with real method relationships. Discover executable entry points including top-level statements; offer method search and arbitrary library-method roots. Provide bounded caller/callee expansion, collapse/reset, source locations, outgoing call sites, and a guided path through calls and branch choices with a hypothetical stack. Identify supported callback registrations and follow handlers as separate event-entry paths. Include referenced source projects and external/unresolved boundaries; do not explore inside source-less DLLs yet.

**3. Real execution, explicitly next:** after a debugger-adapter feasibility/approval gate, launch an explicitly selected, already-built trusted .NET executable with matching source/PDBs. Set source breakpoints at startup or a chosen handler, interact with the target's own window, inspect paused thread stacks, step into/over/out, continue, and stop the session. This is the simpler exact-stack starting point, not continuous invocation recording. Detailed recording/instrumentation is a second-pass capability, not part of this checkpoint.

Work one checkpoint at a time; stop after each handoff before beginning the next. Delivery stages subdivide these checkpoints, not permission to implement the entire roadmap at once.

### Meaning of the graph
- A static call edge represents a source-level relationship, not proof that execution took that path.
- Graph depth is not a recorded call stack. Label interface/virtual targets, unresolved calls, and external boundaries appropriately.
- Simulate shows a user-selected possible path, call sites, relevant branch predicates, and an explicitly hypothetical stack. Branch choices are assumptions, not evaluated conditions or proof of path feasibility; do not claim statement-level interpretation or concrete variable values.
- Startup can register a handler and then return to a message loop. A later click begins a separate callback stack: show registration and dispatch links, not a fictional uninterrupted startup-to-click stack. Likewise distinguish physical calls from async scheduling/continuations.
- Explain what drawing-related source describes by showing declarations, literals, conditions, and calls where available. Do not promise predicted pixels, computed layout, a reconstructed UI, or automatic semantic understanding of arbitrary UI frameworks.
- Real shows actual paused stacks tagged with process, thread, stop, source/build match, and observation origin. Do not label every adjacent frame as an observed source call site when symbols do not establish it. Neither a paused stack nor a sample is a complete execution history.

### Boundaries
No conventional UI framework, canvas widget in the library, generic graph engine, automatic whole-solution diagram, source editing, binary decompilation, live file watching, code interpreter, predicted UI preview, runtime profiler, automatic input replay, or complete call recording in these checkpoints. Runtime attach, arbitrary expression evaluation, variable editing, and reverse/time-travel debugging are deferred; the first Real slice only launches a consented target. Library changes require consultation and explicit approval individually; permission to plan them is not permission to implement them.

# Technical Design

### Existing foundation
The completed refactor is the baseline. `ScratchGround.Ui/README.md` and the actual sources establish Clay layout, CsWin32-backed Direct2D/DirectWrite/DirectComposition, `net11.0-windows`, and the public `ScratchGround` namespace. Preserve the completed refactor and archive. The accepted canvas checkpoint is committed as `3d6bf8e`; source-analysis work remains a separate application slice except for individually approved host APIs.

Follow `ScratchGround.Dock/Program.cs` and `DockScene.cs`: create `WindowsUiHost` on the STA UI thread, describe chrome with `UiBuilder`, handle application input through `WindowsUiHostCallbacks`, and derive drawing in `PresentFrame`. `Invalidate()` coalesces redraws; no continuous rendering loop is needed. Use the existing xUnit project and the real-scene arrangement pattern from `ScratchGround.Tests/DockLayoutTests.cs`.

### Application ownership and data flow
Keep one new executable initially, with ordinary internal components rather than an engine or extra service projects. Analysis executes in-process on cancellable background work, as agreed; neither compiler objects nor mutable worker state cross into rendering. Publish results through a thread-safe completion queue and apply matching-generation results on the UI thread. Cancel and discard stale results on reload or shutdown. `WindowsUiHost.Invalidate` is owner-thread-only; the current animated canvas schedules the next frame, and any future cross-thread wake-up API needs separate approval. Clay, native hosting, text measurement, and rendering remain UI-thread-only.

```mermaid
graph LR
 Input[Host input] --> Scene[Application scene]
 Scene --> Camera[Camera and selection]
 Scene --> Analysis[Background source analysis]
 Analysis --> Snapshot[Plain graph data]
 Snapshot --> Scene
 Analysis --> Walk[Assumed path and stack]
 Walk --> Scene
 Scene --> Runtime[Runtime session]
 Runtime --> Adapter[Approved debugger adapter]
 Adapter --> Target[Separate target process]
 Adapter --> Stops[Observed paused stacks]
 Stops --> Scene
 Scene --> Layout[Chrome layout]
 Camera --> Canvas[Visible graph projection]
 Layout --> Frame[Presented frame]
 Canvas --> Frame
 Frame --> Host[Host drawing]
```

### Canvas mechanics
- Lay out only chrome and a viewport placeholder through Clay. Build graph node cards and connector commands in the application's presentation pass; do not insert an entire codebase into the layout tree.
- Maintain double-precision world positions, separate from viewport DIPs and signed native client pixels. Convert pixels using event DPI, then use `view = viewportOrigin + (world - cameraOrigin) * zoom`; invert the same equation for picking. Cast to drawing floats only after subtracting the camera origin.
- Clamp zoom to finite positive bounds, preserve the world point under the cursor during zoom, and reject non-finite geometry. Use left-button background dragging for pan, taking advantage of the host's existing capture for interactive elements. Cancel gestures on capture/focus loss.
- The viewport placeholder is the host hit target. Application hit-testing selects graph nodes in reverse paint order using the same projected geometry and viewport containment as rendering. This avoids relying on the hierarchy clipping that `ElementFrame.HitTest` explicitly does not provide.
- Cull off-screen nodes before command generation; cull edges by segment/route intersection, including edges whose endpoints are both off-screen. Start with a simple bounds scan, not a speculative spatial-index dependency. Clip partial cards and connectors to the viewport.
- Draw connectors behind cards, and chrome outside the graph clip. The visualiser owns eased cubic routing and samples routes into reusable line segments; it computes arrowheads and pulse positions from route tangents. Preserve `CommandSources` alignment when composing the final frame. Keep resting graph positions separate from camera projection and pulse animation.
- Fixtures include a chain, branching, a shared callee, recursion, a cycle, disconnected nodes, and large signed coordinates. Start with fixed fixture placement; source-backed views use deterministic breadth/rank placement with a visited set and bounded expansion, not a force-directed simulation.

### Library consultation gates
Current `Rendering/Drawing.cs` supports rectangles, borders, text, and editor snapshots—not connector lines or scoped viewport clips. `Windows/WindowsCommandRenderer.cs` rejects unknown commands. The host now provides managed minimise and `SetBounds`; it does not yet provide a native file/folder picker.

The user approved these narrowly scoped additions individually:
- A straight line-segment drawing primitive with endpoints, stroke width, and color. The visualiser samples eased curves and constructs arrowheads; no curve or arrow widget belongs in the library.
- Scoped rectangular clipping, with balanced renderer state and defined compatibility with `Presentation/ElementPresentation.cs`. Rendering clips do not silently change hit-testing semantics.
- A managed host minimise operation and a `ShowInTaskbar` option (normal GUI-window behavior by default, with an opt-out for tool windows), using CsWin32-backed APIs and the native restore/surface handling needed to resume correctly. Do not expose HWNDs to the application; the existing dock opts out to preserve its role.
- A host-owned managed file/folder picker operation using CsWin32-supported Windows Common Item Dialogs. The app chooses file or folder mode and supplies source-file filters; the host owns the native dialog and HWND and returns a managed selected path. Keep application-specific workspace discovery and selection in the visualiser.

No generic canvas, camera, graph, node, or graph-layout type belongs in the library. If an addition is declined, agree a reduced proof explicitly rather than hiding missing functionality or bypassing the host with handwritten native code.

The maximise control initially means application-controlled fill-current-monitor-work-area/restore through `SetBounds`, preserving the existing no-native-maximise/no-snap policy. Save restored bounds and DPI and keep signed monitor placement explicit. This is not a claim of full Windows caption/snap behavior. Native maximise, drag/resize gestures, and general display-change handling require a separate decision.

### Analysis contracts
Use a small backend-neutral boundary, introduced only for the real analysis slice:
```csharp
Task<CodeIndex> LoadAsync(LoadRequest request, CancellationToken cancellationToken);
Task<CallNeighborhood> GetCallsAsync(
    SymbolId root, CallDirection direction, int limit,
    CancellationToken cancellationToken);
```
`LoadRequest` identifies path and selected target framework/configuration. `CodeIndex` exposes method identities/search data and load diagnostics; `CallNeighborhood` returns nodes, edges, and truncation/coverage information. A node carries project-qualified identity, signature, containing type, and optional source location. An edge carries caller, callee, call-site location, and resolution classification: declared target, candidate target, external boundary, or unresolved. Keep uncertain calls explicit rather than manufacturing a unique destination.

Graph positions, expansion/selection state, and camera state are separate from analysis results. IDs distinguish overloads, generic arity, projects, and target frameworks within a loaded snapshot; cross-edit identity persistence is not promised. Preserve recursive edges without recursively expanding forever. Return loading/partial/failure diagnostics visibly rather than presenting incomplete results as complete.

### Entry points and guided walkthrough
Use `ScratchGround.Dock/Program.cs` as the first worked example: `Main` creates `DockScene` and `WindowsUiHost`, supplies input/description/activation/presentation delegates, and calls `Run`. In `ScratchGround.Ui/Windows/WindowsUiHost.cs`, `Run` pumps `GetMessage`/`DispatchMessage`, activation invokes the supplied delegate after pointer release, and `RenderFrame` invokes description/presentation before drawing. These are registration, later dispatch, and rendering paths—not just direct calls reachable by recursively traversing `Main`.

- Ask the chosen semantic backend for the actual executable entry point for the selected project/configuration. For multiple executable projects present a choice; for libraries or failed discovery keep arbitrary method roots available. Never infer the entry point solely from a method named `Main`.
- Preserve source order and call-site identity. The walkthrough offers supported next calls/branch alternatives, step into/over/out, back, and reset. Maintain bounded path history and repeated invocation frames; graph-node deduplication must not erase recursion from the assumed stack. Stop on depth/step limits, unresolved dispatch, or unsupported flow rather than inventing execution.
- Represent registration separately from invocation. Initially resolve explicit source-visible events, method-group/lambda delegate assignments, and simple callback initializer/parameter-to-invocation flows needed by the dock example. Mark relationships as candidate when object identity, reassignment, framework dispatch, or data flow is uncertain. Arbitrary delegate/reflection/DI inference is not promised.
- Selecting a registered click handler starts a new event scenario while retaining a navigation link to its registration. An `await` or scheduled callback carries an explicit continuation boundary; do not reconstruct logical async stacks without backend evidence. Branch display is a bounded source/control-flow aid, not exhaustive path solving.
- Drawing code appears in source/details with originating method and call site. Source-backed summaries preserve unknowns instead of evaluating native window creation, application methods, properties, or layout code.

### Real execution boundary
Choose a narrow debugger-first slice rather than writing a CLR debugger or profiler. A small application-owned `RuntimeSession` communicates asynchronously with an approved existing adapter, provisionally over Debug Adapter Protocol (`DAP`) stdio. This does not change the agreed in-process static-analysis service; the debugger adapter and target run separately. Do not depend on the planning agent's Rider tools or add IDE automation as an application runtime dependency.

Run a compatibility spike before selecting/installing an adapter or protocol package: prove a Windows target launch, verified source breakpoint, threads/stack retrieval, stepping, continue, and shutdown using the actual `net11.0-windows` SDK/runtime and portable PDBs. `Samsung/netcoredbg` is a candidate with a DAP interface and MIT-licensed repository, not a validated dependency or guarantee of .NET 11 support. Verify binary licenses, deployment and runtime support. If none works, stop for a scoped decision rather than silently replacing exact stacks with sampled traces.

- Start with one debugger session and one explicitly selected prebuilt target, arguments, working directory, and optional environment. Show the launch command and require consent; no automatic restore/build, self-debugging, or launch of arbitrary solution projects. Libraries require a user-selected consuming executable/test harness; do not generate or run one implicitly.
- Own adapter transport/request correlation, bounded message sizes, timeouts, capability negotiation, startup breakpoint sequencing, and orderly disconnect/termination. Drain output without blocking UI; show rejected/unverified breakpoints and adapter failures. Scope target termination to the launched session; never kill unrelated processes.
- Keep runtime states explicit: idle, starting, running, paused, stopping, ended/failed. Stop generation IDs invalidate frame handles and pending queries on resume, step, exit, or restart. Publish plain snapshots onto the existing UI-thread completion path.
- At a stop, retrieve thread and physical stack frames with source locations where available. Render an observed stack path alongside the static graph, keeping unmatched/external/generated frames visible. Match project/module/build/PDB/source identity before mapping to static nodes; disclose mismatches and never guess from method names alone. No implicit property getters or expression evaluation.
- Real controls are launch, selected source breakpoint, thread selection, step into/over/out, continue, and end session as supported by the adapter. The target's own UI is paused at a breakpoint; users must continue before clicking it again. A few saved stop snapshots are observations, not the calls between stops or an automatically correlated click history.

### Additional contracts
Keep these application-owned, backend-neutral records distinct from static call contracts:
- `EntryPoint`: project/configuration identity, symbol/source location, and kind (declared or compiler-generated top-level entry).
- `FlowLink`: source call site, target/candidate, link kind (call, registration, callback dispatch, continuation), resolution evidence, and optional branch predicate text. These are possibilities, not runtime events.
- `WalkthroughState`: scenario root, bounded chosen steps/assumptions, hypothetical invocation frames and pending source locations; supports back/reset without mutating the source graph.
- `RuntimeLaunchRequest`: approved executable path, working directory, arguments/environment, and source/build identity.
- `RuntimeStopSnapshot`: session/stop ID, process/thread identity, stop reason, timestamp, and copied ordered frames with optional static-symbol match and match diagnostics. Adapter frame handles remain stop-scoped, not persistent graph IDs.

### File structure
Proposed names, aligned to the repository's existing consumer pattern:
- Add `ScratchGround.Visualiser/ScratchGround.Visualiser.csproj`, `app.manifest`, and `Program.cs`; reference `ScratchGround.Ui` and register in `ScratchGround.slnx`.
- Add `VisualiserScene.cs` and `WindowState.cs` for chrome, input orchestration, and application-controlled window bounds.
- Add `Graph/GraphModel.cs`, `Graph/GraphLayout.cs`, and `Graph/FixtureGraphs.cs` for display data and placement.
- Add `Canvas/CanvasCamera.cs`, `Canvas/CanvasInteraction.cs`, and `Canvas/GraphPresenter.cs` for coordinate conversion, gesture/picking policy, culling, and commands.
- At checkpoint 2, add `Analysis/AnalysisContracts.cs`, `Analysis/AnalysisSession.cs`, and the approved Roslyn backend for method/entry-point indexing and supported flow-link extraction. Add `Flow/WalkthroughState.cs` and `Flow/WalkthroughNavigator.cs` for bounded scenarios, assumptions, and hypothetical stack navigation. Use the approved host-owned file/folder picker; keep workspace discovery, project/configuration selection, and method search in the visualiser scene.
- At checkpoint 3, add `Runtime/RuntimeContracts.cs`, `Runtime/RuntimeSession.cs`, `Runtime/DebugAdapterClient.cs`, and `Runtime/RuntimeSymbolMapper.cs` for consented launch, adapter transport, stop snapshots, and source/build matching. Extend `VisualiserScene.cs` with separate Simulate/Real controls and assumed/observed stack displays; no runtime/debugger code belongs in `ScratchGround.Ui`.
- Subject to approval, modify `ScratchGround.Ui/Rendering/Drawing.cs`, `Presentation/ElementPresentation.cs`, `Windows/WindowsCommandRenderer.cs`, `Windows/WindowsGraphicsDevice.cs`, `Windows/WindowsUiHost.cs`, and `NativeMethods.txt` for the individual primitive/host additions.
- Extend `ScratchGround.Tests/ScratchGround.Tests.csproj` and add focused visualiser and primitive tests there. Reuse its existing xUnit setup.
- Update `PLAN.md` and root/library READMEs where behavior changes at each completed checkpoint. Preserve `scratch.md` and the archived application.

# Backend Research

### Findings and decision gate
Roslyn Workspaces is the selected source-analysis backend following the bounded compatibility spike and user approval. Compiled metadata remains a useful alternative for prebuilt assemblies, not the source-first project loader:

| Approach | Fit | Important limitation |
|---|---|---|
| Roslyn Workspaces + semantic/operation APIs | Leading candidate for source projects, compiler-resolved symbols, references, overloads, and call sites | Requires compatible project/toolset loading; does not determine all runtime dispatch, reflection, or delegate targets |
| `System.Reflection.Metadata`/PEReader with IL decoding, or a library such as Mono.Cecil | Alternative for compiled assembly relationships, including library binaries | Requires built artifacts; source mapping and compiler-generated async/lambda machinery complicate a source-first explanation |
| `ICSharpCode.Decompiler`/ILSpy | Candidate for a later source-less dependency view | Decompiled code is reconstructed, not original source; extra dependency and licensing/version evaluation |
| Syntax-only parsing | Cheap navigation/declaration proof | Insufficient as the authoritative caller/callee engine because names alone cannot reliably resolve symbols |

The spike used Roslyn Workspaces `5.9.0` and `Microsoft.Build.Locator` `1.11.2` on SDK `11.0.100`. `MSBuildWorkspace` loaded sample `.csproj`, `.sln`, `.slnx`, and the repository `.slnx`; semantic resolution produced the integer overload and source line. A `PEReader` pass on the same emitted sample identified the matching token/signature but needed PDB processing for source mapping. Source loading and the guided walkthrough are implemented; desktop validation remains pending.

Evaluate entry-point/top-level-statement discovery, branch/call ordering, explicit event registrations, delegate assignments and callback invocation, plus overloads, extension calls, cross-project calls, constructors/accessors, local functions/lambdas, async code, interface/virtual dispatch, missing references, and generated code. Specify what is supported, approximated, or only shown as a boundary in the first slice. Start with declared targets; do not promise complete interprocedural control/data-flow inference.

### Loading and trust
Static analysis does not mean executing the target application. However, project evaluation/design-time builds and generators can execute project-supplied tooling. Explain that distinction before loading; initially support trusted local repositories, avoid automatic restore/build/launch, show missing SDK/reference diagnostics, and require explicit consent for additional tooling execution. In-process analysis is not a sandbox.

### Runtime feasibility and second pass
Checkpoint 3 uses an existing debugger adapter for selected exact paused stacks because the immediate need is following an entry point or click handler, not collecting a complete recording. DAP standardizes launch/control/stop/stack exchange but does not implement a .NET debugger itself; launch arguments and support are adapter-specific. The opt-in DAP test passed on both `netcoredbg 3.1.3-1` and the Scoop `3.2.0-1092` package against the prebuilt `.NET 11` Consumer and portable PDB, including source stop, thread/stack, step-in/over/out, continue, and disconnect. The user approved `3.2.0-1092` as the external application adapter target; do not bundle or silently install it.

In a second pass, EventPipe and `Microsoft.Diagnostics.NETCore.Client` can provide runtime events and sampled managed stacks for a non-pausing overview. Samples can miss short click handlers and are not an ordered invocation log. Detailed call recording and reliable input-to-work correlation require scoped instrumentation or a profiler, with separate overhead, deployment, privacy, dropped-event, and async-correlation decisions. Do not present samples as exact click histories or advertise complete flow capture.

### References
- [Roslyn Workspaces model](https://learn.microsoft.com/en-us/dotnet/csharp/roslyn-sdk/work-with-workspace)
- [Roslyn operation analysis](https://github.com/dotnet/roslyn/blob/main/docs/analyzers/Analyzer%20Actions%20Semantics.md)
- [.NET metadata and IL](https://learn.microsoft.com/en-us/dotnet/standard/metadata-and-self-describing-components)
- [ILSpy and reusable decompiler](https://github.com/icsharpcode/ILSpy)
- [EventPipe capabilities and limitations](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/eventpipe)
- [DAP lifecycle, capabilities, and stop-scoped references](https://microsoft.github.io/debug-adapter-protocol/overview.html)
- [NetCoreDbg candidate and licensing](https://github.com/Samsung/netcoredbg)

# Testing

### Canvas checkpoint
Use existing xUnit infrastructure for camera round trips, pointer-anchored zoom, zoom limits, negative/large coordinates, DPI conversion, empty viewport/graph, fit/reset, culling, and hit-testing clipped/overlapping nodes. Verify crossing edges remain visible even with both endpoints off-screen. Test eased-route sampling, arrowhead direction, and deterministic pulse-position math. Assert pan/capture-loss behavior and stable node identity across camera changes.

Test generated frames for command/provenance alignment, connector/card ordering, and balanced scoped clipping. Test approved library command transformations and host-boundary contracts without adding tests solely to assert HWND creation. Generate a larger fixture and assert off-screen nodes do not produce drawing commands; record limitations instead of claiming arbitrary-scale performance.

### Source checkpoint
Use deterministic sample projects to check exact resolved caller/callee IDs and call sites, library roots without `Main`, overloads and cross-project references, recursion/cycles, unresolved/external calls, and bounded expansion. Cover load failure, partial results, cancellation, rapid reload/stale completion, and framework/configuration identity. Validate the selected backend's actual format/SDK support during its spike.

### Guided walkthrough and Real execution
Use deterministic sample projects for executable/top-level entry discovery, multiple startup projects, library roots, branch assumptions, source-order calls, recursion limits, back/reset, and unsupported flow. Include startup -> callback registration -> separate click scenario -> drawing-related source. Assert that registration is not a synchronous call, unknown dispatch is visible, and hypothetical stacks never acquire observed labels. Use the dock's `Program.Main`, callback initializer, host dispatch, and `DockScene.Describe` as the repository acceptance example with documented limits.

For runtime, test session transitions, request/event ordering, timeouts, framing, rejected breakpoints, stale stop handles/responses, output bounds, and exit/disconnect with a fake adapter. `NetCoreDbgCompatibilityTests` is an opt-in DAP spike gated by `SCRATCHGROUND_NETCOREDBG`; it verifies a terminating sample's .NET 11 launch, portable-PDB source breakpoint, threads/stack, step-in/over/out, continue, and adapter disconnect. Both installed adapter builds passed the spike; deployment packaging, production adapter selection, and runtime-session implementation remain gated. Check that unmatched frames remain visible and static candidates do not become observed edges without evidence. Do not evaluate target expressions in tests implicitly.

Desktop validation of the launched dock remains a user-run checklist: confirm launch consent, verified handler breakpoint, click the target window, inspect the paused stack, step, continue so target input works again, then end the session with no leftover owned processes. Fake-adapter tests cannot establish actual runtime compatibility or native UI behavior.

### Execution and handoff
After code/config changes run `dotnet build ScratchGround.slnx` and `dotnet test ScratchGround.slnx`; run the terminating `ScratchGround.Consumer` regression check where supported. This planning session does not claim these have run.

Have the user launch `ScratchGround.Visualiser` interactively. Supply a checklist for minimise/taskbar restore, fill-work-area/restore/close, viewport clipping, pan/capture outside the viewport, zoom-at-cursor, selection, fit/reset, large-coordinate fixtures, and supported DPI/monitor placement. For checkpoint 2 add trusted-project loading, entry-point discovery, library-method roots, caller/callee exploration, assumed branch/path navigation, separate callback scenarios, hypothetical stacks, and visible load errors. For checkpoint 3 add the consented-launch/handler-breakpoint/observed-stack checklist above. Mark desktop behavior unverified until reported; compilation alone does not complete any checkpoint.

# Delivery Steps

### ✓ Step 1: Create the visualiser shell and approved low-level support
The new consumer opens a chromeless window with toolbar and window controls, ready to host the graph viewport.
- Create `ScratchGround.Visualiser` using the dock's project, manifest, STA host, and callback patterns; register it in the solution and existing tests.
- Implement only the individually approved line-segment command, scoped clip, managed minimise operation, and normal-window/taskbar host option in `ScratchGround.Ui`, including renderer/presentation support and focused regressions; explicitly retain the dock's tool-window behavior.
- Implement toolbar actions and application-owned work-area maximise/restore in `WindowState`; retain the no-native-maximise/no-snap policy.
- Add an honest loading placeholder and graph viewport element; keep the existing dock and archived application unchanged.
- Build and run applicable automated regressions; document any declined capability as an agreed limitation.

### ✓ Step 2: Deliver checkpoint 1: navigable fixture graph
A fixture-driven graph can be panned, zoomed, selected, clipped, fitted, and reset without an analysis backend; eased connectors have arrowheads and an application-owned traveling pulse.
- Implement graph fixtures and double-precision camera math in the application's `Graph` and `Canvas` components.
- Project only visible geometry into DIPs, sample app-owned eased connector routes into line-segment commands behind cards within the viewport clip, draw tangent-derived arrowheads and an animated pulse, and preserve frame provenance.
- Add background-drag pan, cursor-anchored wheel zoom, node selection/details, fit/reset, and focus/capture-loss cancellation using existing host input.
- Test coordinate inverses, DPI conversion, clipped picking, curve sampling, arrow direction, pulse progression, cycle fixtures, and off-screen command culling in `ScratchGround.Tests`.
- Build/test, provide the interactive checklist, and update `PLAN.md` and `README.md` with actual outcomes. Stop for the canvas checkpoint handoff before beginning analysis.

### ✓ Step 3: Deliver a real source-analysis loading slice
The application selects a trusted C# project or solution through a Windows picker and displays a real selected method with its direct callees.
- Compare source-semantic and compiled-IL approaches on a bounded sample; verify toolset, package/API, and project-format compatibility and obtain approval before committing to the backend.
- Implement `AnalysisContracts` and the selected in-process backend, keeping compiler/tooling types out of graph and rendering code.
- Replace path entry with a Load workflow: let the user choose File or Folder, then show a filtered native file dialog for `.csproj`, `.sln`, or `.slnx`, or a native folder dialog. For folders, prefer a sole top-level solution; require a choice when there are multiple solutions, or when there is no solution and multiple projects.
- Show the workspace name, a project dropdown covering the loaded C# projects including source references, an evaluated configuration dropdown, and target-framework selection where needed. Discover `.sln` configurations through `Microsoft.Build.Construction.SolutionFile`, `.slnx` build types from its XML, and standalone project configurations through `Microsoft.Build.Evaluation.Project.ConditionedProperties` using the approved compile-time-only `Microsoft.Build` `17.11.48` reference; use a visible fallback when none are available.
- Keep loading diagnostics, cancellation, and generation-checked UI-thread result application; warn about trusted-project evaluation before opening.
- Index searchable methods and executable entry points, including top-level programs; offer project selection or a library-method root rather than assuming every project has `Main`.
- Show a chosen root plus bounded direct calls, source locations, and explicit external/unresolved boundaries; test multiple executable projects and entry discovery.
- Test source-library input, cross-project resolution, missing dependencies, reload cancellation, and the approved format matrix; build/test and document exact analysis coverage.

### ✓ Step 4: Deliver checkpoint 2: entry-to-interaction source walkthrough
Simulate follows an assumed source path from entry or a chosen method, with separate callback scenarios and a hypothetical stack.
- Add method/entry selection, incoming/outgoing expansion, collapse/reset, and selected-call-site details to `VisualiserScene`.
- Implement deterministic bounded graph placement, visited-node handling, and truncation/dispatch classification in `GraphLayout` and analysis queries.
- Extract supported branch/call ordering and registration/dispatch/continuation links; show unknown data flow explicitly, using the dock startup and callbacks as the worked example.
- Implement `Flow/WalkthroughState` and `WalkthroughNavigator` with next-call/branch selection, step into/over/out, back/reset, assumed invocation frames, and recursion/step limits. Show drawing-related source without interpreting it into pixels.
- Preserve camera and interaction independently of analysis; reject stale results and test entry/branch/callback navigation, identities, cycles, and partial results alongside caller/callee accuracy.
- Run build/tests and consumer regressions; update checkpoint documentation with actual coverage and the source/walkthrough desktop checklist. Stop for handoff before runtime work.

### ✓ Step 5: Implement bounded debugger launch and stop capture
An approved existing adapter can launch one consented target and return plain paused-stack snapshots.
- Prove Windows/.NET 11/PDB compatibility, source breakpoints, stepping, and shutdown with a terminating sample; both `netcoredbg 3.1.3-1` and the updated Scoop `3.2.0-1092` passed the opt-in spike. The user approved `3.2.0-1092` as the external runtime target; deployment packaging remains separate, and the app must use an explicitly configured adapter path.
- Implement `RuntimeContracts`, `DebugAdapterClient`, and `RuntimeSession` for explicit prebuilt-target configuration, consent, capability negotiation, startup breakpoints, thread/stack retrieval, and bounded asynchronous transport.
- Model running/paused/ended states and stop-scoped frame handles; publish generation-checked snapshots through the existing UI-thread completion path.
- Add owned-session termination/disconnect, failure diagnostics, output draining, and timeout handling without touching unrelated processes or auto-building target projects.
- Test lifecycle, protocol ordering, bounds, stale responses, rejected breakpoints, and failure cleanup with a fake adapter and the approved terminating runtime sample; build/test and document compatibility limits.

### ✓ Step 6: Deliver checkpoint 3: bounded observed startup and handler stacks
Real lets users break and step through a launched application's startup or selected handler while keeping observations distinct from assumed source paths.
- Add launch configuration/consent, breakpoint status, thread selection, step/continue/end controls, and an observed stack panel to `VisualiserScene`.
- Implement a conservative `RuntimeSymbolMapper`: exact current-workspace identity plus source-path/line matches may be displayed as static candidates only. Keep all frames and mismatch diagnostics visible; verified target module/build/PDB mapping is outside this bounded first Real slice.
- Keep hypothetical walkthrough state separate from stop snapshots; clearly label origin, stop, thread, physical-stack limits, and target-paused behavior. Do not infer the invocation history between stops.
- Cover candidate matching, mismatch/ambiguity, resume invalidation, and observation labels with automated tests; run solution build/tests and consumer regressions.
- Update checkpoint documentation and provide the user-run Visualiser launch/consent/breakpoint/thread/step/continue/shutdown checklist. Stop at handoff; verified build mapping, recorded flow, attach, profiling, and instrumentation remain separate scope decisions.