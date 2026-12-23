# ScratchGround.Dock

> A frozen copy kept for the library's tests and benchmarks. The living app is in [ScratchGround.Apps](https://github.com/hovrawl/ScratchGround.Apps); change this copy only when a library change needs it.

An example app for ScratchGround.Ui. It references the library as a project, so it always builds against
the library in the same commit; your own app would use the `ScratchGround.Ui` package and the same code.

A floating "layout lab" panel. Press Ctrl+Alt+Space anywhere in Windows to summon it on the monitor under the mouse,
and again (or Esc) to dismiss it. Inside, you add and remove up to six tiles in a three-column grid, select them, edit
each tile's multi-line text (Latin, Japanese, Arabic, Greek, Cyrillic and emoji samples), and flip layout options with
single keys to watch the layout reflow and animate. It is the smallest app that uses most of the library at once, so
start here.

```powershell
dotnet run --project Apps\ScratchGround.Dock
```

Keys (shown at the bottom of the panel): Tab moves between controls, arrows enter and move between tiles, Space or
Enter selects, and `W` width, `O` order, `P` spacing, `B` borders, `A` animation on/off, `T` snap animations, `L`
details, `R` wrapping, `G` sizing. Esc leaves an editor first, then dismisses the panel.

| Feature | Where to look |
| --- | --- |
| A `WindowsUiWindow` subclass with the minimum overrides, started from an STA `Main` | `Program.cs`, `DockWindow.cs` |
| Global hotkey registered in `OnStarted` and handled in `OnGlobalHotKeyPressed` | `DockWindow.cs` |
| Placing the window on the monitor under the cursor (`WindowsUiHost.CursorMonitor`, `WindowsUiGeometry`) and moving it on summon with `Host.SetBounds` | `DockWindow.cs` |
| Presentation padding (room for the surface to scale and move) and hiding from the taskbar | `DockWindow.CreateHostOptions` |
| Describing the UI each frame with `UiBuilder`: Fit, Grow and Fixed sizes, wrapped labels, interactions | `DockScene.Describe` |
| App-owned focus, hover and press state, keyboard navigation across controls and tiles | `DockScene.HandleInput`, `DockScene.HandleKeyDown` |
| Routing pointer, wheel, keyboard and caret-blink input to several `TextEditor`s, with clipboard and focus | `DockEditing.cs` |
| Putting editor snapshots into the presented frame after animation | `DockEditing.UpdateFrame` |
| Item add/remove with `ScalarTransition`, reflow with `BoundsTransition`, press and selection with `ScalarKeyframeCurve`, applied with `ElementPresentation.MapSubtreeToBounds` | `DockMotion.cs` |
| Summon and dismiss on the composition surface with `WindowsUiSurfaceAnimation` and `WindowsUiSurfacePresentation` | `DockVisibility.cs`, plus the `PresentSurface`, `RequestSurfaceAnimation` and `CompleteSurfaceAnimation` overrides in `DockWindow.cs` |

See [Text and editing](../../docs/ui/text-and-editing.md), [Animation and presentation](../../docs/ui/animation-and-presentation.md) and
[The Windows host](../../docs/ui/windows-host.md).

More example apps: [Example apps](../../docs/examples.md#scratchgrounddock).
