---
sessionId: session-261214-110649-uhxn
---

# Requirements

### Overview & Goals
`ScratchGround.Emoter` is a lightweight, Native AOT-compatible Windows emoji picker built on `ScratchGround.Ui` (Direct2D / DirectWrite / DirectComposition + Clay) to replace the slow built-in Windows Emoji Panel (`Win+.` / `Win+;`).

When running in the background, it intercepts the Windows emoji shortcuts via a low-level keyboard hook (`WH_KEYBOARD_LL`), opens instantaneously at the current system cursor position, displays recently used emojis, lets the user type to fuzzy-find across the full Unicode CLDR emoji catalog, and inserts the chosen emoji into the previously focused application on `Enter` or click.

### Scope
#### In Scope
- Background Windows utility (`WinExe`, `net11.0-windows`, Native AOT compatible) with a system tray icon (`Open` / `Quit`).
- Low-level keyboard hook (`WH_KEYBOARD_LL`) intercepting and swallowing `Win+.` and `Win+;` so the native Windows Emoji Panel never opens while `ScratchGround.Emoter` is running, without triggering the Start menu on `Win` release.
- Instant borderless, topmost, non-taskbar popup opening at the current system cursor position, clamped to the cursor monitor's work area (multi-monitor & mixed-DPI safe).
- Bundled offline U nicode CLDR emoji metadata (glyphs, names, keywords, categories) rendered natively via DirectWrite color fonts (`Segoe UI Emoji`) with no animations.
- Persisted recently-used (MRU) emojis shown immediately when the search box is empty.
- Real-time fuzzy search as you type, virtualized row-windowed grid scrolling, and full keyboard + mouse navigation.
- Direct Unicode text injection (`SendInput` with `KEYEVENTF_UNICODE`) into the previously focused window, with automatic clipboard fallback (`WindowsTextClipboard`) + user notice if `SendInput` is blocked (e.g. UIPI / elevated target window), plus explicit copy (`Ctrl+Enter` / `Ctrl+C`).
- Auto-dismiss on `Escape`, `FocusLost`, or re-pressing `Win+.` / `Win+;`.

#### Out of Scope (v1)
- Animations (explicitly excluded; instant show/hide and static color emoji glyphs).
- GIFs, kaomoji, clipboard history, or symbol/math tabs.
- Skin-tone modifier picker UI or custom user aliases.
- Auto-start Windows registry / Task Scheduler installer.
- Extending `ScratchGround.Ui` with general-purpose virtualization or non-UI Win32 wrappers (kept local to `ScratchGround.Emoter`).

### User Stories
- As a Windows user, I want pressing `Win+.` or `Win+;` to open `ScratchGround.Emoter` right at my cursor instead of the slow Windows Emoji Panel, so I can insert emojis with zero lag.
- As a user, I want my recently used emojis visible immediately when the picker opens, so I can pick common emojis in a single keystroke or click.
- As a user, I want to start typing immediately to fuzzy-find emojis by name or keyword and press `Enter` to insert the highlighted emoji into the app I was typing in.
- As a user, I want the picker to gracefully copy the emoji to my clipboard and tell me if an elevated/Admin target window blocks synthetic input, so I am never left wondering why nothing was typed.
- As a user, I want a system tray icon so I can see `ScratchGround.Emoter` is running and cleanly exit it when needed.

### Functional Requirements
1. **Shortcut Interception**:
   - While running, `Win+.` and `Win+;` toggle the picker (open if hidden, dismiss if visible) and are swallowed before Explorer/TextInputHost sees them.
   - Releasing the `Win` key after triggering the shortcut must not open the Windows Start menu.
2. **Placement & Visibility**:
   - Starts hidden in the background (only the system tray icon is visible).
   - On summon, captures the currently focused `HWND` (the target window) before activating the picker, positions the picker near the current system cursor (`GetCursorPos`), clamps it inside the cursor monitor's `WorkArea`, and brings the picker to the foreground with the search input focused.
   - Dismissing via `Escape`, clicking outside (`FocusLost`), or toggling the shortcut hides the picker cleanly without exiting the process.
