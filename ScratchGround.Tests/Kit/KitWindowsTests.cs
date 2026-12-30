using ScratchGround;
using ScratchGround.Kit;

namespace ScratchGround.Tests.Kit;

public class KitWindowsTests
{
    private static readonly ScreenPixelRect Start = new(100, 100, 800, 600);

    [Fact]
    public void WindowStateMovesMaximisesAndRestores()
    {
        var state = new KitWindowState(Start, 96);
        var calls = new List<(ScreenPixelRect Bounds, uint Dpi)>();
        void Set(ScreenPixelRect bounds, uint dpi) => calls.Add((bounds, dpi));

        Assert.True(state.MoveByPixels(10, -20, Set));
        Assert.Equal(Start with { X = 110, Y = 80 }, state.CurrentBounds);
        Assert.False(state.MoveByPixels(0, 0, Set));

        var monitor = new WindowsMonitorInfo(new(0, 0, 2560, 1440), new(0, 0, 2560, 1400), 144);
        state.ToggleMaximize(monitor, Set);
        Assert.True(state.IsMaximized);
        Assert.Equal(monitor.WorkArea, state.CurrentBounds);
        Assert.Equal(144u, state.CurrentDpi);
        Assert.False(state.MoveByPixels(5, 5, Set));
        Assert.False(state.SetRestoredBounds(Start, 96, Set));

        state.ToggleMaximize(monitor, Set);
        Assert.False(state.IsMaximized);
        Assert.Equal(Start with { X = 110, Y = 80 }, state.CurrentBounds);
        Assert.Equal(96u, state.CurrentDpi);
        Assert.Equal(3, calls.Count);
    }

    [Fact]
    public void AFailedSetLeavesTheStateAsItWas()
    {
        var state = new KitWindowState(Start, 96);
        Assert.Throws<InvalidOperationException>(() => state.MoveByPixels(5, 5, (_, _) => throw new InvalidOperationException()));
        Assert.Equal(Start, state.CurrentBounds);
    }

    [Theory]
    [InlineData(2, 2, KitResizeEdge.TopLeft)]
    [InlineData(400, 2, KitResizeEdge.Top)]
    [InlineData(797, 300, KitResizeEdge.Right)]
    [InlineData(797, 597, KitResizeEdge.BottomRight)]
    [InlineData(2, 597, KitResizeEdge.BottomLeft)]
    [InlineData(400, 300, KitResizeEdge.None)]
    [InlineData(-1, 300, KitResizeEdge.None)]
    public void ResizeEdgesAreFoundNearTheBorder(int x, int y, KitResizeEdge expected) =>
        Assert.Equal(expected, KitWindowState.HitTestResizeEdge(x, y, 800, 600, 6));

    [Fact]
    public void ResizingKeepsTheOppositeEdgesAndTheMinimumSize()
    {
        Assert.Equal(new ScreenPixelRect(50, 100, 850, 600), KitWindowState.ResizedBounds(Start, KitResizeEdge.Left, -50, 0, 200, 150));
        Assert.Equal(new ScreenPixelRect(700, 100, 200, 600), KitWindowState.ResizedBounds(Start, KitResizeEdge.Left, 900, 0, 200, 150));
        Assert.Equal(new ScreenPixelRect(100, 100, 800, 150), KitWindowState.ResizedBounds(Start, KitResizeEdge.Bottom, 0, -900, 200, 150));
        Assert.Equal(UiCursor.ResizeNwSe, KitWindowState.CursorFor(KitResizeEdge.BottomRight));
        Assert.Null(KitWindowState.CursorFor(KitResizeEdge.None));
    }

