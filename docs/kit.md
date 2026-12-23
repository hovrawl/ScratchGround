# The app kit

`ScratchGround.Kit` is a separate, opt-in package of app habits: themes, type scales and icons, with buttons,
notices and other small controls to follow. The library itself draws what you describe and leaves the look to you;
the Kit is a ready-made look for apps that don't need their own. Nothing in `ScratchGround.Ui` references it, and each
piece works without the others.

```xml
<PackageReference Include="ScratchGround.Kit" Version="0.3.0" />
```

It builds on `ScratchGround.Ui.Core`, so it runs on the Windows host and the browser host alike.

## Themes

A `KitTheme` is a record with a name, whether it is dark, a type scale, two corner radii and 27 colour slots. Pass
it to the code that describes your UI; the Kit keeps no current theme of its own.

| Theme | What it is |
| --- | --- |
| `KitThemes.Light` | The default: cool grey surfaces, white cards and a blue accent |
| `KitThemes.Dark` | The Designer's and the Library's navy surfaces |
| `KitThemes.Latte` | Catppuccin Latte, the light flavour |
| `KitThemes.Frappe`, `Macchiato`, `Mocha` | Catppuccin's three dark flavours, lightest to darkest |

### Following the system

The hosts report the system's light or dark setting as `ui.Appearance`, and describe again when it changes.
`KitThemes.Resolve` turns a person's choice into a theme:

```csharp
// settings.Theme is KitThemePreference.System, Light or Dark.
KitTheme theme = KitThemes.Resolve(settings.Theme, ui.Appearance);

// With your own pair, such as Catppuccin:
KitTheme theme = KitThemes.Resolve(settings.Theme, ui.Appearance, KitThemes.Latte, KitThemes.Mocha);
```

When the host doesn't know the system's setting, `Resolve` picks the light theme.

### The slots

| Group | Slots |
| --- | --- |
| Surfaces | `Window`, `Chrome`, `Panel`, `Card`, `CardSelected`, `Input`, `Button` |
| Edges | `PanelBorder`, `ControlBorder`, `Focus` |
| Text | `Foreground`, `Muted` |
| Actions | `Accent`, `AccentBorder`, `OnAccent`, `Danger`, `DangerBorder`, `OnDanger` |
| Status | `Success`, `Warning`, `Progress` |
| Layers | `Hover`, `Press`, `Scrim`, `Selection`, `ScrollThumb`, `Shadow` |

Each built-in theme meets these contrast targets, and the Kit's tests check them:

- `Foreground` is 4.5:1 or more on every surface, and `Muted` on the window, chrome, panels, cards and fields.
- `OnAccent` is 4.5:1 or more on `Accent`, and `OnDanger` on `Danger`.
- `ControlBorder`, `Focus` and `Progress` are 3:1 or more on the window, panels, cards and fields, so the edge of
  anything a person can press stays visible.
- `Success` and `Warning` are 3:1 or more on cards, except in Catppuccin Latte, whose green and yellow are lighter
  than that in Catppuccin's own palette. Pair them with an icon or a word there.

`KitColors.Contrast(foreground, background)` gives the ratio for a theme of your own.

### Changing a theme

Themes are records, so change what you need with a copy:

```csharp
KitTheme mine = KitThemes.Light with { Accent = KitColors.FromRgb(0x0f766e), Focus = KitColors.FromRgb(0x0f766e) };
KitTheme dense = KitThemes.Dark with { Type = KitTypeScale.Compact() };
```

An app that needs more colours (a chart palette, a syntax theme) keeps them in its own record beside the theme.

### JSON palettes

`KitThemeJson` reads palettes a person can write themselves, in the same shape Passenger Scratch uses:

```json
{
  "name": "My Mocha",
  "base": "Catppuccin Mocha",
  "type": "compact",
  "family": "Cascadia Code",
  "colors": { "Window": "#11111b", "Accent": "#89b4fa" }
}
```

`base` is the theme it starts from (Light when left out), and every slot it doesn't set comes from there. `dark`
(or Passenger's `light`) says whether it is dark; it defaults to the base's. Colours are `#rrggbb` or
`#rrggbbaa`, by slot name, ignoring case. `KitThemeJson.LoadFolder(folder)` gives the built-in themes plus every
palette in a folder, and `KitThemeJson.Write(theme)` writes one out.

## Type scales

`KitTypeScale` holds the text styles an app uses: `Title`, `Heading`, `Section`, `Body`, `BodyStrong`, `Caption`,
`Button` and `Field`, all in one family (Segoe UI unless you say otherwise).

- `KitTypeScale.Comfortable()`: 14 body text and 16 fields, the Library's and the Designer's size.
- `KitTypeScale.Compact()`: 12 body text and 13 fields, for dense tool windows.

On touch, use `theme.Type.ForTouch()`: it keeps fields at 16 or more, so iOS Safari doesn't zoom the page when the
browser host's hidden field takes focus. `WithFamily("Inter")` changes every style's family.

## Icons

`KitIconShape` is a stroke icon on a 16 by 16 grid, scaled into whatever square it is drawn in. Strokes are 1.5
units wide, so 1.5 DIPs at 16 DIPs and 2.25 at 24.

`KitIcons` has the icons most apps repeat: `Close`, `Minimize`, `Maximize`, `Restore`, `Plus`, `Minus`, `Check`,
`Trash`, `Pencil`, `Search`, `Menu`, `More`, `Settings`, the four chevrons, `Download`, `Folder`, `ExternalLink`,
`Info`, `Warning` and `Error`.

To draw one, mark an element with a `KitIconAspect` and give the host a `KitAspectRenderer`. The icon is drawn
inside the element's padding, after its background and before its text and children:

```csharp
var options = new WindowsUiHostOptions("My app", bounds) { AspectRenderer = new KitAspectRenderer() };
// In the browser: new BrowserUiHostOptions("app") { AspectRenderer = new KitAspectRenderer() }

using (ui.OpenElement("add", new ElementOptions
{
    Layout = new ElementLayout { Width = ElementSize.Fixed(16), Height = ElementSize.Fixed(16) },
    PaintAspects = [new KitIconAspect(KitIcons.Plus, theme.Foreground)],
}))
{
}
```

Make your own icons with the same pen, once, in static fields:

```csharp
static class MyIcons
{
    public static KitIconShape Books { get; } = KitIconShape.Create(p =>
    {
        p.Closed(2, 2.5f, 5.5f, 2.5f, 5.5f, 13.5f, 2, 13.5f);
        p.Closed(6.5f, 2.5f, 10, 2.5f, 10, 13.5f, 6.5f, 13.5f);
    });
}
```

The pen has `Line`, `Poly` (open), `Closed`, `Circle`, `Dot` (filled) and `Figure(x, y)` for strokes with arcs and
curves. Each icon keeps the commands it built for each size and colour, so an unchanged icon builds nothing on later
frames. If your app has paint aspects of its own, derive your renderer from `KitAspectRenderer` and call the base
methods, or call `KitAspectRenderer.IconCommands(element)` from your own.