3. **Catalog, Recents & Fuzzy Search**:
   - Ships with an offline Unicode CLDR emoji metadata table (~1,800+ standard emojis with names and search keywords).
   - Empty search query shows **Recent** emojis first (persisted across restarts in `%LOCALAPPDATA%\ScratchGround\Emoter\recents.json`, capped at e.g. 24–32 items), followed by the browsable catalog.
   - Typing filters in real time using fuzzy matching across emoji name and CLDR keywords, automatically highlighting the top match (`index 0`).
4. **Navigation & Virtualized Grid**:
   - Displays emojis in a fixed-column grid (`8` columns) using row-windowed virtualization so scrolling the full catalog remains instant.
   - Supports `Left`/`Right`/`Up`/`Down`/`PageUp`/`PageDown`, mouse hover, mouse click, and mouse wheel scrolling.
   - Footer displays the currently selected emoji's canonical name and key hints.
5. **Insertion & Fallback**:
   - `Enter` or primary click hides the picker, restores foreground focus to the previously captured target window, records the emoji in Recents, and injects the emoji's UTF-16 code units via `SendInput` (`KEYEVENTF_UNICODE`).
   - If `SendInput` returns fewer events than submitted (e.g. blocked by UIPI on an elevated target), `ScratchGround.Emoter` copies the emoji to the clipboard via `WindowsTextClipboard` and surfaces a brief non-blocking notice (or keeps the footer banner visible briefly) so the user can press `Ctrl+V`.
   - `Ctrl+Enter` (and `Ctrl+C` when the search input has no text selection) explicitly copies the selected emoji to the clipboard, records it in Recents, and dismisses.
6. **System Tray Lifecycle**:
   - Left-click on tray icon summons the picker; right-click opens a native context menu with `Open` and `Quit`.
   - `Quit` unhooks `WH_KEYBOARD_LL`, removes the tray icon, flushes recents, and exits the message loop cleanly.

### Non-Functional Requirements
- **Latency**: Summon-to-first-frame and per-keystroke filter + layout must feel instantaneous (< 16 ms), with O(visible) Clay element count (~48–56 cells).
- **Native AOT**: Must compile and publish cleanly with `<PublishAot>true</PublishAot>` (`win-x64`) with zero AOT/trimmer warnings (no reflection JSON, no COM/delegate marshaling).
- **Idle Footprint**: Zero background CPU when hidden (no polling timers, no animation loops).
- **Safety & Ownership**: Hook procedure must be minimal and fast (compare key + post message only) so Windows never evicts the hook; all native handles (`HHOOK`, tray `HWND`, `NOTIFYICONDATAW`, `HMENU`) must be deterministically released on shutdown.

# Technical Design

### Current Implementation
- **`ScratchGround.Ui`** (`net11.0-windows`, `<IsAotCompatible>true</IsAotCompatible>`) already provides:
  - `WindowsUiWindow` / `WindowsUiHost`: borderless, topmost (`topmost: true`), non-taskbar (`showInTaskbar: false`) DirectComposition window with `PresentSurface()` supporting initial hidden startup (`isVisible: false` never calls `SW_SHOW`) and runtime show/hide (`SW_SHOW` / `SW_HIDE`).
  - `WindowsTextService`: already passes `D2D1_DRAW_TEXT_OPTIONS_ENABLE_COLOR_FONT` to `ID2D1DeviceContext::DrawTextLayout`, so `Segoe UI Emoji` color glyphs render natively out of the box.
  - `TextEditor` + `WindowsTextClipboard`: reusable single-line text input and Unicode clipboard (`CF_UNICODETEXT`).
  - `WindowsUiInputEvent`: delivers `KeyDown`, `Character`, `PointerMoved`, `PointerDown`, `PointerUp`, `PointerWheel`, and `FocusLost` (`WM_KILLFOCUS`).
  - `WindowsMonitorInfo` / `WindowsUiGeometry`: signed multi-monitor physical pixel geometry (`ScreenPixelRect`, `PixelPoint`, `PixelSize`, `ToPixels`).
