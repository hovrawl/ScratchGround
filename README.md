<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/media/banner-dark.png">
  <img alt="ScratchGround: a UI renderer for .NET, not a framework" src="docs/media/banner-light.png">
</picture>

# ScratchGround

ScratchGround is a UI renderer for .NET, not a framework. Your app describes its interface from its own state every
frame, in plain C#. ScratchGround lays that description out and turns it into a list of draw commands. A platform
host then draws the commands and hands input back. On Windows the host draws with Direct2D, DirectWrite and
DirectComposition, and in a browser it draws on a `<canvas>` on .NET's WebAssembly runtime.

Because it only renders, it fits wherever a UI has to go: a desktop tool, a web page, or the menus and HUD of a game
that draws its own 3D world. ScratchGround handles the minimum it can and leaves the rest to the app. It does layout, text, drawing, animation
maths, hit testing and the platform boilerplate: window messages, DPI, input and the clipboard. State, focus, what
input means, widgets and window placement stay with your app. There is no retained widget tree, markup or data
binding. A widget is just a method that describes some elements.

```csharp
protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)
{
    using (ui.OpenElement("root", new ElementOptions
           {
               Layout = new ElementLayout(ElementDirection.Column, Padding: 24, Gap: 16) { Width = ElementSize.Grow, Height = ElementSize.Grow },
               Background = new ElementBackground(Panel, 12),
           }))
    {
        using (ui.OpenElement("title", new ElementOptions { Text = new ElementText($"Clicked {clicks} times", Body, Ink) }))
        {
        }

        using (ui.OpenElement("count", new ElementOptions
               {
                   Layout = new ElementLayout(Padding: 10),
                   Background = new ElementBackground(Accent, 6),
                   Text = new ElementText("Click me", Body, Ink),
                   Interaction = new ElementInteraction("count", Radius: 6),
               }))
        {
        }
    }
}
```

[Getting started](docs/getting-started.md) builds that window from an empty folder.

## See it running

These run in the browser, so you can try them now. They are early builds.

