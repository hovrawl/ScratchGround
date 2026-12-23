namespace ScratchGround.Kit;

/// <summary>
/// A small card window, such as a settings window: centred on the monitor under the cursor, drawn with the card
/// chrome of its theme, and the Kit's aspect renderer on. The Bar's and the Dock's settings windows were this.
/// </summary>
/// <remarks>
/// <para>Derive from it and describe the card in <see cref="DescribeCard"/>. Other threads use
/// <see cref="RequestFocus"/>, <see cref="Refresh"/> and <see cref="RequestClose"/>; each only posts to the window's
/// own thread. Run it on a thread of its own with <see cref="KitWindowThread{TWindow}"/>.</para>
/// <para>What the window edits, and whether closing saves or cancels, stay with the app.</para>
/// </remarks>
public abstract class KitCardWindow : WindowsUiWindow
{
    private int pendingFocus;

    /// <summary>Creates the window centred on the cursor's monitor.</summary>
    /// <param name="title">The window's title, shown in the taskbar and Alt+Tab.</param>
    /// <param name="widthDips">The card's width in DIPs.</param>
    /// <param name="heightDips">The card's height in DIPs.</param>
    /// <param name="theme">The theme it opens in, which sets its first chrome.</param>
    /// <param name="topmost">True to keep it above other windows.</param>
    /// <param name="showInTaskbar">True to give it a taskbar button.</param>
    protected KitCardWindow(string title, float widthDips, float heightDips, KitTheme theme, bool topmost = true, bool showInTaskbar = true)
        : base(CreateOptions(title, widthDips, heightDips, theme, topmost, showInTaskbar))
    {
        WidthDips = widthDips;
        HeightDips = heightDips;
    }

    /// <summary>The card's width in DIPs.</summary>
    protected float WidthDips { get; }

    /// <summary>The card's height in DIPs.</summary>
    protected float HeightDips { get; }

    /// <summary>The theme to draw the chrome in now. The window asks again each frame, so a theme change shows at
    /// once.</summary>
    protected abstract KitTheme CurrentTheme { get; }

    /// <summary>The window's corner radius in DIPs.</summary>
    protected virtual float CornerRadius => 12;

    /// <summary>Moves the window to the monitor under the cursor and brings it to the front on its next frame. Safe
    /// from any thread.</summary>
    public void RequestFocus()
    {
        Interlocked.Exchange(ref pendingFocus, 1);
        Host.PostInvalidate();
    }

    /// <summary>Describes the window again, for when its data or theme changed. Safe from any thread.</summary>
    public void Refresh() => Host.PostInvalidate();

    /// <summary>Closes the window. Safe from any thread.</summary>
    public void RequestClose() => Host.PostClose();

    /// <summary>Describes the card, filling the window.</summary>
    protected abstract void DescribeCard(UiBuilder ui, ITextLayoutMeasurer layout);

    /// <inheritdoc />
    protected override void OnStarted() => Host.Activate();

    /// <inheritdoc />
    protected sealed override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)
    {
        if (Interlocked.Exchange(ref pendingFocus, 0) == 1)
        {
            KitPlacement placement = KitWindows.CenteredOnCursorMonitor(WidthDips, HeightDips);
            Host.SetBounds(placement.Bounds, placement.Dpi);
            Host.Activate();
        }

        DescribeCard(ui, layout);
    }

    /// <inheritdoc />
    protected override WindowsUiWindowChrome PresentChrome() => KitWindows.CardChrome(CurrentTheme, CornerRadius);

    private static WindowsUiHostOptions CreateOptions(string title, float widthDips, float heightDips, KitTheme theme,
        bool topmost, bool showInTaskbar)
    {
        ArgumentNullException.ThrowIfNull(theme);
        KitPlacement placement = KitWindows.CenteredOnCursorMonitor(widthDips, heightDips);
        return new WindowsUiHostOptions(title, placement.Bounds, topmost: topmost, showInTaskbar: showInTaskbar,
            noActivate: false, chrome: KitWindows.CardChrome(theme))
        {
            AspectRenderer = new KitAspectRenderer(),
        };
    }
}
