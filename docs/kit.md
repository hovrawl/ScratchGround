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

## Hover and press

The library leaves hover and press feedback to the app. `KitPointer` keeps it in one place: pass it every input
event, and describe again when `Update` returns true.

```csharp
public bool HandleInput(UiInputEvent input)
{
    bool changed = pointer.Update(input);
    // ... the app's own handling ...
    return changed;
}

public void Advance(double now)
{
    if (pointer.Advance(now)) Invalidate();   // ends a tap's short flash
}
```

It tracks controls by their interaction's action, so a button keeps its feedback when the layout moves it. A mouse or
pen shows the theme's `Hover` layer; a finger shows none, and a tap keeps the `Press` layer for 0.18 seconds after it
lifts so it can be seen. `pointer.IsTouch` tells the controls to use `TouchControlHeight` (36) in place of
`ControlHeight` (30). `pointer.Clear()` forgets both when a dialog or loader opens.

## Buttons

```csharp
KitButtons.Describe(ui, "add", new KitButton("add-book") { Label = "Add license", Icon = KitIcons.Plus, Kind = KitButtonKind.Accent }, theme, pointer);
KitButtons.Describe(ui, "close", new KitButton("close") { Icon = KitIcons.Close, Kind = KitButtonKind.Quiet }, theme, pointer);
KitButtons.Segmented(ui, "theme", [new("Light", "theme:light"), new("Dark", "theme:dark"), new("System", "theme:system")],
    "theme:" + current, theme, pointer);
```

- `KitButton` has a label, an icon or both. With no label it is a square, which suits toolbars and narrow rows:
  leave the label out when there isn't room and name the button another way.
- `Normal` is filled with an edge, `Accent` is the main action, `Danger` is for deleting, and `Quiet` has no fill
  until it is hovered or pressed. Text on the accent and danger fills uses `OnAccent` and `OnDanger`.
- `Enabled = false` draws it dimmed with no interaction. `Grow = true` fills the row.
- `KitButtons.Pill` is a rounded on/off choice, and `Segmented` is a row of pills with one chosen.

The hover and press layers are `KitLayerAspect`s, drawn by `KitAspectRenderer` over the control.

## Notices

`KitNotices` shows the results of work that isn't part of what the person is doing, such as a save, in a corner. They
go by themselves after 4 seconds (8 for an error), fade in and out over 0.3 seconds, never move the layout and let
the pointer through except on a notice itself. At most three show; posting the same text again restarts it.

```csharp
notices.Notify("Saved.");
notices.Notify("Couldn't reach GitHub.", KitNoticeKind.Error);

// Each frame:        notices.Advance(now);   (keep frames coming while notices.NeedsFrames)
// Each action:       if (notices.TryHandle(action)) return;   (a tap dismisses one)
// Last in Describe:  notices.Describe(ui, theme, viewport.Width, inset: topBarHeight + 8);
```

`Placement = KitNoticePlacement.BottomRight` puts them above the on-screen keyboard instead. `NoticeAspects` adds
aspects of the app's own to each notice, such as one that names it in a status bar.

## Loader

`KitLoader.Describe(ui, theme, "Opening the project…", now, viewport.Width)` covers the window with the theme's
scrim and a card with a spinner and the message. It takes the pointer, so nothing under it can be pressed. Describe
it last while the work runs and keep frames coming so the spinner turns.

## Dialogs

`KitDialog.Open` returns a scope for a card in the middle of a scrim. It is centred in what the on-screen keyboard
leaves, so a field in it stays in sight:

```csharp
using (KitDialog.Open(ui, theme, width: 440, viewWidth: ui.Viewport.Width, bottomInset: ui.Viewport.BottomInset))
{
    KitText.Paragraph(ui, "heading", "Remove the book?", theme.Type.Heading, theme.Foreground);
    KitText.Paragraph(ui, "body", "This deletes its license from this device.", theme.Type.Body, theme.Muted);
    using (KitDialog.OpenButtons(ui))
    {
        KitText.Spacer(ui);
        KitButtons.Describe(ui, "cancel", new KitButton("cancel") { Label = "Cancel" }, theme, pointer);
        KitButtons.Describe(ui, "remove", new KitButton("remove") { Label = "Remove", Kind = KitButtonKind.Danger }, theme, pointer);
    }
}
```

What the buttons do, and closing the dialog, stay with the app. `KitText` has the small helpers the controls use:
`Label`, `Paragraph`, `Spacer` and `Icon`.

## Windows

`ScratchGround.Kit.Windows` holds the pieces only Windows apps need. It builds on `ScratchGround.Ui` and the Kit.

```xml
<PackageReference Include="ScratchGround.Kit.Windows" Version="0.3.0" />
```

### Window state and resize edges

ScratchGround leaves moving, maximising and resizing to the app. `KitWindowState` keeps that state in one place:

```csharp
var state = new KitWindowState(bounds, dpi);
state.MoveByPixels(dx, dy, Host.SetBounds);                  // a title-bar drag
state.ToggleMaximize(WindowsUiHost.CursorMonitor, Host.SetBounds);   // a double-click on the title bar

KitResizeEdge edge = KitWindowState.HitTestResizeEdge(x, y, clientWidth, clientHeight, borderPixels: 6);
UiCursor? cursor = KitWindowState.CursorFor(edge);
ScreenPixelRect resized = KitWindowState.ResizedBounds(startBounds, edge, dx, dy, minWidth, minHeight);
state.SetRestoredBounds(resized, 0, Host.SetBounds);
```

The state changes only after `setBounds` returns, so a call that throws leaves it as it was.

### Card windows on their own thread

`KitCardWindow` is a small window such as settings. It opens centred on the monitor under the cursor, draws the
card chrome of its theme (light or dark) and has the Kit's aspect renderer on. `RequestFocus()` brings it back to
the cursor's monitor, and `Refresh()` and `RequestClose()` are safe from any thread. What it edits, and whether
closing saves, stay with the app.

`KitWindowThread<TWindow>` runs a window on an STA thread of its own, so a tray app can open it without blocking:

```csharp
settings.Start(() => new SettingsWindow(current), onClosed: () => coordinator.SettingsClosed());
settings.With(window => window.RequestFocus());
settings.RequestClose(window => window.RequestClose(), wait: TimeSpan.FromMilliseconds(500));
```

`KitWindows.CenteredOnCursorMonitor` and `KitWindows.CardChrome(theme)` are the two helpers underneath, for
windows that aren't cards.

### Shell services

- `KitSingleInstance.TryAcquire("My.App")` returns null when another copy runs, after signalling it.
  `StartListening(onSummon)` calls back each time a later launch signals this copy.
- `KitStartupRegistration("My.App")` starts the app with Windows through the current user's Run key. It refuses
  anything but a full path to an existing `.exe` that isn't `dotnet.exe`, so a debug run can't register itself.
- `KitTrayIcon` puts an icon in the notification area with a menu of `KitTrayMenuItem`s. A left click calls
  `OnActivate`, and the icon's hidden window also reports `OnDisplayChanged` and `OnAppearanceChanged`. Run its
  message loop on the thread that created it; `PostQuit()` ends it from anywhere.

### Summon animations

`KitSurfaceAnimations.Summon(now)`, `Dismiss(now)` and `Recover(now, current)` are the drop-in, lift-out and
settle-back animations for a window's surface, for `WindowsUiWindow.RequestSurfaceAnimation`. `Sample` builds your
own from a `KitSurfacePose` for each moment.