- [The Adventurers Guild](https://adventurers-guild.hovrawl.workers.dev): a party auto-battler. The game draws its
  world with its own renderer (WebGL in the browser, Direct3D 11 on Windows), and ScratchGround draws every menu and
  HUD on top.
- [SageClash](https://sageclash.hovrawl.workers.dev): a two-player card game built for phones and iPads, with touch,
  drag and drop, and light and dark themes.
- [The Designer](https://scratchground-designer.hovrawl.workers.dev): ScratchGround's scene editor, itself drawn by
  ScratchGround. Choose Open Starter Sample to look around.

[![The Adventurers Guild, the Designer, SageClash and the Library app, all drawn by ScratchGround](docs/media/showcase.png)](docs/media/showcase.png)

## Packages

| Package | What it is |
| --- | --- |
| `ScratchGround.Ui` | The Windows host: borderless windows that the app places, drawn with Direct2D, DirectWrite and DirectComposition. `net11.0-windows`, Native AOT safe. |
| `ScratchGround.Ui.Browser` | The browser host: draws on a canvas in your own web page, on .NET's WebAssembly runtime. It has no page, template or server of its own. |
| `ScratchGround.Ui.Core` | The platform-neutral core that every host builds on: describing, layout, presentation, animation, hit testing, draw commands and text editing. Each host brings it, with the SGUI build rules. |
| `ScratchGround.Kit` | Optional pieces on top of the core: light, dark and Catppuccin themes, type scales, stroke icons, buttons, notices, a loader, a dialog card, tooltips, popups and menus, text fields, a scrollbar thumb, a command palette and a settings file. Nothing else depends on it. |
| `ScratchGround.Style` | Painted frames for a drawn look: a signed distance painter for outlined, gradient, glossy, dotted and shadowed shapes, drawn into `PixelImage`s. Platform neutral; nothing else depends on it. |
| `ScratchGround.Testing` | Tests for apps with no window or browser: the browser host on a stand-in for the page, a clock the test moves, and a driver that finds elements and taps, types, drags and scrolls. Not published yet. |
| `ScratchGround.Testing.Browser` | The same tests in a real browser, through Playwright, with pictures. Not published yet. |
| `ScratchGround.Testing.Windows` | The same tests in a Windows app's own window, with pictures. Not published yet. |
| `ScratchGround.Automation` | Lets tests and tools read a running app. For debug and test builds. Not published yet. |
| `ScratchGround.Mcp` | An MCP server that lets an assistant start, read, use and picture apps on your computer ([guide](docs/mcp.md)). Not published yet. |
| `ScratchGround.Kit.Windows` | The Kit's Windows half: window state and resize edges, card windows on their own thread, single instance, start with Windows, a tray icon and summon animations. |
| `ScratchGround.Templates` | `dotnet new scratchground-app`: a Windows window, a browser page or both, with the UI in a scene class or inline. See [templates](templates/README.md). |

The packages are published to the hovrawl GitHub Packages feed, always together and at the same version.

```xml
<PackageReference Include="ScratchGround.Ui" Version="0.3.0" />
```

## What it does

- **Layout:** ScratchGround's own layout pass, adapted from [Clay](https://github.com/nicbarker/clay). It covers fit,
  grow, fixed and percent sizes, min and max, wrapping text, floating elements, clipping and scrolling, and size
  classes for responsive layouts.
- **Text:** measuring and drawing through the host's text engine, styled runs, line breaking, and a `TextEditor`
  model with selection, undo and the clipboard.
- **Drawing:** a renderer-neutral command list that every host replays: rectangles, borders, paths, ellipses,
  images, shared GPU textures and clips. Your own paint aspects plug in through `ElementAspectRenderer`.
- **Animation:** transitions, keyframe curves and easing that move, fade and scale elements or the whole window. They
  apply when the frame is presented, so layout stays put.
- **Input:** pointer, touch, wheel, keys and text arrive as one platform-neutral event, hit-tested against what is on
  screen. The hosts report the system's light or dark setting, and the browser host reports the on-screen keyboard.
- **Build rules:** descriptions that would throw at runtime are build errors (SGUI002 to SGUI012).

## Platforms

| Platform | Host | State |
| --- | --- | --- |
| Windows 10 and 11, x64 | `ScratchGround.Ui` | The reference platform |
| Chrome, Edge, Firefox and Safari | `ScratchGround.Ui.Browser` | Works in current browsers |
| macOS, iPadOS and iOS | `ScratchGround.Ui.Mac`, `ScratchGround.Ui.Ios` | Planned, stubs only ([platform backends](docs/research/platform-backends.md)) |

The core runs anywhere .NET 10 or 11 does.

## Things to know

- **One UI thread.** Construct, run and dispose a window on the same `[STAThread]` thread. Other threads call
  `Host.PostInvalidate()`.
- **A crash closes the window.** An exception in `Describe` or any hook ends `Run`. The build rules catch most layout
  mistakes at compile time, and [What can go wrong](docs/ui/pitfalls.md) covers the rest.
- **The app places its windows.** Windows have no title bar, and nothing moves, resizes or snaps them unless the app
  builds that.
- **Not there yet:** IME composition, UI Automation (accessibility), following DPI changes automatically, and hosting
  inside another app's window.

## Documentation

- [Getting started](docs/getting-started.md) and [How ScratchGround works](docs/ui/concepts.md)
- [Describing UI](docs/ui/describing-ui.md), [Responsive layout](docs/ui/responsive-layout.md),
  [Text and editing](docs/ui/text-and-editing.md), [Animation and presentation](docs/ui/animation-and-presentation.md),
  [Drawing and custom aspects](docs/ui/drawing-and-custom-aspects.md)
- [The Windows host](docs/ui/windows-host.md) and [The browser host](docs/ui/browser-host.md)
- [The app kit](docs/kit.md), [Build rules](docs/analyzers.md) and [What can go wrong](docs/ui/pitfalls.md)
- The full index is [docs/README.md](docs/README.md).

## Apps and tools

Apps built on ScratchGround live in [ScratchGround.Apps](https://github.com/hovrawl/ScratchGround.Apps). There is a
dock and layout showcase, an emoji picker, a program-flow visualiser, an e-book library that runs on Windows and in a
browser, and a browser demo with its own server. That repository takes this one as a submodule.

This repository also holds the [Designer](docs/designer.md), a visual tool for making ScratchGround scenes with live
preview, shapes, animations and C# code generation. It runs on Windows (`ScratchGround.Designer`) and in a browser
(`ScratchGround.Designer.Web`, with `ScratchGround.Designer.Agent` to open projects on your machine).

## What's in this repository

| Folder | What it is |
| --- | --- |
| [ScratchGround.Ui.Core](ScratchGround.Ui.Core/), [ScratchGround.Ui](ScratchGround.Ui/), [ScratchGround.Ui.Browser](ScratchGround.Ui.Browser/) | The core and the two hosts |
| [ScratchGround.Ui.Mac](ScratchGround.Ui.Mac/), [ScratchGround.Ui.Ios](ScratchGround.Ui.Ios/) | Stubs for the planned hosts, not in the solution |
| [ScratchGround.Kit](ScratchGround.Kit/), [ScratchGround.Kit.Windows](ScratchGround.Kit.Windows/) | The optional app kit and its Windows half |
| [ScratchGround.Style](ScratchGround.Style/), [ScratchGround.Style.Bake](ScratchGround.Style.Bake/) | The painted-style package and its bake command |
| [ScratchGround.Testing](ScratchGround.Testing/), [ScratchGround.Testing.Tests](ScratchGround.Testing.Tests/) | Click-through tests with no window or browser ([guide](docs/testing.md)) |
| [ScratchGround.Testing.Browser](ScratchGround.Testing.Browser/), [ScratchGround.Testing.Browser.Tests](ScratchGround.Testing.Browser.Tests/), [ScratchGround.Automation](ScratchGround.Automation/) | The same in a real browser, with pictures |
| [ScratchGround.Testing.Windows](ScratchGround.Testing.Windows/), [ScratchGround.Testing.Windows.Tests](ScratchGround.Testing.Windows.Tests/) | The same in a Windows app's own window |
| [ScratchGround.Mcp](ScratchGround.Mcp/), [ScratchGround.Mcp.Tests](ScratchGround.Mcp.Tests/) | The MCP server ([guide](docs/mcp.md)) |
| [templates](templates/) | The `dotnet new` templates |
| [ScratchGround.Ui.Analyzers](ScratchGround.Ui.Analyzers/) | The SGUI build rules, shipped inside `ScratchGround.Ui.Core` |
| [ScratchGround.Designer](ScratchGround.Designer/), [Designer.Core](ScratchGround.Designer.Core/), [Designer.Web](ScratchGround.Designer.Web/), [Designer.Agent](ScratchGround.Designer.Agent/) | The Designer |
| [ScratchGround.Tests](ScratchGround.Tests/), [ScratchGround.Benchmarks](ScratchGround.Benchmarks/) | Tests and performance checks |
| [Fixtures](Fixtures/) | Frozen copies of three small scenes that the tests and benchmarks run against |

Every project folder has its own README.md.

## Build from source

```powershell
dotnet build ScratchGround.slnx
dotnet test ScratchGround.slnx
```

The core and the browser host build on any OS. The Windows host and the Designer target Windows, and some tests call
Windows and pass only there. The test project checks the layout pass against `Hovrawl.Clay.Net` from the hovrawl
package feed, which [Getting started](docs/getting-started.md#2-add-the-package-feed) sets up. The library itself
doesn't depend on it.

`.github/workflows/publish-ui.yml` packs the five packages on every push and pull request to `main`. It publishes
them for a release, a `v*` or `ui-v*` tag, or a manual run. The version comes from `<Version>` in each project file
unless the tag or run gives one.

## Working on ScratchGround

Read [AGENTS.md](AGENTS.md) for how changes are made here, and [PLAN.md](PLAN.md) for the history of milestones.
New behaviour goes in `ScratchGround.Ui.Core` when every platform can use it, or in a host when only that platform
can, and either way it stays app-agnostic. App habits that aren't baseline support go in `ScratchGround.Kit` or stay
in the apps. When a new runtime check can be seen in source, add a build rule for it too.

## Licence and contributions

ScratchGround is under the [MIT licence](LICENSE), so you can build apps on it. It isn't taking contributions yet:
issues are welcome, but please don't open pull requests for now.

The layout pass is adapted from Clay under the zlib licence. See [its notice](ScratchGround.Ui.Core/Layout/NOTICE.md).
