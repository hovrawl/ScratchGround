using ScratchGround;
using ScratchGround.Browser.Ladybird.Engine;

namespace ScratchGround.Browser.Ladybird.Tabs;

internal sealed class LadybirdTab : IDisposable
{
    private readonly SharedTextureSurface gpuSurface = new();
    private readonly PixelSurface cpuSurface = new();
    private ulong lastPresentedGeneration;
    private int lastDeviceWidth;
    private int lastDeviceHeight;
    private double lastDeviceScale;
    private bool gpuFallbackTriggered;
    private bool disposed;

    public LadybirdTab(int id, LadybirdView view, int initialDeviceWidth, int initialDeviceHeight, double initialScale)
    {
        Id = id;
        View = view ?? throw new ArgumentNullException(nameof(view));
        lastDeviceWidth = initialDeviceWidth;
        lastDeviceHeight = initialDeviceHeight;
        lastDeviceScale = initialScale;
        View.SetGpuPresentation(true);
        CurrentState = view.GetState();
    }

    public int Id { get; }
    public LadybirdView View { get; }
    public LadybirdViewState CurrentState { get; private set; }
    public SharedTextureFrame? CurrentGpuFrame { get; private set; }
    public PixelImage? CurrentFrame { get; private set; }
    public bool IsUsingGpuPresentation { get; private set; }

    public bool IsLoading => CurrentState.IsLoading;

    public string DisplayTitle
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(CurrentState.Title))
            {
                return CurrentState.Title;
            }

            if (!string.IsNullOrWhiteSpace(CurrentState.Url))
            {
                if (Uri.TryCreate(CurrentState.Url, UriKind.Absolute, out Uri? uri) && !string.IsNullOrWhiteSpace(uri.Host))
                {
                    return uri.Host;
                }

                return CurrentState.Url;
            }

            return "New Tab";
        }
    }

    public string Monogram
    {
        get
        {
            string source = DisplayTitle;
            if (!string.IsNullOrWhiteSpace(CurrentState.Url) &&
                Uri.TryCreate(CurrentState.Url, UriKind.Absolute, out Uri? uri) &&
                !string.IsNullOrWhiteSpace(uri.Host))
            {
                string host = uri.Host;
                if (host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) && host.Length > 4)
                {
                    host = host[4..];
                }

                source = host;
            }

            foreach (char ch in source)
            {
                if (char.IsLetterOrDigit(ch))
                {
                    return char.ToUpperInvariant(ch).ToString();
                }
            }

            return "•";
        }
    }

    public void Poll()
    {
        if (disposed)
        {
            return;
        }

        if (!gpuFallbackTriggered && gpuSurface.HasOpenFailure)
        {
            gpuFallbackTriggered = true;
            gpuSurface.Clear();
            CurrentGpuFrame = null;
            IsUsingGpuPresentation = false;
            View.SetGpuPresentation(false);
        }

        CurrentState = View.GetState();
        if (!gpuFallbackTriggered &&
            View.TryUpdateGpuFrame(gpuSurface, ref lastPresentedGeneration, out SharedTextureFrame? nextGpuFrame) &&
            nextGpuFrame is not null)
        {
            CurrentGpuFrame = nextGpuFrame;
            CurrentFrame = null;
            IsUsingGpuPresentation = true;
            return;
        }

        if (View.TryUpdateFrame(cpuSurface, ref lastPresentedGeneration, out PixelImage? nextFrame) && nextFrame is not null)
        {
            CurrentFrame = nextFrame;
            CurrentGpuFrame = null;
            IsUsingGpuPresentation = false;
        }
    }

    public void SyncGeometry(int deviceWidth, int deviceHeight, double scale)
    {
        if (disposed)
        {
            return;
        }

        if (deviceWidth == lastDeviceWidth &&
            deviceHeight == lastDeviceHeight &&
            Math.Abs(scale - lastDeviceScale) <= 0.001)
        {
            return;
        }

        lastDeviceWidth = deviceWidth;
        lastDeviceHeight = deviceHeight;
        lastDeviceScale = scale;
        View.Resize(deviceWidth, deviceHeight, scale);
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        gpuSurface.Dispose();
        View.Dispose();
    }
}
