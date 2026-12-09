using ScratchGround.Browser;
using ScratchGround.Browser.Engine;
using ScratchGround.Browser.Tabs;

namespace ScratchGround.Tests.Browser;

public sealed class TabLifecycleTests
{
    [Fact]
    public async Task SwitchingTabsTransitionsActiveToBackgroundLiveAndBack()
    {
        var sessions = new List<FakeBrowserPageSession>();
        using var scene = new BrowserScene(
            new BrowserLaunchOptions(BrowserSessionMode.Browser, "https://one.example/"),
            sessionFactory: (_, _, _) =>
            {
                var fake = new FakeBrowserPageSession();
                sessions.Add(fake);
                return fake;
            });

        TabModel first = scene.Tabs[0];
        await first.Worker!.FlushAsync();
        Assert.Equal(TabLifecycleState.Active, first.LifecycleState);

        TabModel second = scene.CreateTab("https://two.example/", select: true);
        await second.Worker!.FlushAsync();

        Assert.Equal(TabLifecycleState.BackgroundLive, first.LifecycleState);
        Assert.Equal(TabLifecycleState.Active, second.LifecycleState);

        scene.SelectTab(0);
        Assert.Equal(TabLifecycleState.Active, first.LifecycleState);
        Assert.Equal(TabLifecycleState.BackgroundLive, second.LifecycleState);
    }

    [Fact]
    public async Task PauseAndResumeViaPaletteFreezeWithoutDisposingAndIdleTabsDoNotPollUi()
    {
        var fake = new FakeBrowserPageSession();
        int invalidateCount = 0;
        using var scene = new BrowserScene(
            new BrowserLaunchOptions(BrowserSessionMode.Minimal, "https://example.com/"),
            sessionFactory: (_, _, _) => fake,
            requestInvalidate: () => Interlocked.Increment(ref invalidateCount));

        TabModel tab = scene.ActiveTab!;
        await tab.Worker!.FlushAsync();
        tab.PollSnapshot();
        Assert.False(scene.HasActiveAnimations);
        Assert.True(Volatile.Read(ref invalidateCount) > 0, "Publishing a snapshot should request UI invalidation.");

        // Invoke Pause Tab through command palette
        scene.OpenCommandPalette("Pause Tab");
        Assert.True(scene.CommandPalette.ExecuteSelected());
        await tab.Worker.FlushAsync();

        Assert.Equal(TabLifecycleState.Paused, tab.LifecycleState);
        Assert.False(fake.Disposed);
        Assert.False(scene.HasActiveAnimations);

        // Invoke Resume Tab through command palette
        scene.OpenCommandPalette("Resume Tab");
        Assert.True(scene.CommandPalette.ExecuteSelected());
        await tab.Worker.FlushAsync();

        Assert.Equal(TabLifecycleState.Active, tab.LifecycleState);
        Assert.False(scene.HasActiveAnimations);
    }

    [Fact]
    public async Task HibernateCapturesSnapshotDisposesSessionAndWakeRestoresUrlAndScroll()
    {
        var sessions = new List<FakeBrowserPageSession>();
        using var scene = new BrowserScene(
            new BrowserLaunchOptions(BrowserSessionMode.Browser, "https://docs.example/guide"),
            sessionFactory: (_, _, _) =>
            {
                var fake = new FakeBrowserPageSession();
                sessions.Add(fake);
                return fake;
            });

        TabModel tab = scene.ActiveTab!;
        await tab.Worker!.FlushAsync();
        tab.PollSnapshot();

        // Simulate user scrolling down on the page
        tab.Worker.Scroll(100, 100, deltaX: 24, deltaY: 420);
        await tab.Worker.FlushAsync();
        tab.PollSnapshot();

        FakeBrowserPageSession originalSession = sessions[0];
        TabHibernationSnapshot snapshot = await scene.HibernateTabAsync(tab);

        Assert.Equal(TabLifecycleState.Hibernated, tab.LifecycleState);
        Assert.Null(tab.Worker);
        Assert.True(originalSession.Disposed);
        Assert.Equal("https://docs.example/guide", snapshot.Url);
        Assert.Equal(24.0, snapshot.ScrollX, precision: 2);
        Assert.Equal(420.0, snapshot.ScrollY, precision: 2);
        Assert.NotNull(snapshot.LastPreviewFrame);
        Assert.False(scene.HasActiveAnimations);

        // Open a second tab, then select the hibernated first tab to wake it
        scene.CreateTab("https://other.example/", select: true);
        scene.SelectTab(0);

        Assert.Equal(TabLifecycleState.Active, tab.LifecycleState);
        Assert.NotNull(tab.Worker);
        Assert.Equal(3, sessions.Count);

        FakeBrowserPageSession wokenSession = sessions[2];
        await tab.Worker!.FlushAsync();

        Assert.Contains("Navigate:https://docs.example/guide", wokenSession.Operations);
        Assert.Contains("ScrollTo:24,420", wokenSession.Operations);
    }

    [Fact]
    public void ClosingLastTabReopensDefaultTabInBrowserModeAndClosesWindowInMinimalMode()
    {
        bool browserClosed = false;
        using var browserScene = new BrowserScene(
            new BrowserLaunchOptions(BrowserSessionMode.Browser, "https://example.com/"),
            sessionFactory: (_, _, _) => new FakeBrowserPageSession(),
            requestClose: () => browserClosed = true);

        Assert.True(browserScene.CloseTab(0));
        Assert.False(browserClosed);
        Assert.Single(browserScene.Tabs);

        bool minimalClosed = false;
        using var minimalScene = new BrowserScene(
            new BrowserLaunchOptions(BrowserSessionMode.Minimal, "https://example.com/"),
            sessionFactory: (_, _, _) => new FakeBrowserPageSession(),
            requestClose: () => minimalClosed = true);

        Assert.True(minimalScene.CloseTab(0));
        Assert.True(minimalClosed);
        Assert.Empty(minimalScene.Tabs);
    }
}