- **Prior art in `archive/ScratchGround`**:
  - `archive/ScratchGround/KeyboardHookHotKey.cs` demonstrates `WH_KEYBOARD_LL`, the `VK_E8` mask key to suppress Start menu activation on `Win` release, and `InjectedMarker` filtering.
  - `archive/ScratchGround/TrayIcon.cs` demonstrates `Shell_NotifyIcon` + `TrackPopupMenuEx`.
  - `archive/ScratchGround/FloatingWindows.cs` demonstrates `TryActivate(HWND)` using `SetForegroundWindow` with `AttachThreadInput` fallback.
- **Gap in `WindowsUiHost`**: `WindowsUiHost` keeps `private HWND window` private and calls `ShowWindow(window, SW_SHOW)` without `SetForegroundWindow`. Summoning from a background `WH_KEYBOARD_LL` hook requires a small `WindowsUiHost.Activate()` method so the host can reliably take foreground focus.

### Key Decisions
1. **Emoter-local Win32 boundary**: Keep `ScratchGround.Ui` changes strictly minimal — only add `WindowsUiHost.Activate()` (app-agnostic host focus). All non-UI-library Win32 interop (`WH_KEYBOARD_LL`, `SendInput`, `Shell_NotifyIcon`, `GetCursorPos`, target `HWND` capture/restore) lives inside `ScratchGround.Emoter/Windows/` with its own CsWin32 `NativeMethods.txt` and `"allowMarshaling": false` `NativeMethods.json`.
2. **AOT-safe native callbacks**: Unlike the archived experiment's managed delegates, `EmojiShortcutHook` and `EmoterTrayIcon` use static `[UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]` procedures so `ScratchGround.Emoter` publishes cleanly as `win-x64` Native AOT.
3. **App-local row-windowed virtualization**: `ScratchGround.Ui` does not need a library virtualization extension. `EmojiGridViewport` computes the visible row range `[firstRow..lastRow]` from a fixed cell size (`40×40 DIP`, `8` columns, `6` visible rows = 48 cells) and `EmoterScene` only emits those rows to `UiBuilder`, keeping Clay element count tiny and hit-testing exact.
4. **Unicode `SendInput` with UIPI clipboard fallback**: `EmojiInjector` captures `GetForegroundWindow()` before summon, hides the picker, restores focus to the target `HWND`, and submits UTF-16 `KEYBDINPUT` pairs (`KEYEVENTF_UNICODE` down + up, handling BMP, surrogate pairs, and ZWJ sequences). If `SendInput` returns `< expected` (UIPI block on elevated windows), it writes to `WindowsTextClipboard` and reports `EmojiInsertOutcome.CopiedFallback` so the UI informs the user.
5. **Offline AOT-safe CLDR metadata**: Bundle a compact UTF-8 embedded resource (e.g. tab-delimited `glyph\tname\tkeywords\tcategory` generated from Unicode CLDR annotations) parsed once at startup into `EmojiEntry[]` — ~250–450 KB, zero images/fonts, zero reflection, instant load.

### Proposed Changes
- **Minimal `ScratchGround.Ui` addition**:
  - `ScratchGround.Ui/Windows/WindowsUiHost.cs`: add `public bool Activate()` which calls `SetForegroundWindow(window)` and, if foreground is still owned by another thread, briefly attaches via `AttachThreadInput` + `SetForegroundWindow` (matching `archive/ScratchGround/FloatingWindows.cs`).
  - `ScratchGround.Ui/NativeMethods.txt`: add `SetForegroundWindow`, `AttachThreadInput`, `GetWindowThreadProcessId`, `GetCurrentThreadId`.
