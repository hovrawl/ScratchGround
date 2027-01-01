# ScratchGround documentation

ScratchGround is a UI renderer for .NET: a platform-neutral core, a Windows host and a browser host, the build rules
that ship with them, an optional app kit, and a Designer tool for making scenes. Start with Getting started, then
read the page for what you are building.

## Using the library

| Page | Read it when |
| --- | --- |
| [Getting started](getting-started.md) | You want a first window from the NuGet package |
| [How ScratchGround.Ui works](ui/concepts.md) | Before your first real screen: the frame pipeline and who owns what |
| [Describing UI](ui/describing-ui.md) | Building screens with `UiBuilder` and `ElementOptions`: sizing, text, interaction, overlays, clipping and scrolling |
| [Responsive layout](ui/responsive-layout.md) | Screens that change size: why content gets cut off, finding it with `FindOverflow`, and rules that keep a scene fitting from a phone to a desktop |
| [Text and editing](ui/text-and-editing.md) | Fonts, wrapping, styled runs and editable text fields |
| [Animation and presentation](ui/animation-and-presentation.md) | Moving, fading and scaling elements or the whole window |
| [The browser host](ui/browser-host.md) | Drawing a scene on a canvas in your own web page with .NET WebAssembly: setup, the page and server you own, input, text |
| [The Windows host](ui/windows-host.md) | Window options, input, hotkeys, placement, dialogs, images, file drops, threading, DPI and Native AOT |
| [Drawing and custom aspects](ui/drawing-and-custom-aspects.md) | Drawing commands, custom painting, images and shared GPU textures |
| [What can go wrong](ui/pitfalls.md) | A window closes unexpectedly, or before a large layout |
| [The app kit](kit.md) | You want ready-made themes (light, dark, Catppuccin), type scales or icons, without writing your own |
| [Painted styles](style.md) | You want a drawn look (outlined glossy buttons, dotted panels, badges) generated from numbers with `ScratchGround.Style` |
| [Testing an app](testing.md) | You want tests that tap, type and drag through your app, headless, or in a real browser or window with pictures |
| [Letting an assistant use an app](mcp.md) | You want Claude Code or another MCP client to run, read and use your app |
| [Build rules](analyzers.md) | You see an SGUI error, or want to change a rule's severity |
| [Performance checks](performance/README.md) | Measuring speed and memory before and after a change to the library or a host |

## Tools and examples

| Page | What it covers |
| --- | --- |
| [The Designer](designer.md) | `ScratchGround.Designer`, the visual tool for making ScratchGround apps |
| [Example apps](examples.md) | Where the example apps are now (the ScratchGround.Apps repository) and the fixtures kept here |

## Each project's own notes

Every project folder has a README.md: [ScratchGround.Ui](../ScratchGround.Ui/README.md) (the Windows host),
[ScratchGround.Ui.Core](../ScratchGround.Ui.Core/README.md) (the shared core),
[ScratchGround.Ui.Browser](../ScratchGround.Ui.Browser/README.md) (the browser host),
[ScratchGround.Ui.Mac](../ScratchGround.Ui.Mac/README.md) and [ScratchGround.Ui.Ios](../ScratchGround.Ui.Ios/README.md)
(stubs for planned hosts),
[ScratchGround.Kit](../ScratchGround.Kit/README.md), [ScratchGround.Kit.Windows](../ScratchGround.Kit.Windows/README.md),
[ScratchGround.Style](../ScratchGround.Style/README.md), [ScratchGround.Style.Bake](../ScratchGround.Style.Bake/README.md),
[ScratchGround.Ui.Analyzers](../ScratchGround.Ui.Analyzers/README.md),
[ScratchGround.Designer](../ScratchGround.Designer/README.md), [ScratchGround.Designer.Core](../ScratchGround.Designer.Core/README.md), [ScratchGround.Designer.Web](../ScratchGround.Designer.Web/README.md), [ScratchGround.Designer.Agent](../ScratchGround.Designer.Agent/README.md), [ScratchGround.Testing](../ScratchGround.Testing/README.md), [ScratchGround.Testing.Browser](../ScratchGround.Testing.Browser/README.md), [ScratchGround.Testing.Windows](../ScratchGround.Testing.Windows/README.md), [ScratchGround.Automation](../ScratchGround.Automation/README.md), [ScratchGround.Mcp](../ScratchGround.Mcp/README.md), [ScratchGround.Tests](../ScratchGround.Tests/README.md),
and each fixture under [Fixtures](../Fixtures/). The example apps have their own repository, [ScratchGround.Apps](https://github.com/hovrawl/ScratchGround.Apps).

## Background

- [PLAN.md](../PLAN.md): the milestone history and decisions behind the library.
- [fluent-gpu-research.md](fluent-gpu-research.md): research notes on Fluent-style GPU effects.
- [research/](research/README.md): notes on possible directions, such as a browser (WASM) backend and iPad and Mac support.
