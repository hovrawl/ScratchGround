---
sessionId: session-261206-085003-3vlh
---

# Requirements

### Overview & Goals

Build a Windows .NET browser UI (`ScratchGround.Browser`) powered by `ScratchGround.Ui` and the pure-.NET `Starling.Engine` browser engine (`voltern-org/starling`).

The first runnable checkpoint delivers both:
1. A **standalone chromeless minimal session** (`--mode=minimal`) for an always-available, isolated single-tab web utility with no tab chrome.
2. A **multi-tab browser session** (`--mode=browser`) centered on a collapsible **vertical tab rail**, explicit **tab hibernation** and **tab pausing**, and a **command palette** for reaching actions without cluttering the window with toolbars.

### Scope

#### In Scope (Checkpoint 1)
- New `ScratchGround.Browser` WinExe project in `ScratchGround.slnx` consuming `ScratchGround.Ui` and `Starling.Engine`.
- Two CLI-selectable session modes in one executable (`--mode=browser` and `--mode=minimal --url=...`), giving process-level isolation between the minimal utility and the tabbed browser.
- Live web page rendering from `Starling.Engine.PageSession` CPU frames (`RenderAsync`) displayed through `ScratchGround.Ui`'s `ElementImage` / `PixelImage`, with pointer, wheel, keyboard, focus, resize, and DPI forwarding.
- Collapsible vertical tab rail on the left edge: collapses to a compact icon rail, auto-expands as an overlay on mouse-over (no page reflow), and expands/collapses as a pinned sidebar on click (resizes viewport cleanly).
- Four-state tab lifecycle:
  - **Active**: visible tab; runs `AdvanceAsync` and `RenderAsync` when dirty.
  - **Background Live**: hidden tab; continues throttled `AdvanceAsync` so web apps do not break when unfocused, while skipping `RenderAsync` and pixel conversion until visible again.
  - **Paused** (bespoke command-palette action): freezes both `AdvanceAsync` and `RenderAsync` while retaining DOM/JS state in memory for instant resume.
  - **Hibernated** (tab rail button & command-palette action): snapshots URL, title, scroll offset, and history summary, disposes `PageSession` to free memory, and reloads + restores scroll on wake.
- Command palette overlay (`Ctrl+P` / `Ctrl+K`) backed by `ScratchGround.TextEditor` for URL navigation, history (Back/Forward/Reload), tab switching/creation/closing, Pause/Resume, Hibernate/Wake, and Rail Pin toggle.
- Pure-logic xUnit test coverage in `ScratchGround.Tests` for pixel conversion, worker lifecycle, rail state machine, command palette filtering, viewport coordinate mapping, and hibernation transitions.

#### Out of Scope (Deferred)
- Pinned tabs (explicitly deferred past Checkpoint 1).
- Bookmarks, downloads manager, DevTools/console UI, extensions, persistent disk profiles/cookies across restarts.
- Multi-window hosting inside a single process (defer until/if `ScratchGround.Ui` adds multi-window message-pump support).
- Changes to `ScratchGround.Ui` that introduce browser-specific widgets or domain policy.

### User Stories

- **As a user running a bespoke always-available web tool**, I want to launch a minimal single-tab session with no tab rail or toolbar so that it stays clean, focused, and isolated from my main browser session.
- **As a browser user**, I want a vertical tab list that collapses down to a narrow icon rail and expands either on mouse-over (without janking the page layout) or by clicking to pin it open so that I maximize reading space while keeping tabs one glance away.
- **As a browser user with many tabs open**, I want background tabs to keep their web apps alive without wasting CPU painting hidden frames, a command-palette action to pause a tab in memory, and a hibernate action to discard its engine memory and restore it when I return.
- **As a keyboard-first user**, I want a command palette to navigate to URLs, switch tabs, pause/hibernate tabs, and run browser commands without needing a heavy traditional toolbar.

### Functional Requirements

