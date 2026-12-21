# ScratchGround.Ui.Core

The platform-neutral part of ScratchGround. It holds everything a ScratchGround app has in common across platforms:

- describing UI from app state (`UiBuilder`, `ElementOptions` and the other element types);
- layout in ScratchGround's own layout pass, adapted from Clay (`UiLayout` outside a host);
- the laid-out frame, presentation and hit testing (`ElementFrame`, `ElementPresentation`);
- animation maths (`ScalarTransition`, `BoundsTransition`, `ScalarKeyframeCurve`, `Easing`);
- the draw command list every renderer replays (`DrawCommand` and its records, `FrameDirtyRegion`);
- the text editing model and the text measuring contracts (`TextEditor`, `ITextMeasurer`, `ITextLayoutMeasurer`);
- the internal frame core each host drives from its own loop (`FrameCore`);
- the platform-neutral input every host but Windows delivers (`UiInputEvent`, `UiInputKind`, `UiKey`).

It has no window, no renderer and no platform calls, and targets plain `net11.0`, so it also compiles into
WebAssembly apps. Native AOT and trimming safe.

## Which package to reference

Apps reference a platform host, which brings this package with it:

| Platform | Package | Host |
| --- | --- | --- |
| Windows | `ScratchGround.Ui` | `WindowsUiHost`, `WindowsUiWindow` |
| Web (WebAssembly) | `ScratchGround.Ui.Browser` | `BrowserUiHost`, `BrowserUiCanvas` |
| macOS | `ScratchGround.Ui.Mac` (stub) | `MacUiHost`, `MacUiWindow` |
| iPadOS and iOS | `ScratchGround.Ui.Ios` (stub) | `IosUiHost`, `IosUiView` |

Reference `ScratchGround.Ui.Core` on its own for code that only describes or lays out UI, such as a shared scenes
project used by apps on several platforms, or layout in tests.

The SGUI build rules (`ScratchGround.Ui.Analyzers`) ship inside this package, so every app that references any host
gets them.

All types keep the `ScratchGround` namespace, so moving between this package and a host package needs no `using`
changes. See [platform backends](https://github.com/hovrawl/ScratchGround/blob/main/docs/research/platform-backends.md)
for why the library is split this way.
