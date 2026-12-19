# ScratchGround.Web.Scenes

Example: the demo scene that both browser builds run, so the scene is written once.

- `DemoCanvas` is a `BrowserUiCanvas`: text and wrapping, buttons and swatches with hover and click, two
  `TextEditor`s, styled text runs, an image, vector shapes and an animation. Its constructor takes the canvas's id and
  the name of the runtime it says it's running on.
- Targets `net10.0` for [ScratchGround.Web.NetWasm](../ScratchGround.Web.NetWasm/README.md), which only compiles
  `net10.0` code, and `net11.0` for [ScratchGround.Web.Client](../ScratchGround.Web.Client/README.md).

It references only `ScratchGround.Ui.Browser`, like a real app's own scene code would.
