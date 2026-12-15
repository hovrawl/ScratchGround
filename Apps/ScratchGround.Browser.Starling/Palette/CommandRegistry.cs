using ScratchGround.Browser.Starling.Tabs;

namespace ScratchGround.Browser.Starling.Palette;

public sealed record PaletteCommand(
    string Id,
    string Title,
    string? Subtitle,
    string? ShortcutHint,
    bool AvailableInMinimalMode,
    Action Execute);

public static class CommandRegistry
{
    public static IReadOnlyList<PaletteCommand> BuildCommands(
        BrowserSessionMode mode,
        IReadOnlyList<TabModel> tabs,
        TabModel? activeTab,
        bool isRailPinned,
        Action<string> navigate,
        Action reload,
        Action back,
        Action forward,
        Action newTab,
        Action closeActiveTab,
        Action<int> selectTab,
        Action togglePauseActiveTab,
        Action toggleHibernateActiveTab,
        Action toggleRailPin,
        Action quit)
    {
        var commands = new List<PaletteCommand>();

        if (activeTab is not null)
        {
            commands.Add(new PaletteCommand(
                "nav-reload",
                "Reload Page",
                activeTab.Url,
                "Ctrl+R",
                AvailableInMinimalMode: true,
                reload));

            if (activeTab.CanGoBack)
            {
                commands.Add(new PaletteCommand(
                    "nav-back",
                    "Go Back",
                    "Navigate to previous history entry",
                    "Alt+Left",
                    AvailableInMinimalMode: true,
                    back));
            }

            if (activeTab.CanGoForward)
            {
                commands.Add(new PaletteCommand(
                    "nav-forward",
                    "Go Forward",
                    "Navigate to next history entry",
                    "Alt+Right",
                    AvailableInMinimalMode: true,
                    forward));
            }

            if (activeTab.LifecycleState != TabLifecycleState.Hibernated)
            {
                bool isPaused = activeTab.LifecycleState == TabLifecycleState.Paused;
                commands.Add(new PaletteCommand(
                    isPaused ? "tab-resume" : "tab-pause",
                    isPaused ? "Resume Tab" : "Pause Tab",
                    isPaused
                        ? "Resume timers and rendering for this tab"
                        : "Freeze timers and rendering while keeping page state in memory",
                    null,
                    AvailableInMinimalMode: true,
                    togglePauseActiveTab));
            }

            if (mode == BrowserSessionMode.Browser)
            {
                bool isHibernated = activeTab.LifecycleState == TabLifecycleState.Hibernated;
                commands.Add(new PaletteCommand(
                    isHibernated ? "tab-wake" : "tab-hibernate",
                    isHibernated ? "Wake Tab" : "Hibernate Tab",
                    isHibernated
                        ? "Reload saved URL and restore scroll offset"
                        : "Snapshot URL and scroll offset, then dispose engine session",
                    null,
                    AvailableInMinimalMode: false,
                    toggleHibernateActiveTab));
            }
        }

        if (mode == BrowserSessionMode.Browser)
        {
            commands.Add(new PaletteCommand(
                "tab-new",
                "New Tab",
                "Open a new browser tab",
                "Ctrl+T",
                AvailableInMinimalMode: false,
                newTab));

            commands.Add(new PaletteCommand(
                "tab-close",
                "Close Current Tab",
                "Close the active tab",
                "Ctrl+W",
                AvailableInMinimalMode: false,
                closeActiveTab));

            commands.Add(new PaletteCommand(
                "rail-toggle-pin",
                isRailPinned ? "Unpin Tab Rail" : "Pin Tab Rail Open",
                isRailPinned
                    ? "Collapse vertical tab rail back to icon bar"
                    : "Keep vertical tab rail expanded alongside viewport",
                null,
                AvailableInMinimalMode: false,
                toggleRailPin));

            for (int i = 0; i < tabs.Count; i++)
            {
                int tabIndex = i;
                TabModel tab = tabs[i];
                string statusTag = tab.LifecycleState switch
                {
                    TabLifecycleState.Paused => " [Paused]",
                    TabLifecycleState.Hibernated => " [Hibernated]",
                    _ => string.Empty
                };

                commands.Add(new PaletteCommand(
                    $"tab-switch-{tab.Id}",
                    $"Switch to Tab: {tab.Title}{statusTag}",
                    string.IsNullOrWhiteSpace(tab.Url) ? $"Tab #{tab.Id}" : tab.Url,
                    null,
                    AvailableInMinimalMode: false,
                    () => selectTab(tabIndex)));
            }
        }

        commands.Add(new PaletteCommand(
            "nav-example",
            "Open example.com",
            "https://example.com/",
            null,
            AvailableInMinimalMode: true,
            () => navigate("https://example.com/")));

        commands.Add(new PaletteCommand(
            "app-quit",
            "Quit Browser",
            "Close this window",
            null,
            AvailableInMinimalMode: true,
            quit));

        return commands;
    }
}
