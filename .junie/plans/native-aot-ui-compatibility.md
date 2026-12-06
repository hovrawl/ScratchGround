---
sessionId: session-261206-111228-1fpa
---

# Requirements

### Overview & Goals

Make `ScratchGround.Ui` **Native AOT compatible** (`<IsAotCompatible>true</IsAotCompatible>`) so consuming Windows desktop applications can opt into `<PublishAot>true</PublishAot>` to reduce cold-startup latency and working-set memory without changing `ScratchGround.Ui`'s public API or sacrificing its clean separation of concerns.

The work is intentionally split into small, verifiable checkpoints, starting with an explicit audit gate for `Orcolom.Clay_cs` before committing to any Clay-specific interop rewrite.

### Scope

#### In Scope
- Separating `ScratchGround.Ui` clearly into **AOT-safe as-is** vs. **interop code requiring migration**.
- Auditing `Orcolom.Clay_cs` 0.4.0 for Native AOT compatibility and deciding between patching/forking `clay-cs`, writing narrow custom P/Invoke bindings to `clay.h`, or evaluating a pure .NET port.
- Migrating `ScratchGround.Ui/Windows` off built-in COM interop, reflection-based COM activation, and instance `WNDPROC` delegate marshaling while preserving every public type and signature.
- Enabling `<IsAotCompatible>true</IsAotCompatible>` on `ScratchGround.Ui` with zero AOT/trimmer warnings.
- Verifying Native AOT publishing progressively on **`ScratchGround.Consumer`** (headless) and then **`ScratchGround.Dock`** (first interactive GUI consumer).
- Updating `PLAN.md` and `README.md` at checkpoint completion.

#### Out of Scope
- Making `ScratchGround.Visualiser`, `Scratch.Library`, `ScratchGround.Designer`, or `ScratchGround.Browser` Native AOT compatible in this pass (tracked as follow-on phases: `Visualiser` -> `Library` -> `Designer`, noting that `Designer` uses JSON serialization, Roslyn, and collectible `AssemblyLoadContext`).
- Modifying `archive/ScratchGround`.
- Redesigning `ScratchGround.Ui`'s public API, widget model, or rendering pipeline.
- Replacing Direct2D/DirectWrite/DirectComposition or CsWin32.

### User Stories
- As a `ScratchGround.Ui` consumer author, I want the UI library to be AOT-compatible so I can publish lightweight desktop utilities like `ScratchGround.Dock` with `<PublishAot>true</PublishAot>` for fast cold startup.
- As a maintainer of `ScratchGround.Ui`, I want to audit `Orcolom.Clay_cs` first before writing custom layout bindings so I do not take on unnecessary upstream maintenance burden.
- As a developer reading `ScratchGround.Ui`, I want the public API (`UiBuilder`, `ElementFrame`, `TextEditor`, `WindowsUiHost`, `WindowsUiWindow`, `WindowsImageDecoder`) to stay unchanged and idiomatic, with low-level COM pointer plumbing isolated inside `ScratchGround.Ui/Windows/`.

### Functional Requirements
1. **Zero Public API Breakage:** All public classes, structs, interfaces, and method signatures in `ScratchGround.Ui` remain source-compatible with existing consumers and tests.
2. **Clear Separation of Concerns:**
   - **Safe as-is (no changes required):** `Animation/`, `Authoring/`, `Presentation/`, `Rendering/`, `Text/`, and non-COM Windows helpers (`WindowGeometry.cs`, `WindowsMonitorQueries.cs`, `WindowsTextClipboard.cs`, `WindowsUiAnimationTiming.cs`, `WindowsUiConsole.cs`, `WindowsUiInput.cs`, `WindowsUiPresentation.cs`, `WindowsUiSurfaceAnimation.cs`, `WindowsUiWindow.cs`).
   - **Requires migration:** CsWin32 COM interop, WIC activation, `WNDPROC` callbacks in `ScratchGround.Ui/Windows/`, and the Clay interop boundary in `ScratchGround.Ui/Layout/ClayLayoutAdapter.cs`.
