using System.Runtime.InteropServices;
using ScratchGround;
using ScratchGround.Browser.Ladybird.Native;

namespace ScratchGround.Browser.Ladybird.Engine;

public readonly record struct LadybirdViewState(
    string Url,
    string Title,
    bool IsLoading,
    int StandardCursor,
    int FrameWidth,
    int FrameHeight,
    ulong FrameGeneration,
    string HoveredUrl = "",
    double ZoomLevel = 1.0);

public sealed class LadybirdView : IDisposable
{
    private readonly object stateLock = new();
    private readonly object handleLock = new();
    private readonly Action? onStateChanged;

    // Rooted delegates passed to native code; kept alive until after lb_view_destroy returns.
    private readonly LadybirdNative.OnFrameCallback onFrameDelegate;
    private readonly LadybirdNative.OnStringCallback onUrlChangedDelegate;
    private readonly LadybirdNative.OnStringCallback onTitleChangedDelegate;
    private readonly LadybirdNative.OnIntCallback onLoadingChangedDelegate;
    private readonly LadybirdNative.OnIntCallback onCursorChangedDelegate;
    private readonly LadybirdNative.OnStringCallback onHoveredUrlChangedDelegate;
    private readonly LadybirdNative.OnNewTabCallback onNewTabRequestedDelegate;

    private nint handle;
    private bool disposed;

    private string url = string.Empty;
    private string title = "New Tab";
    private string hoveredUrl = string.Empty;
    private bool isLoading;
    private int standardCursor;
    private int frameWidth;
    private int frameHeight;
    private ulong frameGeneration;
    private readonly Queue<(string Url, bool Activate)> pendingNewTabs = new();

    // Reusable UI-thread scratch buffer for standalone PixelImage copies.
    private byte[] bgraScratch = [];

    internal LadybirdView(
        LadybirdEngineHost engine,
        int widthPixels,
        int heightPixels,
        double devicePixelRatio,
        Action? onStateChanged)
    {
        ArgumentNullException.ThrowIfNull(engine);
        this.onStateChanged = onStateChanged;

        onFrameDelegate = HandleFrame;
        onUrlChangedDelegate = HandleUrlChanged;
        onTitleChangedDelegate = HandleTitleChanged;
        onLoadingChangedDelegate = HandleLoadingChanged;
        onCursorChangedDelegate = HandleCursorChanged;
        onHoveredUrlChangedDelegate = HandleHoveredUrlChanged;
        onNewTabRequestedDelegate = HandleNewTabRequested;

        var callbacks = new LadybirdNative.ViewCallbacks
        {
            UserData = nint.Zero,
            OnFrame = Marshal.GetFunctionPointerForDelegate(onFrameDelegate),
            OnUrlChanged = Marshal.GetFunctionPointerForDelegate(onUrlChangedDelegate),
            OnTitleChanged = Marshal.GetFunctionPointerForDelegate(onTitleChangedDelegate),
            OnLoadingChanged = Marshal.GetFunctionPointerForDelegate(onLoadingChangedDelegate),
            OnCursorChanged = Marshal.GetFunctionPointerForDelegate(onCursorChangedDelegate),
            OnHoveredUrlChanged = Marshal.GetFunctionPointerForDelegate(onHoveredUrlChangedDelegate),
            OnNewTabRequested = Marshal.GetFunctionPointerForDelegate(onNewTabRequestedDelegate)
        };

        int clampedW = Math.Max(1, widthPixels);
        int clampedH = Math.Max(1, heightPixels);
        double clampedDpr = devicePixelRatio > 0 ? devicePixelRatio : 1.0;

        handle = LadybirdNative.lb_view_create(engine.Handle, clampedW, clampedH, clampedDpr, in callbacks);
        if (handle == nint.Zero)
        {
            string error = LadybirdNative.GetLastError();
            throw new InvalidOperationException(
                string.IsNullOrWhiteSpace(error)
                    ? "Failed to create Ladybird view."
                    : $"Failed to create Ladybird view: {error}");
        }
    }

    public LadybirdViewState GetState()
    {
        double zoom = GetZoomLevel();
        lock (stateLock)
        {
            return new LadybirdViewState(
                url,
                title,
                isLoading,
                standardCursor,
                frameWidth,
                frameHeight,
                frameGeneration,
                hoveredUrl,
                zoom);
        }
    }

    public bool TryDequeueNewTabRequest(out string targetUrl, out bool activate)
    {
        lock (stateLock)
        {
            if (pendingNewTabs.Count > 0)
            {
                (targetUrl, activate) = pendingNewTabs.Dequeue();
                return true;
            }
        }

        targetUrl = string.Empty;
        activate = false;
        return false;
    }