1. **Session Modes & Isolation**
   - `--mode=browser` (default) launches the multi-tab browser with a compact draggable title/window-control bar, vertical tab rail, web viewport, and command palette.
   - `--mode=minimal --url=<url>` launches a chromeless single-tab window (no tab rail, no toolbar) that renders the page edge-to-edge and exposes navigation/reload/close/pause via the command palette shortcut.
   - Each invocation is an independent process with its own `Starling.Engine` state and cookies.

2. **Vertical Tab Rail**
   - Default collapsed width (~44 DIPs): displays one compact icon/monogram badge per tab, active highlight, paused/hibernated visual state indicator, `+` new tab button, and expand/pin toggle.
   - **Mouse-over auto-expand**: moving the pointer over the collapsed rail expands it (~240 DIPs) as a floating overlay over the left side of the web viewport; moving the pointer away (after a brief grace delay) collapses it back without triggering a viewport resize.
   - **Click to expand/collapse (pin)**: clicking the rail toggle pins the expanded rail in layout, shrinking the web viewport and issuing one settled `ResizeAsync` to Starling; clicking again collapses and restores full viewport width.

3. **Tab Lifecycle: Background Live, Pause, and Hibernate**
   - Switching away from a tab transitions it to `BackgroundLive`: its worker continues calling `AdvanceAsync` on a throttled cadence (~250–500 ms) but skips `RenderAsync` and pixel conversion.
   - Invoking **Pause Tab** from the command palette transitions a tab to `Paused`: stops `AdvanceAsync` and `RenderAsync` while keeping `PageSession` alive; **Resume Tab** restores it immediately.
   - Invoking **Hibernate Tab** (from the expanded tab row button or command palette) captures `Url`, `Title`, `ScrollX`, `ScrollY`, and history metadata (retaining the last `PixelImage` if available as a dimmed preview), disposes `PageSession`, and marks the tab `Hibernated`.
   - Selecting a `Hibernated` tab (or running **Wake Tab**) creates a new `PageSession`, navigates to the saved URL, and calls `ScrollToAsync(ScrollX, ScrollY)` after load completes.

4. **Command Palette**
   - Opens with `Ctrl+P` or `Ctrl+K` (and `Ctrl+L` pre-focused for URL entry); closes on `Escape` or clicking outside.
   - Filters registered commands and open tabs in real time; if the input looks like a URL (or starts with `http://`, `https://`, `file://`, `about:`, or a domain-like token), offers an immediate **Go to `<url>`** top action.
   - Supports `Up`/`Down` selection and `Enter` execution; in minimal mode, hides multi-tab-only commands.

5. **Web Viewport & Input**
   - Displays the active tab's latest `PixelImage` fitted to the viewport bounds at the window's DPI (`SetDeviceScaleAsync(dpi / 96.0)`).
   - Translates viewport-relative pointer moves, down/up/click, wheel scroll (`ScrollAsync`), and keyboard/character input (`TypeTextAsync`, `PressKeyAsync`) into `PageSession` commands when the command palette is closed.

### Non-Functional Requirements

- **UI-thread discipline**: All `Starling.Engine.PageSession` async work and RGBA→BGRA pixel conversion run off the Win32 UI thread; `WindowsUiWindow` never blocks on network, JS, or CPU rasterization.
- **No busy loop**: `HasActiveAnimations` only stays true while a tab is actively advancing/loading or a UI transition (rail animation, palette fade/slide) is running; when all tabs are paused/hibernated and UI transitions are settled, the host timer stops.
- **Library cleanliness**: `ScratchGround.Ui` remains app-agnostic; only general-purpose host capabilities (e.g., additional `WindowsUiKey` values if needed) are touched in `ScratchGround.Ui`.
- **Platform**: Windows x64, `net11.0-windows`, CsWin32 + Direct2D/DirectWrite/DirectComposition + Clay.

# Technical Design

### Current Implementation