3. **Clay-cs Decision Gate First:** No Clay binding rewrite or port begins until `Orcolom.Clay_cs` 0.4.0 is audited and its exact AOT blockers and upstream maintenance tradeoffs are documented.
4. **Clean AOT Analyzer Status:** `ScratchGround.Ui` builds with `<IsAotCompatible>true</IsAotCompatible>` and zero IL2xxx/IL3xxx warnings.
5. **Progressive Consumer Verification:** `ScratchGround.Consumer` publishes and runs under Native AOT before validating `ScratchGround.Dock` as the first Native AOT GUI binary.

### Non-Functional Requirements
- **Ownership & Lifetime Parity:** Every COM pointer acquired via Direct3D11, DXGI, Direct2D, DirectWrite, DirectComposition, WIC, and Shell dialogs is deterministically released on both normal shutdown and partial-initialization failure paths.
- **Native Callback Safety:** Managed exceptions must never escape `[UnmanagedCallersOnly]` window procedures or Clay error callbacks; existing `callbackFailure` capture semantics in `WindowsUiHost` must be preserved.
- **Regression Safety:** `dotnet build ScratchGround.slnx` and `dotnet test ScratchGround.slnx` remain green after each implementation checkpoint.

# Technical Design

### Current Implementation

An audit of all 40 files in `ScratchGround.Ui` confirms that the library's core is already reflection-free and AOT-clean. Every current Native AOT blocker is confined to `ScratchGround.Ui/Windows/` and `ScratchGround.Ui/Layout/ClayLayoutAdapter.cs`:

- **Already AOT-safe (33 files):**
  - `Animation/` (`BoundsTransition.cs`, `Easing.cs`, `ScalarKeyframeCurve.cs`, `ScalarTransition.cs`)
  - `Authoring/` (`ElementAddress.cs`, `Elements.cs`, `UiDesignerAttributes.cs`, `UiWidgetAttribute.cs`)
  - `Presentation/` (`ElementFrame.cs`, `ElementPresentation.cs`)
  - `Rendering/` (`Drawing.cs`, `ElementAspectRenderer.cs`, `PixelImage.cs`)
  - `Text/` (`ScrollModel.cs`, `TextBuffer.cs`, `TextContracts.cs`, `TextEditing.cs`, `TextEditor.cs`, `TextNavigation.cs`, `Utf16Input.cs`, `WordSelection.cs`)
  - `Windows/` non-COM helpers (`WindowGeometry.cs`, `WindowsMonitorQueries.cs`, `WindowsTextClipboard.cs`, `WindowsUiAnimationTiming.cs`, `WindowsUiConsole.cs`, `WindowsUiInput.cs`, `WindowsUiPresentation.cs`, `WindowsUiSurfaceAnimation.cs`, `WindowsUiWindow.cs`)
- **Current Native AOT blockers (7 files + CsWin32 config):**
  1. **Built-in COM interop (CsWin32 default marshaling):** `ScratchGround.Ui` has `NativeMethods.txt` but no `NativeMethods.json`, so CsWin32 generates classic `[ComImport]` RCWs (`ID3D11Device`, `ID2D1DeviceContext`, `IDWriteFactory`, `IDCompositionDevice`, `IWICImagingFactory`, `IFileOpenDialog`, `IFileSaveDialog`, `IShellItem`, etc.). Used in `WindowsComOwner.cs`, `WindowsGraphicsDevice.cs`, `WindowsCommandRenderer.cs`, `WindowsTextService.cs`, `WindowsImageDecoder.cs`, and `WindowsUiHost.cs` (`Marshal.ReleaseComObject`, `Marshal.FinalReleaseComObject`, `Marshal.IsComObject`, `typeof(...).GUID`, `out object`, and `new FileOpenDialog()`/`new FileSaveDialog()`).
  2. **Reflection-based COM activation:** `WindowsImageDecoder.cs` calls `Type.GetTypeFromCLSID(PInvoke.CLSID_WICImagingFactory)` + `Activator.CreateInstance(...)`.
  3. **Managed delegate-to-function-pointer marshaling:** `WindowsUiHost.cs` stores instance `WNDPROC` delegates (`windowProcedure`, `presentationWindowProcedure`) assigned to `WNDCLASSW.lpfnWndProc`.
  4. **Clay dependency (`Orcolom.Clay_cs` 0.4.0):** `ClayLayoutAdapter.cs` passes a managed `ClayErrorDelegate` into `Clay.Initialize(...)`; the package itself (`https://github.com/Orcolom/clay-cs`, commit `832dde5515fc732a6afd428966b0c63ccea2becd`) targets `net8.0`/`net9.0`/`netstandard2.1` and has not yet been audited for `[LibraryImport]`, blittable marshaling, or AOT annotations.