- **New `ScratchGround.Emoter` project**:
  - **Catalog & Search**: `EmojiCatalog` loads the embedded CLDR table; `EmojiFuzzyMatcher` scores queries with zero-LINQ tight loops (exact prefix > word prefix > fuzzy subsequence > keyword match + recency tie-break).
  - **Persistence**: `RecentEmojiStore` reads/writes `%LOCALAPPDATA%\ScratchGround\Emoter\recents.json` via source-generated `EmoterJsonContext`.
  - **Win32 layer**: `EmojiShortcutHook` intercepts `Win+.` / `Win+;` and posts a `WM_APP` message to its hidden window on the UI thread; `EmoterTrayIcon` manages the tray icon and context menu; `CursorPlacement` anchors near `GetCursorPos` and clamps to `WorkArea`; `EmojiInjector` manages target `HWND` capture/restore and `SendInput` + clipboard fallback.
  - **UI layer**: `EmoterWindow` (derived from `WindowsUiWindow`, `HasSurfacePresentation => true`, starting hidden) coordinates summon/dismiss/injection and delegates layout/input to `EmoterScene` + `EmojiGridViewport`.

### Data Models / Contracts
```csharp
internal sealed record EmojiEntry(
    string Glyph,
    string Name,
    string[] Keywords,
    string Category);

internal readonly record struct EmojiMatch(
    EmojiEntry Entry,
    int Score,
    bool IsRecent);

internal enum EmojiInsertOutcome
{
    Injected,
    CopiedFallback,
    Failed
}

internal readonly record struct GridWindow(
    int FirstRow,
    int VisibleRows,
    int TotalRows,
    int StartIndex,
    int EndExclusive,
    float ThumbOffsetFraction,
    float ThumbHeightFraction);

internal static class CursorPlacement
{
    public static ScreenPixelRect AnchorNearCursor(
        PixelPoint cursor,
        ScreenPixelRect workArea,
        PixelSize popupSize,
        int offsetPixels = 12);
}

internal static class EmojiInjector
{
    public static nint CaptureForegroundWindow();
    public static EmojiInsertOutcome TryInsert(
        nint targetWindow,
        string emoji,
        ITextClipboard fallbackClipboard);
}
```

### File Structure
```text
ScratchGround.slnx                             (modified: add ScratchGround.Emoter)
publish.ps1                                    (modified: add Emoter AOT publish target)
ScratchGround.Ui/
├── NativeMethods.txt                          (modified: add SetForegroundWindow, AttachThreadInput, GetWindowThreadProcessId, GetCurrentThreadId)
└── Windows/
    └── WindowsUiHost.cs                       (modified: add public bool Activate())
ScratchGround.Emoter/
├── ScratchGround.Emoter.csproj                (new: net11.0-windows, WinExe, PublishAot=true, CsWin32)
├── app.manifest                               (new: PerMonitorV2 DPI manifest)
├── NativeMethods.json                         (new: allowMarshaling=false)
├── NativeMethods.txt                          (new: WH_KEYBOARD_LL, SendInput, Shell_NotifyIcon, GetCursorPos, menu & focus APIs)
├── Program.cs                                 (new: [STAThread] entry point)
├── Data/
│   ├── cldr-emojis.tsv                        (new: embedded compact CLDR emoji metadata)
│   ├── EmojiEntry.cs                          (new)
│   └── EmojiCatalog.cs                        (new)
├── Search/
│   └── EmojiFuzzyMatcher.cs                   (new)
├── Storage/
│   └── RecentEmojiStore.cs                    (new: source-gen JSON MRU store)
├── Windows/
│   ├── ChordState.cs                          (new: pure testable Win+. / Win+; state tracker)
│   ├── EmojiShortcutHook.cs                   (new: [UnmanagedCallersOnly] WH_KEYBOARD_LL + VK_E8 mask)
│   ├── EmoterTrayIcon.cs                      (new: [UnmanagedCallersOnly] Shell_NotifyIcon + context menu)
│   ├── CursorPlacement.cs                     (new: signed multi-monitor work-area clamping)
│   └── EmojiInjector.cs                       (new: foreground restore + SendInput KEYEVENTF_UNICODE + clipboard fallback)
└── Ui/
    ├── EmojiGridViewport.cs                   (new: row-windowed virtualization & scrollbar math)
    ├── EmoterScene.cs                         (new: immediate-mode Clay UI, search TextEditor, keyboard/mouse handling)
    └── EmoterWindow.cs                        (new: WindowsUiWindow coordinator)
ScratchGround.Tests/Emoter/
├── EmojiCatalogAndSearchTests.cs              (new)
├── RecentEmojiStoreTests.cs                   (new)
├── CursorPlacementAndChordTests.cs            (new)
├── EmojiInjectorSequenceTests.cs              (new)
└── EmoterSceneAndViewportTests.cs             (new)
```

