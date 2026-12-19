# Research

Notes on directions ScratchGround might take. They are research, not plans of record: the library stays Windows-only
until a change of direction is agreed (see [AGENTS.md](../../AGENTS.md)). Each note records the commit it was checked
against, so read it with the current source.

| Note | Date | Question |
| --- | --- | --- |
| [WASM backend](wasm-backend.md) | 2026-12-16 | Could ScratchGround run in a browser tab, with a canvas host and a Canvas 2D or WebGPU renderer? |
| [ScratchGround on iPad and Mac](apple-ipad-and-mac.md) | 2026-12-19 | Could ScratchGround run on iPadOS and macOS, and could an iPad Passenger IDE build on another machine? |
| [fluent-gpu rendering](../fluent-gpu-research.md) | 2026-12-08 | What a Direct3D 12 renderer does that ScratchGround's Direct2D one doesn't, and what was adopted. |

## What the platform notes share

Both the browser and the Apple notes reach the same first step: a platform-neutral host contract. Today the app-facing
API is Windows-named and Windows-shaped (`WindowsUiWindow`, `WindowsUiInputEvent`, `WindowsUiKey`, wheel units of 120
per notch, UTF-16 `Character` events, a blocking `Run()`), while layout, the element model, animation, the draw command
list and the text model are already portable. Doing that step once would serve any second backend:

- a portable `ScratchGround.Ui` core beside a `ScratchGround.Ui.Windows` host;
- neutral window, input and key types, with pointer kinds (mouse, touch, pen) and precise scrolling;
- a host loop that can be driven by callbacks (browser `requestAnimationFrame`, Apple display links) as well as a
  message pump;
- a text input model with composition (IME), which the Windows host also lacks today.