### Key Decisions

1. **CsWin32 `"allowMarshaling": false` + Raw COM Pointers over `[GeneratedComInterface]`**
   - *How `[GeneratedComInterface]` works:* .NET 8+ source-generated COM lets you write `partial interface` definitions annotated with `[GeneratedComInterface]` and `[Guid(...)]`, and Roslyn generates AOT-safe `ComWrappers` vtable stubs at compile time so you can keep reference-type COM objects.
   - *Why we choose CsWin32 raw pointers instead:* CsWin32 does **not** emit `[GeneratedComInterface]` interfaces; its official Native AOT mode is `"allowMarshaling": false`, which generates unmanaged COM structs (`ID2D1DeviceContext*`, `IDWriteFactory*`, etc.) that call vtables directly with zero marshaling or wrapper overhead. Using `[GeneratedComInterface]` would require hand-writing ~20 Direct2D/D3D11/DXGI/DirectWrite/DirectComposition/WIC/Shell interfaces manually, duplicating CsWin32 metadata and violating the repository's rule to prefer CsWin32 generation over handwritten declarations. Because all COM types are already `internal` or `private` in `ScratchGround.Ui/Windows/`, raw pointers + a tiny internal `WindowsComOwner` keep the public API 100% untouched.
2. **Static `[UnmanagedCallersOnly]` `WndProc` Trampolines with Per-HWND Dispatch**
   - Native AOT prohibits marshaling instance delegates to native function pointers. `WindowsUiHost` will register static `[UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]` procedures for both the main window and the presentation window, routing messages to the owning `WindowsUiHost` instance via a `GCHandle`-backed `lpCreateParams` on `WM_NCCREATE` and a thread-safe `Dictionary<nint, WindowsUiHost>` (or `GWLP_USERDATA`) lookup.
3. **Direct `CoCreateInstance` for WIC and Common Item Dialogs**
   - Replace `Type.GetTypeFromCLSID` + `Activator.CreateInstance` (WIC) and `new FileOpenDialog()` / `new FileSaveDialog()` (Shell dialogs) with `PInvoke.CoCreateInstance` using `CLSCTX.CLSCTX_INPROC_SERVER` and CsWin32's generated `CLSID_*` / `IID_Guid` constants.
4. **Clay-cs Audit Gate Before Code Changes**
   - Stage 1 audits `Orcolom.Clay_cs` 0.4.0 first to determine whether (A) a small PR/fork adds AOT support, (B) a narrow internal `[LibraryImport]` wrapper around the ~15–20 `clay.h` functions used by `ClayLayoutAdapter` is cleaner, or (C) a pure C# port is warranted. No Clay code is rewritten until that audit completes.
5. **Progressive Consumer Verification (`Consumer` -> `Dock`)**
   - Validate headless AOT publishing on `ScratchGround.Consumer` first to isolate Clay and linker issues quickly, then validate GUI AOT publishing on `ScratchGround.Dock`. Heavier tooling consumers (`Visualiser`, `Library`, `Designer`) remain separate future checkpoints.

