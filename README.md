# ScratchGround

ScratchGround is a Windows UI library for .NET. You describe your interface from your app's state each frame;
`ScratchGround.Ui` lays it out in its own layout pass (adapted from Clay), draws it with Direct2D, DirectWrite and DirectComposition,
and hands input back to you. It takes care of the Win32 and rendering boilerplate and leaves state, focus, input
meaning, widgets and window placement to your app.

This repository holds the library, the build rules that ship with it, the opt-in app kit, and the Designer tool. The
example apps are in [ScratchGround.Apps](https://github.com/hovrawl/ScratchGround.Apps).

## Use it in your app

```xml
<PackageReference Include="ScratchGround.Ui" Version="0.3.0" />
```

The package comes from the hovrawl GitHub Packages feed. It brings `ScratchGround.Ui.Core` (the shared core, with the
SGUI build rules) and the API docs for IntelliSense. [Getting started](docs/getting-started.md) sets up the feed and a first window in about ten minutes.

## What's here

| Project | What it is |
| --- | --- |
| [ScratchGround.Ui](ScratchGround.Ui/) | The Windows host and the package Windows apps reference: `ScratchGround.Ui`. `net11.0-windows`, Native AOT safe. |
| [ScratchGround.Ui.Core](ScratchGround.Ui.Core/) | The platform-neutral core every host builds on: describing, layout, presentation, draw commands, text editing. `net11.0`, published as `ScratchGround.Ui.Core` and brought in by each host package. |
| [ScratchGround.Ui.Browser](ScratchGround.Ui.Browser/) | The browser host: draws scenes on a canvas in the app's own web page, on .NET's WebAssembly runtime. `net11.0`, published as `ScratchGround.Ui.Browser`. |
| [ScratchGround.Ui.Mac](ScratchGround.Ui.Mac/), [ScratchGround.Ui.Ios](ScratchGround.Ui.Ios/) | Stubs marking the planned macOS and iPadOS/iOS hosts. Not built yet and not in the solution. |
| [ScratchGround.Kit](ScratchGround.Kit/) | Opt-in app habits outside the library: light, dark and Catppuccin themes, type scales and stroke icons. Platform neutral, published as `ScratchGround.Kit`. Nothing in the library uses it. |
| [ScratchGround.Ui.Analyzers](ScratchGround.Ui.Analyzers/) | Build rules SGUI002–SGUI012: layouts that would throw at runtime become build errors. Shipped inside `ScratchGround.Ui.Core`, so every host package brings them. |
| [ScratchGround.Designer](ScratchGround.Designer/) | A tool for making ScratchGround apps: visual scene editing with live preview, model binding, shapes, animations and C# code generation. The desktop (Windows) app. |
| [ScratchGround.Designer.Core](ScratchGround.Designer.Core/) | The Designer's platform-neutral engine, shared by the desktop Designer and the browser Designer. |
| [ScratchGround.Designer.Web](ScratchGround.Designer.Web/) | The Designer in a browser, on .NET's WebAssembly runtime. |
| [ScratchGround.Designer.Agent](ScratchGround.Designer.Agent/) | Lets the browser Designer open and save a project on your machine. |
| [ScratchGround.Tests](ScratchGround.Tests/) | Tests for the library, the rules and the Designer. |
| [Fixtures](Fixtures/) | Frozen copies of three small examples (Dock, Consumer, the browser demo's scene) that the tests and benchmarks run against. The living apps are in ScratchGround.Apps. |

Every project folder has its own README.md.

## Documentation

- [Getting started](docs/getting-started.md) and [How ScratchGround.Ui works](docs/ui/concepts.md)
- [Describing UI](docs/ui/describing-ui.md), [Text and editing](docs/ui/text-and-editing.md),
  [Animation and presentation](docs/ui/animation-and-presentation.md), [The Windows host](docs/ui/windows-host.md),
  [The browser host](docs/ui/browser-host.md),
  [Drawing and custom aspects](docs/ui/drawing-and-custom-aspects.md)
- [What can go wrong](docs/ui/pitfalls.md) and [Build rules](docs/analyzers.md)
- [The Designer](docs/designer.md) and [Example apps](docs/examples.md)
- The full index is [docs/README.md](docs/README.md).

## Things to know

- **Windows and the browser** for drawing (Windows 10/11 x64, and current browsers through WebAssembly). The core
  (`ScratchGround.Ui.Core`: layout, descriptions, draw commands, text editing) runs anywhere .NET 11 does; Mac and
  iPad hosts are planned ([platform backends](docs/research/platform-backends.md)).
- **One UI thread.** Construct, run and dispose a window on the same `[STAThread]` thread; workers call
  `Host.PostInvalidate()`.
- **A crash closes the window.** An exception in `Describe` or any hook ends `Run`. The SGUI rules stop most layout
  mistakes at build time; [What can go wrong](docs/ui/pitfalls.md) covers the rest, including the crashes the old
  native Clay binding caused (fixed by the managed port, and since 0.3.0 layout is ScratchGround's own pass).
- **Borderless, app-placed windows.** No title bar, move, resize or snap unless the app builds them.
- **Not implemented:** IME composition, UI Automation (accessibility), following DPI changes automatically, hosting
  inside another app's window.

## Build from source

On Windows, from the repository root:

```powershell
dotnet build ScratchGround.slnx
dotnet test ScratchGround.slnx
dotnet run --project ScratchGround.Designer
```

Restoring the test project needs access to the `github-hovrawl` package feed for `Hovrawl.Clay.Net`, which the tests
use as the reference the layout pass is checked against (see [Getting started](docs/getting-started.md#2-add-the-package-feed)).
The library itself no longer depends on it. The Designer opens a window, so run it from a desktop session. The
browser examples and their local server are in ScratchGround.Apps.

## Publishing the package

`.github/workflows/publish-ui.yml` builds and packs `ScratchGround.Ui.Core`, `ScratchGround.Ui`,
`ScratchGround.Ui.Browser` and `ScratchGround.Kit` on every push and pull request to `main`, and pushes them to GitHub Packages for a release, a `v*` or `ui-v*` tag, or a manual run (with
an optional version). Both hosts and the Kit depend on `ScratchGround.Ui.Core`, so the packages always go out together with the same
version. The version comes from `<Version>` in each project file unless the tag or run gives one.

## Working on the library

Read [AGENTS.md](AGENTS.md) for how changes are made here and [PLAN.md](PLAN.md) for the milestone history and the
current checkpoint. New reusable behaviour goes in `ScratchGround.Ui.Core` when every platform can use it, or in the
platform's host (`ScratchGround.Ui` for Windows) when only that platform can; either way it stays app-agnostic and gets
shown in an example app. When a new runtime check can be seen in source, add a build rule for it too.