### Architecture Diagram
```mermaid
graph LR
  Hook[EmojiShortcutHook WH_KEYBOARD_LL] -->|WM_APP summon| Window[EmoterWindow]
  Tray[EmoterTrayIcon] -->|Open / Quit| Window
  Window --> Placement[CursorPlacement]
  Window --> Scene[EmoterScene + EmojiGridViewport]
  Scene --> Matcher[EmojiFuzzyMatcher + EmojiCatalog]
  Scene --> Recents[RecentEmojiStore]
  Scene -->|OnInsert / OnCopy| Window
  Window -->|Hide + Restore + SendInput| Injector[EmojiInjector]
  Injector -->|UIPI fallback| Clipboard[WindowsTextClipboard]
  Window --> Host[ScratchGround.Ui WindowsUiHost]
```

### Risks
- **Hook eviction if callback blocks**: Windows silently removes a `WH_KEYBOARD_LL` hook if `HookProc` takes longer than `LowLevelHooksTimeout` (~300 ms). Mitigation: `HookProc` only inspects `KBDLLHOOKSTRUCT`, updates `ChordState`, optionally posts `WM_APP`, and returns immediately; all UI/placement/injection work runs on the UI thread message loop.
- **Start Menu opening on `Win` key release**: Swallowing `.` / `;` while `LWin`/`RWin` is held causes Explorer to think `Win` was pressed alone and open the Start menu on key-up. Mitigation: inject the harmless unassigned `VK_E8` mask key with `InjectedMarker` (proven in `archive/ScratchGround/KeyboardHookHotKey.cs`), and ignore our own `InjectedMarker` in `HookProc`.
- **Foreground focus race on injection**: Calling `SendInput` before the target window finishes regaining focus after `SW_HIDE` can drop keystrokes. Mitigation: hide the picker (`PresentSurface` -> `SW_HIDE`), explicitly call `SetForegroundWindow(targetHwnd)` (verifying `GetForegroundWindow() == targetHwnd` with a short bounded retry/yield if needed), and only then emit `SendInput`.
- **UIPI / elevated target windows**: Non-elevated `WH_KEYBOARD_LL` does not see keystrokes directed at an elevated (Admin) foreground window, and `SendInput` into an elevated window is blocked by Windows UIPI (`sent == 0`). Mitigation: detect `sent < expected` and automatically copy to clipboard + notify the user; document the non-elevated hook limitation honestly.
- **Multi-codepoint / ZWJ emojis in `SendInput`**: Complex emojis (e.g. `👨‍👩‍👧‍👦`, `🇺🇸`) span multiple UTF-16 `char` code units (surrogate pairs + `U+200D`). Mitigation: iterate every `char` in `string` emitting paired `KEYEVENTF_UNICODE` down + up `INPUT` entries in a single atomic `SendInput` batch.

# Testing

### Validation Approach
- **Automated unit tests** (`dotnet test ScratchGround.slnx`) for all pure logic: CLDR catalog parsing, fuzzy search ranking, MRU recents persistence, `Win+.`/`Win+;` chord state machine, UTF-16 `SendInput` buffer construction, signed multi-monitor cursor placement, virtualized row windowing, and `EmoterScene` input/navigation state.
- **Build & Native AOT verification**: `dotnet build ScratchGround.slnx` (0 warnings/errors) and `.\publish.ps1 Emoter` producing a clean `win-x64` Native AOT executable with 0 AOT/trimmer warnings.
- **Interactive Windows desktop checklist** (executed by the user in a desktop session, since GUI processes cannot be hosted by non-interactive command runners).

