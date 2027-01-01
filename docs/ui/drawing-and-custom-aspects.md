# Drawing and custom aspects

This page covers what gets drawn: the drawing commands, the order elements paint in, how to add your own drawing
(in `PresentFrame`, or with an `ElementAspectRenderer` given to the host or to your own layout), images, shared GPU textures,
vector paths, and which mistakes throw while drawing.

## How elements become drawing commands

Layout turns each element's options into renderer-neutral `DrawCommand`s, in **paint order**: later commands are
drawn on top. For each element, in description order:

1. Shadow (`BoxShadowCommand`), when `Shadow` is set
2. Background (`RoundedRectangleCommand` or `LinearGradientRectCommand`)
3. Underlay: the shared texture (`SharedTextureCommand`), or else the image (`ImageCommand`)
4. Text: the editor (`TextEditorCommand`), or else the label (`TextBoxCommand`, inset by the padding)
5. `PushClipCommand` or `PushRoundedClipCommand` with the element's bounds, if it has `Clip`
6. The children, the same way
7. `PopClipCommand`, if it has `Clip`
8. Border (`RoundedBorderCommand` or `GradientBorderCommand`), outside the element's own clip
9. Overlay (nothing by default)

An element with a `Transform` has all of these, its children included, between a `PushTransformCommand` and a
`PopTransformCommand`.

Floating elements and their children are lifted out of this order and drawn after everything else, lowest
`ZIndex` first. Each command is paired with a `DrawCommandSource` naming the element it was made for
(`ElementFrame.CommandSources`), which is how `ElementPresentation` moves commands with their element.

## The command vocabulary

All coordinates and sizes are logical units (DIPs). Only these types can be drawn; the renderer throws
`NotSupportedException` for a `DrawCommand` subclass of your own.

| Command | Draws | Made by layout from |
| --- | --- | --- |
| `RoundedRectangleCommand(Bounds, Radius, Color)` | A filled rounded rectangle | `Background` (solid uniform radius) |
| `LinearGradientRectCommand(Bounds, Corners, Brush)` | A filled rectangle with per-corner radii and an explicit `DrawBrush` | `Background` (gradient or per-corner radii) |
| `RoundedBorderCommand(Bounds, Radius, Width, Color)` | A border just inside a rectangle | `Border` (solid uniform radius) |
| `GradientBorderCommand(Bounds, Corners, Width, Brush)` | An inner border with per-corner radii and an explicit `DrawBrush` | `Border` (gradient or per-corner radii) |
| `BoxShadowCommand(Bounds, Corners, OffsetX, OffsetY, BlurRadius, Spread, Color)` | A soft drop shadow behind a rounded box | `Shadow` |
| `TextBoxCommand(Text, Style, Bounds, Wrap, Color, CacheBitmap, Runs)` | Text in a box, wrapped or with an ellipsis | `Text` |
| `TextEditorCommand(Bounds, Snapshot)` | An editable field with selection and caret | `EditableText` |
| `ImageCommand(Bounds, Image)` | A `PixelImage` stretched to the bounds | `Image` |
| `SharedTextureCommand(Bounds, Texture)` | A shared GPU texture stretched to the bounds | `SharedTexture` |
| `PushClipCommand(Bounds)`, `PushRoundedClipCommand(Bounds, Corners)`, `PopClipCommand()` | Start and end a rectangular or rounded clip; they nest | `Clip` |
| `PushTransformCommand(Matrix, Origin)`, `PopTransformCommand()` | Draw what's between them through a matrix applied around `Origin`; they nest with clips | `Transform` |
| `LineSegmentCommand(StartX, StartY, EndX, EndY, Width, Color)` | A straight line | (yours only) |
| `EllipseCommand(Bounds, Fill, Stroke, StrokeWidth)` | A filled and/or outlined ellipse | (yours only) |
| `PathCommand(Figures, Fill, Stroke, StrokeWidth, FillRule)` | Lines, Bezier curves and arcs | (yours only) |

Under a transform, the Windows host draws a clip that is turned or skewed through a Direct2D layer (an upright one
stays a fast axis-aligned clip), and draws text with DirectWrite rather than from its glyph cache, so it stays sharp.
Rounded clips also use a Direct2D geometry layer on Windows, a rounded path clip on Canvas 2D, and SDF/scissor clipping
on GPU hosts.