- **`ScratchGround.Ui`** (`net11.0-windows`) provides `WindowsUiWindow` (`ScratchGround.Ui/Windows/WindowsUiWindow.cs`), `WindowsUiHost` (`WindowsUiHost.cs`), `UiBuilder` (`Authoring/Elements.cs`), `ClayLayoutAdapter` (`Layout/ClayLayoutAdapter.cs`), `ElementPresentation` (`Presentation/ElementPresentation.cs`), `ScalarTransition` (`Animation/ScalarTransition.cs`), `TextEditor` (`Text/TextEditor.cs`), and `PixelImage` / `ElementImage` (`Rendering/PixelImage.cs`).
- `WindowsUiHost` owns a single blocking Win32 message loop and DirectComposition surface; `ClayLayoutAdapter` uses process-global native state. Existing apps (`ScratchGround.Dock/DockWindow.cs`, `ScratchGround.Visualiser/VisualiserWindow.cs`, `Scratch.Library/LibraryWindow.cs`) keep `WindowsUiWindow` thin, put state and `Describe`/`HandleInput`/`PresentFrame` in a testable scene class, and poll background worker snapshots inside `AdvanceAnimations`.
- **`Starling.Engine`** (`0.1` preview, `.NET 11`) exposes `PageSession` (`NavigateAsync`, `BackAsync`, `ForwardAsync`, `ReloadAsync`, `GetStateAsync`, `ResizeAsync`, `SetDeviceScaleAsync`, `ScrollToAsync`, `ScrollAsync`, `MoveAsync`, `ClickAsync`, `MouseDownAsync`, `MouseUpAsync`, `TypeTextAsync`, `PressKeyAsync`, `AdvanceAsync`, `NeedsRenderAsync`, `RenderAsync`, `DisposeAsync`). `PageSession` serializes calls internally, has no background loop, and renders top-down RGBA CPU frames (`frame.Width * 4` stride).

### Key Decisions

1. **Per-Tab Async Worker + Skip-Render When Hidden**
   - Each live tab owns a dedicated single-writer async command queue (`TabWorker`) driving its `PageSession` off the UI thread and publishing immutable `TabRenderSnapshot` objects (including premultiplied BGRA `PixelImage`).
   - Background live tabs continue ticking `AdvanceAsync` on a throttled interval (~250–500 ms) so web apps do not break when unfocused, but skip `RenderAsync` and RGBA→BGRA conversion until visible. Slow pages in one tab cannot stall other tabs or the UI thread.
2. **Explicit 4-State Tab Lifecycle Separating Pause from Hibernate**
   - `Active`, `BackgroundLive`, `Paused`, and `Hibernated` are distinct states. **Pause** is a bespoke command-palette action that stops `AdvanceAsync` while keeping DOM/JS in memory; **Hibernate** snapshots `PageState` (`Url`, `Title`, `ScrollX`, `ScrollY`, `History`) and calls `DisposeAsync()` on `PageSession` to reclaim memory, reloading and restoring scroll on wake.
3. **Hover-Overlay, Click-Pins Vertical Rail**
   - Hovering over the collapsed rail expands it as an app-composited overlay in `PresentFrame`, preventing `PageSession.ResizeAsync` reflow jitter during casual hover. Clicking the expand/pin toggle commits `PinnedExpanded` in resting layout and issues one settled `ResizeAsync` for the updated viewport width.
4. **Single Executable with CLI Modes (`--mode=browser` / `--mode=minimal`)**
   - One `ScratchGround.Browser` WinExe project supports both modes. Launching separate processes gives true OS/memory/cookie isolation between the always-available minimal session and the tabbed browser session while staying aligned with `WindowsUiHost`'s single-pump design.
5. **Testable Engine Seam (`IBrowserPageSession`)**
   - Wrap `Starling.Engine.PageSession` behind `IBrowserPageSession` so worker queuing, skip-render-when-hidden, hibernation/wake, rail geometry, and command palette flows are fully unit-tested in `ScratchGround.Tests` without live network dependencies.

### Proposed Changes