### Key Scenarios
1. **Catalog & Fuzzy Search**:
   - Loading embedded CLDR catalog yields >1,500 valid non-empty emoji entries.
   - Exact name match (`fire`), prefix match (`smi`), subsequence match (`tmb` -> thumbs up), and CLDR keyword match rank in deterministic order; recent items boost appropriately.
2. **Recents Persistence**:
   - Recording an emoji moves it to index 0, deduplicates prior occurrences, enforces max capacity, persists to JSON, and reloads cleanly.
3. **Shortcut Chord Tracking (`ChordState`)**:
   - `LWin`/ `RWin` + `.` (`VK_OEM_PERIOD`) and `Win` + `;` (`VK_OEM_1`) trigger swallow + summon; auto-repeat keydown while held is swallowed without double-toggling; injected `InjectedMarker` events pass through untouched; unrelated `Win` chords (e.g. `Win+E`, `Win+V`) pass through untouched.
4. **Cursor Placement (`CursorPlacement`)**:
   - Anchors near cursor on primary monitor, negative-coordinate secondary monitors, and mixed-DPI displays; flips/clamps within `WorkArea` when cursor is near bottom-right or top-left edges.
5. **Virtualized Grid & Scene Navigation**:
   - `EmojiGridViewport` emits only `VisibleRows` rows regardless of catalog size, keeps selection visible on `Down`/`Up`/`PageDown`/`PageUp`, clamps wheel scroll, and computes valid scrollbar fractions.
   - `EmoterScene` resets query/selection on summon, updates matches on `Character`/`Backspace`, emits insert on `Enter`/click, copy on `Ctrl+Enter`/`Ctrl+C`, and dismiss on `Escape`.
6. **UTF-16 Injection Sequence**:
   - Single-char BMP symbols (`☀`), surrogate-pair emojis (`🔥`), and ZWJ/flag sequences (`👨‍💻`, `🇬🇧`) produce the exact paired `KEYEVENTF_UNICODE` keydown/keyup `INPUT` array.

### Edge Cases
- Corrupt or missing `recents.json` falls back to an empty list without throwing.
- Empty search results render a clean `"No matching emojis"` empty state and ignore `Enter` without crashing.
- Target window closed before insertion (`IsWindow` false or `SendInput` returns `0` under UIPI) triggers clipboard fallback and surfaces a user-visible notice instead of silently failing.
- Rapid `Win+.` press/release does not open the Start menu or the native Windows Emoji Panel.
- `FocusLost` while hidden or during controlled hide-before-inject does not cause re-entrant state corruption.

### Test Changes
- Add `ScratchGround.Tests/Emoter/`:
  - `EmojiCatalogAndSearchTests.cs`
  - `RecentEmojiStoreTests.cs`
  - `CursorPlacementAndChordTests.cs`
  - `EmojiInjectorSequenceTests.cs`
  - `EmoterSceneAndViewportTests.cs`
- Manual Windows desktop checklist (documented in `PLAN.md`):
  - Launch `Publish\ScratchGround.Emoter\ScratchGround.Emoter.exe` (and `dotnet run --project ScratchGround.Emoter`): verify tray icon appears and window starts hidden.
  - Press `Win+.` and `Win+;` from Notepad, browser, and VS Code/Rider: verify native Windows Emoji Panel does NOT open, Start menu does NOT open on `Win` release, and Emoter opens at the cursor (including near screen edges and on secondary monitors).
  - Type to fuzzy-find, navigate with arrow keys and mouse wheel, press `Enter` (and click) to insert BMP, surrogate-pair, and ZWJ emojis; confirm Recents persist across restarts.
  - Test `Ctrl+Enter` / `Ctrl+C` explicit copy, `Escape` / click-outside dismiss, and inserting into an elevated Admin terminal to verify UIPI clipboard fallback + notice.
  - Right-click tray icon -> `Quit` and verify `Win+.` immediately reverts to Windows' native picker cleanly.

# Delivery Steps