    public void LoadUrl(string targetUrl)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetUrl);
        nint h = GetHandleOrZero();
        if (h != nint.Zero)
        {
            LadybirdNative.lb_view_load_url(h, targetUrl);
        }
    }

    public void LoadHtml(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        nint h = GetHandleOrZero();
        if (h != nint.Zero)
        {
            LadybirdNative.lb_view_load_html(h, html);
        }
    }

    public void Reload()
    {
        nint h = GetHandleOrZero();
        if (h != nint.Zero)
        {
            LadybirdNative.lb_view_reload(h);
        }
    }

    public void Stop()
    {
        nint h = GetHandleOrZero();
        if (h != nint.Zero)
        {
            LadybirdNative.lb_view_stop(h);
        }
    }

    public void GoBack()
    {
        nint h = GetHandleOrZero();
        if (h != nint.Zero)
        {
            LadybirdNative.lb_view_go_back(h);
        }
    }

    public void GoForward()
    {
        nint h = GetHandleOrZero();
        if (h != nint.Zero)
        {
            LadybirdNative.lb_view_go_forward(h);
        }
    }

    public void Resize(int widthPixels, int heightPixels, double devicePixelRatio)
    {
        nint h = GetHandleOrZero();
        if (h != nint.Zero)
        {
            LadybirdNative.lb_view_resize(
                h,
                Math.Max(1, widthPixels),
                Math.Max(1, heightPixels),
                devicePixelRatio > 0 ? devicePixelRatio : 1.0);
        }
    }

    public void SetFocus(bool focused)
    {
        nint h = GetHandleOrZero();
        if (h != nint.Zero)
        {
            LadybirdNative.lb_view_set_focus(h, focused ? 1 : 0);
        }
    }

    public void MouseEvent(
        int type,
        int xPixels,
        int yPixels,
        int button,
        int buttons,
        int modifiers,
        int clickCount = 1)
    {
        nint h = GetHandleOrZero();
        if (h != nint.Zero)
        {
            LadybirdNative.lb_view_mouse_event(h, type, xPixels, yPixels, button, buttons, modifiers, clickCount);
        }
    }

    public void WheelEvent(
        int xPixels,
        int yPixels,
        double deltaX,
        double deltaY,
        int buttons,
        int modifiers)
    {
        nint h = GetHandleOrZero();
        if (h != nint.Zero)
        {
            LadybirdNative.lb_view_wheel_event(h, xPixels, yPixels, deltaX, deltaY, buttons, modifiers);
        }
    }

    public void KeyEvent(
        bool isDown,
        uint keyCode,
        uint codePoint,
        int modifiers,
        bool repeat,
        bool shouldInsertText)
    {
        nint h = GetHandleOrZero();
        if (h != nint.Zero)
        {
            LadybirdNative.lb_view_key_event(
                h,
                isDown ? 1 : 0,
                keyCode,
                codePoint,
                modifiers,
                repeat ? 1 : 0,
                shouldInsertText ? 1 : 0);
        }
    }

    /// <summary>
    /// Enables or disables GPU shared-texture presentation for this view.
    /// </summary>
    public void SetGpuPresentation(bool enabled)
    {
        nint h = GetHandleOrZero();
        if (h != nint.Zero)
        {
            LadybirdNative.lb_view_set_gpu_presentation(h, enabled ? 1 : 0);
        }
    }

    public void ZoomIn()
    {
        nint h = GetHandleOrZero();
        if (h != nint.Zero)
        {
            LadybirdNative.lb_view_zoom_in(h);
        }
    }

    public void ZoomOut()
    {
        nint h = GetHandleOrZero();
        if (h != nint.Zero)
        {
            LadybirdNative.lb_view_zoom_out(h);
        }
    }

    public void ResetZoom()
    {
        nint h = GetHandleOrZero();
        if (h != nint.Zero)
        {
            LadybirdNative.lb_view_reset_zoom(h);
        }
    }

    public double GetZoomLevel()
    {
        nint h = GetHandleOrZero();
        return h != nint.Zero ? LadybirdNative.lb_view_get_zoom_level(h) : 1.0;
    }

    /// <summary>
    /// Acquires the latest Windows D3D shared GPU texture handle into <paramref name="surface"/>
    /// with zero CPU pixel copies. Returns false if no new GPU frame is available.
    /// </summary>
    public bool TryUpdateGpuFrame(SharedTextureSurface surface, ref ulong lastGeneration, out SharedTextureFrame? frame)
    {
        ArgumentNullException.ThrowIfNull(surface);
        frame = null;
        nint h = GetHandleOrZero();
        if (h == nint.Zero)
        {
            return false;
        }

        if (LadybirdNative.lb_view_get_frame_kind(h) != LadybirdNative.FrameKindGpuD3dHandle)
        {
            return false;
        }

        if (LadybirdNative.lb_view_get_frame_info(h, out int width, out int height, out ulong generation) == 0)
        {
            return false;
        }

        if (generation == 0 || generation == lastGeneration || width <= 0 || height <= 0)
        {
            return false;
        }

        if (LadybirdNative.lb_view_acquire_gpu_frame(
                h,
                out nint sharedHandle,
                out ulong textureId,
                out int gpuWidth,
                out int gpuHeight,
                out ulong gpuGen) == 0 ||
            sharedHandle == nint.Zero)
        {
            return false;
        }

        if (gpuWidth <= 0 || gpuHeight <= 0)
        {
            surface.Clear();
            return false;
        }

        frame = surface.Update(
            sharedHandle,
            textureId,
            gpuWidth,
            gpuHeight,
            SharedTextureFormat.R8G8B8A8Premultiplied);
        lastGeneration = gpuGen;
        return true;
    }

    /// <summary>
    /// Copies the latest premultiplied BGRA8888 frame directly into a reusable <see cref="PixelSurface"/>
    /// with zero per-frame managed array allocations or pixel swizzling.
    /// </summary>
    public bool TryUpdateFrame(PixelSurface surface, ref ulong lastGeneration, out PixelImage? image)
    {
        ArgumentNullException.ThrowIfNull(surface);
        image = null;
        nint h = GetHandleOrZero();
        if (h == nint.Zero)
        {
            return false;
        }

        if (LadybirdNative.lb_view_get_frame_info(h, out int width, out int height, out ulong generation) == 0)
        {
            return false;
        }

        if (generation == 0 || generation == lastGeneration || width <= 0 || height <= 0)
        {
            return false;
        }

        if ((long)width * height > int.MaxValue / 4)
        {
            return false;
        }

        Span<byte> dst = surface.BeginWrite(width, height);
        if (LadybirdNative.lb_view_copy_frame_bgra(
                h,
                ref MemoryMarshal.GetReference(dst),
                dst.Length,
                out int copiedW,
                out int copiedH,
                out ulong copiedGen) == 0)
        {
            // Frame may have resized between get_frame_info and copy; retry once with fresh size.
            if (LadybirdNative.lb_view_get_frame_info(h, out width, out height, out generation) == 0 ||
                width <= 0 || height <= 0 ||
                (long)width * height > int.MaxValue / 4)
            {
                return false;
            }

            dst = surface.BeginWrite(width, height);
            if (LadybirdNative.lb_view_copy_frame_bgra(
                    h,
                    ref MemoryMarshal.GetReference(dst),
                    dst.Length,
                    out copiedW,
                    out copiedH,
                    out copiedGen) == 0)
            {
                return false;
            }
        }

        if (copiedW <= 0 || copiedH <= 0)
        {
            return false;
        }

        if (copiedW != width || copiedH != height)
        {
            // Frame shrank between get_frame_info and copy; bytes are already at the start of the buffer.
            surface.BeginWrite(copiedW, copiedH);
        }

        image = surface.Commit();
        lastGeneration = copiedGen;
        return true;
    }

    public bool TryCopyLatestFrame(ref ulong lastGeneration, out PixelImage? image)
    {
        image = null;
        nint h = GetHandleOrZero();
        if (h == nint.Zero)
        {
            return false;
        }

        if (LadybirdNative.lb_view_get_frame_info(h, out int width, out int height, out ulong generation) == 0)
        {
            return false;
        }

        if (generation == 0 || generation == lastGeneration || width <= 0 || height <= 0)
        {
            return false;
        }

        long requiredBytesLong = (long)width * height * 4L;
        if (requiredBytesLong > int.MaxValue)
        {
            return false;
        }

        int requiredBytes = (int)requiredBytesLong;
        if (bgraScratch.Length < requiredBytes)
        {
            bgraScratch = new byte[requiredBytes];
        }

        if (LadybirdNative.lb_view_copy_frame_bgra(
                h,
                ref MemoryMarshal.GetArrayDataReference(bgraScratch),
                bgraScratch.Length,
                out int copiedW,
                out int copiedH,
                out ulong copiedGen) == 0)
        {
            // Frame may have resized between get_frame_info and copy; retry once with fresh size.
            if (LadybirdNative.lb_view_get_frame_info(h, out width, out height, out generation) == 0 ||
                width <= 0 || height <= 0)
            {
                return false;
            }

            requiredBytesLong = (long)width * height * 4L;
            if (requiredBytesLong > int.MaxValue)
            {
                return false;
            }

            requiredBytes = (int)requiredBytesLong;
            if (bgraScratch.Length < requiredBytes)
            {
                bgraScratch = new byte[requiredBytes];
            }

            if (LadybirdNative.lb_view_copy_frame_bgra(
                    h,
                    ref MemoryMarshal.GetArrayDataReference(bgraScratch),
                    bgraScratch.Length,
                    out copiedW,
                    out copiedH,
                    out copiedGen) == 0)
            {
                return false;
            }
        }

        if (copiedW <= 0 || copiedH <= 0)
        {
            return false;
        }

        image = new PixelImage(copiedW, copiedH, bgraScratch.AsSpan(0, copiedW * copiedH * 4));
        lastGeneration = copiedGen;
        return true;
    }

    public void Dispose()
    {
        nint toDestroy;
        lock (handleLock)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            toDestroy = handle;
            handle = nint.Zero;
        }

        if (toDestroy != nint.Zero)
        {
            LadybirdNative.lb_view_destroy(toDestroy);
        }

        GC.KeepAlive(onFrameDelegate);
        GC.KeepAlive(onUrlChangedDelegate);
        GC.KeepAlive(onTitleChangedDelegate);
        GC.KeepAlive(onLoadingChangedDelegate);
        GC.KeepAlive(onCursorChangedDelegate);
        GC.KeepAlive(onHoveredUrlChangedDelegate);
        GC.KeepAlive(onNewTabRequestedDelegate);
    }

    private nint GetHandleOrZero()
    {
        lock (handleLock)
        {
            return disposed ? nint.Zero : handle;
        }
    }

    private void HandleFrame(nint userData, int width, int height, ulong generation)
    {
        try
        {
            lock (stateLock)
            {
                frameWidth = width;
                frameHeight = height;
                frameGeneration = generation;
            }

            onStateChanged?.Invoke();
        }
        catch
        {
            // Never let managed exceptions escape a native callback.
        }
    }

    private void HandleUrlChanged(nint userData, nint utf8Text)
    {
        try
        {
            string nextUrl = utf8Text == nint.Zero ? string.Empty : Marshal.PtrToStringUTF8(utf8Text) ?? string.Empty;
            lock (stateLock)
            {
                url = nextUrl;
            }

            onStateChanged?.Invoke();
        }
        catch
        {
            // Never let managed exceptions escape a native callback.
        }
    }

    private void HandleTitleChanged(nint userData, nint utf8Text)
    {
        try
        {
            string nextTitle = utf8Text == nint.Zero ? string.Empty : Marshal.PtrToStringUTF8(utf8Text) ?? string.Empty;
            lock (stateLock)
            {
                title = string.IsNullOrWhiteSpace(nextTitle) ? "New Tab" : nextTitle;
            }

            onStateChanged?.Invoke();
        }
        catch
        {
            // Never let managed exceptions escape a native callback.
        }
    }

    private void HandleLoadingChanged(nint userData, int loading)
    {
        try
        {
            lock (stateLock)
            {
                isLoading = loading != 0;
            }

            onStateChanged?.Invoke();
        }
        catch
        {
            // Never let managed exceptions escape a native callback.
        }
    }

    private void HandleCursorChanged(nint userData, int cursor)
    {
        try
        {
            bool changed;
            lock (stateLock)
            {
                changed = standardCursor != cursor;
                standardCursor = cursor;
            }

            if (changed)
            {
                onStateChanged?.Invoke();
            }
        }
        catch
        {
            // Never let managed exceptions escape a native callback.
        }
    }

    private void HandleHoveredUrlChanged(nint userData, nint utf8Text)
    {
        try
        {
            string nextHovered = utf8Text == nint.Zero ? string.Empty : Marshal.PtrToStringUTF8(utf8Text) ?? string.Empty;
            bool changed;
            lock (stateLock)
            {
                changed = !string.Equals(hoveredUrl, nextHovered, StringComparison.Ordinal);
                hoveredUrl = nextHovered;
            }

            if (changed)
            {
                onStateChanged?.Invoke();
            }
        }
        catch
        {
            // Never let managed exceptions escape a native callback.
        }
    }

    private void HandleNewTabRequested(nint userData, nint utf8Url, int activate)
    {
        try
        {
            string nextUrl = utf8Url == nint.Zero ? string.Empty : Marshal.PtrToStringUTF8(utf8Url) ?? string.Empty;
            if (string.IsNullOrWhiteSpace(nextUrl))
            {
                return;
            }

            lock (stateLock)
            {
                pendingNewTabs.Enqueue((nextUrl, activate != 0));
            }

            onStateChanged?.Invoke();
        }
        catch
        {
            // Never let managed exceptions escape a native callback.
        }
    }
}