- **Host & Scene Separation**: Follow `VisualiserWindow` / `VisualiserScene`. `BrowserWindow` owns `WindowsUiHost` bounds/drag/maximize/close and resource disposal; `BrowserScene` owns session mode, `TabRailState`, `CommandPaletteState`, `TabController` list, focus routing (palette vs. web viewport), and `Describe` / `PresentFrame`.
- **Pixel Conversion Pipeline**: Convert Starling's straight RGBA (`R,G,B,A`) frames to `ScratchGround.PixelImage`'s premultiplied BGRA (`B*A/255, G*A/255, R*A/255, A`) on the tab's worker thread. Only publish a new `PixelImage` when `NeedsRenderAsync()` is true (or on first frame after switching back to a tab).
- **UI Polling & Animation Cadence**: `BrowserWindow.HasActiveAnimations` returns `true` when any UI transition is active (rail expand/collapse) or any tab is `Active` / `BackgroundLive` / `Loading`. `AdvanceAnimations` polls latest-wins snapshots from `TabWorker`s on the UI thread without locks blocking the message pump.
- **Input Routing**:
  - Global window shortcuts (`Ctrl+P`, `Ctrl+K`, `Ctrl+L`, `Ctrl+T`, `Ctrl+W`, `Ctrl+R`, `Alt+Left`, `Alt+Right`) are intercepted in `BrowserScene.HandleInput`.
  - When the command palette is open, all key/character input routes to its `TextEditor` and list navigation.
  - When closed, pointer/wheel/key events within the viewport bounds are converted to viewport-local CSS pixels (`(clientPx - viewportOriginPx) / scale`) and enqueued to the active tab's `TabWorker`.
- **Minor `ScratchGround.Ui` Addition**: Inspect `WindowsUiKey` (`ScratchGround.Ui/Windows/WindowsUiInput.cs`) and `WindowsUiHost.cs` and add `K`, `F`, `PageUp`, `PageDown` (if absent) so `Ctrl+K` and page-scroll keys work cleanly without browser-specific code in `ScratchGround.Ui`.

### Data Models / Contracts

```csharp
public enum BrowserSessionMode { Browser, Minimal }

public sealed record BrowserLaunchOptions(
    BrowserSessionMode Mode,
    string? InitialUrl,
    float WidthDips = 1280,
    float HeightDips = 800);

public enum TabLifecycleState { Active, BackgroundLive, Paused, Hibernated }

public sealed record TabHibernationSnapshot(
    string Url,
    string Title,
    double ScrollX,
    double ScrollY,
    IReadOnlyList<string> History,
    int HistoryIndex,
    PixelImage? LastPreviewFrame);

public sealed record TabRenderSnapshot(
    long Generation,
    string Url,
    string Title,
    bool IsLoading,
    bool CanGoBack,
    bool CanGoForward,
    string? ErrorMessage,
    PixelImage? Frame);

public interface IBrowserPageSession : IAsyncDisposable
{
    Task<PageState> NavigateAsync(string url, CancellationToken ct);
    Task<PageState> BackAsync(CancellationToken ct);
    Task<PageState> ForwardAsync(CancellationToken ct);
    Task<PageState> ReloadAsync(CancellationToken ct);
    Task ResizeAsync(int cssWidth, int cssHeight, CancellationToken ct);
    Task SetDeviceScaleAsync(double scale, CancellationToken ct);
    Task ScrollToAsync(double x, double y, CancellationToken ct);
    Task ScrollAsync(double x, double y, double deltaX, double deltaY, CancellationToken ct);
    Task MoveAsync(double x, double y, CancellationToken ct);
    Task MouseDownAsync(double x, double y, int button, CancellationToken ct);
    Task MouseUpAsync(double x, double y, int button, CancellationToken ct);
    Task TypeTextAsync(string text, CancellationToken ct);
    Task PressKeyAsync(string key, bool ctrl, bool shift, bool alt, CancellationToken ct);
    Task AdvanceAsync(CancellationToken ct);
    Task<bool> NeedsRenderAsync(CancellationToken ct);
    Task<RgbaFrame> RenderAsync(CancellationToken ct);
    Task<PageState> GetStateAsync(CancellationToken ct);
}

public sealed record PaletteCommand(
    string Id,
    string Title,
    string? Subtitle,
    string? ShortcutHint,
    bool AvailableInMinimalMode,
    Action Execute);
```