### Proposed Changes

- **Stage 1 (Audit Gate):** Inspect `Orcolom.Clay_cs` 0.4.0 source/IL and run an AOT analyzer dry-run to capture the exact IL2xxx/IL3xxx baseline. Decide the Clay path before modifying `ClayLayoutAdapter.cs`.
- **Stage 2 (Atomic CsWin32 No-Marshaling Migration):** Because `NativeMethods.json` applies project-wide to `ScratchGround.Ui`, flipping `"allowMarshaling": false` and migrating all 6 COM/Win32 files in `ScratchGround.Ui/Windows/` happens in one cohesive checkpoint so `dotnet build` and `dotnet test` stay green.
  - Replace `typeof(IFoo).GUID` with CsWin32's `IFoo.IID_Guid` (or `in Guid` helper).
  - Replace managed interface casts like `(IDXGIDevice)d3dDevice` with `d3dDevice->QueryInterface(&iid, (void**)&dxgiDevice)`.
  - Replace `WindowsComOwner`'s `List<object>` + `Marshal.FinalReleaseComObject` with `List<nint>` (`IUnknown*`) + `((IUnknown*)ptr)->Release()`.
  - Replace `WindowsCommandRenderer`'s `Dictionary<PixelImage, LinkedListNode<(PixelImage, ID2D1Bitmap1)>>` with `nint` (`ID2D1Bitmap1*`) entries released via `((ID2D1Bitmap1*)ptr)->Release()`.
  - Replace `WindowsTextService`'s `IDWriteTextFormat` / `IDWriteTextLayout` caches with raw pointer storage released via `->Release()`.
  - Update `WindowsUiHost` `WNDCLASSW.lpfnWndProc` to `&MainWindowProcedure` / `&PresentationWindowProcedure`, passing a `GCHandle` in `CreateWindowEx`'s `lpParam` so `WM_NCCREATE` binds `HWND -> WindowsUiHost` before `CreateWindowEx` returns (respecting the guideline that `WndProc` is called during window creation).
- **Stage 3 (Clay AOT & Library Enforcement):** Apply the chosen Clay AOT path in `ClayLayoutAdapter.cs` (eliminating managed `ClayErrorDelegate` marshaling) and add `<IsAotCompatible>true</IsAotCompatible>` to `ScratchGround.Ui.csproj`.
- **Stages 4–5 (Consumer AOT Verification):** Publish and run `ScratchGround.Consumer` with `PublishAot=true`, then publish `ScratchGround.Dock` with `PublishAot=true` and update `PLAN.md` and `README.md`.

### Data Models / Contracts

#### `ScratchGround.Ui/NativeMethods.json` (new)
```json
{
  "$schema": "https://aka.ms/CsWin32.schema.json",
  "allowMarshaling": false
}
```

#### Internal `WindowsComOwner` (updated)
```csharp
internal sealed unsafe class WindowsComOwner : IDisposable
{
    private readonly List<nint> pointers = [];

    public T* Add<T>(T* pointer) where T : unmanaged
    {
        if (pointer is not null && !pointers.Contains((nint)pointer))
        {
            pointers.Add((nint)pointer);
        }
        return pointer;
    }

    public void Dispose()
    {
        for (int i = pointers.Count - 1; i >= 0; i--)
        {
            ((IUnknown*)pointers[i])->Release();
        }
        pointers.Clear();
    }
}
```

#### Static `WndProc` Entry Point Pattern in `WindowsUiHost`
```csharp
[UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
private static LRESULT MainWindowProcedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
{
    if (message == PInvoke.WM_NCCREATE)
    {
        var create = (CREATESTRUCTW*)lParam.Value;
        if (create is not null && create->lpCreateParams is not null)
        {
            var host = (WindowsUiHost)GCHandle.FromIntPtr((nint)create->lpCreateParams).Target!;
            RegisterWindowInstance(hwnd, host);
        }
    }

    return TryGetWindowInstance(hwnd, out WindowsUiHost? instance)
        ? instance.HandleWindowMessage(hwnd, message, wParam, lParam)
        : PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
}
```