    [Fact]
    public void StartupRegistrationWritesTheQuotedExeAndRemovesIt()
    {
        var store = new MemoryStore();
        string exe = OperatingSystem.IsWindows() ? @"C:\Apps\Bar\HomeSpace.Bar.exe" : "/apps/HomeSpace.Bar.exe";
        var startup = new KitStartupRegistration("HomeSpace.Bar", store, () => exe, _ => true);

        Assert.False(startup.IsEnabled());
        startup.SetEnabled(true);
        Assert.Equal($"\"{Path.GetFullPath(exe)}\"", store.Values[(KitStartupRegistration.RunKeyPath, "HomeSpace.Bar")]);
        Assert.True(startup.IsEnabled());

        store.Values[(KitStartupRegistration.RunKeyPath, "HomeSpace.Bar")] = "\"C:\\Elsewhere\\Other.exe\"";
        Assert.False(startup.IsEnabled());

        startup.SetEnabled(false);
        Assert.Empty(store.Values);
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative\\App.exe")]
    [InlineData("/apps/App.dll")]
    [InlineData("/apps/dotnet.exe")]
    [InlineData("/apps/App.exe & calc")]
    public void StartupRegistrationRefusesPathsThatArentTheAppsOwnExe(string path) =>
        Assert.Throws<ArgumentException>(() => KitStartupRegistration.Command(path, _ => true));

    [Fact]
    public void StartupRegistrationRefusesAMissingFile() =>
        Assert.Throws<ArgumentException>(() => KitStartupRegistration.Command(Path.GetFullPath("/apps/App.exe"), _ => false));

    [Fact]
    public void SummonStartsHiddenAndEndsAtRestTakingInput()
    {
        WindowsUiSurfaceAnimation summon = KitSurfaceAnimations.Summon(10);
        Assert.False(summon.StartPresentation.IsVisible);
        Assert.True(summon.EndPresentation.IsVisible);
        Assert.True(summon.EndPresentation.AcceptsInput);
        Assert.Equal(-48, summon.StartPresentation.OffsetYDips, 3);
        Assert.Equal(0, summon.StartPresentation.Opacity, 3);
        WindowsUiSurfacePresentation end = summon.Evaluate(10 + KitSurfaceAnimations.SummonSeconds);
        Assert.Equal(1, end.Opacity, 3);
        Assert.Equal(0, end.OffsetYDips, 3);

        WindowsUiSurfaceAnimation dismiss = KitSurfaceAnimations.Dismiss(0);
        Assert.False(dismiss.EndPresentation.IsVisible);
        Assert.Equal(0, dismiss.EndPresentation.Opacity, 3);

        WindowsUiSurfaceAnimation recover = KitSurfaceAnimations.Recover(0, dismiss.Evaluate(0.1));
        Assert.Equal(1, recover.EndPresentation.Opacity, 3);
        Assert.Throws<ArgumentOutOfRangeException>(() => KitSurfaceAnimations.Sample(0, 0, _ => KitSurfacePose.Rest, true, true, true));
    }

    [Fact]
    public void CardChromeFollowsTheTheme()
    {
        Assert.Equal(WindowsUiWindowChrome.FloatingCardLight(12), KitWindows.CardChrome(KitThemes.Light));
        Assert.Equal(WindowsUiWindowChrome.FloatingCardDark(12), KitWindows.CardChrome(KitThemes.Mocha));
        KitPlacement placement = KitWindows.CenteredOn(new WindowsMonitorInfo(new(0, 0, 1920, 1080), new(0, 0, 1920, 1040), 192), 400, 300);
        Assert.Equal(new ScreenPixelRect(560, 220, 800, 600), placement.Bounds);
        Assert.Equal(192u, placement.Dpi);
    }

    [Fact]
    public void AppIdsForSingleInstanceAreChecked()
    {
        Assert.Throws<ArgumentException>(() => KitSingleInstance.TryAcquire("bad name"));
        Assert.Equal(@"Local\HomeSpace.Bar.SingleInstance", KitSingleInstance.MutexName("HomeSpace.Bar"));
        if (!OperatingSystem.IsWindows())
        {
            return; // A second copy asks user32 to let the first take the foreground, so this part runs on Windows.
        }

        string id = "ScratchGround.Tests." + Guid.NewGuid().ToString("N");
        using KitSingleInstance? first = KitSingleInstance.TryAcquire(id);
        Assert.NotNull(first);
        using var summoned = new ManualResetEventSlim();
        first.StartListening(summoned.Set);
        Assert.Null(KitSingleInstance.TryAcquire(id));
        Assert.True(summoned.Wait(TimeSpan.FromSeconds(30)));
    }

    private sealed class MemoryStore : IKitRegistryStore
    {
        public Dictionary<(string, string), string> Values { get; } = [];

        public string? Read(string keyPath, string valueName) => Values.GetValueOrDefault((keyPath, valueName));

        public void Write(string keyPath, string valueName, string value) => Values[(keyPath, valueName)] = value;

        public void Delete(string keyPath, string valueName) => Values.Remove((keyPath, valueName));
    }
}
