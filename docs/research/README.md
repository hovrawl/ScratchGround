# Research

Notes on directions ScratchGround might take. They are research, not plans of record, except where a note says it was
built. The core split and the browser host on dotnet wasm were built on 2026-12-19 (see [PLAN.md](../../PLAN.md)). Each note records the commit it was checked
against, so read it with the current source.

| Note | Date | Question |
| --- | --- | --- |
| [WASM backend](wasm-backend.md) | 2026-12-16 | Could ScratchGround run in a browser tab, with a canvas host and a Canvas 2D or WebGPU renderer? |
| [ScratchGround on iPad and Mac](apple-ipad-and-mac.md) | 2026-12-19 | Could ScratchGround run on iPadOS and macOS, and could an iPad Passenger IDE build on another machine? |
| [Platform backends without hurting Windows](platform-backends.md) | 2026-12-19 | How to add web and iPad hosts as separate projects on the shared draw commands, with Windows unchanged and apps owning their server or app shell. Read this first. |
| [Supporting NetWasm beside dotnet wasm](netwasm-plan.md) | 2026-12-19 | What differs between Microsoft's WebAssembly runtime and NetWasm, and how one browser host can support both. Steps 1 to 3 built: the NetWasm example runs the demo. |
| [Responsive layout](responsive-layout.md) | 2026-12-21 | Why layouts clip when the space shrinks, and the plan: ScratchGround's own layout pass from Clay's logic, an overflow finder shared by the Designer and tests, and portrait layouts. Not built. |
| [The Designer in a browser](designer-in-browser.md) | 2026-12-22 | Can the Designer run in a browser, with files in browser storage or a remote agent that owns the project? Decided: design first with plain file sync, and a split into a shared Designer core, the desktop app and a web client. Includes a measured spike of Roslyn compiling on dotnet wasm. Not built. |
| [Plan: the web Designer on Cloudflare](designer-web-plan.md) | 2026-12-23 | Implementation plan: split the Designer, a data-only web client, deploy it as a Cloudflare Worker, an agent for file sync reached through a Cloudflare Tunnel, light code editing; builds later. Not built. |
| [fluent-gpu rendering](../fluent-gpu-research.md) | 2026-12-08 | What a Direct3D 12 renderer does that ScratchGround's Direct2D one doesn't, and what was adopted. |

## What the platform notes share

[Platform backends without hurting Windows](platform-backends.md) works this out in detail.

Both the browser and the Apple notes reach the same first step: a platform-neutral host contract. Today the app-facing
API is Windows-named and Windows-shaped (`WindowsUiWindow`, `WindowsUiInputEvent`, `WindowsUiKey`, wheel units of 120
per notch, UTF-16 `Character` events, a blocking `Run()`), while layout, the element model, animation, the draw command
list and the text model are already portable. Doing that step once would serve any second backend:

- a portable `ScratchGround.Ui` core beside a `ScratchGround.Ui.Windows` host;
- neutral window, input and key types, with pointer kinds (mouse, touch, pen) and precise scrolling;
- a host loop that can be driven by callbacks (browser `requestAnimationFrame`, Apple display links) as well as a
  message pump;
- a text input model with composition (IME), which the Windows host also lacks today.
