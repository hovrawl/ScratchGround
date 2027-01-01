# Working in ScratchGround

## Purpose

ScratchGround is a UI renderer for .NET that the user builds and uses in their own apps, published as the `ScratchGround.Ui.Core` package with a Windows host (`ScratchGround.Ui`) and a browser host (`ScratchGround.Ui.Browser`). The repository is public. It is past the experimental stage; the user still wants to understand each layer rather than receive a large, opaque framework implementation. The library handles the minimum it can and lets apps decide from there: it removes repeated platform/UI boilerplate (including unwanted Windows behaviour) while application state, composition choices, and interaction policy stay bespoke. The example apps live in the ScratchGround.Apps repository, which takes this repository as a submodule; `ScratchGround.Designer` is a tool for making apps and stays here, and `ScratchGround.Kit` holds opt-in app habits (themes, icons, controls) outside the library. `Fixtures/` holds frozen copies of three small examples that the tests and benchmarks run against.

Read `README.md`, `ScratchGround.Ui/README.md`, `docs/` (start at `docs/README.md`), `PLAN.md`, and `scratch.md` before proposing significant changes. Inspect the actual source and Git status: documentation describes intent, but must not override newer user work. New reusable behavior belongs in `ScratchGround.Ui` (or, when it is an app habit rather than baseline support, in `ScratchGround.Kit`) and is demonstrated by the apps in ScratchGround.Apps.

## Collaboration

- Work on one agreed milestone or a small slice of it at a time. Do not implement the remaining roadmap in one pass.
- Explain the goal, relevant native concepts, and tradeoffs before substantial changes.
- When asked for instructions, provide a walkthrough rather than silently editing files. When asked to implement, make focused changes and explain them.
- Prefer runnable learning checkpoints over infrastructure or speculative abstraction.
- Stop at meaningful decision points, particularly package/backend selection, composition API selection, and large architecture changes.
- Do not commit, create branches, or configure a remote unless explicitly requested. Use short imperative commit subjects when asked.

## Current technology constraints

- Split into a platform-neutral core and platform hosts. `ScratchGround.Ui.Core` (`net11.0`) holds describing, layout, presentation, animation maths, draw commands, text editing and the internal `FrameCore`; it has no platform calls and must not reference a host. `ScratchGround.Ui` (`net11.0-windows`) is the Windows host and the package Windows apps reference; Windows remains the reference platform and must not get slower or lose behaviour for other hosts' sake (see `docs/research/platform-backends.md` and `docs/performance/`). `ScratchGround.Ui.Ios` (`net11.0-ios`, UIKit and Metal) is the iPhone and iPad host; it is outside the solution because it builds only on a Mac. `ScratchGround.Ui.Mac` is a stub outside the solution.
- CsWin32 is the chosen Win32 binding generator, used only in the Windows host. Library-host requests belong in `ScratchGround.Ui/NativeMethods.txt`. Avoid handwritten extern declarations when generation supports the API.
- No Silk.NET. Do not introduce WPF, WinForms, WinUI, Avalonia, or another conventional UI framework without discussing a change of direction.
- Direct2D, DirectWrite, and DirectComposition through the Windows bindings are integrated in `ScratchGround.Ui/Windows`; preserve the Windows-only direction. Clay is integrated for layout. Do not introduce Skia or another renderer without discussing a change of direction.
- Platform warning `CA1416` is intentionally suppressed through `NoWarn`. Preserve that decision unless asked to revisit it; suppression does not remove runtime OS requirements.

## Implementation principles

- Keep native window behavior, rendering, layout, animation, and interaction conceptually distinct. Extract code when a concrete responsibility emerges; do not scaffold a general-purpose engine.
- Window placement, moving, and resizing are application-controlled by design: no `WS_THICKFRAME`, maximize, or snap behavior. Compute placement from monitor geometry; implement any drag or resize explicitly (pointer capture, own hit regions) and only where a window role needs it.
- Keep physical pixels, logical units, client coordinates, and screen coordinates explicit. Support signed coordinates on multi-monitor desktops.
- Keep resting layout separate from animated presentation. Hit-testing uses the presented frame so it follows supported presentation transforms; hierarchy-aware clipping remains a documented limitation.
- Keep `ScratchGround.Ui` reusable and app-agnostic: no application-specific widgets, domain state, focus policy, or bespoke dock composition in the library.
- Keep native window creation, message pumping, and thread-affine rendering work on the owning UI thread.
- A window procedure can be called during window creation. Do not depend on the returned HWND already being stored.
- Root managed delegates passed as retained native callbacks. Prevent managed exceptions from escaping native callbacks; report failures through a controlled path.
- Respect ownership: release owned resources, not borrowed handles or system-owned brushes. Define shutdown and renderer/device-loss paths as those systems are introduced.
- Handle `GetMessage` results of greater than zero, zero, and minus one distinctly. Preserve `DefWindowProc` for unhandled messages.
- Do not add an unbounded busy rendering loop. Introduce frame scheduling only when animation requires it.
- Do not edit generated code under `obj/`, or track `bin/` and `obj/`.

## Validation

Run `dotnet build` after code/configuration changes. Use the Windows desktop to validate visual and interactive behavior when available; otherwise ask the user to run the explicit manual checklist and mark it unverified.

When building or refining UI in ScratchGround apps or `ScratchGround.Kit`, follow the `scratchground-ux` skill: prefer `KitSelect` / `KitSheet` / `KitOverlays` / `KitScrollView` over cycling pills or layout-pushing inline panels, avoid nested bordered wireframes, verify responsive fit with `HeadlessApp` (`AssertNoOverflowAsync` / `AssertUxHealthAsync`), and visually inspect screens with `ScratchGround.Mcp` when available.

Do not run `dotnet run` through a command tool that cannot safely host an indefinitely running GUI process. Let the user launch it interactively instead.

Introduce focused automated tests for pure logic when that logic appears (coordinate conversion, hit-testing, layout-command translation, animation math). Do not add a test framework solely to assert that a window handle was created.

Report what actually passed, what failed, and what was not tested. Do not mark a milestone complete solely because it compiles.

## Handoff

Update `PLAN.md` at each completed checkpoint with:

- What changed and which files now own the behavior.
- Build/test results and manual checks, including checks still awaiting the user.
- Decisions, limitations, and the next small step.
- A commit reference when a checkpoint was actually committed.

Keep the documentation aligned with the code: update the XML docs on any public API you change (the build generates `ScratchGround.Ui.xml` for IntelliSense), the affected page under `docs/`, and `docs/ui/pitfalls.md` plus a build rule in `ScratchGround.Ui.Analyzers` when you add a runtime check that source can reveal. The root README describes the solution, not checkpoint status; that lives in `PLAN.md`. Preserve `scratch.md` as the original design notes unless the user requests changes to it.