### File Structure

- `ScratchGround.slnx` (modified — add `ScratchGround.Browser`)
- `ScratchGround.Ui/Windows/WindowsUiInput.cs` & `WindowsUiHost.cs` (modified — add general-purpose keys like `K`, `PageUp`, `PageDown` if needed)
- `ScratchGround.Browser/` (new project):
  - `ScratchGround.Browser.csproj` & `app.manifest`
  - `Program.cs` (STA entry point + CLI arg parsing)
  - `BrowserWindow.cs` (`WindowsUiWindow` host shell + `WindowState`)
  - `BrowserScene.cs` (top-level composition, focus/input routing, `PresentFrame` overlays)
  - `Engine/IBrowserPageSession.cs`, `Engine/StarlingPageSessionAdapter.cs`, `Engine/PixelFrameConverter.cs`, `Engine/TabWorker.cs`
  - `Tabs/TabModel.cs`, `Tabs/TabLifecycleState.cs`, `Tabs/TabHibernationSnapshot.cs`, `Tabs/TabRailState.cs`
  - `Palette/CommandPaletteState.cs`, `Palette/CommandRegistry.cs`
  - `Viewport/BrowserViewportController.cs`
- `ScratchGround.Tests/ScratchGround.Tests.csproj` (modified — reference `ScratchGround.Browser`)
- `ScratchGround.Tests/Browser/` (new tests):
  - `PixelFrameConverterTests.cs`
  - `TabWorkerTests.cs`
  - `ViewportCoordinateTests.cs`
  - `CommandPaletteTests.cs`
  - `TabRailStateTests.cs`
  - `TabLifecycleTests.cs`
- `PLAN.md` & `README.md` (modified at checkpoint completion)

### Architecture Diagram

```mermaid
graph LR
  CLI[Program CLI Mode] --> Win[BrowserWindow]
  Win --> Scene[BrowserScene]
  Scene --> Rail[TabRailState]
  Scene --> Pal[CommandPaletteState]
  Scene --> VP[BrowserViewportController]
  VP -->|Enqueue input/nav| W1[TabWorker Active]
  Scene -->|Pause / Hibernate| W2[TabWorker Bg/Paused]
  W1 --> PS1[Starling PageSession]
  W2 --> PS2[Starling PageSession]
  PS1 -->|RGBA to BGRA| Snap[TabRenderSnapshot]
  Snap -->|Poll in AdvanceAnimations| Win
  Rail -->|Hover overlay| Scene
  Rail -->|Click pin ResizeAsync| VP
```

### Risks

- **Starling 0.1 preview API & web compatibility**: `Starling.Engine` is an experimental 0.1 preview (no GPU compositor, limited site compatibility). Mitigation: surface `Result.Error` / load errors cleanly in the viewport status banner rather than crashing, and verify against simple standards-compliant pages (`https://example.com/` and local `file:` HTML pages) first.
- **Per-frame pixel upload cost**: `ScratchGround.Ui` uploads and releases a Direct2D bitmap per `ImageCommand` draw. Mitigation: gate `RenderAsync` behind `NeedsRenderAsync()`, skip `RenderAsync` completely for non-visible tabs, and avoid redundant frame invalidations when no new `TabRenderSnapshot.Generation` has arrived.
- **DisposeAsync during in-flight load**: `PageSession.DisposeAsync` waits for the active call to finish (it does not cancel it). Mitigation: cancel the tab's `CancellationTokenSource` before calling `DisposeAsync()` during hibernation or window shutdown, and run disposal off the UI thread with a bounded timeout on app exit.
- **Hover-overlay hit-testing & pointer-leave**: Because `ElementPresentation` transforms hit-testing to match the presented frame, the hover-expanded rail overlay must be hit-tested before the underlying viewport so clicks on expanded tabs never leak into the web page, and a short collapse grace timer (~150–250 ms) prevents flicker at the rail edge.

