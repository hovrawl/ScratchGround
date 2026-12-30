# Painted styles (ScratchGround.Style)

`ScratchGround.Style` generates the pieces of a drawn, "storybook" look (outlined glossy buttons, dark dotted
panels, slanted bands, badges) as pictures, from numbers. The library's drawing vocabulary is deliberately small:
no gradients, shadows, blur or patterns. Instead of adding those to every host, this package paints them once into a
`PixelImage`, which every host already draws. The package depends only on `ScratchGround.Ui.Core`.

This page grows with the package. It covers, in order:

1. [The distance painter](#the-distance-painter): how a shape becomes a picture.

## The distance painter

![A button in six steps: the field, a crisp edge, an outline, gradient with rim and gloss, halftone dots, a soft shadow](ui/style-button-steps.png)

### One number per pixel

A **signed distance field** gives every pixel one number: how far it is from the shape's edge. It is negative
inside, 0 on the edge and positive outside. The first picture above shows those numbers: blue inside, orange
outside, a dark line every 4 pixels and white on the edge. Notice the lines stay the same distance apart all the way
round, corners included. That is what makes everything else simple: every layer is a rule on that one number.

`ShapeDistance` has exact functions for the shapes the look needs. Each takes the point relative to the shape's
centre:

| Function | Shape |
| --- | --- |
| `Box`, `RoundedBox` | Rectangle; with round corners |
| `Pill` | A rounded box whose radius is half its smaller side |
| `ChamferedBox` | A rectangle with its corners cut at 45 degrees |
| `SlantedBox` | A parallelogram, for slanted header bands and meters |
| `Diamond` | A rhombus touching the middle of each side, for badges |
| `Circle` | A circle |

A rounded box shows the pattern. `q = abs(p) - half + r` is how far the point is past each edge of a box shrunk by
the radius; outside, the distance is the length of the part of `q` past the edges, inside it is the nearer edge
(negative), and subtracting `r` grows the box back out with round corners:
`d = length(max(q, 0)) + min(max(q.x, q.y), 0) - r`. The others are a few lines each, written out with comments in
`ScratchGround.Style/Distance/ShapeDistance.cs`, and the tests check each against a brute-force distance to its
polygon.

`StyleShape` names a kind and its numbers (corner radius, chamfer, slant angle); `ShapeField` places one in a
picture's box, so a layer can ask for the distance at any pixel. Every shape fills its box: a slanted box leans
within its rectangle rather than past it. Subclass `DistanceField` for a field of your own (a glyph's, later).

### The layers

`PaintLayers` paints one rule at a time over what is already in a `PaintBuffer`. Each pixel is sampled at its centre.

| Layer | Rule on the distance `d` |
| --- | --- |
| `Fill` | Crisp edge: `1 - smoothstep(-0.7, 0.7, d)`. Full inside, empty outside, a smooth step about a pixel wide. |
| `Outline` | The band between `d = 0` and `d = -width`: one crisp edge minus another. |
| `VerticalGradient` | The crisp edge, coloured by the pixel's row. |
| `InnerRim` | A thin band just inside an edge, full strength at the top and faded out by a row you choose. |
| `Gloss` | A second, smaller shape's crisp edge, multiplied by the first shape's so it never spills out. |
| `Dots` | Halftone: turn the pixel into a rotated grid, measure to the nearest dot centre, and treat "distance minus the dot's radius" as another field; the radius grows between two rows. Kept inside the shape. |
| `Shadow` | The shape's field read at a moved position, with a wider smooth step (`softness` either side). |

Every layer takes an **inset**: a layer with an inset of 3 behaves as if the shape were 3 pixels smaller. That is how
the body sits inside the outline without a second shape: fill the whole shape in the outline colour, then fill again
with an inset of the outline's width.

A button is then a short list, painted bottom first:

```csharp
var buffer = new PaintBuffer(160, 72);
var button = new ShapeField(new StyleShape(StyleShapeKind.Pill), 14, 10, 132, 46);
PaintLayers.Shadow(buffer, button, offsetX: 0, offsetY: 4, softness: 3, new DrawColor(0, 0, 0, 0.4f));
PaintLayers.Fill(buffer, button, Navy);                                           // the outline colour
PaintLayers.VerticalGradient(buffer, button, LightGreen, Green, 13, 53, inset: 3); // the body
PaintLayers.InnerRim(buffer, button, 1.5f, new DrawColor(1, 1, 1, 0.55f), untilY: 35, fadeHeight: 10, inset: 3);
PaintLayers.Gloss(buffer, new ShapeField(new StyleShape(StyleShapeKind.Pill), 28, 15, 104, 17), button,
    new DrawColor(1, 1, 1, 0.22f), maskInset: 3);
PaintLayers.Dots(buffer, button, new DotGrid(5, 1.6f, 45, 26, 56), new DrawColor(0, 0.15f, 0, 0.22f), inset: 3);
PixelImage image = buffer.ToPixelImage();
```

### The buffer

`PaintBuffer` keeps premultiplied red, green, blue and alpha as floats from 0 to 1.

- **Floats** so many faint layers stack without rounding at every step; rounding to bytes happens once.
- **Premultiplied** (each colour already scaled by its alpha) so painting one thing over another is a single line,
  `result = source + destination * (1 - source alpha)`, and because it is the form `PixelImage` takes.
- `ToPixelImage()` rounds to bytes and never lets a colour byte exceed its alpha byte, which is `PixelImage`'s rule.

Painting is pure: no host, no platform calls, no shared state. The same calls on the same size give the same bytes
(the tests check this). Paint on any thread, then hand the image to the UI thread.

### Costs and limits

- Each layer visits every pixel and calls the field once per pixel, so a 160 by 72 button with six layers is about
  70,000 distance calls: well under a millisecond. Paint once and keep the `PixelImage`; drawing the same instance
  every frame lets the host upload it once.
- A picture is for one pixel density. Paint at the size you will draw, in device pixels.
- The picture is stretched to whatever bounds it is drawn into. Stretching a whole button distorts its round ends;
  the next checkpoints cut frames into nine slices so they can grow without that.