### ✓ Step 1: Scaffold ScratchGround.Emoter, CLDR catalog, fuzzy search & recents store
`ScratchGround.Emoter` compiles in `ScratchGround.slnx` with an embedded CLDR emoji catalog, fuzzy search engine, MRU recents store, and passing unit tests.

- Create `ScratchGround.Emoter/ScratchGround.Emoter.csproj` (`net11.0-windows`, `OutputType=WinExe`, `PublishAot=true`, `InternalsVisibleTo("ScratchGround.Tests")`, referencing `ScratchGround.Ui` and `Microsoft.Windows.CsWin32`) and register it in `ScratchGround.slnx`.
- Add `ScratchGround.Emoter/app.manifest` (PerMonitorV2 DPI awareness, matching `ScratchGround.Dock/app.manifest`).
- Add a compact bundled Unicode CLDR emoji metadata table (`ScratchGround.Emoter/Data/EmojiCatalogData.cs` or embedded compact delimited resource parsed with zero reflection) containing emoji glyphs, short names, CLDR keywords, and categories, exposed via `EmojiCatalog`.
- Implement `ScratchGround.Emoter/Search/EmojiFuzzyMatcher.cs` with deterministic scoring (exact shortcode/name prefix > word-boundary prefix > subsequence fuzzy match > keyword match, with recency boost and tie-breaking).
- Implement `ScratchGround.Emoter/Storage/RecentEmojiStore.cs` persisting MRU emoji glyphs in `%LOCALAPPDATA%\ScratchGround\Emoter\recents.json` using AOT-safe `System.Text.Json` source generation (`EmoterJsonContext`), with graceful fallback on missing/corrupt files.
- Add unit tests in `ScratchGround.Tests/Emoter/` covering catalog loading, fuzzy ranking/matching, and recents persistence/deduplication/cap.

### * Step 2: Implement Emoter-local Win32 hook, tray icon, placement & Unicode injection
Low-level `Win+.` / `Win+;` interception, system tray lifecycle, cursor-anchored placement, foreground-window restore, and `SendInput` Unicode insertion with UIPI fallback are implemented and tested.

- Add one minimal, app-agnostic `WindowsUiHost.Activate()` method in `ScratchGround.Ui/Windows/WindowsUiHost.cs` (and `SetForegroundWindow`/`AttachThreadInput`/`GetWindowThreadProcessId`/`GetCurrentThreadId` in `ScratchGround.Ui/NativeMethods.txt`) so a hidden host can reliably take foreground focus when summoned from a background hook.
- Add `ScratchGround.Emoter/NativeMethods.txt` and `ScratchGround.Emoter/NativeMethods.json` (`"allowMarshaling": false`) for Emoter-local Win32 APIs (`SetWindowsHookEx`, `UnhookWindowsHookEx`, `CallNextHookEx`, `SendInput`, `Shell_NotifyIcon`, `TrackPopupMenuEx`, `CreatePopupMenu`, `AppendMenu`, `DestroyMenu`, `GetCursorPos`, `GetForegroundWindow`, `SetForegroundWindow`, `AttachThreadInput`, `GetWindowThreadProcessId`, `GetCurrentThreadId`).
- Implement `ScratchGround.Emoter/Windows/EmojiShortcutHook.cs` using `[UnmanagedCallersOnly]` `WH_KEYBOARD_LL` to intercept `Win+.` (`VK_OEM_PERIOD`) and `Win+;` (`VK_OEM_1`), swallow them so Windows' native picker never opens, inject the `VK_E8` mask key with `InjectedMarker` so releasing `Win` never opens the Start menu, and post a UI-thread trigger message.
- Implement `ScratchGround.Emoter/Windows/EmoterTrayIcon.cs` (`Shell_NotifyIcon` + right-click `Open` / `Quit` menu and left-click summon) using `[UnmanagedCallersOnly]` hidden message window.
- Implement `ScratchGround.Emoter/Windows/EmojiInjector.cs` (captures target `HWND` before summon, restores foreground after hide, sends UTF-16 code units via `SendInput` `KEYEVENTF_UNICODE`, detects UIPI/partial failure `sent < expected`, and falls back to `WindowsTextClipboard.TryWriteText`).
- Implement `ScratchGround.Emoter/Windows/CursorPlacement.cs` computing signed physical-pixel popup bounds anchored near `GetCursorPos()` and clamped inside `WindowsMonitorInfo.WorkArea` across multi-monitor/mixed-DPI setups.
- Add pure-logic unit tests in `ScratchGround.Tests/Emoter/` for chord state tracking, UTF-16 `INPUT` sequence building (BMP, surrogate pairs, ZWJ sequences), and cursor-anchored multi-monitor work-area clamping.