# Testing

### Validation Approach

1. **Automated build & unit tests**: Run `dotnet build ScratchGround.slnx` (0 errors, 0 warnings) and `dotnet test ScratchGround.slnx` to verify all existing 1,282+ ScratchGround tests plus the new `ScratchGround.Tests/Browser/*` suite.
2. **Interactive Windows desktop checklist** (run by the user in a desktop session, since `dotnet run` for GUI apps must not be executed in a non-interactive terminal runner): validate both `--mode=browser` and `--mode=minimal` against live web/local pages.

### Key Scenarios

- **Pixel conversion**: Straight RGBA pixels (opaque, transparent, semi-transparent) convert accurately to premultiplied BGRA `PixelImage` without failing `PixelImage`'s premultiplied-alpha invariant.
- **Background live vs. paused vs. hibernated**:
  - Switching tabs moves the old tab to `BackgroundLive`: worker continues `AdvanceAsync` ticks but `RenderAsync` call count stays 0 while hidden, then renders once immediately when switched back to `Active`.
  - Running `Pause Tab` from the command palette stops both `AdvanceAsync` and `RenderAsync` without disposing `PageSession`; `Resume Tab` resumes ticking immediately.
  - Running `Hibernate Tab` snapshots URL/title/scroll and calls `DisposeAsync()`; waking the tab constructs a fresh `IBrowserPageSession`, navigates to the saved URL, and calls `ScrollToAsync` with the saved scroll coordinates.
- **Vertical tab rail**:
  - Hovering over the collapsed rail enters `HoverExpanded` overlay without changing the viewport's CSS width or invoking `ResizeAsync`.
  - Leaving the rail collapses it back to `Collapsed` after the grace period.
  - Clicking the pin/expand button enters `PinnedExpanded`, reduces viewport width, and triggers a single `ResizeAsync`; clicking again unpins and restores width.
- **Command palette**:
  - Typing filters commands and open tabs; typing a URL offers direct navigation; `Up`/`Down`/`Enter`/`Escape` work without leaking keystrokes to the web page.
  - Minimal mode omits multi-tab commands (`New Tab`, `Close Tab`, `Toggle Rail Pin`).

### Edge Cases

- Navigating to an invalid URL or unreachable host returns a clean error state on the tab without crashing the worker or window.
- Hibernating a tab while a navigation is still in flight cancels the pending load token before disposing `PageSession`.
- Clicking a tab item in the hover-expanded overlay switches tabs and does not click through to the underlying web page.
- Closing the last open tab in `--mode=browser` either opens a clean blank/new tab or closes gracefully without null-reference errors.
- DPI scaling (e.g., 125% / 150%) maps client pixels accurately to Starling CSS viewport coordinates so links are clicked at the exact visual position.

### Test Changes

Add focused xUnit test files in `ScratchGround.Tests/Browser/`:
- `PixelFrameConverterTests.cs` — RGBA→premultiplied BGRA math, edge alpha values (0, 128, 255), stride/bounds validation.
- `TabWorkerTests.cs` — single-writer ordering, coalesced snapshot generation, background `AdvanceAsync`-without-`RenderAsync`, cancellation and disposal.
- `ViewportCoordinateTests.cs` — DIP/DPI conversion, viewport origin offset under collapsed vs. pinned rail, input suppression when palette is open.
- `CommandPaletteTests.cs` — filtering, URL detection, keyboard navigation, minimal vs. browser mode command filtering.
- `TabRailStateTests.cs` — `Collapsed` ↔ `HoverExpanded` ↔ `PinnedExpanded` transitions, grace-delay collapse, viewport width calculation.
- `TabLifecycleTests.cs` — full 4-state lifecycle transitions including hibernate snapshot + dispose + wake + scroll restore.

