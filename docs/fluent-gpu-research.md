# `fluent-gpu` Windows Rendering Research & `ScratchGround.Ui` Adoption Notes

Date: 2026-12-08  
Reference repository: [christosk92/fluent-gpu](https://github.com/christosk92/fluent-gpu)

## 1. Key Architectural Difference

Although both `fluent-gpu` and `ScratchGround.Ui` are C# UI libraries targeting Windows with custom DSLs and Windows composition, their rendering backends are fundamentally different:

- **`fluent-gpu`** (`src/FluentGpu.Windows/D3D12/`) is a custom **Direct3D 12** engine. It renders primitives via custom HLSL instanced Signed Distance Field (SDF) shaders, rasterizes text via DirectWrite into a custom GPU R8 glyph atlas, presents the main window through a DXGI `FLIP_SEQUENTIAL` swapchain, and uses `Windows.UI.Composition` (via hand-written WinRT COM vtable interop in `CompositionBackdrop.cs`) for desktop-sampling acrylic popups and compositor-driven animations.
- **`ScratchGround.Ui`** (`ScratchGround.Ui/Windows/`) uses **D3D11 + Direct2D (`ID2D1DeviceContext`) + DirectWrite (`IDWriteTextLayout`) + DirectComposition (`IDCompositionSurface`)** via CsWin32 bindings.

`fluent-gpu` is effectively a browser-compositor-grade GPU renderer written in C#, whereas `ScratchGround.Ui` intentionally delegates rasterization, geometry tessellation, and glyph caching to Direct2D/DirectWrite to stay small, transparent, and learnable.

---

## 2. Notable Techniques in `fluent-gpu`

### Zero-Allocation Managed Draw Stream (`DrawList.cs`)
- Every draw command (`FillRoundRectCmd`, `DrawGlyphRunCmd`, `ClipCmd`, etc.) is an unmanaged `struct` written into a flat, reused `byte[]` (allocated with `GC.AllocateUninitializedArray<byte>`) encoded as `[int opcode][POD payload]`, alongside a parallel `ulong[]` sort-key buffer.
- `DrawList` is double-buffered (`_buf` / `_priorBuf` via `SwapAndReset()`), enabling zero-allocation `SequenceEqual` byte diffs against the previous frame and clean-span reuse without re-recording unchanged subtrees.

### Explicit GPU & CPU Memory Pooling
- **Shared per-frame `UploadArena` (`UploadArena.cs`)**: One persistently-mapped D3D12 `UPLOAD` buffer per frame-in-flight (`FrameBankDepth = 3`), bump-allocated (`TryReserve`) across all pipelines (rounded rects, shadows, arcs, polylines, gradients, images, paths). Starts at `3 × 384 KiB` (~1.125 MiB) instead of 9 separate worst-case rings (~4.45 MiB resident on UMA GPUs). Overflow allocations use temporary chunks and grow the main bank only at the next fenced `BeginFrame`.
- **Submission-keyed `SubmissionRing`**: Command allocators, upload banks, SRV descriptor banks, and GPU timestamp query banks are indexed by a monotonic submission counter (`SubmitCounter % FrameBankDepth`) rather than swapchain back-buffer index, guarded by D3D12 fences so multi-window/popup submits cannot race in-flight GPU reads.
- **Placed-resource `TileHeapPool` (`TileHeapPool.cs`)**: Retained `1024×512` BGRA8 tile textures are placed inside pooled `16.5 MiB` `ID3D12Heap`s (`D3D12_HEAP_FLAG_CREATE_NOT_ZEROED`) using a `ulong[]` 64 KiB block bitmap. Freeing a tile only clears bitmap bits—avoiding the driver's ~0.3 ms per-committed-resource release overhead—and empty heaps are released only at idle.
- **Retained derived surfaces (`SurfacePool.cs`)**: Expensive offscreen results (blurs, acrylic backdrops) are cached by content key across turns and returned to the scratch pool only after 30 unused turns.
- **Bounded image staging (`D3D12Device.cs`)**: Caps CPU-to-GPU image upload bytes per present turn so bursts of decoded images carry across frames instead of causing missed vblanks.

### Retained Tiling & Buffer-Age Partial Present (`D3D12Device.PartialPresent.cs`)
- Because the primary swapchain is `FLIP_SEQUENTIAL`, back buffers retain their previous pixels.
- Each frame diffs its composite item list (keyed by identity, signature, and rect), unions dirty rects across the back buffer's age, repaints only those rects with a `PRESERVE` load + scissor clip, and calls `Present1` with dirty rects—falling back to a full clear when dirty coverage exceeds a threshold.

### Instanced SDF Shaders & Sub-Pixel Glyph Atlas (`RoundRectPipeline.cs`, `GlyphRenderer.cs`)
- Rounded rects, strokes, soft Gaussian shadows, arcs, and polylines are drawn as instanced GPU quads evaluated analytically in pixel shaders—no CPU geometry tessellation or per-primitive COM objects.
- Text uses DirectWrite `CreateGlyphRunAnalysis` / `CreateAlphaTexture` into a shelf-packed R8 atlas (`2048²` growing to `4096²`) with 4 vertical sub-pixel phases (separated by 1-texel transparent gutters to prevent bleed under linear sampling) and dirty-row band uploads, backed by a value-type `RunKey` shaping cache.

### Frame Pacing, Latency Control & Robustness (`D3D12Device.cs`, `Win32CompositorClock.cs`)
- **Adaptive `SetMaximumFrameLatency`**: Defaults to `1` for minimal input-to-photon latency and raises to `2` only when measured GPU time approaches the refresh interval.
- **Compositor clock pacing**: Uses `DCompositionWaitForCompositorClock` on a dedicated waiter thread with tick coalescing/filtering instead of a fixed 16 ms Win32 timer.
- **Fence-stall watchdog**: Logs at 1.5 s of no fence progress and forces a controlled device-loss recovery at 2.5 s before a driver TDR wedges the process.

---

## 3. What `ScratchGround.Ui` Already Did Well

- **Direct raw COM interop without RCW overhead**: Unsafe COM pointers (`ID2D1DeviceContext*`, `IDCompositionSurface*`, `stackalloc`) via CsWin32 instead of managed COM wrappers.
- **DirectComposition-driven surface animations**: `WindowsUiHost` uses `IDCompositionVisual`, `IDCompositionEffectGroup`, and `IDCompositionScaleTransform` with native `WindowsUiSurfaceAnimation` tracks running on the compositor independently of content redraws.
- **Event-driven, active-only rendering**: No unbounded render loop; repaints occur only on invalidation or while `HasActiveAnimations()` is true.
- **Text and bitmap caching**: `WindowsTextService` caches `IDWriteTextFormat*` per `TextStyle` and keeps a 256-entry LRU cache of `IDWriteTextLayout*` with precomputed line metrics; `WindowsCommandRenderer` keeps a 64-entry LRU `ID2D1Bitmap1*` cache keyed by `PixelImage` reference.

---

## 4. Per-Frame Allocation & Pacing Gaps Identified in `ScratchGround.Ui`

1. **Per-draw `ID2D1SolidColorBrush` creation**: 11 call sites across `WindowsGraphicsDevice.cs` (7) and `WindowsTextService.cs` (4) created and released a new `ID2D1SolidColorBrush*` for every primitive draw.
2. **Per-draw `ID2D1Factory` lookup**: `FillRoundedBorder` and `DrawPath` called `context->GetFactory(&factory)` and released it on every invocation.
3. **Per-frame `DrawIntoSurface` closure**: `WindowsUiHost.RenderFrame` captured `this` in `context => renderer!.Draw(frame.Commands, context)` on every repaint.
4. **Fixed 16 ms `SetTimer` animation pacing**: `WindowsUiHost` drove content animations with a 16 ms Win32 timer rather than syncing to the display compositor clock.
5. **Full-surface redraws on every frame**: `DrawIntoSurface` always passed `null` to `IDCompositionSurface::BeginDraw`, redrawing the entire surface even for a blinking caret or single hover state change.
6. **Per-frame managed allocations in layout/presentation/render**: `ClayLayoutAdapter` recreated scratch collections (`identities`, `prepared`, `elements`, `wrappedHeights`, `budget`) every frame; `ElementPresentation` allocated LINQ enumerators/closures; `WindowsCommandRenderer` boxed enumerators on `IReadOnlyList<DrawCommand>` and had no flat value-type command buffer.
7. **No device-loss recovery**: `D2DERR_RECREATE_TARGET` / `DXGI_ERROR_DEVICE_REMOVED` / `DXGI_ERROR_DEVICE_RESET` propagated as unhandled failures instead of recreating the graphics device, bitmap cache, and composition tree.

---

## 5. Adopted Recommendations vs. Intentionally Deferred

### Adopted in `ScratchGround.Ui`
1. **Single reusable `ID2D1SolidColorBrush*`** owned by `WindowsGraphicsDevice` (`SetColor` before each draw, passed to `WindowsTextService`).
2. **Cached `ID2D1Factory*`** queried once during `WindowsGraphicsDevice` initialization and reused across `DrawPath` and `FillRoundedBorder`.
3. **Closure-free `DrawIntoSurface<TState>`** passing state by value with a static delegate (zero per-frame delegate allocation).
4. **Compositor-paced animation ticks (`WindowsCompositorClock`)** using `DCompositionWaitForCompositorClock` on a dedicated waiter thread with coalesced `WM_APP` delivery and automatic fallback to 16 ms `SetTimer` when unavailable.
5. **Partial surface updates (`FrameDirtyRegion` + `IDCompositionSurface::BeginDraw(&updateRect, ...)`)** diffing previous vs. current commands, computing the clamped physical dirty rect, applying the DirectComposition `(offset - rect.topLeft)` transform + axis-aligned clip, and skipping `BeginDraw` when frames are identical.
6. **Flat value-type `RenderCommandBuffer` & layout/presentation allocation reduction**: A flat `readonly struct RenderCommand` buffer for zero-allocation command encoding/rendering, reusable scratch collections in `ClayLayoutAdapter`, and closure-free loops in `ElementPresentation` and `WindowsCommandRenderer`—while preserving the public `DrawCommand` / `ElementFrame` API.
7. **Device-loss recovery (`D2DERR_RECREATE_TARGET`, `DXGI_ERROR_DEVICE_REMOVED`, `DXGI_ERROR_DEVICE_RESET`)** in `WindowsUiHost` that tears down and recreates `WindowsGraphicsDevice`, `WindowsCommandRenderer` (bitmap cache), and the DirectComposition tree, then retries the frame cleanly.

### Intentionally Not Adopted
- **Raw D3D12 + custom HLSL SDF pipelines + `UploadArena` + `SubmissionRing` + `TileHeapPool` + custom DirectWrite glyph atlas**: Adds tens of thousands of lines of GPU synchronization, descriptor management, and memory-pooling code. Direct2D on D3D11 already handles GPU batching, antialiasing, path tessellation, and DirectWrite glyph caching while keeping `ScratchGround.Ui` small and readable.