### ✓ Step 3: Build virtualized immediate-mode picker UI (EmoterScene & EmoterWindow)
The borderless immediate-mode emoji picker UI renders Recents and a virtualized row-windowed emoji grid with full keyboard and mouse interaction.

- Implement `ScratchGround.Emoter/Ui/EmojiGridViewport.cs` encapsulating fixed-column (`8` cols) row virtualization: maps total item count, visible row count, scroll row offset, and active selection index to the exact visible slice `[firstRow..lastRow]` and proportional scrollbar geometry.
- Implement `ScratchGround.Emoter/Ui/EmoterScene.cs` composing the compact picker (`360×340 DIP`, dark neutral surface, crisp 1px border, no animations):
  - Single-line `TextEditor` search input (auto-focused on summon) with placeholder text and clear-on-summon behavior.
  - Section header (`Recent` when query is empty and recents exist, or `Results (N)` / `All Emojis`).
  - Virtualized row-windowed grid emitting only visible rows (~48–56 `Segoe UI Emoji` cells) with hover/selection highlight and a right-edge scrollbar indicator.
  - Compact footer showing the selected emoji's name + shortcut hints (or transient UIPI clipboard-fallback notice).
- Wire full keyboard and pointer interaction in `EmoterScene`: typing filters immediately, `Left`/`Right`/`Up`/`Down`/`PageUp`/`PageDown` move selection and auto-scroll, `Enter` or primary click inserts, `Ctrl+Enter` / `Ctrl+C` copies to clipboard, `Escape` dismisses, and mouse wheel scrolls rows.
- Implement `ScratchGround.Emoter/Ui/EmoterWindow.cs` (subclassing `WindowsUiWindow` with `topmost: true`, `showInTaskbar: false`, `HasSurfacePresentation => true`) starting hidden, wiring `EmojiShortcutHook`, `EmoterTrayIcon`, `EmojiInjector`, `CursorPlacement`, `FocusLost` auto-dismiss, and clean shutdown disposal.
- Add `ScratchGround.Emoter/Program.cs` (`[STAThread]` entry point constructing, running, and disposing `EmoterWindow`).
- Add unit tests in `ScratchGround.Tests/Emoter/` for `EmojiGridViewport` scrolling/clamping and `EmoterScene` keyboard navigation, filtering, selection, and dismiss/insert commands.

### ✓ Step 4: Finalize lifecycle edge cases, Native AOT publish & handoff docs
The complete app builds cleanly with Native AOT, all automated tests pass, and repo handoff docs reflect the new app and desktop validation checklist.

- Wire end-to-end summon/dismiss/insert lifecycle edge cases in `EmoterWindow` (suppressing re-entrant `FocusLost` during summon/injection, resetting search query and scroll position on summon, recording recents on successful insert or copy, and showing a brief clipboard-copied status when UIPI blocks `SendInput`).
- Add `Emoter` support to `publish.ps1` alongside `Consumer` and `Dock` for `win-x64` Native AOT publishing.
- Run `dotnet build ScratchGround.slnx`, `dotnet test ScratchGround.slnx`, and `.\publish.ps1 Emoter` to verify zero warnings/errors, zero AOT/trimmer warnings, and passing tests.
- Update `PLAN.md` and `README.md` with the `ScratchGround.Emoter` checkpoint summary, file ownership, known limits (UIPI elevated-target fallback, no skin-tone picker or animations in v1), and interactive Windows desktop validation checklist.