### File Structure

- **Added:**
  - `ScratchGround.Ui/NativeMethods.json` — enables CsWin32 `"allowMarshaling": false`.
- **Modified:**
  - `ScratchGround.Ui/ScratchGround.Ui.csproj` — adds `<IsAotCompatible>true</IsAotCompatible>` (Stage 3).
  - `ScratchGround.Ui/NativeMethods.txt` — adds `CoCreateInstance`, `CLSCTX`, `CREATESTRUCTW` (and any needed raw Win32 symbols).
  - `ScratchGround.Ui/Windows/WindowsComOwner.cs` — raw `IUnknown*` ownership and reverse-order `Release()`.
  - `ScratchGround.Ui/Windows/WindowsImageDecoder.cs` — `CoCreateInstance` for `IWICImagingFactory*` and raw WIC calls.
  - `ScratchGround.Ui/Windows/WindowsTextService.cs` — raw `IDWriteFactory*`, `IDWriteTextFormat*`, `IDWriteTextLayout*` pointers.
  - `ScratchGround.Ui/Windows/WindowsGraphicsDevice.cs` — raw D3D11, DXGI, D2D1, and DirectComposition pointers + `QueryInterface`.
  - `ScratchGround.Ui/Windows/WindowsCommandRenderer.cs` — raw `ID2D1DeviceContext*` and `ID2D1Bitmap1*` cache.
  - `ScratchGround.Ui/Windows/WindowsUiHost.cs` — `[UnmanagedCallersOnly]` `WndProc` trampolines, raw DirectComposition pointers, and `CoCreateInstance` for `FileOpenDialog`/`FileSaveDialog`.
  - `ScratchGround.Ui/Layout/ClayLayoutAdapter.cs` — AOT-safe Clay binding per Stage 1 decision.
  - `PLAN.md`, `README.md` — checkpoint status, validation results, and follow-on consumer roadmap.

### Architecture Diagram

```mermaid
graph LR
  subgraph Consumers
    Con[ScratchGround.Consumer]
    Dock[ScratchGround.Dock]
  end

  subgraph ScratchGroundUi[ScratchGround.Ui IsAotCompatible]
    Core[AOT-Safe Core: Animation Authoring Presentation Rendering Text]
    Win[Windows Layer: CsWin32 allowMarshaling=false]
    Tramp[UnmanagedCallersOnly WndProc]
    Com[WindowsComOwner Raw IUnknown*]
    Clay[ClayLayoutAdapter]
  end

  subgraph Native
    Win32[Win32 D2D DWrite DComp WIC Shell]
    ClayLib[Clay C ABI or AOT-Safe Binding]
  end

  Con --> Core
  Con --> Clay
  Dock --> Core
  Dock --> Win
  Dock --> Clay
  Win --> Tramp
  Win --> Com
  Tramp --> Win32
  Com --> Win32
  Clay --> ClayLib
```

### Risks

