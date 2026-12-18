# ScratchGround.Emoter

An example app for ScratchGround.Ui. It references the library as a project, so it always builds against
the library in the same commit; your own app would use the `ScratchGround.Ui` package and the same code.

A background emoji picker. It starts hidden with a tray icon, takes over Win+. and Win+; with a low-level keyboard
hook, and opens a small picker at the mouse pointer. Type to fuzzy-search about 1,900 CLDR emoji, move with the arrow
keys, Page Up/Down or the wheel, and press Enter or click to type the emoji into the app you came from. Ctrl+Enter or
Ctrl+C copies instead. Esc or clicking elsewhere dismisses it. Recent picks come first, and a settings view (from the
tray menu) offers a theme choice and a keep-open option.

```powershell
dotnet run --project Apps\ScratchGround.Emoter
```

Starting it a second time summons the running copy instead of opening another. Quit it from the tray menu; Win+.
then goes back to the Windows emoji panel. Recents and settings are saved in
`%LOCALAPPDATA%\ScratchGround\Emoter\recents.json` and `settings.json`.

| Feature | Where to look |
| --- | --- |
| A window that starts hidden, is summoned from outside, takes focus with `Host.Activate` and `Host.EnsureTopmost`, and dismisses on `FocusLost` | `Ui/EmoterWindow.cs` |
| Summon and dismiss surface animation | `Ui/EmoterVisibility.cs` |
| A single-line `TextEditor` for search, with its own key mapping | `Ui/EmoterScene.cs` (`CreateSearchEditor`, `MapEditorKey`) |
| Describing only the visible rows of a long grid (virtualisation) and a draggable scrollbar with pointer capture | `Ui/EmojiGridViewport.cs`, `Ui/EmoterScene.cs`, `Host.CapturePointer` in `Ui/EmoterWindow.cs` |
| A spring-driven selection highlight advanced from `AdvanceAnimations` | `Ui/SelectionHighlightSpring.cs` |
| Light and dark themes, following the Windows setting | `Ui/EmoterTheme.cs`, `Windows/WindowsThemeDetector.cs` |
| App-side Win32 that the library leaves to apps: a `WH_KEYBOARD_LL` hook, a tray icon, `SendInput` text injection with a clipboard fallback, single-instance handling | `Windows/EmojiShortcutHook.cs`, `Windows/EmoterTrayIcon.cs`, `Windows/EmojiInjector.cs`, `Windows/SingleInstanceGuard.cs` |
| Native AOT-safe interop: CsWin32 without marshalling and `[UnmanagedCallersOnly]` callbacks | `NativeMethods.json`, `Windows/EmojiShortcutHook.cs` |
| Hiding emoji the installed emoji font cannot draw | `Windows/EmojiFontSupport.cs` |

The hooks, tray icon and text injection live in the app on purpose: `ScratchGround.Ui` handles the window and leaves
system-wide behaviour like this to apps.

> **Warning:** A hook running without administrator rights does not see keys pressed in an elevated (administrator)
> window, and Windows blocks `SendInput` into one. In that case the Emoter copies the emoji to the clipboard and says
> so in its footer.

More example apps: [Example apps](../../docs/examples.md#scratchgroundemoter).
