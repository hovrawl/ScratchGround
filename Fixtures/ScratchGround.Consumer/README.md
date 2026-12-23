# ScratchGround.Consumer

> A frozen copy kept for the library's tests and benchmarks. The living app is in [ScratchGround.Apps](https://github.com/hovrawl/ScratchGround.Apps); change this copy only when a library change needs it.

An example app for ScratchGround.Ui. It references the library as a project, so it always builds against
the library in the same commit; your own app would use the `ScratchGround.Ui` package and the same code.

A console program that uses the library without opening a window. It builds a small element tree, lays it out with
`UiLayout` and a fixed-width text measurer, then checks custom paint aspects, element addresses, hit-testing,
subtree translation and bounds mapping, `BoundsTransition`, `ScalarKeyframeCurve`, `ScalarTransition` with a custom
easing, and WIC image decoding. It prints `Library consumer checks passed.` or throws.

```powershell
dotnet run --project Apps\ScratchGround.Consumer
```

| Feature | Where to look |
| --- | --- |
| Layout without a window, with your own `ITextMeasurer` | `Program.cs` (`FixedTextMeasurer`) |
| A custom `IElementPaintAspect` and an `ElementAspectRenderer` that adds underlay, border and overlay commands | `Program.cs` (`AccentBorderRenderer`) |
| Finding elements by `ElementAddress`, and hit-testing presented frames | `Program.cs` |

It is also the quickest way to check that a Native AOT build of the library runs: `.\publish.ps1 Consumer -RunConsumer` from the repository root.

More example apps: [Example apps](../../docs/examples.md#scratchgroundconsumer).
