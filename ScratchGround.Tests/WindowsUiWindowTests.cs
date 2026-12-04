using ScratchGround;

namespace ScratchGround.Tests;

public sealed class WindowsUiWindowTests
{
    [Fact]
    public void DefaultHooksAreSafeAndApplicationResourcesAreDisposedOnce()
    {
        var window = new TestWindow();
        WindowsUiHostCallbacks callbacks = window.Callbacks;
        var input = new WindowsUiInputEvent(
            WindowsUiInputKind.FocusLost, null, null, null, 0, 0, 96, 0);
        var frame = new ElementFrame(new DrawRect(0, 0, 1, 1), [], []);

        Assert.False(callbacks.HasFocusedTextEditor!());
        Assert.False(callbacks.HasActiveAnimations!());
        Assert.False(callbacks.Input!(input));
        Assert.Same(frame, callbacks.PresentFrame!(frame));
        Assert.NotNull(callbacks.AdvanceAnimationFrame);
        Assert.Null(callbacks.AdvanceAnimations);
        Assert.Null(callbacks.PresentSurface);
        Assert.Null(callbacks.SurfaceAnimationRequested);
        Assert.Null(callbacks.SurfaceAnimationCompleted);
        Assert.False(callbacks.GlobalHotKeyPressed!(0));
        callbacks.Started!();
        Assert.Equal(0, window.DisposeCount);

        window.Dispose();
        window.Dispose();

        Assert.Equal(1, window.DisposeCount);
        Assert.Throws<ObjectDisposedException>(() => window.Run());
    }

    [Fact]
    public void RuntimeHotkeysRequireALiveWindowAndRejectDisposedHosts()
    {
        var host = new WindowsUiHost(new WindowsUiHostOptions("Test", new ScreenPixelRect(0, 0, 100, 100)));
        var hotKey = new WindowsUiHotKey(WindowsUiKey.Space, control: true, alt: true);

        Assert.Throws<InvalidOperationException>(() => host.RegisterGlobalHotKey(hotKey));
        host.UnregisterGlobalHotKey();
        host.Dispose();

        Assert.Throws<ObjectDisposedException>(() => host.RegisterGlobalHotKey(hotKey));
        Assert.Throws<ObjectDisposedException>(() => host.UnregisterGlobalHotKey());
    }

    [Fact]
    public void HooksForwardStartupAndBothAnimationTimesToTheSingleOwner()
    {
        using var window = new HookWindow();
        WindowsUiHostCallbacks callbacks = window.Callbacks;

        callbacks.Started!();
        callbacks.AdvanceAnimationFrame!(123, 0.125);
        Assert.True(callbacks.GlobalHotKeyPressed!(124));

        Assert.True(window.Started);
        Assert.Equal((123d, 0.125d), window.FrameTime);
        Assert.Equal(124, window.HotKeyTime);
    }

    private sealed class HookWindow : TestWindow
    {
        internal bool Started { get; private set; }
        internal (double, double) FrameTime { get; private set; }
        internal double HotKeyTime { get; private set; }

        protected override void OnStarted() => Started = true;

        protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds) =>
            FrameTime = (elapsedSeconds, deltaSeconds);

        protected override bool OnGlobalHotKeyPressed(double nowSeconds)
        {
            HotKeyTime = nowSeconds;
            return true;
        }
    }

    private class TestWindow : WindowsUiWindow
    {
        internal TestWindow() : base(new WindowsUiHostOptions("Test", new ScreenPixelRect(0, 0, 100, 100)))
        {
        }

        internal int DisposeCount { get; private set; }
        internal WindowsUiHostCallbacks Callbacks => CreateCallbacks();

        protected override IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout) => [];

        protected override void DisposeApplicationResources() => DisposeCount++;
    }
}