Per-element opacity and backdrop blur are not part of the core command vocabulary. Use explicit `DrawBrush` values
(`DrawBrush.Solid`, `Vertical`, `Horizontal`, `Linear`) for fills and borders, `ElementShadow` for elevation, alpha in
`DrawColor` for translucency, `Transform` ([describing UI](describing-ui.md#transforms)) for rotation/skew/scale, and
`ElementPresentation` or a surface animation for movement.

## Adding drawing in PresentFrame

In a `WindowsUiWindow`, the place for drawing that elements can't express (charts, graph edges, selection
outlines) is `PresentFrame`. Find the element to draw in, build commands from its bounds, and return a frame with
the commands added. Give every added command a `DrawCommandSource` so `CommandSources` stays aligned with
`Commands`:

```csharp
private static readonly ElementAddress Chart = ElementAddress.Root("root").Child("chart");

protected override ElementFrame PresentFrame(ElementFrame arranged)
{
    if (arranged.FindElement(Chart) is not { } chart || chart.Bounds.Width <= 0 || chart.Bounds.Height <= 0)
    {
        return arranged;
    }

    DrawRect b = chart.Bounds;
    var extra = new List<DrawCommand> { new PushClipCommand(b) };
    for (int i = 1; i < samples.Count; i++)
    {
        float x0 = b.X + b.Width * (i - 1) / (samples.Count - 1), x1 = b.X + b.Width * i / (samples.Count - 1);
        float y0 = b.Bottom - b.Height * samples[i - 1], y1 = b.Bottom - b.Height * samples[i];
        extra.Add(new LineSegmentCommand(x0, y0, x1, y1, Width: 2, Accent));
    }

    extra.Add(new PopClipCommand());

    return arranged with
    {
        Commands = [.. arranged.Commands, .. extra],
        CommandSources = [.. arranged.CommandSources, .. extra.Select(_ => new DrawCommandSource(chart.Path))]
    };
}
```

Appended commands are drawn on top of everything, floating popups included. To draw under something, insert the
commands at the right index instead: ScratchGround.Apps' `ScratchGround.Visualiser/Canvas/GraphPresenter.cs` inserts its graph
just before the viewport's border.

> **Warning:** Commands added here are not checked until they are drawn. A `NaN` or infinity from a division by
> zero (for example scaling samples by a maximum that is 0), a negative size or a clip without its pop throws on the
> UI thread while drawing, which closes the window. Check your inputs before building commands.

> **Warning:** If you also use `ElementPresentation`, either keep `CommandSources` aligned as above or apply the
> presentation first and add commands last. A frame whose sources don't line up makes `ElementPresentation` throw
> `InvalidOperationException`.

## ElementAspectRenderer and paint aspects

You can change how elements turn into commands: in a window or canvas, pass your renderer to the host as the
options' `AspectRenderer`; when you run layout yourself with a `UiLayout` (offscreen drawing, tests, tools), pass it to
the constructor. Subclass `ElementAspectRenderer`, override any of `CreateBackgroundCommands`,
`CreateUnderlayCommands`, `CreateTextCommands`, `CreateBorderCommands` and `CreateOverlayCommands`, and call `base`
to keep the built-in drawing. Carry your own data on elements with `ElementOptions.PaintAspects`, as immutable
records that implement `IElementPaintAspect`:

```csharp
internal sealed record ProgressAspect(float Fraction, DrawColor Color) : IElementPaintAspect;

internal sealed class ProgressRenderer : ElementAspectRenderer
{
    public override IReadOnlyList<DrawCommand> CreateUnderlayCommands(ArrangedElement element)
    {
        IReadOnlyList<DrawCommand> builtIn = base.CreateUnderlayCommands(element);
        if (element.Options.PaintAspects.OfType<ProgressAspect>().FirstOrDefault() is not { } progress)
        {
            return builtIn;
        }

        DrawRect b = element.Bounds;
        float width = b.Width * Math.Clamp(progress.Fraction, 0, 1);
        return [.. builtIn, new RoundedRectangleCommand(b with { Width = width }, b.Height / 2, progress.Color)];
    }
}

// Describe with: PaintAspects = [new ProgressAspect(0.4f, Accent)]
using var layout = new UiLayout(measurer, new ProgressRenderer());
ElementFrame frame = layout.Arrange(ui.Complete(), width: 400, height: 300);
```

Each method runs once per element on every layout, so keep it cheap. Never return null or a list with a null item
(layout throws `ArgumentNullException`), and pair every `PushClipCommand` with a `PopClipCommand` in the same list.
`Fixtures/ScratchGround.Consumer` uses a custom renderer this way.

In a window, set it once on the host options: `new WindowsUiHostOptions("App", bounds) { AspectRenderer = new
ProgressRenderer() }`; the browser host's `BrowserUiHostOptions` takes the same property. The host calls it during
every layout pass, so what it draws sits in paint order and inside its ancestors' clips, which commands added after
layout in `PresentFrame` don't.

## Images

`PixelImage(width, height, premultipliedBgraPixels)` holds tightly packed, top-down, premultiplied BGRA pixels.
Show one with `Image = new ElementImage(image)`.

- **Loading files:** `WindowsImageDecoder.Decode(bytes)` reads PNG, JPEG, BMP, GIF and any format with an installed
  Windows Imaging Component codec. Only the first frame is decoded; EXIF orientation, animation and colour profiles
  are ignored. Images over `DefaultMaximumPixelCount` (4096 x 4096) throw unless you pass a larger limit. Decode on a
  background thread and call `Host.PostInvalidate()` (see [the Windows host](windows-host.md#invalidation)). Corrupt
  or unsupported data throws, usually a `COMException`, so catch it and show a fallback.
- **Size:** an image has no size of its own; give its element a Fixed or Grow size. It is stretched to fill the
  bounds without keeping its aspect ratio, so compute the size yourself to fit:

  ```csharp
  float height = 160;
  float width = MathF.Round(height * image.Width / image.Height);
  Layout = new() { Width = ElementSize.Fixed(width), Height = ElementSize.Fixed(height) }
  ```

- **Reuse:** the renderer keeps the GPU copy of the 64 most recently drawn images, keyed by the `PixelImage`
  instance. Keep the same instance across frames; a new instance each frame uploads it again every frame.
- **Changing pixels:** for video or a canvas, use a `PixelSurface`: `BeginWrite(width, height)` returns a buffer to
  fill (with premultiplied pixels, which are not checked), and `Commit()` returns a `PixelImage` that shares that
  buffer and has a new version. Draw only the latest committed image.

> **Warning:** The `PixelImage` constructor checks every pixel and throws `ArgumentException` when a colour byte is
> larger than its alpha (straight alpha instead of premultiplied) or the byte count is not `width * height * 4`.
> Keep images within the GPU's texture limit (commonly 16384 pixels per side).

## Shared GPU textures

`SharedTextureSurface` shows a D3D11 or D3D12 texture shared from another component or process without copying it.
Call `Update(ownedSharedHandle, textureId, width, height, format)` on the UI thread with an NT shared handle, and put
the returned `SharedTextureFrame` in `SharedTexture = new ElementSharedTexture(frame)`.

- The surface **owns the handle**: it closes it when a newer one replaces it, on `Clear()` and on `Dispose()`.
  Don't close it yourself; duplicate it first if you still need it.
- Give each distinct texture its own non-zero `textureId`, and reuse an id only for the same texture: the renderer
  reuses an opened texture by id without opening the new handle. Pass 0 to open the handle every time.
- Pass the format the texture was created with (`SharedTextureFormat.R8G8B8A8Premultiplied` or the BGRA one).
- If the texture can't be opened, nothing is drawn and `HasOpenFailure` and `LastOpenFailureHResult` say why.
- Dispose the surface when the source goes away.

## Lines, ellipses and paths

```csharp
// A filled triangle with an outline.
var triangle = new PathCommand(
    [new PathFigure(new DrawPoint(10, 40), [new LineToSegment(30, 10), new LineToSegment(50, 40)])],
    Fill: Accent, Stroke: Ink, StrokeWidth: 1.5f);

var dot = new EllipseCommand(new DrawRect(60, 20, 12, 12), Fill: Accent);
```

- A `PathFigure(Start, Segments, IsClosed = true)` is one connected shape. Segments are `LineToSegment`,
  `QuadraticBezierToSegment`, `CubicBezierToSegment` and `ArcToSegment`; any other `PathSegment` subclass throws.
- `FillRule` is `EvenOdd` by default (overlapping figures cut holes); use `NonZero` to fill them solid.
- Outlines are centred on the edge, so half the stroke falls outside the bounds.
- Build new figure and segment lists for a changed shape. The renderer decides what to repaint by comparing
  commands, and treats the same list instance as unchanged, so a list edited in place can leave stale pixels.

## What throws while drawing

Commands are checked when the frame is drawn, not when they are built. All of these throw on the UI thread and close
the window (the exception is rethrown from `Run`):

| Problem | Exception |
| --- | --- |
| A `DrawCommand` or `PathSegment` type the library doesn't define | `NotSupportedException` |
| A `PopClipCommand` with no open clip, or a frame that ends with a clip open | `InvalidOperationException` |
| Non-finite coordinates or bounds; a negative width, height, radius or stroke width | `ArgumentOutOfRangeException` |
| A `LineSegmentCommand` width of 0 or less (leave the command out instead) | `ArgumentOutOfRangeException` |
| A `TextStyle` with an empty family, a size of 0 or less, or a weight outside 1 to 999 | `ArgumentOutOfRangeException` |

Layout checks element values before it makes commands, so these usually come from commands you build yourself or
from computed values. One command is not checked at all: a `RoundedRectangleCommand` (which is also what
`ElementBackground` makes). A negative or `NaN` radius or bounds doesn't throw, but what it draws is not defined;
keep its values finite, with sizes and radius of 0 or more. See [pitfalls](pitfalls.md) for the layout-time rules.
