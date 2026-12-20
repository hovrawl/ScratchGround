# ScratchGround.Web.Client

Example: a ScratchGround scene in the browser, on .NET's WebAssembly runtime. It shows text and wrapping, buttons and
swatches with hover and click, a single-line and a multi-line `TextEditor` (focus, typing, selection, caret blink,
copy and paste, wheel scrolling), styled text runs, an image, vector shapes (ellipse, path, arc) and an animation that
only runs while switched on.

This project builds only the WebAssembly app (`_framework/` and `_content/`). The scene itself is in
[ScratchGround.Web.Scenes](../ScratchGround.Web.Scenes/README.md), which the NetWasm build
([ScratchGround.Web.NetWasm](../ScratchGround.Web.NetWasm/README.md)) shares. The page and the server are
[ScratchGround.Web.Server](../ScratchGround.Web.Server/README.md)'s, the way a real app owns its own.

## Run it

Run [ScratchGround.Web.AppHost](../ScratchGround.Web.AppHost/README.md): it publishes this project and the NetWasm
build, then starts the server. Running this project on its own doesn't serve the page.

Without Aspire, from the repository root (Windows, macOS or Linux):

```
dotnet publish Apps/ScratchGround.Web.Client -c Release -o artifacts/web-client
dotnet run --project Apps/ScratchGround.Web.Server
```

Then open the address the server prints (http://localhost:5000 by default, or pass `--urls`).

| Feature | Where to look |
| --- | --- |
| Mounting a `BrowserUiCanvas` from `Main` | `Program.cs` |
| Describing UI, hover state from `UiInputEvent.ElementPath`, activation (in Scenes) | `DemoCanvas.Describe`, `OnInput`, `OnActivate` |
| Routing shared input to `TextEditor`s, Enter as a key, the browser clipboard | `DemoCanvas.HandleEditors` |
| Editor snapshots and extra draw commands added in `PresentFrame` | `DemoCanvas.PresentFrame`, `Shapes` |
| Animation only while active | `HasActiveAnimations`, `AdvanceAnimations` |

## Manual check

Checked in headless Chromium at pixel ratio 1.5 in the cloud: every item below except the IME, touch and other
browsers. Still to check by hand in a desktop browser:

1. The page loads with no console errors, and the header text above the canvas is the page's own HTML.
2. Buttons change colour on hover, show a pointer cursor, and count clicks; Reset clears the count.
3. A swatch click moves the white border, recolours the star and the "Colour" text at the bottom.
4. Clicking an editor focuses it (blue border) and blinks the caret; typing, arrows, Shift+arrows, Home/End,
   Ctrl+A, Ctrl+Z, Backspace and Delete work; Escape unfocuses.
5. Ctrl+C then Ctrl+V (Command on a Mac) copies and pastes, also to and from other apps.
6. Typing with an IME (for example Japanese) or the system emoji picker inserts the committed text.
7. The multi-line editor wraps, inserts lines on Enter, and scrolls with the wheel once its text is taller.
8. Start animation pulses the circle and spins the star; Stop holds them still (and no frames are drawn while idle).
9. Resizing the browser window reflows the text and keeps the canvas sharp, also after zooming the page.
10. On a touch screen, tapping buttons works and tapping an editor opens the on-screen keyboard.
