# Painted styles (ScratchGround.Style)

`ScratchGround.Style` generates the pieces of a drawn, "storybook" look (outlined glossy buttons, dark dotted
panels, slanted bands, badges) from numbers. You can either **bake** them once into `PixelImage` atlases (below) or
render them **live and non-baked** at any size or DPI using `StyleSurfaces.Create(kind, role, state, theme)` with
`SurfaceAspect` / `SurfaceCommand` (supported natively across Direct2D, WebGL 2 live SDF shader, Canvas 2D, and Metal).
The package depends only on `ScratchGround.Ui.Core`.

This page grows with the package. It covers, in order:

1. [The distance painter](#the-distance-painter): how a shape becomes a picture.
2. [Themes, recipes and the style file](#themes-recipes-and-the-style-file): what to paint, from which numbers.
3. [Drawing frames: slices, the atlas and aspects](#drawing-frames-slices-the-atlas-and-aspects): how painted frames
   reach the screen at any size.
4. [Pieces of your own](#pieces-of-your-own): any outline, any layers, at any size.
5. [Baked lettering](#baked-lettering): outlined, shadowed, gradient display text from a font file.
6. [Baking in a build, and the typed class](#baking-in-a-build-and-the-typed-class): the bake command, stale atlases,
   baking at startup, generated C#.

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

## Themes, recipes and the style file

![Every recipe in every role and state](ui/style-recipes.png)

Above: every recipe (rows, in groups of four states: normal, pressed, selected, disabled) in every role (columns:
neutral dark, accent green, fire, water, wind, light, shadow), as painted, before any slicing or resizing.

### The theme

A `StyleTheme` is a small set of numbers and colours, and every frame is painted from it:

- **Palette:** three tones per role (`Light`, `Base`, `Dark`) for seven roles: `NeutralDark`, `AccentGreen`, `Fire`,
  `Water`, `Wind`, `Light` and `Shadow`.
- **Shape numbers:** the outline colour and width, panel corner radius, tab chamfer, slant angle of bars.
- **Finish:** bevel (the rim's strength), gloss strength, the halftone (`Period`, `DotRadius`, `Strength`) and the
  drop shadow (offset, softness, opacity).
- **Sizes:** the height of each size class (`Small`, `Medium`, `Large`).
- **Font family:** a field kept for glyph baking.

`StyleTheme.Storybook` is the default. Sizes are logical units; the painter multiplies them by the density.

### Recipes

A recipe is the list of layers for one component, bottom first. `StyleRecipes.Create(kind, role, state, theme)`
returns it with every colour already chosen, so a screen names "a primary button" and never a layer:

| Recipe | Shape | Layers |
| --- | --- | --- |
| `Button` | pill | shadow, outline, gradient (`Light` to `Base`), rim on the top half, gloss, dots growing toward the bottom |
| `Panel` | rounded box | shadow, outline, a lighter band at the top, a light inner border all round, light dots everywhere |
| `Tab` | chamfered box | shadow, outline, gradient (`Base` to `Dark`, or `Light` to `Base` when selected), rim, dots |
| `RoundBadge`, `DiamondBadge` | circle, diamond | shadow, outline, gradient, rim, gloss |
| `Ribbon` | box with pointed ends | shadow, outline, gradient, rim, dots |
| `BarBody` | slanted box | shadow, outline, gradient, rim, gloss |

States change tones, not layers: `Pressed` darkens the body, pulls the shadow in and halves the gloss; `Selected`
lightens the body and strengthens the rim; `Disabled` washes the colours toward grey and drops the dots.

### Painting a frame and how it will be cut

`StylePainter.Paint(key, theme, scale)` paints one `StyleFrameKey` (recipe, role, state, size class) at one density and
returns a `PaintedFrame`:

- `Image`: the picture, larger than the component by `Outset` on each side to leave room for the shadow.
- `Slices`: nine-slice insets in the picture's pixels. Buttons, tabs, ribbons and bars have a fixed height and keep
  their ends, so only the middle changes with width; panels keep their corners and grow both ways; badges are drawn
  whole.
- `TileX` and `TileY`: the middle is **repeated** rather than stretched, because stretching would smear the halftone
  into streaks. For that to join up, the painter makes the dot pattern repeat every whole number of pixels
  (`Period` times the scale, rounded) and starts it on the first repeated pixel, and makes the middle a whole number
  of periods wide. A panel's body is one colour below its top corner for the same reason (a gradient down the whole
  panel could not repeat).
- `ContentPadding`: where a label or icon belongs inside the component.

### The style file

A `.sgstyle.json` file holds a theme, the densities to paint for and the list of frames. `StyleJson` reads and writes
it with source-generated serialisation (trim and AOT safe). Colours are `#RRGGBB` or `#RRGGBBAA`; enums are their names.
A file from a newer format version is refused rather than half read.

```json
{
  "version": 1,
  "theme": { "palette": { "accentGreen": { "light": "#9BE36A", "base": "#3FA34D", "dark": "#2A7436" }, ... },
             "outline": "#161A30", "outlineWidth": 2.5, ... },
  "scales": [1, 2],
  "frames": [
    { "recipe": "Button", "role": "AccentGreen", "states": ["Normal", "Pressed", "Disabled"], "sizes": ["Medium"] },
    { "recipe": "Panel", "role": "NeutralDark", "states": ["Normal"], "sizes": ["Medium"] }
  ]
}
```

`StyleDocument.FrameKeys()` expands each line into one key per state and size. `StyleDocument.Starter` is a starting
file with one line per component.

## Drawing frames: slices, the atlas and aspects

![The first component set: a panel with a slanted header, three buttons, tabs, badges, a meter, a ribbon, a speech bubble and pressed and disabled buttons](ui/style-gallery.png)

Above: the first component set, drawn from a baked atlas through `StyleAspectRenderer` and layout, rendered headless
by the tests at 2x, with labels in baked Fredoka lettering.

### Nine slices

`SlicedFrame` cuts a `PaintedFrame` into a 3 by 3 grid at its slice insets, one `PixelImage` per piece (an
`ImageCommand` always draws a whole image). `Commands(bounds)` returns the image commands for a component at any
size:

1. The bounds are grown by the frame's outset, so the shadow falls outside the component as it did when painted.
2. Corners are drawn at their own size (pixels divided by the frame's scale).
3. The pieces between them fill the rest: **repeated** at their own size where the frame tiles (the last repeat is
   cut off by a clip), stretched where it doesn't.
4. When the bounds are smaller than two corners, the corners shrink in proportion and the middle disappears, so a frame
   never draws outside its bounds.
5. Every piece's edges are moved to the nearest whole screen pixel (`PixelScale`, which `StyleAtlas.TryGetFrame` sets
   to the density asked for). Each piece is its own picture, so at a fractional position its edges are drawn soft,
   and two soft edges side by side let the background show through as a faint line between repeated tiles. On whole
   pixels neighbouring pieces meet exactly.

![Frames at five widths: buttons, tabs, ribbons, bars and panels from 30 to 240 units wide](ui/style-five-sizes.png)

The geometry alone is `NineSlice.Place`, which the tests check at many sizes. Keep one `SlicedFrame` per frame and
reuse it: the piece images are the same instances every frame, so the host uploads them once.

### The atlas

`StyleAtlas.Bake(document)` paints every frame a style file lists, at each of its scales, and packs them into one
page (tallest first, in rows). `Write` saves it in a small binary format, documented on the class: a header, a table
of entries (key, scale, slicing, position, slices, outset, content padding, tiling) and the page's premultiplied
pixels compressed with zlib. It is not a PNG on purpose: PNG has no premultiplied form, the table travels with the
pixels, and reading needs nothing but the base library. `Read` refuses a file that is cut short, damaged or from a
newer version.

`TryGetFrame(key, scale)` returns a frame cut and ready to draw: the one painted for that scale, else the nearest
denser one, else the densest. A denser frame is drawn smaller, which looks right; a less dense one would look soft.

### Aspects

Give the host (or a `UiLayout`) a `StyleAspectRenderer` and put aspects on elements:

| Aspect | Draws |
| --- | --- |
| `StyleFrameAspect(frame)` | A baked frame sized to the element |
| `StyleMeterAspect(track, fill, fraction)` | A track frame, and a fill frame clipped to the first `fraction` of it |
| `StylePathAspect` | A path shape with a hard shadow copy, a fill and an outline: `SlantedBand`, `SpeechBubble`, `Diamond` |

They draw after the element's own background and before its image, text and children.

```csharp
StyleAtlas atlas = StyleAtlas.Read(File.ReadAllBytes("guild.sgatlas"));
atlas.TryGetFrame(new StyleFrameKey(StyleRecipeKind.Button, StyleRole.AccentGreen, StyleState.Normal,
    StyleSizeClass.Medium), scale: 2, out SlicedFrame primary);

using (ui.OpenElement("begin", new ElementOptions
{
    Layout = new() { Width = ElementSize.Fixed(160), Height = ElementSize.Fixed(44) },
    PaintAspects = [new StyleFrameAspect(primary)],
}))
{
}
```

Shapes whose outline changes with their size (a header band's slant, a bubble's tail) are **paths**, not pictures:
`StylePaths` builds their figures, and `PolygonField` can also turn figures into a distance field to paint them.

### Limits

- A meter's fill is clipped by a rectangle, so its slanted end is cut straight where it stops.
- Path shapes have a hard shadow (an offset copy), not a soft one, and a flat fill: the host can't draw gradients.
- Repeating a piece draws one image per repeat. A 400 by 300 panel at 2x is about 30 image commands; measure on a
  real device before filling a screen with them.
- Repeated pieces meet at fractional logical positions when the host's scale differs from the frame's; draw frames
  at the density they were baked for where you can.

## Pieces of your own

![Six pieces, each at three widths: a pill button, a panel, a slanted panel, a notched panel, a speech bubble and a crest](ui/style-pieces.png)

The recipes above are one look. A **piece** is yours from the start: an outline drawn through points, and a stack of
layers painted into it. A style file keeps them under `pieces` (format version 3), and an app draws one by its name.

```csharp
var pieces = new StylePieces(StyleJson.Read(text)); // keep it: it keeps the pictures it paints

using (ui.OpenElement("menu", new ElementOptions
{
    Layout = new() { Width = ElementSize.Fixed(320), Height = ElementSize.Fixed(200) },
    PaintAspects = [new StylePieceAspect(pieces, "slanted", ui.Viewport.Scale)],
}))
{
}
```

Give the host a `StyleAspectRenderer`, as for baked frames. An app with a renderer of its own, such as the Kit's, wraps
it: `new StyleAspectRenderer(new KitAspectRenderer())`.

### Points

Each `PiecePoint` is tied to a place in the box and keeps its distance from there: `AnchorX` and `AnchorY` are 0 for
the left or top, 1 for the right or bottom and 0.5 for the middle, and `X` and `Y` are added to that. So a slanted
panel is four points, of which the top left one is 24 in from the left side and the bottom right one 24 in from the
right, and it leans by the same 24 at any width. `Round` rounds that corner alone.

```json
{ "name": "slanted", "width": 170, "height": 110,
  "points": [ { "anchorX": 0, "anchorY": 0, "x": 24, "y": 0, "round": 6 }, { "anchorX": 1, "anchorY": 0, "x": 0, "y": 0, "round": 6 },
              { "anchorX": 1, "anchorY": 1, "x": -24, "y": 0, "round": 6 }, { "anchorX": 0, "anchorY": 1, "x": 0, "y": 0, "round": 6 } ],
  "layers": [ { "kind": "Fill", "color": "@outline" },
              { "kind": "Gradient", "color": "@water.light", "color2": "#2F86E5", "inset": "@outline", "to": 20 } ] }
```

### Layers

Painted bottom first, in any order and as many as you like. Distances are logical units, measured in from the outline
or down from the top.

| Kind | Paints | Uses |
| --- | --- | --- |
| `Shadow` | The shape moved and softened | `X`, `Y`, `Soft` |
| `Fill` | The shape in one colour | `Inset` |
| `Gradient` | From `Color` at the top to `Color2` | `From`, `To`, `Inset` |
| `Outline` | A line along the edge | `Width`, `Inset` |
| `EdgeLight` | A thin light inside the edge, fading out by `To` | `Width`, `To`, `Inset` |
| `Shine` | A band of light over the shape | `From`, `To`, `Inset` |
| `Dots` | Halftone dots, growing from `From` to `To` | `Width`, `Spacing`, `From`, `To`, `Inset` |

A layer without `To` runs all the way down. For dots of one size everywhere, set `To` to 0.

### Links to the theme

A colour or number is the piece's own, or a link to the theme's: `PieceColor.To("water.light")` and
`PieceNumber.To("outline")`, written `"@water.light"` and `"@outline"`. Changing the theme changes everything linked to
it, in every piece. `PieceColor.Links` and `PieceNumber.Links` list the names. A piece with no links ignores the theme.

### Sizes, and what they cost

`StylePieces` paints a piece the first time it is drawn at a size it has no picture for. Where the middle is the same
from one column (or row) to the next, one picture serves every width (or height):

- **Any width**, when every point is tied to the left or right and each side that joins the two is level.
- **Any height**, when every point is tied to the top or bottom, each side that joins those is upright, and no gradient
  or growing dots run all the way down. Give a gradient a `To` to keep a tall panel cheap.

Otherwise each size has its own picture, painted whole. A panel of 170 by 110 at 2x takes 10 to 40 ms the first time on a
desktop, and several times that in a browser, so don't animate the size of a piece that needs one for each.

## Baked lettering

![Lettering baked from Fredoka: white and gold banners, coloured words, numbers and a line of label text](ui/style-lettering.png)

ScratchGround's hosts draw text with the fonts installed on the machine. A font bundled with an app isn't installed,
and relying on installs would make the look differ per device; the hosts also can't outline, shadow or shade text.
So display lettering (buttons, banners, numbers, headings) is **baked**: each character is painted once, from the
font file, into a picture, and a line of text is drawn as a row of those pictures. Body copy, long or translated text
stays on the host's fonts.

### Reading the font

`StyleFont` reads a TrueType file in managed code with **StbTrueTypeSharp** (a C# port of stb_truetype, public
domain or MIT, no dependencies; the package's only dependency). It gives glyph outlines (curves flattened into short
lines), advances and line metrics, the same on every host. Kerning is read by the package's own checked reader of
the font's GPOS `kern` feature (`FontKerning`), because stb_truetype's returned none for Fredoka.

stb_truetype doesn't check its reads against the file's length. `StyleFont` checks the table directory first, which
refuses files that aren't fonts or are cut short, but bake only from fonts you chose, never from uploads.

### Painting a glyph

A glyph is just another shape. Its outline becomes a `PolygonField` (filled by the non-zero rule, as fonts are),
read once per pixel into a `SampledDistanceField` so the layers are cheap, and painted with the same rules as frames:

- **Shadow:** the field moved and softened.
- **Outline:** the band *outside* the edge (`Fill` with a negative inset), so the letter keeps its own width.
- **Body:** a vertical gradient from the top of the capitals to the baseline, the same for every glyph, so a word
  shades as one.

`GlyphStyle` holds those choices; `GlyphStyle.Label(theme)` (white, outlined), `Colored(theme, role)` and `Ink(theme)`
(plain, for light surfaces) take them from the theme. `GlyphBaker.Bake(font, name, characters, size, style, scale)`
returns a `BakedGlyphSet`: one `BakedGlyph` per character (its picture, its offset from the pen and baseline, its
advance), the kerning pairs, line metrics, and the characters the font doesn't have.

### Drawing text

- `StyleText.Measure(set, text)`: the width, kerning included.
- `StyleText.Commands(set, text, x, baseline)`: one `ImageCommand` per visible glyph.
- `StyleText.Commands(set, text, bounds, align)`: placed in a box, aligned across and centred on the capitals.
- `StyleTextAspect(set, text, align)`: drawn by `StyleAspectRenderer` inside the element's padding, with its text.

A character the set doesn't have is drawn as its `?` (or skipped). Nothing wraps or ellipsizes: measure first.

### Fonts and lettering in the style file

The style file (format version 2) names its fonts, with their licence, and the glyph sets to bake:

```json
"fonts": [ { "name": "Fredoka", "file": "fonts/Fredoka-SemiBold.ttf", "license": "OFL-1.1" } ],
"text": [
  { "name": "label", "font": "Fredoka", "size": 18 },
  { "name": "title", "font": "Fredoka", "size": 24, "look": "Colored", "role": "Light" },
  { "name": "number", "font": "Fredoka", "size": 15, "characters": "0123456789/+-,." }
]
```

`StyleAtlas.Bake(document, readFont)` bakes the glyph sets with the frames, at every scale, into the same page
(atlas format version 2; version 1 files still read). `TryGetGlyphSet(name, scale, out set)` finds one.

### Fonts used here

Fredoka (The Fredoka Project Authors, SIL Open Font License 1.1, no Reserved Font Name) is the storybook default.
The tests carry a static SemiBold instance made from Google Fonts' variable file, with overlapping outlines merged
(`ScratchGround.Tests/Style/Fonts/README.md` has the command). An app ships its own font file and licence beside its
style file.

### Limits

- One line per run; no wrapping, no right-to-left, no shaping beyond pair kerning (fine for Latin display text).
- Only the baked characters and sizes: pick the size classes you use, and use the host's text for the rest.
- TrueType outlines (`glyf`) only; CFF-based OpenType fonts are refused.

## Baking in a build, and the typed class

An atlas is data, not code: the style file and its fonts are the source, and the atlas is what they bake to.

### The bake command

`ScratchGround.Style.Bake` (a console app, also packable as the .NET tool `sgstyle-bake`) bakes with no window, so a
build or CI can run it:

```
sgstyle-bake content/ui/guild.sgstyle.json --code src/Ui/GuildStyle.g.cs --namespace Guild.Ui --class GuildStyle
sgstyle-bake content/ui/guild.sgstyle.json --check
```

- The atlas goes beside the style file as `<name>.sgatlas` unless `--out` says otherwise. Fonts are found relative
  to the style file.
- It lists any characters a font doesn't have.
- `--check` bakes nothing: it exits with 0 when the atlas is current and 1 when it is stale or missing (2 for an
  error), for a CI step that catches a style change committed without its atlas.

### Stale atlases

`StyleBake.Bake(json, readFont)` marks the atlas with a SHA-256 of the style file's text (line endings made the
same), its fonts' bytes and `StyleBake.PainterVersion`, stored in the atlas (format version 3). `IsCurrent` compares
it. Raise `PainterVersion` whenever a change to the painter, recipes or glyph baking changes the pictures, so atlases
baked before it count as stale.

### Baking at startup

`StyleBake.LoadOrBake(json, atlasBytes, readFont)` returns the shipped atlas when it is current, and otherwise bakes
in memory (missing, damaged or stale atlas). It suits development and apps with no build step; a shipped app should
carry a current atlas, because baking lettering takes a while (seconds for a few glyph sets at two densities).

### The typed class

`--code` (or `StyleBake.GenerateCode`) writes a partial class with a property per frame and glyph set, so screens
name frames instead of building keys:

```csharp
GuildStyle style = GuildStyle.Load(atlasBytes, scale: 2);
PaintAspects = [new StyleFrameAspect(style.ButtonAccentGreenNormalMedium),
                new StyleTextAspect(style.LabelText, "Begin")],
```

`GuildStyle.Keys` holds the keys, and `Frame(key)` and `Text(name)` look up anything else.