#### Manual Desktop Checklist (User Verification)
- Launch `dotnet run --project ScratchGround.Browser -- --mode=minimal --url=https://example.com/`: confirm chromeless window, crisp page render, link clicking, wheel scrolling, and `Ctrl+P` command palette (reload, navigate, pause, quit).
- Launch `dotnet run --project ScratchGround.Browser -- --mode=browser`: confirm vertical icon rail on left, hover auto-expand overlay without page reflow, click-to-pin resize, opening multiple tabs, switching tabs, pausing a tab via palette, hibernating a tab and waking it back to the same URL/scroll offset, and clean shutdown.

# Delivery Steps

### ✓ Step 1: Scaffold ScratchGround.Browser, CLI modes, and Starling worker bridge
A new `ScratchGround.Browser` WinExe project builds in `ScratchGround.slnx` with CLI mode parsing (`--mode=browser` and `--mode=minimal`), RGBA-to-premultiplied-BGRA pixel conversion, and a per-tab async `TabWorker` over `Starling.Engine.PageSession`.

- Add `ScratchGround.Browser/ScratchGround.Browser.csproj` targeting `net11.0-windows`, referencing `ScratchGround.Ui` and the `Starling.Engine` NuGet package, and register it in `ScratchGround.slnx` and `ScratchGround.Tests/ScratchGround.Tests.csproj`.
- Add `BrowserLaunchOptions` and CLI argument parser in `Program.cs` supporting `--mode=browser|minimal`, `--url=<url>`, and optional initial window size.
- Implement `PixelFrameConverter` to convert Starling's top-down RGBA byte buffer into immutable premultiplied BGRA `PixelImage` instances (with pure unit tests in `ScratchGround.Tests/Browser/PixelFrameConverterTests.cs`).
- Define `IBrowserPageSession` and `StarlingPageSessionAdapter` wrapping `Starling.Engine.PageSession`, plus `TabWorker` with a single-writer async command queue, throttled background `AdvanceAsync` ticking that skips `RenderAsync` when hidden, and coalesced `TabRenderSnapshot` publication.
- Add unit tests in `ScratchGround.Tests/Browser/TabWorkerTests.cs` using a fake `IBrowserPageSession` to verify command serialization, background skip-render behavior, and clean disposal.

### ✓ Step 2: Implement minimal chromeless session, live viewport, and input forwarding
Running `ScratchGround.Browser --mode=minimal --url=...` opens a standalone chromeless `WindowsUiWindow` that renders a live Starling page and forwards pointer, wheel, and keyboard input.

- Implement `BrowserWindow : WindowsUiWindow` (following `VisualiserWindow` and `LibraryWindow` conventions: borderless window, monitor-aware initial bounds, draggable header strip in browser mode or minimal edge/shortcut drag in minimal mode, window controls, and `DisposeApplicationResources` cleanup).
- Implement `BrowserViewportController` to map client DIPs and DPI to Starling CSS viewport coordinates (`ResizeAsync`, `SetDeviceScaleAsync`, `MoveAsync`, `MouseDownAsync`, `MouseUpAsync`, `ClickAsync`, `ScrollAsync`, `TypeTextAsync`, `PressKeyAsync`) and display the latest `PixelImage` via `ElementImage`.
- Wire `AdvanceAnimations` in `BrowserWindow` to poll coalesced worker snapshots only while tabs are active/loading or animations are running, keeping the UI thread free of blocking Starling calls and idle when nothing is pending.
- Add any missing common browser shortcut/navigation keys (such as `K`, `F`, `PageUp`, `PageDown`) to `WindowsUiKey` in `ScratchGround.Ui/Windows/WindowsUiInput.cs` and its key translation in `WindowsUiHost.cs` if needed for viewport/palette input.
- Add unit tests in `ScratchGround.Tests/Browser/ViewportCoordinateTests.cs` covering DPI scaling, viewport offset subtraction, and input routing when the viewport vs. overlay is focused.