- **CsWin32 signature shifts under `"allowMarshaling": false`:** Enabling `allowMarshaling: false` changes generated `BOOL` parameters/returns, string pointers (`PCWSTR`), and COM `out` parameters to raw pointers across all `Windows/` files at once. *Mitigation:* Perform the `NativeMethods.json` switch and all 6 `Windows/` file updates together in Stage 2 and verify with the full existing test suite.
- **COM reference-count leaks or double-release:** Unlike `Marshal.FinalReleaseComObject`, raw `Release()` decrements by one; `QueryInterface` adds a reference that must be released separately from the source pointer. *Mitigation:* Register every newly acquired or `QueryInterface`'d pointer in `WindowsComOwner` (or a `try/finally` local release) and keep `Dispose()` idempotent.
- **Early messages during `CreateWindowEx`:** `WM_NCCREATE` and `WM_GETMINMAXINFO` fire before `CreateWindowEx` returns the `HWND`. *Mitigation:* Pass a pinned/normal `GCHandle` via `lpParam` and bind `HWND -> WindowsUiHost` on `WM_NCCREATE`, freeing the `GCHandle` in a `finally` block around `CreateWindowEx` and removing the map entry on `WM_NCDESTROY` / cleanup.
- **Clay upstream divergence:** If `Orcolom.Clay_cs` is not AOT-ready and we fork or wrap `clay.h` directly, upstream Clay updates must be tracked deliberately. *Mitigation:* Stage 1 audits `Orcolom.Clay_cs` before any commitment and documents the exact maintenance tradeoff.

# Testing

### Validation Approach

Validation combines compile-time Roslyn AOT/trimmer analyzers, existing automated unit tests, real `win-x64` Native AOT publish builds, and a targeted manual desktop checklist for `ScratchGround.Dock`:

1. **Analyzer & Build Gate:** `dotnet build ScratchGround.slnx` after Stage 2 and Stage 3 must succeed with 0 warnings and 0 errors, including `<IsAotCompatible>true</IsAotCompatible>` on `ScratchGround.Ui` (no IL2xxx/IL3xxx warnings).
2. **Automated Regression Suite:** `dotnet test ScratchGround.slnx` must keep all existing tests passing (layout, text editing, DirectWrite measurement, WIC decoding, presentation, animation, and consumer tests).
3. **Headless Native AOT Publish & Run (`ScratchGround.Consumer`):** Run `dotnet publish ScratchGround.Consumer -c Release -r win-x64 -p:PublishAot=true`, verify zero AOT warnings, and execute the resulting native `.exe` to confirm end-to-end runtime behavior without a JIT.
4. **GUI Native AOT Publish (`ScratchGround.Dock`):** Run `dotnet publish ScratchGround.Dock -c Release -r win-x64 -p:PublishAot=true`, verify zero AOT warnings and presence of required native assets (`clay.dll` if dynamically linked), and hand off the interactive desktop checklist to the user (per guidelines, do not launch interactive GUI apps from a non-interactive terminal).

### Key Scenarios

- **Headless layout & text pipeline under Native AOT:** `ScratchGround.Consumer` native binary runs `UiBuilder` -> `ClayLayoutAdapter.Arrange` -> `ElementPresentation` -> `TextEditor` without runtime marshaling or missing-metadata exceptions.
- **WIC image decoding under Native AOT:** `WindowsImageDecoder.Decode` instantiates `IWICImagingFactory` via `CoCreateInstance`, decodes valid image bytes to `PixelImage`, and releases all COM pointers cleanly.
- **DirectWrite measurement & layout cache:** `WindowsTextService` measures single-line and wrapped text, hit-tests carets, and evicts/releases cached `IDWriteTextLayout*` pointers without leaks.
- **GUI Native AOT startup (`ScratchGround.Dock`, manual desktop check):** Native AOT binary launches cleanly, renders Direct2D/DirectComposition content, responds to global hotkey summon/dismiss, supports text editing + clipboard, plays surface animations, and shuts down cleanly.

### Edge Cases

- **Partial COM initialization failure:** If D2D/DComp creation fails after D3D11 creation, `WindowsComOwner.Dispose()` releases already-created pointers in reverse order without null dereference.
- **Early Win32 messages during window creation:** Messages arriving before `CreateWindowEx` returns (`WM_NCCREATE`, `WM_CREATE`, `WM_GETMINMAXINFO`) route cleanly or fall back to `DefWindowProc` without throwing or leaking the `GCHandle`.
- **Exception inside UI callback:** An exception thrown from `Describe` / `OnInput` / `OnStarted` inside the `[UnmanagedCallersOnly]` `WndProc` is caught, stored in `callbackFailure`, and rethrown on the managed `Run()` loop rather than escaping into Win32.
- **Canceled Common Item Dialog:** `IFileOpenDialog::Show` / `IFileSaveDialog::Show` returning `HRESULT_FROM_WIN32(ERROR_CANCELLED)` (`0x800704C7`) returns `null` cleanly instead of throwing.
- **Invalid WIC input / pixel budget overflow:** `WindowsImageDecoder.Decode` throws `ArgumentException` / COM failure while still releasing all acquired WIC pointers and balancing `CoUninitialize`.
- **Clay native error callback:** Triggering a Clay error condition records `nativeError` via the AOT-safe callback without throwing across the native boundary.

