# ScratchGround.Web.Scenes

> A frozen copy kept for the library's tests and benchmarks. The living app is in [ScratchGround.Apps](https://github.com/hovrawl/ScratchGround.Apps); change this copy only when a library change needs it.

Example: the demo scene that both browser builds run, so the scene is written once.

- `DemoCanvas` is a `BrowserUiCanvas`: text and wrapping, buttons and swatches with hover and click, two
  `TextEditor`s, styled text runs, an image, vector shapes, an animation and a page that scrolls. Its constructor takes
  the canvas's id and the name of the runtime it says it's running on. It keeps the state and handles input.
- `DemoScene.Describe(ui, state)` is the description, a static method over `DemoState`, so tests lay the scene out at
  phone and desktop sizes without a browser (`DemoSceneResponsiveTests`). It fits from a 320-wide phone held upright
  to a desktop: the page scrolls, and the art row stacks when it is narrow. See
  [responsive layout](../../docs/ui/responsive-layout.md).
- Targets `net10.0` for [ScratchGround.Web.NetWasm](../ScratchGround.Web.NetWasm/README.md), which only compiles
  `net10.0` code, and `net11.0` for [ScratchGround.Web.Client](../ScratchGround.Web.Client/README.md).

It references only `ScratchGround.Ui.Browser`, like a real app's own scene code would.
