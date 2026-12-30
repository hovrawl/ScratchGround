# ScratchGround.Style

Painted frames for a drawn look: buttons, panels, tabs and badges with outlines, gradients, rims, gloss, halftone dots
and soft shadows, generated from numbers instead of shipped as art. It paints them into `PixelImage`s, which every
ScratchGround host already draws, so nothing in the library or the hosts changes.

It is platform neutral (`net11.0`, on `ScratchGround.Ui.Core` only), so the same code runs in the Windows and browser
hosts, the Designer and tests.

## The idea: one number per pixel

A **signed distance field** gives every pixel one number: how far it is from a shape's edge, negative inside, 0 on
the edge, positive outside. Every layer is a rule on that number:

| Layer | Rule |
| --- | --- |
| Crisp edge | `1 - smoothstep(-0.7, 0.7, d)`: full inside, empty outside, a one-pixel soft step between |
| Outline | the band between `d = 0` and `d = -width` |
| Body | the edge rule on `d + width`, so it sits inside the outline, coloured by the pixel's row (a vertical gradient) |
| Inner rim | a thin band just inside the outline, on the upper part only |
| Gloss | a second, smaller shape laid over the top at low alpha, kept inside the body |
| Halftone | a turned grid of dots whose radius grows towards one edge, kept inside the body |
| Soft shadow | the same field moved by an offset and faded over a wider band |

`ShapeDistance` has the exact distance functions (rounded box, pill, chamfered box, slanted box, diamond, circle);
`StyleShape` and `ShapeField` place one in a picture; `PaintLayers` paints the layers into a `PaintBuffer`, which
keeps premultiplied float colour and turns into a `PixelImage` at the end.

```csharp
var buffer = new PaintBuffer(160, 64);
var button = new ShapeField(new StyleShape(StyleShapeKind.Pill), 8, 6, 144, 48);
PaintLayers.Shadow(buffer, button, 0, 3, 3, new DrawColor(0, 0, 0, 0.35f));
PaintLayers.Fill(buffer, button, Navy);                                   // becomes the outline
PaintLayers.VerticalGradient(buffer, button, LightGreen, Green, 6, 54, inset: 3);
PaintLayers.InnerRim(buffer, button, 1.5f, new DrawColor(1, 1, 1, 0.5f), untilY: 30, fadeHeight: 8, inset: 3);
PixelImage image = buffer.ToPixelImage();
```

See [Painted styles](../docs/style.md) for the guide.