### Test Changes

- No test rewrites are expected because `ScratchGround.Ui`'s public API does not change.
- Add focused unit tests in `ScratchGround.Tests` only if new internal helpers (e.g., `WindowsComOwner` pointer deduplication/release ordering or `ClayLayoutAdapter` error handling under the new binding) warrant direct coverage.

# Delivery Steps

### ✓ Step 1: Audit Orcolom.Clay_cs and establish AOT baseline (Decision Gate)
Produce a concrete AOT compatibility report for `Orcolom.Clay_cs` 0.4.0 and a baseline list of IL2xxx/IL3xxx warnings for `ScratchGround.Ui`, ending at an explicit decision gate for the Clay layout boundary.

- Clone or inspect `Orcolom.Clay_cs` (`https://github.com/Orcolom/clay-cs`, commit `832dde5515fc732a6afd428966b0c63ccea2becd`) and audit its P/Invoke declarations (`DllImport` vs `LibraryImport`), struct marshaling, `ClayErrorDelegate` callback signature, `ClayArenaHandle`, and native `clay.dll` packaging under `runtimes/win-x64/native`.
- Run a temporary AOT analyzer check (`IsAotCompatible=true` / `dotnet publish -p:PublishAot=true` dry-run against `ScratchGround.Consumer`) to confirm the exact compiler/trimmer/AOT warnings from both `ScratchGround.Ui` and `Orcolom.Clay_cs`.
- Document the Clay findings and select one path before writing Clay changes: (A) patch/fork `Orcolom.Clay_cs` for AOT, (B) introduce a narrow internal `LibraryImport` binding in `ScratchGround.Ui` against the upstream `clay.h` C ABI, or (C) evaluate a pure C# port.

### ✓ Step 2: Migrate ScratchGround.Ui/Windows to CsWin32 no-marshaling COM and UnmanagedCallersOnly WndProc
`ScratchGround.Ui/Windows` compiles and passes all existing unit tests with CsWin32 `"allowMarshaling": false`, zero built-in COM RCWs, zero reflection COM activation, and `[UnmanagedCallersOnly]` window procedures.

- Add `ScratchGround.Ui/NativeMethods.json` with `"allowMarshaling": false` and add `CoCreateInstance` (and `CLSCTX`, `GWLP_USERDATA` / `SetWindowLongPtr` / `GetWindowLongPtr` if needed) to `ScratchGround.Ui/NativeMethods.txt`.
- Rewrite `ScratchGround.Ui/Windows/WindowsComOwner.cs` to track raw `IUnknown*` pointers (plus a small internal `ComPtr<T>` helper if helpful) and call `Release()` deterministically in reverse order instead of `Marshal.FinalReleaseComObject`.
- Update `ScratchGround.Ui/Windows/WindowsImageDecoder.cs` to create `IWICImagingFactory*` via `PInvoke.CoCreateInstance` instead of `Type.GetTypeFromCLSID` + `Activator.CreateInstance`, and release WIC pointers through `WindowsComOwner`.
- Update `ScratchGround.Ui/Windows/WindowsTextService.cs` to hold raw `IDWriteFactory*`, `IDWriteTextFormat*`, and `IDWriteTextLayout*` pointers and use `->` vtable calls.
- Update `ScratchGround.Ui/Windows/WindowsGraphicsDevice.cs` and `ScratchGround.Ui/Windows/WindowsCommandRenderer.cs` to use raw `ID3D11*`, `IDXGIDevice*`, `IDXGISurface*`, `ID2D1*`, and `IDComposition*` pointers with explicit `Release()` cleanup and `QueryInterface` instead of managed interface casts.
- Update `ScratchGround.Ui/Windows/WindowsUiHost.cs` to replace instance `WNDPROC` delegates with static `[UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]` dispatch entry points (handling early `WM_NCCREATE` safely via `CREATESTRUCTW.lpCreateParams` + HWND dispatch map), switch DirectComposition fields to raw pointers, and instantiate `FileOpenDialog`/`FileSaveDialog` via `CoCreateInstance`.
- Run `dotnet build ScratchGround.slnx` and `dotnet test ScratchGround.slnx` to confirm zero regressions and unchanged public API.

