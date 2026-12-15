using System.Reflection;
using System.Runtime.InteropServices;

namespace ScratchGround.Browser.Ladybird.Native;

internal static class LadybirdNative
{
    public const string LibraryName = "ladybird_bridge";

    public const int MouseMove = 0;
    public const int MouseDown = 1;
    public const int MouseUp = 2;
    public const int MouseLeave = 3;

    public const int ButtonNone = 0;
    public const int ButtonPrimary = 1;
    public const int ButtonSecondary = 2;
    public const int ButtonMiddle = 4;
    public const int ButtonBackward = 8;
    public const int ButtonForward = 16;

    public const int ModNone = 0;
    public const int ModAlt = 1 << 0;
    public const int ModCtrl = 1 << 1;
    public const int ModShift = 1 << 2;
    public const int ModSuper = 1 << 3;
    public const int ModKeypad = 1 << 4;

    public const int FrameKindNone = 0;
    public const int FrameKindCpuBgra = 1;
    public const int FrameKindGpuD3dHandle = 2;

    private static readonly object InitLock = new();
    private static bool resolverRegistered;
    private static nint loadedBridgeHandle;
    private static LadybirdRuntimeConfig? configuredPaths;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void OnFrameCallback(nint userData, int width, int height, ulong frameGeneration);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void OnStringCallback(nint userData, nint utf8Text);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void OnIntCallback(nint userData, int value);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void OnNewTabCallback(nint userData, nint utf8Url, int activate);

    [StructLayout(LayoutKind.Sequential)]
    public struct ViewCallbacks
    {
        public nint UserData;
        public nint OnFrame;
        public nint OnUrlChanged;
        public nint OnTitleChanged;
        public nint OnLoadingChanged;
        public nint OnCursorChanged;
        public nint OnHoveredUrlChanged;
        public nint OnNewTabRequested;
    }

    public static void EnsureInitialized(LadybirdRuntimeConfig config)
    {
        lock (InitLock)
        {
            if (loadedBridgeHandle != nint.Zero)
            {
                return;
            }

            configuredPaths = config;

            // Ensure dependent lagom-*.dll and vcpkg runtime DLLs in ladybird\Build\release\bin
            // are discoverable when loading ladybird_bridge.dll.
            string existingPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            string binDir = config.LadybirdBinDir;
            if (!existingPath.Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Any(entry => string.Equals(entry.TrimEnd('\\'), binDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)))
            {
                Environment.SetEnvironmentVariable("PATH", $"{binDir};{existingPath}");
            }

            loadedBridgeHandle = NativeLibrary.Load(config.BridgeDllPath);

            if (!resolverRegistered)
            {
                NativeLibrary.SetDllImportResolver(typeof(LadybirdNative).Assembly, ResolveNativeLibrary);
                resolverRegistered = true;
            }
        }
    }

    private static nint ResolveNativeLibrary(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (string.Equals(libraryName, LibraryName, StringComparison.OrdinalIgnoreCase))
        {
            if (loadedBridgeHandle != nint.Zero)
            {
                return loadedBridgeHandle;
            }

            if (configuredPaths is { } cfg)
            {
                loadedBridgeHandle = NativeLibrary.Load(cfg.BridgeDllPath);
                return loadedBridgeHandle;
            }
        }

        return nint.Zero;
    }

    public static string GetLastError()
    {
        nint ptr = lb_last_error();
        return ptr == nint.Zero ? string.Empty : Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
    }

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern nint lb_last_error();

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern nint lb_engine_create(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string ladybirdBinDir,
        int temporaryProfile);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void lb_engine_destroy(nint engine);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern nint lb_view_create(
        nint engine,
        int width,
        int height,
        double devicePixelRatio,
        in ViewCallbacks callbacks);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void lb_view_destroy(nint view);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void lb_view_load_url(
        nint view,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string urlUtf8);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void lb_view_load_html(
        nint view,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string htmlUtf8);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void lb_view_reload(nint view);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void lb_view_stop(nint view);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void lb_view_go_back(nint view);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void lb_view_go_forward(nint view);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void lb_view_resize(nint view, int width, int height, double devicePixelRatio);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void lb_view_set_focus(nint view, int focused);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void lb_view_set_gpu_presentation(nint view, int enabled);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void lb_view_zoom_in(nint view);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void lb_view_zoom_out(nint view);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void lb_view_reset_zoom(nint view);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern double lb_view_get_zoom_level(nint view);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void lb_view_mouse_event(
        nint view,
        int type,
        int x,
        int y,
        int button,
        int buttons,
        int modifiers,
        int clickCount);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void lb_view_wheel_event(
        nint view,
        int x,
        int y,
        double deltaX,
        double deltaY,
        int buttons,
        int modifiers);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern void lb_view_key_event(
        nint view,
        int isDown,
        uint keyCode,
        uint codePoint,
        int modifiers,
        int repeat,
        int shouldInsertText);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int lb_view_get_frame_info(
        nint view,
        out int outWidth,
        out int outHeight,
        out ulong outGeneration);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int lb_view_get_frame_kind(nint view);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int lb_view_acquire_gpu_frame(
        nint view,
        out nint outSharedHandle,
        out ulong outTextureId,
        out int outWidth,
        out int outHeight,
        out ulong outGeneration);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int lb_view_copy_frame_bgra(
        nint view,
        ref byte dstBuffer,
        int dstCapacityBytes,
        out int outWidth,
        out int outHeight,
        out ulong outGeneration);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    public static extern int lb_view_copy_frame_rgba(
        nint view,
        [Out] byte[] dstBuffer,
        int dstCapacityBytes,
        out int outWidth,
        out int outHeight,
        out ulong outGeneration);
}
