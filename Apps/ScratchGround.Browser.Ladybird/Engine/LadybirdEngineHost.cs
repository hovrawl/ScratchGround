using ScratchGround.Browser.Ladybird.Native;

namespace ScratchGround.Browser.Ladybird.Engine;

public sealed class LadybirdEngineHost : IDisposable
{
    private readonly object disposeLock = new();
    private nint handle;
    private bool disposed;

    public LadybirdRuntimeConfig RuntimeConfig { get; }

    internal nint Handle
    {
        get
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            return handle;
        }
    }

    public LadybirdEngineHost(LadybirdRuntimeConfig runtimeConfig, bool temporaryProfile = false)
    {
        RuntimeConfig = runtimeConfig;
        LadybirdNative.EnsureInitialized(runtimeConfig);

        handle = LadybirdNative.lb_engine_create(runtimeConfig.LadybirdBinDir, temporaryProfile ? 1 : 0);
        if (handle == nint.Zero)
        {
            string error = LadybirdNative.GetLastError();
            throw new InvalidOperationException(
                string.IsNullOrWhiteSpace(error)
                    ? "Failed to initialize Ladybird engine."
                    : $"Failed to initialize Ladybird engine: {error}");
        }
    }

    public LadybirdView CreateView(
        int widthPixels,
        int heightPixels,
        double devicePixelRatio,
        Action? onStateChanged = null)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return new LadybirdView(this, widthPixels, heightPixels, devicePixelRatio, onStateChanged);
    }

    public void Dispose()
    {
        nint toDestroy;
        lock (disposeLock)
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
            LadybirdNative.lb_engine_destroy(toDestroy);
        }
    }
}