### ✓ Step 3: Apply approved Clay AOT path and enable IsAotCompatible on ScratchGround.Ui
`ScratchGround.Ui` integrates the approved AOT-safe Clay path and builds with `<IsAotCompatible>true</IsAotCompatible>` producing zero IL2xxx/IL3xxx warnings.

- Implement the Clay option approved at Stage 1 in `ScratchGround.Ui/Layout/ClayLayoutAdapter.cs` (and project references/bindings as applicable), replacing the managed `ClayErrorDelegate` callback with an `[UnmanagedCallersOnly]` static handler or AOT-safe equivalent while keeping `ClayLayoutAdapter`'s public API unchanged.
- Enable `<IsAotCompatible>true</IsAotCompatible>` in `ScratchGround.Ui/ScratchGround.Ui.csproj` and verify zero trimmer/AOT analyzer warnings across all 40 files in `ScratchGround.Ui`.
- Run `dotnet build ScratchGround.slnx` and `dotnet test ScratchGround.slnx` to verify full layout, text, animation, and consumer regression coverage.

### ✓ Step 4: Verify Native AOT publish and execution on ScratchGround.Consumer
`ScratchGround.Consumer` publishes cleanly as a `win-x64` Native AOT executable and executes its headless library checks successfully.

- Configure `ScratchGround.Consumer` for Native AOT publish testing (`dotnet publish ScratchGround.Consumer -c Release -r win-x64 -p:PublishAot=true`) without breaking normal `dotnet run` workflows.
- Verify that the published native executable runs cleanly end-to-end, exercising `UiBuilder`, `ClayLayoutAdapter`, `ElementPresentation`, `TextEditor`, and `WindowsImageDecoder` / DirectWrite paths as applicable.
- Resolve any remaining IL2xxx/IL3xxx linker warnings surfaced by the Native AOT compiler in `ScratchGround.Ui` or `ScratchGround.Consumer`.

### ✓ Step 5: Verify Native AOT publish on ScratchGround.Dock and update checkpoint handoff docs
`ScratchGround.Dock` publishes cleanly as a `win-x64` Native AOT GUI binary ready for interactive desktop verification, and project documentation reflects the completed checkpoint and next-consumer roadmap.

- Publish `ScratchGround.Dock` with `dotnet publish ScratchGround.Dock -c Release -r win-x64 -p:PublishAot=true` and fix any dock-specific AOT warnings while keeping `dotnet run --project ScratchGround.Dock` working.
- Verify that native runtime assets (such as `clay.dll`, if dynamically linked) and `app.manifest` are present in the published output directory.
- Update `PLAN.md` and `README.md` with what changed, build/test/publish results, the interactive desktop validation checklist for the Native AOT `ScratchGround.Dock` binary (startup latency, global hotkey summon/dismiss, text editing, clipboard, DirectComposition surface animations, clean shutdown), and the follow-on consumer roadmap (`ScratchGround.Visualiser` -> `Scratch.Library` -> `ScratchGround.Designer`).