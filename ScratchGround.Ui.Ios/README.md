# ScratchGround.Ui.Ios

The iPhone and iPad host for ScratchGround: a `UIView` that draws a scene with Metal, built on
[ScratchGround.Ui.Core](../ScratchGround.Ui.Core/) the same way [ScratchGround.Ui](../ScratchGround.Ui/) is the Windows
host and [ScratchGround.Ui.Browser](../ScratchGround.Ui.Browser/) the browser one.

**Being built.** Shapes, pictures, clips and touch work. Text and paths come next. It is not published as a package.

```csharp
public sealed class CounterView() : IosUiView(new IosUiHostOptions())
{
    private int taps;

    protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout) { /* the same as on the other hosts */ }

    protected override void OnActivate(ArrangedElement element) => taps++;
}
```

Add the view to a view controller like any other. It draws once it is on a window, at its own size, and is transparent
where the scene draws nothing, so it can lie over a view of the app's own.

| | |
| --- | --- |
| Target | `net11.0-ios` (iOS and iPadOS 18.2 or later, the .NET 11 minimum) |
| `IosUiView` | The view to subclass, with the hooks of `WindowsUiWindow` and `BrowserUiCanvas` |
| `IosUiHost` | Redraw, size, clock and the text measurer, as `Host` on the view |
| The app owns | Its app and scene delegates, view controllers, where the view sits (the safe area too), and its fonts |

## What the host does, and nothing more

- **Frame clock:** a display link that runs only while something changed or an animation runs, and never in the
  background, where iOS ends apps that draw.
- **Touch:** fingers, Pencil and a trackpad's pointer as `UiInputEvent`. `MultiTouch` sends each finger on its own.
- **Scale:** scenes see DIPs, which on iOS are points.
- **Drawing:** the shared draw command list turned into quads for one shader pair. Shapes are worked out in the shader.
  Pictures share large textures, so an interface painted from many pieces draws in a call or two. A frame is drawn
  whole or, when no command changed, not at all.

Not there yet: text and paths, the on-screen keyboard and `UITextInput`, a hardware keyboard, Pencil pressure and hover,
pinch without `MultiTouch`, and the clipboard.

## The files

| | |
| --- | --- |
| `IosUiView`, `IosUiHost` | UIKit: the view, the clock, the scene's life |
| `MetalRenderer`, `MetalShaders` | Metal: textures, the pipeline, a frame |
| `CoreTextMeasure` | Fonts and text widths |
| `MetalQuads`, `MetalImages`, `TouchRouter` | Plain C#: commands to quads, what goes in which texture, touches to input. Tested in `ScratchGround.Tests`. |

It isn't in `ScratchGround.slnx`, because building `net11.0-ios` needs a Mac with Xcode and the `ios` workload.
[The iOS workflow](../.github/workflows/ios.yml) builds it and runs
[ScratchGround.IosCheck](../Fixtures/ScratchGround.IosCheck/) in the simulator, which draws one of everything.

Why Metal from the start, not Core Graphics first: the first app to use this host redraws its whole screen from about
1,700 commands a frame, nearly all of them pictures.
