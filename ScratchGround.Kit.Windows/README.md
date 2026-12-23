# ScratchGround.Kit.Windows

The Windows half of [ScratchGround.Kit](../ScratchGround.Kit/): pieces only Windows apps need, kept out of both the
library and the platform-neutral kit. `net11.0-windows`, on `ScratchGround.Ui` and `ScratchGround.Kit`.

- `KitWindowState`: where a borderless window is, moving, maximising and restoring it, and resize edges
  (`HitTestResizeEdge`, `CursorFor`, `ResizedBounds`).
- `KitWindows`: a placement centred on the cursor's monitor, and the card chrome that matches a theme.
- `KitCardWindow`: a small card window, such as settings, that comes back to the cursor's monitor on
  `RequestFocus`, follows its theme's chrome and draws the Kit's aspects.
- `KitWindowThread<TWindow>`: runs a window on an STA thread of its own and closes it from anywhere.
- `KitSingleInstance`: one running copy per session; a second launch summons the first.
- `KitStartupRegistration`: start with Windows through the current user's Run key.
- `KitTrayIcon`: a notification area icon with a menu, which also reports display and light or dark changes.
- `KitSurfaceAnimations`: the summon, dismiss and recover animations for a window's surface.

See [The app kit](../docs/kit.md#windows).