### ✓ Step 3: Implement command palette overlay and core actions
Both `--mode=minimal` and `--mode=browser` open a keyboard-driven command palette overlay (`Ctrl+P` / `Ctrl+Shift+P` / `Ctrl+K`) using `TextEditor` to filter and execute navigation, tab, and pause/hibernate actions.

- Implement `CommandPaletteState` and `CommandRegistry` with fuzzy/substring filtering, Up/Down selection, Enter execution, Escape dismissal, and URL-bar fallback (typing a URL or `go <url>` navigates the active tab directly).
- Register initial commands: Navigate / Open URL, Reload, Back, Forward, New Tab, Close Tab, Switch Tab (dynamic entries per open tab), Pause / Resume Tab (bespoke palette command), Hibernate / Wake Tab, Toggle Rail Pin, and Quit.
- Render the command palette as an app-composited overlay in `BrowserScene.PresentFrame` backed by a dedicated `ScratchGround.TextEditor` instance so it never reflows the Starling viewport.
- Add unit tests in `ScratchGround.Tests/Browser/CommandPaletteTests.cs` covering filtering, keyboard navigation, URL recognition, mode-specific command visibility (e.g. hiding multi-tab commands in minimal mode), and focus handoff.

### ✓ Step 4: Implement vertical tab rail with hover-overlay and click-to-pin
In `--mode=browser`, a collapsible vertical tab rail sits on the left edge, auto-expands as an overlay on mouse-over without reflowing Starling, and pins/unpins on click with clean viewport resizing.

- Implement `TabRailState` managing `Collapsed`, `HoverExpanded` (overlay), and `PinnedExpanded` (layout-pushing) states, driven by `ScalarTransition` for smooth width animation and hover-exit grace delay so accidental pointer slips don't flicker.
- Render the collapsed rail (~44 DIPs) with compact tab icon/monogram badges, active indicator, status badges (live, paused, hibernated), new-tab button, and pin/expand toggle button.
- Composite the hover-expanded rail (~240 DIPs) over the left edge of the viewport in `PresentFrame` so pointer hover never calls `PageSession.ResizeAsync`, while clicking the expand/pin toggle transitions to `PinnedExpanded` and triggers a single settled `ResizeAsync` for the reduced viewport width.
- Support clicking tabs to switch, closing tabs, and triggering Hibernate from the expanded tab row while keeping Pause exclusively in the command palette.
- Add unit tests in `ScratchGround.Tests/Browser/TabRailStateTests.cs` verifying hover-overlay vs. click-pin transitions, pointer-leave collapse behavior, and viewport width calculation.

### ✓ Step 5: Implement tab hibernation, pause/resume lifecycle, and checkpoint handoff
Tabs support explicit 4-state lifecycle transitions (`Active`, `BackgroundLive`, `Paused`, `Hibernated`) including snapshot/dispose/wake in Starling, and repository handoff docs are updated.

- Implement `TabHibernationSnapshot` capture (`Url`, `Title`, `ScrollX`, `ScrollY`, `History`, `HistoryIndex`, optional frozen preview `PixelImage`) before calling `DisposeAsync()` on the tab's `PageSession` when hibernated.
- Implement wake-on-select (or via palette command) to recreate `PageSession`, navigate back to the saved `Url`, restore scroll position via `ScrollToAsync`, and transition the tab back to `Active`.
- Implement the bespoke `Pause Tab` / `Resume Tab` command-palette action that stops/resumes `AdvanceAsync` on the tab's worker while keeping its `PageSession` and DOM intact in memory, and clearly differentiate Paused vs. Hibernated indicators in the tab rail and palette.
- Add unit tests in `ScratchGround.Tests/Browser/TabLifecycleTests.cs` verifying all transitions (`Active` ↔ `BackgroundLive`, `Pause`/`Resume`, `Hibernate` → `DisposeAsync` → `Wake` → `NavigateAsync` + `ScrollToAsync`).
- Run `dotnet build ScratchGround.slnx` and `dotnet test ScratchGround.slnx`, and update `PLAN.md` and `README.md` with the Checkpoint 1 summary, build/test results, and interactive desktop verification checklist.