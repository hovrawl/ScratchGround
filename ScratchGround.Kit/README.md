# ScratchGround.Kit

Opt-in pieces for ScratchGround apps: the habits that apps kept writing for themselves, gathered so the next app
can take them instead. The library stays small and leaves these choices to apps; the Kit is one set of answers, and
an app can take any piece on its own or none at all.

- **Themes:** `KitThemes.Light` (the default), `KitThemes.Dark` and the four Catppuccin flavours, each with 27
  colour slots, a type scale and corner radii. `KitThemes.Resolve` picks light or dark from a preference and the
  host's `ui.Appearance`. `KitThemeJson` reads and writes JSON palettes, so people can add their own.
- **Type scales:** `KitTypeScale.Comfortable()` and `KitTypeScale.Compact()`, with `ForTouch()` for 16 px fields.
- **Icons:** `KitIconShape` draws stroke icons on a 16 by 16 grid at any size; `KitIcons` has the ones apps repeat
  (window buttons, add, remove, chevrons, search, the three notice icons, the three theme icons). Mark an element with `KitIconAspect` and
  give the host a `KitAspectRenderer`.
- **Controls:** `KitPointer` (hover and press), `KitButtons`, `KitNotices`, `KitLoader`, `KitDialog` and `KitText`.
- **Overlays and fields:** `KitTooltips` (after a short rest, kept inside the window), `KitPopups` (menus and small
  panels that close on an outside press, Escape or focus loss), `KitFields` (text fields by id, with the caret's
  blink and Enter and Escape handled) and `KitScrollbar` (a scroll area's thumb in the theme's colours).
- **Command palette:** `KitPalette` with `KitPaletteMode` (prefix modes such as "&gt;" for commands) and
  `KitPaletteItem` rows: fuzzy ranking, recent items first, keys shown, arrows, Enter and Escape.
- **Settings:** `KitSettingsStore<T>` keeps an app's settings as one versioned JSON file in its app data folder,
  written atomically.

It is platform neutral (`net10.0` and `net11.0`, on `ScratchGround.Ui.Core`), so the same code runs on the Windows
and browser hosts.

```csharp
KitTheme theme = KitThemes.Resolve(settings.Theme, ui.Appearance);

using (ui.OpenElement("close", new ElementOptions
{
    Layout = new ElementLayout { Width = ElementSize.Fixed(32), Height = ElementSize.Fixed(32), Padding = 8 },
    Background = new ElementBackground(theme.Button, theme.ControlRadius),
    PaintAspects = [new KitIconAspect(KitIcons.Close, theme.Foreground)],
    Interaction = new ElementInteraction("close", theme.ControlRadius),
}))
{
}
```

See [The app kit](../docs/kit.md) for the guide.
