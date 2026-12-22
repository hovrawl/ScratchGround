# Designer in the browser: Roslyn spike

Throwaway research code for [The Designer in a browser](../designer-in-browser.md). Not in the solution.

It compiles C# with Roslyn inside .NET's WebAssembly runtime, loads the result, describes it with
`ScratchGround.Ui.Core` and lays it out, and prints timings: a one-method widget, the web demo's `DemoScene` and
`DemoState`, a syntax-only parse of the Designer's `DesignerScene.cs`, and whether 40 loaded assemblies unload.

```sh
dotnet publish docs/research/designer-browser-spike -c Release -o artifacts/designer-browser-spike
node docs/research/designer-browser-spike/run.mjs artifacts/designer-browser-spike
```

Node runs the same .NET WebAssembly runtime a browser does, on V8. Text is measured with a stand-in (half the font
size per character), so the layout's sizes are not real text sizes.
