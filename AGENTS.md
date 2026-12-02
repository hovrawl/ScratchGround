# Working in ScratchGround

## Purpose

This is an experiment in building a Windows .NET GUI application from scratch. The user wants to learn and work side by side, understanding each layer rather than receiving a large, opaque framework implementation.

Read `README.md`, `PLAN.md`, and `scratch.md` before proposing significant changes. Inspect the actual source and Git status: documentation describes intent, but must not override newer user work.

## Collaboration

- Work on one agreed milestone or a small slice of it at a time. Do not implement the remaining roadmap in one pass.
- Explain the goal, relevant native concepts, and tradeoffs before substantial changes.
- When asked for instructions, provide a walkthrough rather than silently editing files. When asked to implement, make focused changes and explain them.
- Prefer runnable learning checkpoints over infrastructure or speculative abstraction.
- Stop at meaningful decision points, particularly package/backend selection, composition API selection, and large architecture changes.
- Do not commit, create branches, or configure a remote unless explicitly requested. Use short imperative commit subjects when asked.

## Current technology constraints

- Windows-only; currently `net11.0-windows`.
- CsWin32 is the chosen Win32 binding generator. Add requests to `ScratchGround/NativeMethods.txt`, beside the application project; avoid handwritten extern declarations when generation supports the API.
- No Silk.NET. Do not introduce WPF, WinForms, WinUI, Avalonia, or another conventional UI framework without discussing a change of direction.
- Direct2D/DirectWrite through Vortice is the intended first drawing experiment, not an installed dependency yet. Check compatible package versions and actual signatures before use.
- Clay, Skia, and application-level Windows composition are not integrated. Treat them as future evaluations, not available components.
- Platform warning `CA1416` is intentionally suppressed through `NoWarn`. Preserve that decision unless asked to revisit it; suppression does not remove runtime OS requirements.

## Implementation principles

- Keep native window behavior, rendering, layout, animation, and interaction conceptually distinct. Extract code when a concrete responsibility emerges; do not scaffold a general-purpose engine.
- Window placement, moving, and resizing are application-controlled by design: no `WS_THICKFRAME`, maximize, or snap behavior. Compute placement from monitor geometry; implement any drag or resize explicitly (pointer capture, own hit regions) and only where a window role needs it.
- Keep physical pixels, logical units, client coordinates, and screen coordinates explicit. Support signed coordinates on multi-monitor desktops.
- Keep resting layout separate from animated presentation. Hit-testing must eventually account for presentation transforms and clipping.
- Keep native window creation, message pumping, and thread-affine rendering work on the owning UI thread.
- A window procedure can be called during window creation. Do not depend on the returned HWND already being stored.
- Root managed delegates passed as retained native callbacks. Prevent managed exceptions from escaping native callbacks; report failures through a controlled path.
- Respect ownership: release owned resources, not borrowed handles or system-owned brushes. Define shutdown and renderer/device-loss paths as those systems are introduced.
- Handle `GetMessage` results of greater than zero, zero, and minus one distinctly. Preserve `DefWindowProc` for unhandled messages.
- Do not add an unbounded busy rendering loop. Introduce frame scheduling only when animation requires it.
- Do not edit generated code under `obj/`, or track `bin/` and `obj/`.

## Validation

Run `dotnet build` after code/configuration changes. Use the Windows desktop to validate visual and interactive behavior when available; otherwise ask the user to run the explicit manual checklist and mark it unverified.

Do not run `dotnet run` through a command tool that cannot safely host an indefinitely running GUI process. Let the user launch it interactively instead.

Introduce focused automated tests for pure logic when that logic appears (coordinate conversion, hit-testing, layout-command translation, animation math). Do not add a test framework solely to assert that a window handle was created.

Report what actually passed, what failed, and what was not tested. Do not mark a milestone complete solely because it compiles.

## Handoff

Update `PLAN.md` at each completed checkpoint with:

- What changed and which files now own the behavior.
- Build/test results and manual checks, including checks still awaiting the user.
- Decisions, limitations, and the next small step.
- A commit reference when a checkpoint was actually committed.

Keep the README's current-state and next-checkpoint sections aligned. Preserve `scratch.md` as the original design notes unless the user requests changes to it.
